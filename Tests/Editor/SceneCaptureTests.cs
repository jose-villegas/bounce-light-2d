using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Baiyuandian.BounceLight.Tests
{
    // When the scene capture is drawn and how large: the three things a project sets from outside (the
    // resolution share, the refresh share and the pause). Awake and LateUpdate are called by hand, since edit mode
    // runs neither; no frame is drawn, as the capture camera is only enabled for the render phase.
    [TestFixture]
    public class SceneCaptureTests
    {
        private const int Downscale = 4;

        // 100 seconds between captures, so the few milliseconds a frame adds mean nothing against a share of it.
        private const int FrameInterval = 6000;

        private GameObject _camera;
        private BounceLightSettings _settings;
        private SceneCapture _capture;

        [SetUp]
        public void SetUp()
        {
            Assume.That(Screen.width >= 16 && Screen.height >= 16, "needs a screen to size from");
            _settings = ScriptableObject.CreateInstance<BounceLightSettings>();
            _settings.MovingCamera = false;
            _settings.CaptureDownscale = Downscale;
            _settings.CaptureFrameInterval = FrameInterval;
            _camera = new GameObject("SceneCaptureTests", typeof(Camera));
            _capture = _camera.AddComponent<SceneCapture>();
            Field("_settings", _settings);
            Field("_capturedLayers", (LayerMask)1);
            Call("Awake");
            _capture.Acquire();
        }

        [TearDown]
        public void TearDown()
        {
            var texture = _capture != null ? _capture.CaptureTexture : null;
            Object.DestroyImmediate(_camera);
            if (texture != null)
            {
                texture.Release();
                Object.DestroyImmediate(texture);
            }

            Object.DestroyImmediate(_settings);
        }

        [Test]
        public void TheResolutionScale_SizesTheCapture_AndAnotherOneSizesItAgain()
        {
            _capture.ResolutionScale = 0.5f;
            Render();
            var camera = _camera.GetComponent<Camera>();
            Assert.That(_capture.CaptureTexture.width, Is.EqualTo((int)(camera.pixelWidth * 0.5f) / Downscale));
            Assert.That(_capture.CaptureTexture.height, Is.EqualTo((int)(camera.pixelHeight * 0.5f) / Downscale));

            _capture.ResolutionScale = 1f;
            Render();
            Assert.That(_capture.CaptureTexture.width, Is.EqualTo(camera.pixelWidth / Downscale));
        }

        [Test]
        public void APausedCapture_DrawsNothing_AndDrawsAgainWhenItIsLetGo()
        {
            _capture.Paused = true;
            Render();
            Assert.That(_capture.CaptureTexture, Is.Null);
            Assert.That(_capture.ContentVersion, Is.EqualTo(0));

            _capture.Paused = false;
            Render();
            Assert.That(_capture.CaptureTexture, Is.Not.Null);
        }

        [Test]
        public void TheRefreshScale_StretchesTheWait_NotJustTheNextOne()
        {
            _capture.SetRenderPhase(0.6f);

            _capture.RefreshScale = 2f;
            Call("LateUpdate");
            Assert.That(_capture.CaptureTexture, Is.Null, "60% of a wait of 1 is under the 2 it now takes");

            _capture.RefreshScale = 0.5f;
            Call("LateUpdate");
            Assert.That(_capture.CaptureTexture, Is.Not.Null, "and over the half it takes at the fastest");
        }

        [Test]
        public void ALongPause_IsNotFollowedByARunOfCaptures()
        {
            _capture.SetRenderPhase(50f);

            var captures = 0;
            for (var i = 0; i < 10; i++)
            {
                Call("LateUpdate");
                captures += CaptureCamera().enabled ? 1 : 0;
            }

            Assert.That(captures, Is.LessThanOrEqualTo(2));
        }

        // Its camera switched on for a frame that isn't drawn, say one skipped: the copy is still the one before.
        [Test]
        public void ACopyIsOnlyCountedOnceItIsDrawn()
        {
            Call("OnEnable");
            Render();
            Render();

            Assert.That(_capture.ContentVersion, Is.EqualTo(0));

            CaptureCamera().Render();
            Call("OnDisable");

            Assert.That(_capture.ContentVersion, Is.EqualTo(1));
            Assert.That(_capture.ContentArea.IsEmpty, Is.False);
        }

        [Test]
        public void ARolledCamera_IsCopiedUpright()
        {
            _camera.transform.rotation = Quaternion.Euler(0f, 0f, 30f);

            Render();

            Assert.That(Quaternion.Angle(CaptureCamera().transform.rotation, Quaternion.identity), Is.LessThan(1e-3f));
        }

        [Test]
        public void AMovingCamera_IsCopiedAtOnceWhereItGoes_AStillOneWaitsItsTurn()
        {
            Render();
            Call("LateUpdate");
            _camera.transform.position = new Vector3(30f, 0f, 0f);

            Call("LateUpdate");
            Assert.That(CaptureCamera().enabled, Is.False, "a still camera waits");

            _settings.MovingCamera = true;
            Call("LateUpdate");
            Assert.That(CaptureCamera().enabled, Is.True, "a moving one doesn't");
            Assert.That(CaptureCamera().transform.position.x, Is.EqualTo(30f).Within(1f));
        }

        [Test]
        public void WithNothingReadingIt_TheCaptureIsNotDrawn()
        {
            _capture.Release();

            Render();

            Assert.That(_capture.CaptureTexture, Is.Null);
        }

        [Test]
        public void SwitchedOff_ItsCameraStopsToo()
        {
            Render();
            var camera = CaptureCamera();
            Assume.That(camera.enabled, "a capture is due this frame");

            Call("OnDisable");

            Assert.That(camera.enabled, Is.False);
        }

        // The bounce light's quad is on this layer, and captured it would light itself.
        [Test]
        public void WhateverLayersArePicked_TheLightsOwnIsLeftOut()
        {
            var overlay = 1 << LayerMask.NameToLayer("TransparentFX");
            Object.DestroyImmediate(CaptureCamera().gameObject);
            Field("_capturedLayers", (LayerMask)~0);

            Call("Awake");

            Assert.That(CaptureCamera().cullingMask, Is.EqualTo(~overlay));
        }

        private Camera CaptureCamera()
        {
            return _capture.CaptureCamera;
        }

        // Puts the capture at the end of its wait and runs a frame.
        private void Render()
        {
            _capture.SetRenderPhase(1f);
            Call("LateUpdate");
        }

        private void Field(string name, object value)
        {
            typeof(SceneCapture)
                .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_capture, value);
        }

        private void Call(string method)
        {
            typeof(SceneCapture)
                .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(_capture, null);
        }
    }
}

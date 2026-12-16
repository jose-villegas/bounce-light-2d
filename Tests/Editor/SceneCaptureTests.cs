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
            Assert.That(_capture.CaptureTexture.width, Is.EqualTo((int)(Screen.width * 0.5f) / Downscale));
            Assert.That(_capture.CaptureTexture.height, Is.EqualTo((int)(Screen.height * 0.5f) / Downscale));

            _capture.ResolutionScale = 1f;
            Render();
            Assert.That(_capture.CaptureTexture.width, Is.EqualTo(Screen.width / Downscale));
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
                captures = _capture.ContentVersion;
            }

            Assert.That(captures, Is.LessThanOrEqualTo(2));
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
            return _camera.transform.Find("SceneCaptureCamera").GetComponent<Camera>();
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

using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Baiyuandian.BounceLight.Tests
{
    // The light while the camera scrolls, zooms and cuts: each moving frame must be the same picture as the same view
    // standing still until the light has settled. The scripts' messages are called by hand, in the order of a frame, and
    // the two cameras drawn after them, the copy's first.
    [TestFixture]
    public class MovingCameraTests
    {
        private const int Width = 320;
        private const int Height = 180;
        private const int Frames = 24;

        private static readonly int FieldOnId = Shader.PropertyToID("_BL2D_FieldOn");

        private readonly List<Object> _made = new();
        private BounceLightSettings _settings;
        private Camera _main;
        private SceneCapture _capture;
        private BounceLight2D _bounce;
        private LightField _field;
        private RenderTexture _target;

        [SetUp]
        public void SetUp()
        {
            Assume.That(LightPictures.CanDraw, "needs a graphics device");
            _settings = Made(ScriptableObject.CreateInstance<BounceLightSettings>());
            _settings.CaptureFrameInterval = 1;
            _settings.TexelsPerUnit = 16;
            _settings.ShadowStrength = 1f;
            _settings.BounceStrength = 1f;
            _settings.Reach = 1f;
            _settings.ShadowTint = Color.black;

            _target = Made(new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32));
            var go = Made(new GameObject("MovingCameraTests", typeof(Camera)));
            _main = go.GetComponent<Camera>();
            _main.enabled = false;
            _main.orthographic = true;
            _main.clearFlags = CameraClearFlags.SolidColor;
            _main.backgroundColor = new Color(0.5f, 0.5f, 0.5f);
            _main.targetTexture = _target;

            _capture = go.AddComponent<SceneCapture>();
            Set(_capture, "_settings", _settings);
            Set(_capture, "_capturedLayers", (LayerMask)1);
            Call(_capture, "Awake");
            Call(_capture, "OnEnable");
            _bounce = go.AddComponent<BounceLight2D>();
            Set(_bounce, "_settings", _settings);
            Call(_bounce, "Awake");
            Call(_bounce, "OnEnable");

            AmbientLight.Set(new Vector2(-1f, 1f), Color.white, 1f);
            _field = new LightField(_settings);
            BuildScene();
        }

        [TearDown]
        public void TearDown()
        {
            _field?.Dispose();
            if (_capture != null)
            {
                Call(_capture, "OnDisable");
                Call(_capture, "OnDestroy");
            }

            foreach (var made in _made)
            {
                Object.DestroyImmediate(made);
            }

            _made.Clear();
            Shader.SetGlobalFloat(FieldOnId, 0f);
        }

        // Ten units a second at 60 frames, off the axis so both of the grid's lines are crossed.
        [Test]
        public void AScroll_KeepsTheLightOnItsObjects()
        {
            AssertSameAsStill(i => new Pose(new Vector2(-2f + i * 0.1633f, -0.4f + i * 0.0333f), 4f));
        }

        [Test]
        public void AZoom_KeepsTheLightOnItsObjects()
        {
            AssertSameAsStill(i => new Pose(new Vector2(0.2f, 0f), 4f + i * 0.09f));
        }

        [Test]
        public void ARolledCamera_KeepsTheLightOnItsObjects()
        {
            AssertSameAsStill(i => new Pose(new Vector2(i * 0.05f, 0f), 4f, i * 2f));
        }

        [Test]
        public void ACaptureEverySecondFrame_LinesUpToo()
        {
            _settings.CaptureFrameInterval = 4;
            AssertSameAsStill(i => new Pose(new Vector2(-2f + i * 0.1f, 0f), 4f));
        }

        // The old place's light must not show in the new one, and the copy must not wait for its turn.
        [Test]
        public void ACut_ShowsNoLightOfThePlaceBefore_AndTheNewOnesAFrameLater()
        {
            Settle(new Pose(Vector2.zero, 4f));
            _settings.CaptureFrameInterval = 6000;
            Place(new Pose(new Vector2(40f, 0f), 4f));
            Frame();

            Assert.That(Overlay().enabled, Is.False);

            Frame();

            Assert.That(Overlay().enabled, Is.True);
        }

        [Test]
        public void TheSceneCopysGlobals_SayWhereItIs()
        {
            Settle(new Pose(new Vector2(5f, 3f), 4f));

            var min = Shader.GetGlobalVector("_BL2D_SceneMin");
            var size = Shader.GetGlobalVector("_BL2D_SceneSize");
            var red = new Vector2((4f - min.x) / size.x, (0f - min.y) / size.y);

            Assert.That(LightPictures.Read(_capture.CaptureTexture, red.x, red.y).r, Is.GreaterThan(0.9f));
            Assert.That(LightPictures.Read(_capture.CaptureTexture, red.x, red.y).g, Is.LessThan(0.1f));
        }

        // A shake or a follow script that runs after the capture must not carry the copy away from where it says it is.
        [Test]
        public void TheCameraMovedLateInTheFrame_LeavesTheCopyWhereItSays()
        {
            Settle(new Pose(Vector2.zero, 4f));
            _settings.CaptureFrameInterval = 6000;
            Place(new Pose(new Vector2(3f, 0f), 4f));
            Call(_capture, "LateUpdate");
            Place(new Pose(new Vector2(3.7f, 0.9f), 4f));
            _capture.CaptureCamera.Render();

            var area = _capture.ContentArea;
            var red = new Vector2((4f - area.Min.x) / area.Size.x, (0f - area.Min.y) / area.Size.y);
            Assert.That(LightPictures.Read(_capture.CaptureTexture, red.x, red.y).r, Is.GreaterThan(0.9f));
            Assert.That(LightPictures.Read(_capture.CaptureTexture, red.x, red.y).g, Is.LessThan(0.1f));
        }

        [Test]
        public void TheGather_TurnsItsBounceInTheWorld_AndKeepsToTheMipsThatHoldStill()
        {
            _settings.MipSpread = 3f;
            _settings.ShadowMipSpread = 0.5f;
            Settle(new Pose(Vector2.zero, 4f));
            var gather = (Material)typeof(BounceLight2D)
                .GetField("_gatherMaterial", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_bounce);
            var area = _capture.ContentArea;

            Assert.That(gather.GetFloat("_SideAspect"), Is.EqualTo(area.Size.x / area.Size.y).Within(1e-4f));
            Assert.That(gather.GetFloat("_MipSpread"), Is.EqualTo(4f / 3f).Within(1e-4f));
            Assert.That(gather.GetFloat("_ShadowMipSpread"), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(gather.GetVector("_LightMin"), Is.EqualTo((Vector4)area.Min));
        }

        private void AssertSameAsStill(System.Func<int, Pose> track)
        {
            Settle(track(0));
            var moving = new List<Color[]>();
            for (var i = 0; i < Frames; i++)
            {
                Place(track(i));
                Frame();
                moving.Add(Picture());
            }

            var seen = 0f;
            for (var i = 0; i < Frames; i++)
            {
                Settle(track(i));
                var still = Picture();
                Assert.That(Worst(moving[i], still), Is.LessThanOrEqualTo(2.5f / 255f), $"frame {i} is off the still one");

                SetOverlay(false);
                Place(track(i));
                _main.Render();
                seen = Mathf.Max(seen, Worst(still, Picture()));
                SetOverlay(true);
            }

            Assert.That(seen, Is.GreaterThan(0.2f), "there is light to see in it");
        }

        private void Settle(Pose pose)
        {
            Place(pose);
            for (var i = 0; i < 4; i++)
            {
                _capture.SetRenderPhase(1f);
                Frame();
            }
        }

        private void Place(Pose pose)
        {
            _main.transform.SetPositionAndRotation(
                new Vector3(pose.Position.x, pose.Position.y, -10f), Quaternion.Euler(0f, 0f, pose.Roll));
            _main.orthographicSize = pose.HalfHeight;
        }

        private void Frame()
        {
            _field.Tick(_main, 1f / 60f, 1f / 60f);
            Call(_bounce, "LateUpdate");
            Call(_capture, "LateUpdate");
            var camera = _capture.CaptureCamera;
            if (camera.enabled)
            {
                camera.Render();
            }

            _main.Render();
        }

        // Red, green and blue blocks on a grid, with a lamp among them.
        private void BuildScene()
        {
            var texture = Made(new Texture2D(4, 4));
            texture.SetPixels(System.Array.ConvertAll(new Color[16], _ => Color.white));
            texture.Apply();
            var sprite = Made(Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f, 4f));
            var colors = new[] { Color.red, Color.green, Color.blue };
            for (var x = -8; x <= 8; x++)
            {
                for (var y = -5; y <= 5; y++)
                {
                    var block = Made(new GameObject("Block", typeof(SpriteRenderer)));
                    block.transform.position = new Vector3(x * 2f, y * 2f);
                    var renderer = block.GetComponent<SpriteRenderer>();
                    renderer.sprite = sprite;
                    renderer.color = colors[((x + 2 * y) % 3 + 3 + 1) % 3];
                }
            }

            _field.RegisterLight(new FieldLight(new Vector3(1f, 1f), 3f, 2f, new LightTint(Color.yellow)));
            _field.RegisterLight(new FieldLight(new Vector3(-3f, -1f), 2f, 1f));
        }

        private Color[] Picture()
        {
            var previous = RenderTexture.active;
            RenderTexture.active = _target;
            var copy = new Texture2D(Width, Height, TextureFormat.RGBA32, false, true);
            copy.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            RenderTexture.active = previous;
            var pixels = copy.GetPixels();
            Object.DestroyImmediate(copy);
            return pixels;
        }

        private static float Worst(Color[] a, Color[] b)
        {
            var worst = 0f;
            for (var i = 0; i < a.Length; i++)
            {
                worst = Mathf.Max(worst, Mathf.Abs(a[i].r - b[i].r), Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b));
            }

            return worst;
        }

        private MeshRenderer Overlay()
        {
            return _main.transform.Find("BounceLightOverlay").GetComponent<MeshRenderer>();
        }

        private void SetOverlay(bool on)
        {
            Overlay().enabled = on;
        }

        private T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        private static void Set(Component on, string field, object value)
        {
            on.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(on, value);
        }

        private static void Call(Component on, string method)
        {
            on.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(on, null);
        }

        private readonly struct Pose
        {
            public Vector2 Position { get; }
            public float HalfHeight { get; }
            public float Roll { get; }

            public Pose(Vector2 position, float halfHeight, float roll = 0f)
            {
                Position = position;
                HalfHeight = halfHeight;
                Roll = roll;
            }
        }
    }
}

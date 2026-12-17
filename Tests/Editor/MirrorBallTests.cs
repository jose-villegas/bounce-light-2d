using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Baiyuandian.BounceLight.Tests
{
    // Two mirror balls with one material between coloured blocks: each shows what is round itself, on the right side.
    [TestFixture]
    public class MirrorBallTests
    {
        private const int Size = 256;
        private const float HalfHeight = 4f;

        private readonly List<Object> _made = new();
        private Camera _main;
        private SceneCapture _capture;
        private RenderTexture _target;
        private Sprite _square;

        [SetUp]
        public void SetUp()
        {
            Assume.That(LightPictures.CanDraw, "needs a graphics device");
            Shader.SetGlobalFloat("_BL2D_FieldOn", 0f);
            AmbientLight.Set(Vector2.up, Color.white, 1f);
            var settings = Made(ScriptableObject.CreateInstance<BounceLightSettings>());
            _target = Made(new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32));
            var go = Made(new GameObject("MirrorBallTests", typeof(Camera)));
            go.transform.position = new Vector3(30f, 0f, -10f);
            _main = go.GetComponent<Camera>();
            _main.enabled = false;
            _main.orthographic = true;
            _main.orthographicSize = HalfHeight;
            _main.clearFlags = CameraClearFlags.SolidColor;
            _main.backgroundColor = Color.black;
            _main.targetTexture = _target;
            _capture = go.AddComponent<SceneCapture>();
            Set("_settings", settings);
            Set("_capturedLayers", (LayerMask)1);
            Call("Awake");
            Call("OnEnable");
            _capture.Acquire();

            var texture = Made(new Texture2D(4, 4));
            texture.SetPixels(System.Array.ConvertAll(new Color[16], _ => Color.white));
            texture.Apply();
            _square = Made(Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f, 4f));
        }

        [TearDown]
        public void TearDown()
        {
            if (_capture != null)
            {
                Call("OnDisable");
                Call("OnDestroy");
            }

            foreach (var made in _made)
            {
                Object.DestroyImmediate(made);
            }

            _made.Clear();
        }

        [Test]
        public void EachBall_ShowsWhatIsBesideIt()
        {
            Scene();
            Frames(2);

            Assert.That(At(28.15f).r, Is.GreaterThan(0.8f), "the left ball's left side: red");
            Assert.That(At(28.85f).g, Is.GreaterThan(0.8f), "its right side: green");
            Assert.That(At(31.15f).g, Is.GreaterThan(0.8f), "the right ball's left side: green");
            Assert.That(At(31.85f).b, Is.GreaterThan(0.8f), "its right side: blue");
            Assert.That(At(28.5f).r, Is.GreaterThan(0.8f), "the middle is the sprite's own white");
            Assert.That(At(28.5f).b, Is.GreaterThan(0.8f));
        }

        // The balls are in the copy too, and one there reading the copy would read the texture it is drawn into.
        [Test]
        public void InTheCopy_ABallShowsNoReflection()
        {
            Scene();
            Frames(2);

            var min = Shader.GetGlobalVector("_BL2D_SceneMin");
            var size = Shader.GetGlobalVector("_BL2D_SceneSize");
            var copied = LightPictures.Read(_capture.CaptureTexture, (28.15f - min.x) / size.x, (0f - min.y) / size.y);

            Assert.That(copied.g, Is.GreaterThan(0.8f), "the left ball's left side, white as its sprite and not red");
            Assert.That(Shader.GetGlobalFloat("_BL2D_DrawingScene"), Is.EqualTo(0f), "and the main camera's may again");
        }

        [Test]
        public void WithNoCopy_ABallShowsNoReflection()
        {
            Scene();
            Frames(2);
            Call("OnDisable");
            Call("OnDestroy");

            _main.Render();

            Assert.That(At(28.15f).g, Is.GreaterThan(0.8f), "white as its sprite, not the red of a copy that is gone");
        }

        private void Scene()
        {
            Block(new Vector2(27f, 0f), Color.red);
            Block(new Vector2(30f, 0f), Color.green);
            Block(new Vector2(33f, 0f), Color.blue);
            var mirror = Made(new Material(Shader.Find("Bounce Light 2D/Mirror Ball")));
            mirror.SetFloat("_Reflection", 1f);
            mirror.SetFloat("_Reach", 4f);
            mirror.SetFloat("_Wrap", 0f);
            Block(new Vector2(28.5f, 0f), Color.white).sharedMaterial = mirror;
            Block(new Vector2(31.5f, 0f), Color.white).sharedMaterial = mirror;
        }

        private void Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                _capture.SetRenderPhase(1f);
                Call("LateUpdate");
                _capture.CaptureCamera.Render();
                _main.Render();
            }
        }

        private Color At(float x)
        {
            return LightPictures.Read(_target, (x - 30f) / (HalfHeight * 2f) + 0.5f, 0.5f);
        }

        private SpriteRenderer Block(Vector2 at, Color color)
        {
            var block = Made(new GameObject("Block", typeof(SpriteRenderer)));
            block.transform.position = at;
            var renderer = block.GetComponent<SpriteRenderer>();
            renderer.sprite = _square;
            renderer.color = color;
            return renderer;
        }

        private T Made<T>(T made) where T : Object
        {
            _made.Add(made);
            return made;
        }

        private void Set(string field, object value)
        {
            typeof(SceneCapture).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_capture, value);
        }

        private void Call(string method)
        {
            typeof(SceneCapture).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_capture, null);
        }
    }
}

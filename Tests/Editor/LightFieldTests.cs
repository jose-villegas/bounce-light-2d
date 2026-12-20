using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Baiyuandian.BounceLight.Tests
{
    // What the light field holds once it has drawn its lights, and when it draws them again.
    [TestFixture]
    public class LightFieldTests
    {
        private const int RedTag = 3;
        private const int BlueTag = 15;

        private static readonly int FieldTexId = Shader.PropertyToID("_BL2D_FieldTex");
        private static readonly int ColorTexId = Shader.PropertyToID("_BL2D_FieldColorTex");
        private static readonly int FieldOnId = Shader.PropertyToID("_BL2D_FieldOn");

        // A colour no render writes: while it is there, the field hasn't been drawn again.
        private static readonly Color Marker = new(0.25f, 0.75f, 0.125f, 0.5f);

        private Vector2 _view;
        private BounceLightSettings _settings;
        private LightField _field;

        [SetUp]
        public void SetUp()
        {
            Assume.That(LightPictures.CanDraw, "needs a graphics device");
            _view = new Vector2(6f, 10f);
            _settings = ScriptableObject.CreateInstance<BounceLightSettings>();
            _settings.TexelsPerUnit = 8;
            _settings.ColorDownscale = 2;
            _settings.MaxLights = 32;
            _settings.AccumulationCeiling = 3f;
            _settings.DirectionResponse = 1f;
            _field = CreateField();
        }

        [TearDown]
        public void TearDown()
        {
            _field?.Dispose();
            Object.DestroyImmediate(_settings);
        }

        [Test]
        public void NoLights_TheFieldIsAtRest()
        {
            Tick();

            var rest = Field(Vector2.zero);

            Assert.That(rest.r, Is.EqualTo(0f).Within(1e-3f), "no light added");
            Assert.That(rest.g, Is.EqualTo(0.5f).Within(1e-3f), "no direction across");
            Assert.That(rest.b, Is.EqualTo(0.5f).Within(1e-3f), "no direction up");
            Assert.That(rest.a, Is.EqualTo(0f).Within(1e-3f), "no tag");
            Assert.That(Shader.GetGlobalFloat(FieldOnId), Is.EqualTo(1f), "the shaders read the field from now on");
        }

        [Test]
        public void ALight_BrightensItsSurroundings_AndNothingPastItsRadius()
        {
            _field.RegisterLight(new FieldLight(new Vector3(1f, -1f), 1.5f, 1f));
            Tick();

            Assert.That(Field(new Vector2(1f, -1f)).r, Is.GreaterThan(0.7f), "its centre");
            Assert.That(Field(new Vector2(1f, 0f)).r, Is.InRange(0.02f, 0.3f), "near its edge");
            Assert.That(Field(new Vector2(1f, 1f)).r, Is.EqualTo(0f).Within(1e-3f), "past its radius");
        }

        [Test]
        public void ALight_PullsTheDirectionTowardItself()
        {
            _field.RegisterLight(new FieldLight(Vector3.zero, 2f, 2f));
            Tick();

            Assert.That(Field(new Vector2(-0.7f, 0f)).g, Is.GreaterThan(0.6f), "left of it, the light is to the right");
            Assert.That(Field(new Vector2(0.7f, 0f)).g, Is.LessThan(0.4f), "right of it, to the left");
            Assert.That(Field(new Vector2(0f, -0.7f)).b, Is.GreaterThan(0.6f), "below it, up");
        }

        [Test]
        public void OpposingLights_StayBrightButLoseTheirPullAtTheJoin()
        {
            _settings.TexelsPerUnit = 32;
            _field.RegisterLight(new FieldLight(new Vector3(-1f, 0f), 3f, 2f));
            _field.RegisterLight(new FieldLight(new Vector3(1f, 0f), 3f, 2f));
            Tick();

            // The brightness slope changes sign between these two texels. Neither should pull hard.
            var halfTexel = 0.5f / _settings.TexelsPerUnit;
            foreach (var y in new[] { -halfTexel, halfTexel })
            {
                var middle = Field(new Vector2(0f, y));
                Assert.That(middle.r, Is.GreaterThan(1f));
                Assert.That(middle.g, Is.EqualTo(0.5f).Within(0.03f));
                Assert.That(middle.b, Is.EqualTo(0.5f).Within(0.03f));
            }

            Assert.That(Field(new Vector2(-0.5f, 0f)).g, Is.LessThan(0.4f));
        }

        [Test]
        public void OpposingLights_PullInProportionToTheirBrightness()
        {
            // The centre of an odd-sized field is a texel centre, equidistant from both lights.
            _view = new Vector2(5f, 9f);
            _settings.TexelsPerUnit = 15;
            _field.RegisterLight(new FieldLight(new Vector3(-1f, 0f), 3f, 1f));
            _field.RegisterLight(new FieldLight(new Vector3(1f, 0f), 3f, 3f));
            Tick();

            var middle = Field(Vector2.zero);
            var projected = 1f / Mathf.Sqrt(1f + Mathf.Pow(0.15f * 3f, 2f));
            Assert.That(middle.g * 2f - 1f, Is.EqualTo(0.5f * projected).Within(0.01f));
            Assert.That(middle.b, Is.EqualTo(0.5f).Within(0.005f));
        }

        [Test]
        public void WeightedDirections_SoftensABeamAxis_AndLeavesBrightnessColourAndTagAlone()
        {
            _settings.TexelsPerUnit = 32;
            _field.RegisterLight(FieldLight.Segment(new Vector3(-1f, 0f), new Vector3(1f, 0f),
                2f, 2f, new LightTint(Color.blue, BlueTag)));
            Tick();
            var weighted = Field(Vector2.zero);
            var colour = Colour(Vector2.zero);
            Assert.That(weighted.b, Is.EqualTo(0.5f).Within(0.04f));
            Assert.That(Field(new Vector2(0f, 0.6f)).b, Is.LessThan(0.2f));

            _settings.WeightedDirections = false;
            Tick();
            var gradient = Field(Vector2.zero);
            Assert.That(gradient.b, Is.LessThan(0.1f));
            Assert.That(gradient.r, Is.EqualTo(weighted.r).Within(0.002f));
            Assert.That(gradient.a, Is.EqualTo(weighted.a));
            Assert.That(Colour(Vector2.zero), Is.EqualTo(colour));

            _settings.WeightedDirections = true;
            Tick();
            Assert.That(Field(Vector2.zero).b, Is.EqualTo(weighted.b).Within(0.002f));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ChangingDirectionResponse_RedrawsAStillLight(bool weighted)
        {
            _settings.WeightedDirections = weighted;
            _field.RegisterLight(new FieldLight(new Vector3(0.5f, 0f)));
            Tick();
            var before = Field(Vector2.zero);
            Assert.That(before.g, Is.GreaterThan(0.7f));

            _settings.DirectionResponse = 0.5f;
            Tick();
            var after = Field(Vector2.zero);
            Assert.That(after.g - 0.5f, Is.EqualTo((before.g - 0.5f) * 0.5f).Within(0.005f));
            Assert.That(after.r, Is.EqualTo(before.r));
        }

        [Test]
        public void ABeam_LightsItsWholeLength()
        {
            _field.RegisterLight(FieldLight.Segment(new Vector3(-2f, 1f), new Vector3(2f, 1f), 0.75f, 1f));
            Tick();

            Assert.That(Field(new Vector2(-1.9f, 1f)).r, Is.GreaterThan(0.5f), "one end");
            Assert.That(Field(new Vector2(0f, 1f)).r, Is.GreaterThan(0.5f), "the middle");
            Assert.That(Field(new Vector2(0f, -0.2f)).r, Is.EqualTo(0f).Within(1e-3f), "beside it");
        }

        [Test]
        public void OverlappingLights_StayUnderTheCeiling()
        {
            for (var i = 0; i < 8; i++)
            {
                _field.RegisterLight(new FieldLight(Vector3.zero, 2f, 2f));
            }

            Tick();

            Assert.That(Field(Vector2.zero).r, Is.InRange(2.5f, 3f));
        }

        [Test]
        public void AColouredLight_CarriesItsColourAndItsTag()
        {
            _field.RegisterLight(new FieldLight(Vector3.zero, 2f, 1f, new LightTint(Color.blue, BlueTag)));
            Tick();

            var colour = Colour(Vector2.zero);

            Assert.That(colour.b, Is.EqualTo(1f).Within(0.01f));
            Assert.That(colour.r, Is.EqualTo(0f).Within(0.01f));
            Assert.That(colour.a, Is.EqualTo(1f).Within(0.01f), "all of the light here is coloured");
            Assert.That(Field(Vector2.zero).a, Is.EqualTo((BlueTag + 1) / 16f).Within(1e-3f), "its tag");
        }

        [Test]
        public void TwoColouredLights_BlendByHowMuchEachAdds()
        {
            _field.RegisterLight(new FieldLight(Vector3.zero, 2f, 3f, new LightTint(Color.red, RedTag)));
            _field.RegisterLight(new FieldLight(Vector3.zero, 2f, 1f, new LightTint(Color.blue, BlueTag)));
            Tick();

            var colour = Colour(Vector2.zero);

            Assert.That(colour.r, Is.EqualTo(0.75f).Within(0.01f));
            Assert.That(colour.b, Is.EqualTo(0.25f).Within(0.01f));
            Assert.That(Field(Vector2.zero).a, Is.EqualTo((RedTag + 1) / 16f).Within(1e-3f), "the stronger one's tag");
        }

        [Test]
        public void AColourWithoutATag_LightsInItsColour()
        {
            _field.RegisterLight(new FieldLight(Vector3.zero, 2f, 1f, new LightTint(Color.green)));
            Tick();

            Assert.That(Colour(Vector2.zero).g, Is.EqualTo(1f).Within(0.01f));
            Assert.That(Field(Vector2.zero).a, Is.EqualTo(0f).Within(1e-3f));
        }

        [Test]
        public void APlainLight_LeavesTheColourToTheMainLight()
        {
            _field.RegisterLight(new FieldLight(Vector3.zero, 2f, 1f));
            Tick();

            Assert.That(Colour(Vector2.zero).a, Is.EqualTo(0f).Within(0.01f));
            Assert.That(Field(Vector2.zero).a, Is.EqualTo(0f).Within(1e-3f));
        }

        [Test]
        public void AnUnchangedField_IsNotDrawnAgain()
        {
            _field.RegisterLight(new FieldLight(Vector3.zero));
            Tick();
            Mark();

            Tick();

            Assert.That(IsMarked(), Is.True);
        }

        [Test]
        public void AMoveSmallerThanHalfATexel_IsNotDrawn()
        {
            var light = new FieldLight(Vector3.zero);
            _field.RegisterLight(light);
            Tick();
            Mark();

            light.Position = new Vector3(0.05f, 0f);
            Tick();
            Assert.That(IsMarked(), Is.True, "0.05 units is under half a texel of 0.125");

            light.Position = new Vector3(0.5f, 0f);
            Tick();
            Assert.That(IsMarked(), Is.False, "0.5 units is four texels");
        }

        [Test]
        public void EveryPropertyOfALight_DrawsTheFieldAgain()
        {
            var light = new FieldLight(Vector3.zero);
            _field.RegisterLight(light);

            AssertDraws(() => light.Position = Vector3.one, "position");
            AssertDraws(() => light.EndPosition = Vector3.one * 2f, "end position");
            AssertDraws(() => light.Radius = 3f, "radius");
            AssertDraws(() => light.EndRadius = 3f, "end radius");
            AssertDraws(() => light.Intensity = 0.3f, "intensity");
            AssertDraws(() => light.FalloffPower = 1f, "falloff");
            AssertDraws(() => light.Tint = new LightTint(Color.red), "colour");
            AssertDraws(() => light.Tint = new LightTint(Color.red, RedTag), "tag");
        }

        [Test]
        public void DisposingARegistration_TurnsOnlyThatLightOff()
        {
            var off = _field.RegisterLight(new FieldLight(new Vector3(-2f, 0f)));
            _field.RegisterLight(new FieldLight(new Vector3(2f, 0f)));
            Tick();

            off.Dispose();
            Tick();

            Assert.That(Field(new Vector2(-2f, 0f)).r, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(Field(new Vector2(2f, 0f)).r, Is.GreaterThan(1f));
        }

        [Test]
        public void ARefreshScale_WaitsThatMuchLongerBetweenRenders()
        {
            _settings.FieldFrameInterval = 6;
            _field.RefreshScale = 2f;
            var light = new FieldLight(Vector3.zero);
            _field.RegisterLight(light);
            Tick();
            Mark();

            light.Intensity = 1f;
            Tick(0.15f, 0.15f);
            Assert.That(IsMarked(), Is.True, "0.15 seconds, of the 0.1 at 60 frames a second times 2");

            Tick(0.06f, 0.06f);
            Assert.That(IsMarked(), Is.False, "0.21 seconds");
        }

        [Test]
        public void MoreLightsThanFit_DropsTheLast_AndWarnsOnce()
        {
            _settings.MaxLights = 2;
            _field.Dispose();
            _field = CreateField();
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("more than 2 lights"));

            _field.RegisterLight(new FieldLight(new Vector3(-2f, 0f)));
            _field.RegisterLight(new FieldLight(Vector3.zero));
            var last = new FieldLight(new Vector3(2f, 0f), 0.5f);
            _field.RegisterLight(last);
            Tick();
            last.Intensity = 1f;
            Tick();

            Assert.That(Field(Vector2.zero).r, Is.GreaterThan(1f));
            Assert.That(Field(new Vector2(2f, 0f)).r, Is.EqualTo(0f).Within(1e-3f));
        }

        [Test]
        public void AnotherViewSize_ResizesTheField_AndKeepsTheLights()
        {
            _field.RegisterLight(new FieldLight(new Vector3(1f, 1f)));
            Tick();
            var before = FieldTexture().height;

            _view *= 2f;
            Tick();

            Assert.That(FieldTexture().height, Is.EqualTo(before * 2));
            Assert.That(Field(new Vector2(1f, 1f)).r, Is.GreaterThan(1f), "the light where it was in the world");
            Assert.That(Field(new Vector2(2f, 2f)).r, Is.LessThan(0.2f));
        }

        [Test]
        public void ClearLights_TurnsEveryLightOff()
        {
            var registration = _field.RegisterLight(new FieldLight(Vector3.zero));
            Tick();

            _field.ClearLights();
            Tick();

            var empty = Field(Vector2.zero);
            Assert.That(empty.r, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(empty.g, Is.EqualTo(0.5f).Within(0.003f));
            Assert.That(empty.b, Is.EqualTo(0.5f).Within(0.003f));
            Assert.DoesNotThrow(registration.Dispose);
        }

        [Test]
        public void AFlash_EndsAfterItsSeconds_OfGameTime()
        {
            _field.Flash(Vector3.zero, 1.5f, 2f, 0.1f);

            Tick(0.06f, 0.06f);
            Tick(0.06f, 0.06f);
            Assert.That(Field(Vector2.zero).r, Is.GreaterThan(1f), "0.06 seconds in");

            Tick(0f, 5f);
            Assert.That(Field(Vector2.zero).r, Is.GreaterThan(1f), "paused: real time passes, game time doesn't");

            Tick(0.06f, 0.06f);
            Assert.That(Field(Vector2.zero).r, Is.EqualTo(0f).Within(1e-3f), "0.12 seconds in");
        }

        [Test]
        public void AFlash_IsDrawnOnce_HoweverLongTheFrame()
        {
            _field.Flash(Vector3.zero, 1.5f, 2f, 0.1f);

            Tick(3f, 3f);
            Assert.That(Field(Vector2.zero).r, Is.GreaterThan(1f));

            Tick(3f, 3f);
            Assert.That(Field(Vector2.zero).r, Is.EqualTo(0f).Within(1e-3f));
        }

        [Test]
        public void AFlash_IsDrawn_WhenItEndsBeforeTheFieldsNextRender()
        {
            _settings.FieldFrameInterval = 60;
            Tick(1f, 1f);
            _field.Flash(Vector3.zero, 1.5f, 2f, 0.1f);

            Tick(0.3f, 0.3f);
            Tick(0.3f, 0.3f);
            Assert.That(Field(Vector2.zero).r, Is.EqualTo(0f).Within(1e-3f), "still waiting for the render");

            Tick(0.4f, 0.4f);
            Assert.That(Field(Vector2.zero).r, Is.GreaterThan(1f), "drawn, though its time is over");

            Tick(1f, 1f);
            Assert.That(Field(Vector2.zero).r, Is.EqualTo(0f).Within(1e-3f));
        }

        [Test]
        public void ARegistration_TurnsItselfOff_NotAnotherOfTheSameLight()
        {
            var light = new FieldLight(Vector3.zero, 1.5f, 2f);
            var registration = _field.RegisterLight(light);
            _field.Flash(light, 0.1f);
            Tick(1f, 1f);

            registration.Dispose();
            Tick(1f, 1f);
            Assert.That(Field(Vector2.zero).r, Is.EqualTo(0f).Within(1e-3f), "both are over");

            var old = _field.RegisterLight(light);
            _field.ClearLights();
            _field.RegisterLight(light);
            old.Dispose();
            Tick(1f, 1f);
            Assert.That(Field(Vector2.zero).r, Is.GreaterThan(1f), "the one registered after the clear is on");
        }

        [Test]
        public void TwoFlashes_EndEachOnItsOwn()
        {
            _field.RegisterLight(new FieldLight(new Vector3(0f, 2f)));
            _field.Flash(new Vector3(-2f, 0f), 1f, 2f, 0.1f);
            _field.Flash(new Vector3(2f, 0f), 1f, 2f, 0.3f);
            Tick();

            Tick(0.2f, 0.2f);

            Assert.That(Field(new Vector2(-2f, 0f)).r, Is.EqualTo(0f).Within(1e-3f), "the short one");
            Assert.That(Field(new Vector2(2f, 0f)).r, Is.GreaterThan(1f), "the long one");
            Assert.That(Field(new Vector2(0f, 2f)).r, Is.GreaterThan(1f), "a light that is no flash");
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        public void AFlashOfNoTime_DoesNothing(float seconds)
        {
            _field.Flash(Vector3.zero, 1.5f, 2f, seconds);
            Tick();

            Assert.That(Field(Vector2.zero).r, Is.EqualTo(0f).Within(1e-3f));
        }

        private static RenderTexture FieldTexture()
        {
            return (RenderTexture)Shader.GetGlobalTexture(FieldTexId);
        }

        private LightField CreateField()
        {
            return new LightField(_settings);
        }

        // A rectangle of the same size somewhere else keeps the textures and is drawn there.
        [Test]
        public void ARectangleElsewhere_MovesTheField()
        {
            Tick();
            _field.Tick(new Rect(new Vector2(40f, 3f) - _view * 0.5f, _view), 1f, 1f);

            Assert.That((Vector2)Shader.GetGlobalVector("_BL2D_FieldMin"), Is.EqualTo(new Vector2(40f, 3f) - _view * 0.5f));
            Assert.That((Vector2)Shader.GetGlobalVector("_BL2D_FieldSize"), Is.EqualTo(_view));
        }

        // Street lamps: far more than the field holds, few of them in view.
        [Test]
        public void LightsOutOfView_TakeNoPlaceInTheField()
        {
            for (var i = 0; i < 40; i++)
            {
                _field.RegisterLight(new FieldLight(new Vector3(20f + i, 0f), 1f, 1f));
            }

            _field.RegisterLight(new FieldLight(Vector3.zero, 1f, 1f));
            _field.RegisterLight(FieldLight.Segment(new Vector3(-20f, 3f), new Vector3(20f, 3f), 0.5f, 1f));

            Tick();

            Assert.That(Field(Vector2.zero).r, Is.GreaterThan(0.7f), "the one in view, turned on last");
            Assert.That(Field(new Vector2(0f, 3f)).r, Is.GreaterThan(0.6f), "a beam with both ends out of view");
            LogAssert.NoUnexpectedReceived();
        }

        private void AssertDraws(System.Action change, string what)
        {
            Tick();
            Mark();
            change();
            Tick();
            Assert.That(IsMarked(), Is.False, what);
        }

        private void Tick()
        {
            Tick(1f, 1f);
        }

        private void Tick(float deltaTime, float unscaledDeltaTime)
        {
            _field.Tick(new Rect(_view * -0.5f, _view), deltaTime, unscaledDeltaTime);
        }

        private void Mark()
        {
            LightPictures.Fill(FieldTexture(), Marker);
        }

        private bool IsMarked()
        {
            return Mathf.Abs(LightPictures.Read(FieldTexture(), 0f, 0f).g - Marker.g) < 0.01f;
        }

        private Color Field(Vector2 world)
        {
            return At(FieldTexture(), world);
        }

        private Color Colour(Vector2 world)
        {
            return At((RenderTexture)Shader.GetGlobalTexture(ColorTexId), world);
        }

        private Color At(RenderTexture texture, Vector2 world)
        {
            return LightPictures.Read(texture, world.x / _view.x + 0.5f, world.y / _view.y + 0.5f);
        }
    }
}

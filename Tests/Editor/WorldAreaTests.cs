using NUnit.Framework;
using UnityEngine;

namespace Baiyuandian.BounceLight.Tests
{
    // The rectangle of the world the light is drawn for while the camera moves.
    [TestFixture]
    public class WorldAreaTests
    {
        private const float Margin = 1.5f;
        private const float Density = 24f;

        [Test]
        public void AScroll_MovesTheAreaInWholeSteps_AndNeverOutOfView()
        {
            var area = default(WorldArea);
            var sizes = 0;
            for (var i = 0; i < 200; i++)
            {
                var view = At(new Vector2(-17.3f + i * 0.173f, 4.1f - i * 0.031f), 5f);
                var next = WorldArea.Around(view, Margin, Density, 2, area);
                sizes += next.Width != area.Width || next.Height != area.Height ? 1 : 0;
                area = next;

                AssertHasItsMargin(area, view, $"step {i}");
                Assert.That(Steps(area.Min.x, 16), Is.EqualTo(0f).Within(1e-3f), "its left edge is on the world's grid");
                Assert.That(Steps(area.Min.y, 16), Is.EqualTo(0f).Within(1e-3f), "its lower edge too");
            }

            Assert.That(sizes, Is.EqualTo(1), "one size from the start to the end");
        }

        [TestCase(1, 16)]
        [TestCase(2, 16)]
        [TestCase(3, 48)]
        [TestCase(4, 16)]
        public void AStep_IsAWholeNumberOfTexels_OfTheSmallerTexturesToo(int downscale, int step)
        {
            var area = WorldArea.Around(At(new Vector2(7.77f, 3.33f), 5f), Margin, Density, downscale, default);

            Assert.That(Steps(area.Min.x, step), Is.EqualTo(0f).Within(1e-3f));
            Assert.That(area.Width % downscale, Is.EqualTo(0));
            Assert.That(area.Height % downscale, Is.EqualTo(0));
        }

        [Test]
        public void AZoomBackAndForth_KeepsItsTextures()
        {
            var view = At(Vector2.zero, 5f);
            var area = WorldArea.Around(view, Margin, Density, 2, default);
            var width = area.Width;

            for (var i = 0; i < 50; i++)
            {
                area = WorldArea.Around(At(Vector2.zero, 5f + 0.2f * Mathf.Sin(i)), Margin, Density, 2, area);
                width = Mathf.Max(width, area.Width);
            }

            Assert.That(area.Width, Is.EqualTo(width));
        }

        [Test]
        public void ACameraZoomedFarOut_GetsFewerTexelsToTheUnit_NotHugeTextures()
        {
            var view = At(Vector2.zero, 100f);
            var area = WorldArea.Around(view, Margin, Density, 2, default);

            Assert.That(area.Width, Is.LessThanOrEqualTo(1024 + 64));
            AssertHasItsMargin(area, view, "covered to its edges");
            Assert.That(area.Width / area.Size.x, Is.EqualTo(area.Height / area.Size.y).Within(1e-3f), "square texels");
        }

        [Test]
        public void ARolledCamera_IsCoveredToItsCorners()
        {
            var go = new GameObject("WorldAreaTests", typeof(Camera));
            try
            {
                var camera = go.GetComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 5f;
                camera.aspect = 2f;
                go.transform.SetPositionAndRotation(new Vector3(3f, -2f, -10f), Quaternion.Euler(0f, 0f, 30f));

                var view = WorldArea.View(camera);

                foreach (var corner in new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one })
                {
                    var world = camera.ViewportToWorldPoint(new Vector3(corner.x, corner.y, 10f));
                    Assert.That(world.x, Is.InRange(view.xMin - 1e-3f, view.xMax + 1e-3f));
                    Assert.That(world.y, Is.InRange(view.yMin - 1e-3f, view.yMax + 1e-3f));
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // An area that differs by a hair would build the field again every frame.
        [Test]
        public void TheSameView_GivesTheSameArea()
        {
            var view = At(new Vector2(3.21f, -7.7f), 5f);
            var area = WorldArea.Around(view, Margin, Density, 2, default);

            Assert.That(WorldArea.Around(view, Margin, Density, 2, area), Is.EqualTo(area));
        }

        [Test]
        public void FarFromTheOrigin_TheGridHoldsToAWholeTexel()
        {
            var area = WorldArea.Around(At(new Vector2(123456.7f, -98765.4f), 5f), Margin, Density, 2, default);

            Assert.That(Mathf.Abs(Steps(area.Min.x, 16)), Is.LessThan(0.05f));
            Assert.That(Mathf.Abs(Steps(area.Min.y, 16)), Is.LessThan(0.05f));
        }

        [Test]
        public void ACameraWithNoShape_KeepsTheAreaBefore()
        {
            var area = WorldArea.Around(At(Vector2.zero, 5f), Margin, Density, 2, default);

            Assert.That(WorldArea.Around(new Rect(0f, 0f, float.NaN, 1f), Margin, Density, 2, area), Is.EqualTo(area));
            Assert.That(WorldArea.Around(At(Vector2.zero, 5f), Margin, 0f, 2, area), Is.EqualTo(area));
            Assert.That(WorldArea.Around(new Rect(0f, 0f, float.NaN, 1f), Margin, Density, 2, default).IsEmpty, Is.True);
        }

        private static Rect At(Vector2 center, float halfHeight)
        {
            var size = new Vector2(halfHeight * 16f / 9f, halfHeight) * 2f;
            return new Rect(center - size * 0.5f, size);
        }

        private static void AssertHasItsMargin(WorldArea area, Rect view, string when)
        {
            var max = area.Min + area.Size;
            var least = Mathf.Min(
                Mathf.Min(view.xMin - area.Min.x, view.yMin - area.Min.y), Mathf.Min(max.x - view.xMax, max.y - view.yMax));
            Assert.That(least, Is.GreaterThanOrEqualTo(Margin - 1e-3f), when);
        }

        // How far from a whole number of steps.
        private static float Steps(float world, int texels)
        {
            var steps = world * Density / texels;
            return steps - Mathf.Round(steps);
        }
    }
}

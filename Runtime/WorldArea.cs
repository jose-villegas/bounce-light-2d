using System;
using UnityEngine;

namespace Baiyuandian.BounceLight
{
    /// <summary>The rectangle of the world a texture covers, and its size in texels.</summary>
    internal readonly struct WorldArea : IEquatable<WorldArea>
    {
        // How many mip levels of a followed area's texture hold still on the world.
        internal const int SteadyMips = 4;

        private const int MinTexels = 4;

        // A followed area moves this many texels at a time. A texel then always covers the same patch of the world, and so
        // does one of its first mip levels, so the light holds still on what it falls on as the camera scrolls.
        private const int StepTexels = 1 << SteadyMips;

        // Its size goes in steps twice as large, so a slow zoom doesn't make new textures at every step.
        private const int SizeSteps = 2;

        // Past this many texels a side, a followed area is drawn at half the density, or a quarter: a camera zoomed far
        // out would otherwise ask for textures many times the screen's own size.
        private const int MaxTexels = 1024;

        internal Vector2 Center { get; }
        internal Vector2 Size { get; }
        internal int Width { get; }
        internal int Height { get; }
        internal Vector2 Min => Center - Size * 0.5f;

        /// <summary>No area yet: nothing to draw.</summary>
        internal bool IsEmpty => Width <= 0 || Height <= 0;

        private WorldArea(Vector2 center, Vector2 size, int width, int height)
        {
            Center = center;
            Size = size;
            Width = width;
            Height = height;
        }

        /// <summary>Exactly <paramref name="rect" />.</summary>
        internal static WorldArea Of(Rect rect, int width, int height)
        {
            return new WorldArea(rect.center, rect.size, width, height);
        }

        /// <summary>Exactly <paramref name="rect" />, at a density.</summary>
        internal static WorldArea Of(Rect rect, float texelsPerUnit)
        {
            return Of(rect,
                Mathf.Max(MinTexels, Mathf.RoundToInt(rect.width * texelsPerUnit)),
                Mathf.Max(MinTexels, Mathf.RoundToInt(rect.height * texelsPerUnit)));
        }

        /// <summary>The view and a margin round it, in whole steps of place and of size.</summary>
        /// <param name="downscale">How many times smaller the textures made from this one are, so that they hold still
        /// too.</param>
        /// <param name="last">The area before this one. Its size is kept while it is close to the size needed, so a camera
        /// that zooms back and forth doesn't make new textures each time.</param>
        internal static WorldArea Around(Rect view, float margin, float texelsPerUnit, int downscale, WorldArea last)
        {
            // A minimised window, say, leaves a camera with no shape for a while.
            if (!(texelsPerUnit > 0f) || !IsFinite(view.position) || !IsFinite(view.size))
            {
                return last;
            }

            // 16 divides by 1, 2 and 4.
            var step = downscale == 3 ? StepTexels * 3 : StepTexels;
            var needed = view.size + Vector2.one * (margin * 2f);
            while (Mathf.Max(needed.x, needed.y) * texelsPerUnit > MaxTexels)
            {
                texelsPerUnit *= 0.5f;
            }

            // Rounding its place to a step takes up to half of one from a side.
            needed += Vector2.one * (step / texelsPerUnit);
            var sizeStep = step * SizeSteps;
            var width = TexelsFor(needed.x * texelsPerUnit, sizeStep, last.Width);
            var height = TexelsFor(needed.y * texelsPerUnit, sizeStep, last.Height);

            var size = new Vector2(width, height) / texelsPerUnit;
            var min = view.center - size * 0.5f;
            min = new Vector2(Snap(min.x, step, texelsPerUnit), Snap(min.y, step, texelsPerUnit));
            return new WorldArea(min + size * 0.5f, size, width, height);
        }

        /// <summary>What an orthographic camera looking along Z sees, and round it if the camera is rolled.</summary>
        internal static Rect View(Camera camera)
        {
            var transform = camera.transform;
            var up = transform.up;
            var halfHeight = camera.orthographicSize;
            var halfWidth = halfHeight * camera.aspect;
            var size = up.x == 0f
                ? new Vector2(halfWidth, halfHeight) * 2f
                : new Vector2(
                    Mathf.Abs(up.y) * halfWidth + Mathf.Abs(up.x) * halfHeight,
                    Mathf.Abs(up.x) * halfWidth + Mathf.Abs(up.y) * halfHeight) * 2f;
            return new Rect((Vector2)transform.position - size * 0.5f, size);
        }

        internal bool Overlaps(Rect rect)
        {
            return new Rect(Min, Size).Overlaps(rect);
        }

        /// <summary>Whether anything within <paramref name="radius" /> of the line between two points is inside.</summary>
        internal bool IsReachedBy(Vector2 start, Vector2 end, float radius)
        {
            var min = Min;
            var max = min + Size;
            return Mathf.Max(start.x, end.x) + radius >= min.x && Mathf.Min(start.x, end.x) - radius <= max.x &&
                   Mathf.Max(start.y, end.y) + radius >= min.y && Mathf.Min(start.y, end.y) - radius <= max.y;
        }

        internal Vector2 WorldToUV(Vector3 world)
        {
            return new Vector2((world.x - Center.x) / Size.x + 0.5f, (world.y - Center.y) / Size.y + 0.5f);
        }

        /// <summary>A world length as a share of the width. The shaders scale the vertical distance by the area's height
        /// over its width, so a radius is as long up as it is across.</summary>
        internal float LengthToUV(float length)
        {
            return length / Size.x;
        }

        public bool Equals(WorldArea other)
        {
            return Center.Equals(other.Center) && Size.Equals(other.Size) && Width == other.Width && Height == other.Height;
        }

        public override bool Equals(object obj)
        {
            return obj is WorldArea other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Center, Size, Width, Height);
        }

        // In whole texels first: a step in world units is rarely a float, and the grid would drift far from the origin.
        private static float Snap(float world, int step, float texelsPerUnit)
        {
            return Mathf.Round(world * texelsPerUnit / step) * step / texelsPerUnit;
        }

        private static bool IsFinite(Vector2 value)
        {
            return float.IsFinite(value.x) && float.IsFinite(value.y);
        }

        private static int TexelsFor(float needed, int step, int last)
        {
            var texels = Mathf.Max(1, Mathf.CeilToInt(needed / step)) * step;
            return last % step == 0 && last >= texels && last - texels <= step ? last : texels;
        }
    }
}

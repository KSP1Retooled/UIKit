using System;
using System.Collections.Generic;
using AssetsTools.NET;

namespace UIKit
{
    internal readonly struct SpriteKey : IEquatable<SpriteKey>
    {
        public readonly string Bundle;
        public readonly string Name;
        public readonly int Width;
        public readonly int Height;

        public SpriteKey(string bundle, string name, int width, int height)
        {
            Bundle = bundle;
            Name = name;
            Width = width;
            Height = height;
        }

        public bool Equals(SpriteKey other) =>
            Name == other.Name
            && Width == other.Width
            && Height == other.Height;

        public override bool Equals(object obj) =>
            obj is SpriteKey other && Equals(other);

        public override int GetHashCode() =>
            (Name, Width, Height).GetHashCode();

        public override string ToString() => $"{Name} ({Width}x{Height})";
    }

    internal readonly struct SpriteSettings
    {
        public readonly float Left;
        public readonly float Bottom;
        public readonly float Right;
        public readonly float Top;
        public readonly float PivotX;
        public readonly float PivotY;
        public readonly float PixelsPerUnit;

        public SpriteSettings(
            float left,
            float bottom,
            float right,
            float top,
            float pivotX,
            float pivotY,
            float pixelsPerUnit
        )
        {
            Left = left;
            Bottom = bottom;
            Right = right;
            Top = top;
            PivotX = pivotX;
            PivotY = pivotY;
            PixelsPerUnit = pixelsPerUnit;
        }

        public static SpriteSettings Read(AssetTypeValueField sprite)
        {
            var border = sprite["m_Border"];
            var pivot = sprite["m_Pivot"];
            return new SpriteSettings(
                border["x"].AsFloat,
                border["y"].AsFloat,
                border["z"].AsFloat,
                border["w"].AsFloat,
                pivot["x"].AsFloat,
                pivot["y"].AsFloat,
                sprite["m_PixelsToUnits"].AsFloat
            );
        }

        public bool Matches(SpriteSettings other) =>
            Near(Left, other.Left)
            && Near(Bottom, other.Bottom)
            && Near(Right, other.Right)
            && Near(Top, other.Top)
            && Near(PivotX, other.PivotX)
            && Near(PivotY, other.PivotY)
            && Near(PixelsPerUnit, other.PixelsPerUnit);

        static bool Near(float a, float b) => Math.Abs(a - b) <= 0.001f;

        /// <summary>
        /// Choose the sprite from the list that most closely matches the
        /// requested settings.
        /// </summary>
        /// <remarks>
        /// A sprite with matching settings wins over one without. After that, a
        /// sprite in <paramref name="preferredBundle"/> wins, and then the lowest
        /// bundle name and path ID, so the choice is the same every time.
        /// </remarks>
        public SpriteId? Choose(
            IEnumerable<SpriteId> sprites,
            string preferredBundle
        )
        {
            SpriteId? best = null;
            foreach (var candidate in sprites)
            {
                if (!candidate.Settings.Matches(this))
                    continue;

                if (
                    best == null
                    || IsBetter(candidate, best.Value, preferredBundle)
                )
                    best = candidate;
            }

            if (best != null)
                return best;

            foreach (var candidate in sprites)
            {
                if (
                    best == null
                    || IsBetter(candidate, best.Value, preferredBundle)
                )
                    best = candidate;
            }

            return best;
        }

        static bool IsBetter(SpriteId a, SpriteId b, string preferredBundle)
        {
            bool aPreferred = a.Bundle == preferredBundle;
            bool bPreferred = b.Bundle == preferredBundle;
            if (aPreferred != bPreferred)
                return aPreferred;

            int byBundle = string.CompareOrdinal(a.Bundle, b.Bundle);
            if (byBundle != 0)
                return byBundle < 0;

            return a.PathId < b.PathId;
        }
    }

    /// <summary>A KSP sprite, and where it and its texture are.</summary>
    internal readonly struct SpriteId
    {
        /// <summary>The KSP file that has the sprite.</summary>
        public readonly string Bundle;
        public readonly long PathId;

        /// <summary>The KSP file that has the sprite's texture.</summary>
        public readonly string TextureBundle;
        public readonly long TexturePathId;
        public readonly SpriteSettings Settings;

        public SpriteId(
            string bundle,
            long pathId,
            string textureBundle,
            long texturePathId,
            SpriteSettings settings
        )
        {
            Bundle = bundle;
            PathId = pathId;
            TextureBundle = textureBundle;
            TexturePathId = texturePathId;
            Settings = settings;
        }
    }

    internal readonly struct SpriteQuery
    {
        public readonly SpriteKey Key;
        public readonly SpriteSettings Settings;

        public SpriteQuery(SpriteKey key, SpriteSettings settings)
        {
            Key = key;
            Settings = settings;
        }
    }
}

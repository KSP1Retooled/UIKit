namespace UIKit
{
    /// <summary>A KSP texture's raw data, in the format that KSP stores it in.</summary>
    internal readonly struct SpriteTexture
    {
        public readonly int Width;
        public readonly int Height;

        /// <summary>Unity's <c>TextureFormat</c> value.</summary>
        public readonly int Format;
        public readonly int MipCount;
        public readonly byte[] Data;

        public SpriteTexture(
            int width,
            int height,
            int format,
            int mipCount,
            byte[] data
        )
        {
            Width = width;
            Height = height;
            Format = format;
            MipCount = mipCount;
            Data = data;
        }
    }
}

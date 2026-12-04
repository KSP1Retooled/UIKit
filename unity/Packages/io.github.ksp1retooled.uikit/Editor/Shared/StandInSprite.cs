namespace UIKit
{
    /// <summary>
    /// A stand-in sprite in the package's Imports folder, and the KSP sprite
    /// that it stands in for.
    /// </summary>
    internal readonly struct StandInSprite
    {
        /// <summary>The GUID of the stand-in's texture asset.</summary>
        public readonly string Guid;

        /// <summary>The sprite's local file ID in that asset.</summary>
        public readonly long FileId;

        /// <summary>
        /// The name of the stand-in's texture, which is its file name without
        /// the extension. It can differ from <see cref="KspTextureName"/>.
        /// </summary>
        public readonly string TextureName;

        /// <summary>
        /// The name of the KSP sprite's texture. KSP has a few sprites with the
        /// same name, size and settings on different textures, and this tells
        /// them apart.
        /// </summary>
        public readonly string KspTextureName;

        /// <summary>
        /// Finds the KSP sprite. The key's bundle is the KSP file that has the
        /// sprite, and the sprite's texture can be in another file. The
        /// stand-in sprite has the same name, size and settings as the KSP
        /// sprite.
        /// </summary>
        public readonly SpriteQuery Query;

        public StandInSprite(
            string guid,
            long fileId,
            string textureName,
            string kspTextureName,
            SpriteQuery query
        )
        {
            Guid = guid;
            FileId = fileId;
            TextureName = textureName;
            KspTextureName = kspTextureName;
            Query = query;
        }

        /// <summary>
        /// Makes a stand-in sprite from plain values, which keeps each entry
        /// in <see cref="SpriteList"/> on one line.
        /// </summary>
        public StandInSprite(
            string guid,
            long fileId,
            string textureName,
            string kspTextureName,
            string bundle,
            string name,
            int width,
            int height,
            float left,
            float bottom,
            float right,
            float top,
            float pivotX,
            float pivotY,
            float pixelsPerUnit
        )
            : this(
                guid,
                fileId,
                textureName,
                kspTextureName,
                new SpriteQuery(
                    new SpriteKey(bundle, name, width, height),
                    new SpriteSettings(
                        left,
                        bottom,
                        right,
                        top,
                        pivotX,
                        pivotY,
                        pixelsPerUnit
                    )
                )
            ) { }
    }
}

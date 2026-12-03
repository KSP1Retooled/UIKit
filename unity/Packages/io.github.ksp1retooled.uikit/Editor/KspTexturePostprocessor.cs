using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UIKit.Editor
{
    /// <summary>
    /// Copies the KSP textures that <see cref="KspTextures"/> imported into UIKit's stand-in
    /// sprites when Unity imports them.
    /// </summary>
    /// <remarks>
    /// The package can be read-only, so the stand-in PNG files can't be changed. Changing the
    /// imported texture instead keeps each sprite's GUID and import settings.
    /// </remarks>
    internal sealed class KspTexturePostprocessor : AssetPostprocessor
    {
        const string PackageFolder = "Packages/io.github.ksp1retooled.uikit/";

        public override uint GetVersion() => 1;

        void OnPostprocessTexture(Texture2D texture)
        {
            if (!assetPath.StartsWith(PackageFolder, StringComparison.Ordinal))
                return;

            var file = KspTextures.PathFor(
                AssetDatabase.AssetPathToGUID(assetPath)
            );
            if (!File.Exists(file))
                return;

            var ksp = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                ksp.LoadImage(File.ReadAllBytes(file));
                if (ksp.width != texture.width || ksp.height != texture.height)
                {
                    Debug.LogWarning(
                        $"[UIKit] {file} is {ksp.width}x{ksp.height}, but {assetPath} is "
                            + $"{texture.width}x{texture.height}. Import the KSP textures again."
                    );
                    return;
                }

                texture.SetPixels32(ksp.GetPixels32());
                texture.Apply(true);
            }
            finally
            {
                Object.DestroyImmediate(ksp);
            }
        }
    }
}

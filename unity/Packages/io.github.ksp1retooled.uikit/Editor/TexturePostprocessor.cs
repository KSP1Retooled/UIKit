using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UIKit.Editor
{
    /// <summary>
    /// Replaces placeholder textures under Imports with the actual ones
    /// extracted from the game files.
    /// </summary>
    internal sealed class TexturePostprocessor : AssetPostprocessor
    {
        const string PackageFolder = "Packages/io.github.ksp1retooled.uikit/";

        public override uint GetVersion() => 2;

        void OnPostprocessTexture(Texture2D texture)
        {
            if (!assetPath.StartsWith(PackageFolder, StringComparison.Ordinal))
                return;

            var file = TextureImporter.PathFor(
                AssetDatabase.AssetPathToGUID(assetPath)
            );
            if (!File.Exists(file))
                return;

            var read = TextureImporter.ReadTexture(file);
            if (read == null)
            {
                Debug.LogWarning(
                    $"[UIKit] {file} is from another version of UIKit. Import the KSP textures again."
                );
                return;
            }

            var ksp = read.Value;
            if (ksp.Width != texture.width || ksp.Height != texture.height)
            {
                Debug.LogWarning(
                    $"[UIKit] {file} is {ksp.Width}x{ksp.Height}, but {assetPath} is "
                        + $"{texture.width}x{texture.height}. Import the KSP textures again."
                );
                return;
            }

            var source = new Texture2D(
                ksp.Width,
                ksp.Height,
                (TextureFormat)ksp.Format,
                ksp.MipCount,
                false
            );
            try
            {
                source.LoadRawTextureData(ksp.Data);
                source.Apply(false);
                EditorUtility.CopySerialized(source, texture);
            }
            finally
            {
                Object.DestroyImmediate(source);
            }
        }
    }
}

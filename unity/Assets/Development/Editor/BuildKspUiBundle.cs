using System;
using System.IO;
using UIKit.Editor;
using UnityEditor;
using UnityEngine;

namespace UIKit.Development
{
    // Builds the stand-in imports bundle into src/GameData, where the mod build
    // copies it into GameData/UIKit. Mods depend on this bundle's internal name
    // and path IDs, which come from the bundle name and the sprites' fixed .meta
    // files, so never change either.
    //
    // Unity -batchmode -quit -projectPath unity -executeMethod UIKit.Development.BuildKspUiBundle.Build
    public static class BuildKspUiBundle
    {
        [MenuItem("UIKit/Development/Build Imports Bundle")]
        public static void Build()
        {
            // The bundle ships in GameData, so it must never contain KSP's art.
            if (UIKit.Editor.TextureImporter.Imported)
                throw new InvalidOperationException(
                    "The stand-in sprites are using KSP's textures. "
                        + "Use UIKit > Development > Remove KSP Textures before you build the imports bundle."
                );

            var projectRoot = Path.GetDirectoryName(Application.dataPath);
            var outDir = Path.Combine(projectRoot, "Temp", "UIKitBundles");
            var gameData = Path.Combine(projectRoot, "..", "src", "GameData");
            Directory.CreateDirectory(outDir);
            Directory.CreateDirectory(gameData);

            var build = new AssetBundleBuild
            {
                assetBundleName = BundleBuilder.ImportsBundleName,
                assetNames = AssetDatabase.GetAssetPathsFromAssetBundle(
                    BundleBuilder.ImportsBundleName
                ),
            };
            var options =
                BuildAssetBundleOptions.ChunkBasedCompression
                | BuildAssetBundleOptions.ForceRebuildAssetBundle
                | BuildAssetBundleOptions.DeterministicAssetBundle;
            BuildPipeline.BuildAssetBundles(
                outDir,
                new[] { build },
                options,
                BuildTarget.StandaloneWindows64
            );

            File.Copy(
                Path.Combine(outDir, BundleBuilder.ImportsBundleName),
                Path.Combine(gameData, BundleBuilder.ImportsBundleName),
                true
            );
            Debug.Log(
                $"[UIKit] Built {BundleBuilder.ImportsBundleName} with {build.assetNames.Length} assets"
            );
        }
    }
}

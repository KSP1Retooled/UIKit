using System;
using System.IO;
using UIKit.Editor;
using UnityEditor;
using UnityEngine;

namespace UIKit.Development
{
    // Builds the stand-in ksp_ui bundle into src/GameData, where the mod build
    // copies it into GameData/UIKit. Mods depend on this bundle's internal name
    // and path IDs, which come from the bundle name and the sprites' fixed .meta
    // files, so never change either.
    //
    // Unity -batchmode -quit -projectPath unity -executeMethod UIKit.Development.BuildKspUiBundle.Build
    public static class BuildKspUiBundle
    {
        [MenuItem("UIKit/Development/Build ksp_ui Bundle")]
        public static void Build()
        {
            // The bundle ships in GameData, so it must never contain KSP's art.
            if (KspTextures.Imported)
                throw new InvalidOperationException(
                    "The stand-in sprites are using KSP's textures. "
                        + "Use UIKit > Development > Remove KSP Textures before you build ksp_ui."
                );

            var projectRoot = Path.GetDirectoryName(Application.dataPath);
            var outDir = Path.Combine(projectRoot, "Temp", "UIKitBundles");
            var gameData = Path.Combine(projectRoot, "..", "src", "GameData");
            Directory.CreateDirectory(outDir);
            Directory.CreateDirectory(gameData);

            var build = new AssetBundleBuild
            {
                assetBundleName = ModBundles.KspUiBundle,
                assetNames = AssetDatabase.GetAssetPathsFromAssetBundle(
                    ModBundles.KspUiBundle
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
                Path.Combine(outDir, ModBundles.KspUiBundle),
                Path.Combine(gameData, ModBundles.KspUiBundle),
                true
            );
            Debug.Log(
                $"[UIKit] Built {ModBundles.KspUiBundle} with {build.assetNames.Length} assets"
            );
        }
    }
}

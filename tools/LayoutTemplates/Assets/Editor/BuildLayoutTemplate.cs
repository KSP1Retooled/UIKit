using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// Builds a template bundle for the Unity version that runs it. KSP's data has
// no type trees, so UIKit reads KSP's sprites and textures with the Sprite and
// Texture2D type trees from the template for KSP's Unity version. Run it once
// with each Unity version that a supported KSP version uses:
//
// Unity -batchmode -quit -nographics -projectPath tools/LayoutTemplates -executeMethod BuildLayoutTemplate.Build
//
// The bundle is written to the package's Layouts folder, named after the
// Unity version. Add -layoutsFolder <folder> to write it somewhere else.
public static class BuildLayoutTemplate
{
    const string BundleName = "uikit_layouts";

    [MenuItem("UIKit/Development/Build Template Bundle")]
    public static void Build()
    {
        var projectRoot = Path.GetDirectoryName(Application.dataPath);
        var outDir = Path.Combine(projectRoot, "Temp", "LayoutTemplate");
        var layouts = LayoutsFolder(projectRoot);
        Directory.CreateDirectory(outDir);
        Directory.CreateDirectory(layouts);

        var build = new AssetBundleBuild
        {
            assetBundleName = BundleName,
            assetNames = new[] { "Assets/Template.png" },
        };
        var options =
            BuildAssetBundleOptions.UncompressedAssetBundle
            | BuildAssetBundleOptions.ForceRebuildAssetBundle
            | BuildAssetBundleOptions.DeterministicAssetBundle;
        var manifest = BuildPipeline.BuildAssetBundles(
            outDir,
            new[] { build },
            options,
            BuildTarget.StandaloneWindows64
        );
        if (manifest == null)
            throw new Exception("Unity couldn't build the layout template");

        var target = Path.Combine(layouts, Application.unityVersion);
        File.Copy(Path.Combine(outDir, BundleName), target, true);
        Debug.Log($"[UIKit] Wrote the layout template for Unity {Application.unityVersion}");
    }

    static string LayoutsFolder(string projectRoot)
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-layoutsFolder");
        if (index >= 0 && index + 1 < args.Length)
            return args[index + 1];

        return Path.Combine(
            projectRoot,
            "..",
            "..",
            "unity",
            "Packages",
            "io.github.ksp1retooled.uikit",
            "Layouts"
        );
    }
}

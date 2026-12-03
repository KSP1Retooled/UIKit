using System.IO;
using UnityEditor;

namespace UIKit.Editor
{
    /// <summary>Builds a mod's asset bundles for KSP.</summary>
    public static class BundleBuilder
    {
        /// <summary>
        /// The bundle that holds UIKit's stand-in sprites. The UIKit mod ships
        /// its own copy, so a mod must never ship this one.
        /// </summary>
        public const string ImportsBundleName = "uikit-imports.unity3d";

        const string LastFolderKey = "UIKit.BundleBuilder.OutputFolder";

        [MenuItem("UIKit/Build Asset Bundles")]
        static void BuildFromMenu()
        {
            var folder = EditorUtility.SaveFolderPanel(
                "Asset bundle output folder",
                EditorPrefs.GetString(LastFolderKey, ""),
                ""
            );
            if (string.IsNullOrEmpty(folder))
                return;

            EditorPrefs.SetString(LastFolderKey, folder);
            Build(folder);
            EditorUtility.RevealInFinder(folder);
        }

        /// <summary>
        /// Builds every asset bundle in the project into
        /// <paramref name="outputFolder"/>, then deletes the imports bundle
        /// from it.
        /// </summary>
        /// <remarks>
        /// The imports bundle has to be part of the build. Otherwise Unity copies the
        /// stand-in sprites into each mod bundle instead of making the bundle
        /// depend on the imports bundle.
        /// </remarks>
        public static void Build(
            string outputFolder,
            BuildTarget target = BuildTarget.StandaloneWindows64
        )
        {
            Directory.CreateDirectory(outputFolder);
            var options =
                BuildAssetBundleOptions.ChunkBasedCompression
                | BuildAssetBundleOptions.DeterministicAssetBundle;
            BuildPipeline.BuildAssetBundles(outputFolder, options, target);

            File.Delete(Path.Combine(outputFolder, ImportsBundleName));
            File.Delete(
                Path.Combine(outputFolder, ImportsBundleName + ".manifest")
            );
        }
    }
}

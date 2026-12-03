using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace UIKit.Editor
{
    /// <summary>
    /// Imports KSP's own textures for UIKit's stand-in sprites from a KSP install, so that UI
    /// looks the same in the editor as it does in KSP.
    /// </summary>
    /// <remarks>
    /// The textures are saved in the project's Library folder, so they never get committed or
    /// shipped. When Unity imports a stand-in sprite, <see cref="KspTexturePostprocessor"/>
    /// copies KSP's pixels into it. The sprite assets themselves don't change, so mod bundles
    /// still refer to the sprites in UIKit's ksp_ui bundle.
    /// </remarks>
    public static class KspTextures
    {
        /// <summary>
        /// The folder that holds the imported textures. There is one PNG for each stand-in
        /// texture, named after the stand-in's asset GUID.
        /// </summary>
        public const string Folder = "Library/UIKit/KspTextures";

        const string MenuTitle = "Import KSP Textures";
        const string InstallFolderKey = "UIKit.KspTextures.InstallFolder";
        const string LayoutBundle = "uikit_layouts";

        /// <summary>Whether the stand-in sprites currently use KSP's textures.</summary>
        public static bool Imported =>
            Directory.Exists(Folder)
            && Directory.GetFiles(Folder, "*.png").Length > 0;

        [MenuItem("UIKit/Import KSP Textures...")]
        static void ImportFromMenu()
        {
            var folder = EditorUtility.OpenFolderPanel(
                "KSP install folder",
                EditorPrefs.GetString(InstallFolderKey, ""),
                ""
            );
            if (string.IsNullOrEmpty(folder))
                return;

            EditorPrefs.SetString(InstallFolderKey, folder);
            if (KspData.FindDataFolder(folder) == null)
            {
                EditorUtility.DisplayDialog(
                    MenuTitle,
                    $"There is no KSP install in {folder}.",
                    "OK"
                );
                return;
            }

            int imported = Import(folder);
            EditorUtility.DisplayDialog(
                MenuTitle,
                $"{imported} of {FindStandIns().Count} sprites now use KSP's textures. "
                    + "The console lists any that don't.",
                "OK"
            );
        }

        [MenuItem("UIKit/Remove KSP Textures")]
        static void RemoveFromMenu() => Remove();

        [MenuItem("UIKit/Remove KSP Textures", true)]
        static bool CanRemove() => Imported;

        /// <summary>
        /// Imports KSP's textures from a KSP install, and replaces any that were imported
        /// before. Returns the number of stand-in sprites that now use KSP's texture.
        /// </summary>
        /// <param name="installFolder">The KSP install, or its data folder.</param>
        public static int Import(string installFolder)
        {
            var dataFolder = KspData.FindDataFolder(installFolder);
            if (dataFolder == null)
                throw new DirectoryNotFoundException(
                    $"There is no KSP install in {installFolder}"
                );

            var standIns = FindStandIns();
            if (standIns.Count == 0)
                throw new FileNotFoundException(
                    $"There are no sprites in the {ModBundles.KspUiBundle} bundle"
                );

            var queries = new List<SpriteQuery>();
            foreach (var standIn in standIns)
                queries.Add(standIn.Query);

            var textures = KspData.ReadTextures(
                BuildLayoutBundle(standIns[0].Path),
                dataFolder,
                queries
            );

            DeleteFolder();
            Directory.CreateDirectory(Folder);
            int imported = 0;
            for (int i = 0; i < standIns.Count; i++)
            {
                var standIn = standIns[i];
                var texture = textures[i];
                if (texture == null)
                {
                    Debug.LogWarning(
                        $"[UIKit] KSP has no sprite {standIn.Query.Key}, so it keeps its stand-in texture"
                    );
                    continue;
                }

                if (
                    texture.Width != standIn.TextureWidth
                    || texture.Height != standIn.TextureHeight
                )
                {
                    Debug.LogWarning(
                        $"[UIKit] KSP's texture for {standIn.Query.Key} is {texture.Width}x{texture.Height}, "
                            + $"but the stand-in's is {standIn.TextureWidth}x{standIn.TextureHeight}. "
                            + "The sprite keeps its stand-in texture."
                    );
                    continue;
                }

                File.WriteAllBytes(PathFor(standIn.Guid), EncodeToPng(texture));
                imported++;
            }

            Reimport(standIns);
            Debug.Log(
                $"[UIKit] Imported KSP's textures for {imported} of {standIns.Count} sprites from {dataFolder}"
            );
            return imported;
        }

        /// <summary>Removes the imported textures, so the stand-in sprites use their own again.</summary>
        public static void Remove()
        {
            DeleteFolder();
            Reimport(FindStandIns());
        }

        /// <summary>The imported texture for a stand-in texture asset.</summary>
        internal static string PathFor(string guid) =>
            Path.Combine(Folder, guid + ".png");

        static void DeleteFolder()
        {
            if (Directory.Exists(Folder))
                Directory.Delete(Folder, true);
        }

        static List<StandIn> FindStandIns()
        {
            var standIns = new List<StandIn>();
            foreach (
                var path in AssetDatabase.GetAssetPathsFromAssetBundle(
                    ModBundles.KspUiBundle
                )
            )
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite == null)
                    continue;

                var rect = sprite.rect;
                var border = sprite.border;
                standIns.Add(
                    new StandIn
                    {
                        Path = path,
                        Guid = AssetDatabase.AssetPathToGUID(path),
                        Query = new SpriteQuery
                        {
                            Key = new SpriteKey(
                                sprite.name,
                                (int)rect.width,
                                (int)rect.height
                            ),
                            Settings = new SpriteSettings(
                                border.x,
                                border.y,
                                border.z,
                                border.w,
                                sprite.pivot.x / rect.width,
                                sprite.pivot.y / rect.height,
                                sprite.pixelsPerUnit
                            ),
                        },
                        TextureWidth = sprite.texture.width,
                        TextureHeight = sprite.texture.height,
                    }
                );
            }

            return standIns;
        }

        /// <summary>
        /// Builds a bundle with one stand-in sprite in it, so that <see cref="KspData"/> can read
        /// KSP's data with the Sprite and Texture2D type trees that Unity writes into bundles.
        /// </summary>
        static string BuildLayoutBundle(string assetPath)
        {
            var folder = Path.Combine("Temp", "UIKit", "Layouts");
            Directory.CreateDirectory(folder);
            var build = new AssetBundleBuild
            {
                assetBundleName = LayoutBundle,
                assetNames = new[] { assetPath },
            };
            var manifest = BuildPipeline.BuildAssetBundles(
                folder,
                new[] { build },
                BuildAssetBundleOptions.UncompressedAssetBundle,
                EditorUserBuildSettings.activeBuildTarget
            );
            if (manifest == null)
                throw new IOException(
                    "Unity couldn't build the bundle that the KSP texture import needs"
                );

            return Path.Combine(folder, LayoutBundle);
        }

        static byte[] EncodeToPng(KspTexture texture)
        {
            var source = new Texture2D(
                texture.Width,
                texture.Height,
                (TextureFormat)texture.Format,
                texture.MipCount,
                false
            );
            var png = new Texture2D(
                texture.Width,
                texture.Height,
                TextureFormat.RGBA32,
                false
            );
            try
            {
                source.LoadRawTextureData(texture.Data);
                png.SetPixels32(source.GetPixels32(0));
                return png.EncodeToPNG();
            }
            finally
            {
                Object.DestroyImmediate(source);
                Object.DestroyImmediate(png);
            }
        }

        static void Reimport(List<StandIn> standIns)
        {
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var standIn in standIns)
                    AssetDatabase.ImportAsset(
                        standIn.Path,
                        ImportAssetOptions.ForceUpdate
                    );
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        struct StandIn
        {
            public string Path;
            public string Guid;
            public SpriteQuery Query;
            public int TextureWidth;
            public int TextureHeight;
        }
    }
}

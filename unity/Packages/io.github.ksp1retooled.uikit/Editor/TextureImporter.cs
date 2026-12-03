using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace UIKit.Editor
{
    /// <summary>
    /// Import textures from KSP resource files for use by mod bundles.
    /// </summary>
    public static class TextureImporter
    {
        public const string ImportFolder = "Library/UIKit/ImportedTextures";

        const string Extension = ".texture";
        const string Magic = "UIKT";
        const int FileVersion = 1;

        const string MenuTitle = "KSP Texture Import";
        const string InstallFolderKey = "UIKit.KspTextures.InstallFolder";

        /// <summary>Whether the stand-in sprites currently use KSP's textures.</summary>
        public static bool Imported =>
            Directory.Exists(ImportFolder)
            && Directory.GetFiles(ImportFolder, "*" + Extension).Length > 0;

        [MenuItem("UIKit/Import Textures")]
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
            if (SpriteImporter.FindResourceDir(folder) == null)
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
                $"{imported} of {StandInTextures().Count} stand-in textures now use KSP's art. "
                    + "The console lists any that don't.",
                "OK"
            );
        }

        /// <summary>
        /// Imports KSP's textures from a KSP install, and replaces any that were imported
        /// before. Returns the number of stand-in textures that now use KSP's art.
        /// </summary>
        /// <param name="installFolder">The KSP install, or its data folder.</param>
        public static int Import(string installFolder)
        {
            if (SpriteImporter.FindResourceDir(installFolder) == null)
                throw new DirectoryNotFoundException(
                    $"There is no KSP install in {installFolder}"
                );

            DeleteFolder();
            Directory.CreateDirectory(ImportFolder);

            // The sprites on a sprite sheet share a texture, so only the first
            // sprite on each stand-in texture imports it.
            var tried = new HashSet<string>();
            var imported = SpriteImporter.LoadSprites(
                installFolder,
                sprite =>
                {
                    var guid = sprite.StandIn.Guid;
                    if (!tried.Add(guid))
                        return null;

                    if (!ImportTexture(sprite))
                        return null;

                    return guid;
                }
            );

            var missing = StandInTextures()
                .Except(tried)
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(Path.GetFileNameWithoutExtension)
                .ToList();
            if (missing.Count > 0)
            {
                Debug.LogWarning(
                    $"[UIKit] KSP has no sprite for {missing.Count} stand-in textures, so they "
                        + $"keep the stand-in art: {string.Join(", ", missing)}"
                );
            }

            Reimport();
            Debug.Log(
                $"[UIKit] Imported KSP's art for {imported.Length} of {StandInTextures().Count} "
                    + $"stand-in textures from {installFolder}"
            );
            return imported.Length;
        }

        /// <summary>Removes the imported textures, so the stand-in sprites use their own again.</summary>
        public static void Remove()
        {
            DeleteFolder();
            Reimport();
        }

        /// <summary>The imported texture for a stand-in texture asset.</summary>
        internal static string PathFor(string guid) =>
            Path.Combine(ImportFolder, guid + Extension);

        /// <summary>
        /// Reads an imported texture. Returns null if the file isn't one that this version of
        /// UIKit wrote.
        /// </summary>
        internal static SpriteTexture? ReadTexture(string path)
        {
            using (var reader = new BinaryReader(File.OpenRead(path)))
            {
                if (new string(reader.ReadChars(Magic.Length)) != Magic)
                    return null;

                if (reader.ReadInt32() != FileVersion)
                    return null;

                int width = reader.ReadInt32();
                int height = reader.ReadInt32();
                int format = reader.ReadInt32();
                int mipCount = reader.ReadInt32();
                var data = reader.ReadBytes(reader.ReadInt32());
                return new SpriteTexture(width, height, format, mipCount, data);
            }
        }

        static void WriteTexture(string path, SpriteTexture texture)
        {
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write(Magic.ToCharArray());
                writer.Write(FileVersion);
                writer.Write(texture.Width);
                writer.Write(texture.Height);
                writer.Write(texture.Format);
                writer.Write(texture.MipCount);
                writer.Write(texture.Data.Length);
                writer.Write(texture.Data);
            }
        }

        static void DeleteFolder()
        {
            if (Directory.Exists(ImportFolder))
                Directory.Delete(ImportFolder, true);
        }

        /// <summary>The GUIDs of the stand-in texture assets.</summary>
        static List<string> StandInTextures() =>
            SpriteList
                .Sprites.Select(sprite => sprite.Guid)
                .Distinct()
                .ToList();

        /// <summary>
        /// Saves KSP's texture for a stand-in sprite. Returns false if the stand-in's texture
        /// doesn't have the same size.
        /// </summary>
        static bool ImportTexture(SpriteInfo sprite)
        {
            var path = AssetDatabase.GUIDToAssetPath(sprite.StandIn.Guid);
            var standIn = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (standIn == null)
            {
                Debug.LogWarning(
                    $"[UIKit] There is no stand-in texture for {sprite.StandIn.Query.Key}"
                );
                return false;
            }

            if (
                sprite.Width != standIn.width
                || sprite.Height != standIn.height
            )
            {
                Debug.LogWarning(
                    $"[UIKit] KSP's texture for {sprite.StandIn.Query.Key} is "
                        + $"{sprite.Width}x{sprite.Height}, but {path} is "
                        + $"{standIn.width}x{standIn.height}. It keeps the stand-in art."
                );
                return false;
            }

            var texture = new SpriteTexture(
                sprite.Width,
                sprite.Height,
                (int)sprite.Format,
                sprite.MipCount,
                sprite.GetData()
            );
            WriteTexture(PathFor(sprite.StandIn.Guid), texture);
            return true;
        }

        static void Reimport()
        {
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var guid in StandInTextures())
                    AssetDatabase.ImportAsset(
                        AssetDatabase.GUIDToAssetPath(guid),
                        ImportAssetOptions.ForceUpdate
                    );
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }
    }
}

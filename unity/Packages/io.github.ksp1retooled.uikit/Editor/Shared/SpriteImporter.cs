using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor.PackageManager;
#endif

namespace UIKit
{
    /// <summary>
    /// A stand-in sprite, and the KSP sprite and texture that it stands in for.
    /// </summary>
    internal readonly struct SpriteInfo
    {
        readonly StandInSprite standIn;
        readonly SpriteId id;
        readonly AssetTypeValueField texture;
        readonly string folder;

        internal SpriteInfo(
            StandInSprite standIn,
            SpriteId id,
            AssetTypeValueField texture,
            string folder
        )
        {
            this.standIn = standIn;
            this.id = id;
            this.texture = texture;
            this.folder = folder;
        }

        /// <summary>The stand-in sprite from <see cref="SpriteList"/>.</summary>
        public StandInSprite StandIn => standIn;

        /// <summary>The KSP sprite that the stand-in matched.</summary>
        public SpriteId Id => id;

        public int Width => texture["m_Width"].AsInt;
        public int Height => texture["m_Height"].AsInt;
        public TextureFormat Format =>
            (TextureFormat)texture["m_TextureFormat"].AsInt;
        public int MipCount => texture["m_MipCount"].AsInt;

        public byte[] GetData()
        {
            var stream = texture["m_StreamData"];
            var size = stream["size"].AsUInt;
            if (size == 0)
                return texture["image data"].AsByteArray;

            var path = Path.Combine(folder, stream["path"].AsString);
            return ReadBytes(path, (long)stream["offset"].AsULong, (int)size);
        }

        static byte[] ReadBytes(string path, long offset, int size)
        {
            var data = new byte[size];
            using (var file = File.OpenRead(path))
            {
                file.Seek(offset, SeekOrigin.Begin);
                int read = 0;
                while (read < size)
                {
                    int count = file.Read(data, read, size - read);
                    if (count == 0)
                        throw new EndOfStreamException(
                            $"{path} ends before offset {offset + size}"
                        );

                    read += count;
                }
            }

            return data;
        }
    }

    internal static class SpriteImporter
    {
        public const string ImportFolder = "Library/UIKit/ImportedTextures";

        /// <summary>
        /// Find and load all the sprites, so that they can be processed.
        /// This is shared between the mod and the editor package.
        /// </summary>
        public static T[] LoadSprites<T>(
            string kspdir,
            Func<SpriteInfo, T> func
        )
        {
            var manager = new AssetsManager();
            using (new AssetManagerGuard(manager))
                return LoadSpritesImpl(manager, kspdir, func);
        }

        static T[] LoadSpritesImpl<T>(
            AssetsManager manager,
            string kspdir,
            Func<SpriteInfo, T> func
        )
        {
            var resdir = GetResourceDir(kspdir);
            var files = LoadDataFiles(manager, resdir);
            var candidates = FindCandidates(files);

            var results = new List<T>();
            foreach (var standIn in SpriteList.Sprites)
            {
                var query = standIn.Query;
                if (!candidates.TryGetValue(query.Key, out var list))
                    continue;

                var match = query.Settings.Choose(
                    list,
                    query.Key.Bundle,
                    standIn.KspTextureName
                );
                if (match == null)
                    continue;

                var id = match.Value;
                var file = files[id.TextureBundle];
                var info = file.Assets.file.GetAssetInfo(id.TexturePathId);
                if (info == null)
                    continue;

                var texture = file.Assets.Read(file.Texture, info);
                var result = func(new SpriteInfo(standIn, id, texture, resdir));
                if (result == null)
                    continue;

                results.Add(result);
            }

            return results.ToArray();
        }

        /// <summary>
        /// Finds every KSP sprite that has the name of a stand-in sprite, grouped
        /// by name and size.
        /// </summary>
        static Dictionary<SpriteKey, List<SpriteId>> FindCandidates(
            Dictionary<string, DataFile> files
        )
        {
            var names = new HashSet<string>(
                SpriteList.Sprites.Select(entry => entry.Query.Key.Name)
            );

            var candidates = new Dictionary<SpriteKey, List<SpriteId>>();
            foreach (var file in files.Values)
            {
                var assets = file.Assets;
                foreach (
                    var info in assets.file.GetAssetsOfType(AssetClassID.Sprite)
                )
                {
                    // Reading only the name first skips the mesh data of the
                    // sprites that we don't need.
                    if (!names.Contains(ReadName(assets, info)))
                        continue;

                    var sprite = assets.Read(file.Sprite, info);
                    var texture = sprite["m_RD"]["texture"];
                    var textureBundle = FileName(
                        file,
                        texture["m_FileID"].AsInt
                    );
                    if (
                        textureBundle == null
                        || !files.TryGetValue(
                            textureBundle,
                            out var textureFile
                        )
                    )
                        continue;

                    var texturePathId = texture["m_PathID"].AsLong;
                    var textureInfo = textureFile.Assets.file.GetAssetInfo(
                        texturePathId
                    );
                    if (textureInfo == null)
                        continue;

                    var key = SpriteKey.Read(file.Name, sprite);
                    if (!candidates.TryGetValue(key, out var list))
                    {
                        list = new List<SpriteId>();
                        candidates[key] = list;
                    }

                    list.Add(
                        new SpriteId(
                            file.Name,
                            info.PathId,
                            textureBundle,
                            texturePathId,
                            ReadName(textureFile.Assets, textureInfo),
                            SpriteSettings.Read(sprite)
                        )
                    );
                }
            }

            return candidates;
        }

        /// <summary>
        /// Loads resources.assets and every sharedassets file, with the type tree
        /// templates for the Unity version that wrote each one. Files whose Unity
        /// version has no template are left out.
        /// </summary>
        static Dictionary<string, DataFile> LoadDataFiles(
            AssetsManager manager,
            string resdir
        )
        {
            var layoutsFolder = LayoutsFolder();
            var paths = new List<string>
            {
                Path.Combine(resdir, "resources.assets"),
            };
            paths.AddRange(Directory.GetFiles(resdir, "sharedassets*.assets"));

            var layouts = new Dictionary<string, AssetsFileInstance>();
            var files = new Dictionary<string, DataFile>();
            foreach (var path in paths)
            {
                if (!File.Exists(path))
                    continue;

                var assets = manager.LoadAssetsFile(path, false);
                var version = assets.file.Metadata.UnityVersion;
                if (!layouts.TryGetValue(version, out var layout))
                {
                    layout = LoadLayouts(manager, layoutsFolder, version);
                    layouts[version] = layout;
                }

                if (layout == null)
                    continue;

                var name = Path.GetFileName(path);
                files[name] = new DataFile(
                    name,
                    assets,
                    Template(layout, AssetClassID.Sprite),
                    Template(layout, AssetClassID.Texture2D)
                );
            }

            return files;
        }

        /// <summary>
        /// Loads the template bundle for a Unity version. Returns null if there
        /// isn't one.
        /// </summary>
        static AssetsFileInstance LoadLayouts(
            AssetsManager manager,
            string layoutsFolder,
            string version
        )
        {
            var path = Path.Combine(layoutsFolder, version);
            if (!File.Exists(path))
                return null;

            var bundle = manager.LoadBundleFile(path, true);
            return manager.LoadAssetsFileFromBundle(bundle, 0, false);
        }

        /// <summary>
        /// The name of the file that a file ID in <paramref name="file"/> refers
        /// to, or null if there is no such file.
        /// </summary>
        static string FileName(DataFile file, int fileId)
        {
            if (fileId == 0)
                return file.Name;

            var externals = file.Assets.file.Metadata.Externals;
            if (fileId > externals.Count)
                return null;

            return Path.GetFileName(externals[fileId - 1].PathName);
        }

        /// <summary>
        /// Reads an object's <c>m_Name</c>, which is the first field of every named object.
        /// </summary>
        static string ReadName(AssetsFileInstance file, AssetFileInfo info)
        {
            var reader = file.file.Reader;
            reader.Position = info.GetAbsoluteByteOffset(file.file);
            return reader.ReadCountStringInt32();
        }

        static AssetTypeTemplateField Template(
            AssetsFileInstance file,
            AssetClassID type
        )
        {
            var template = new AssetTypeTemplateField();
            template.FromTypeTree(
                file.file.Metadata.FindTypeTreeTypeByID((int)type)
            );
            return template;
        }

        static AssetTypeValueField Read(
            this AssetsFileInstance file,
            AssetTypeTemplateField template,
            AssetFileInfo info
        ) =>
            template.MakeValue(
                file.file.Reader,
                info.GetAbsoluteByteOffset(file.file),
                null
            );

        static string GetResourceDir(string kspdir)
        {
            var resdir = FindResourceDir(kspdir);
            if (resdir == null)
                throw new Exception(
                    "Unable to identify KSP's resource directory"
                );

            return resdir;
        }

        /// <summary>
        /// Finds KSP's data folder in a KSP install. Returns null if there isn't one.
        /// </summary>
        /// <param name="kspdir">
        /// The KSP install, its data folder, or <c>Application.dataPath</c>.
        /// </param>
        public static string FindResourceDir(string kspdir)
        {
            const string ProbeBundle = "sharedassets0.assets";

            var candidates = new string[]
            {
                kspdir,
                Path.Combine(kspdir, "KSP_x64_Data"),
                Path.Combine(kspdir, "KSP_Data"),
                // Application.dataPath on macOS is KSP.app/Contents.
                Path.Combine(kspdir, "Resources", "Data"),
                Path.Combine(
                    kspdir,
                    "KSP.app",
                    "Contents",
                    "Resources",
                    "Data"
                ),
            };

            foreach (var candidate in candidates)
            {
                if (File.Exists(Path.Combine(candidate, ProbeBundle)))
                    return candidate;
            }

            return null;
        }

        /// <summary>The folder with the layout templates.</summary>
        public static string LayoutsFolder()
        {
            var assembly = typeof(SpriteImporter).Assembly;

#if UNITY_EDITOR
            string location = PackageInfo
                .FindForAssembly(assembly)
                .resolvedPath;
#elif PROXY_CHECK
            // tools/ProxyCheck copies the templates next to its exe.
            string location = Path.GetDirectoryName(assembly.Location);
#else
            // The DLL is in GameData/UIKit/Plugins, and the templates are in
            // GameData/UIKit/Layouts.
            string location = Path.GetDirectoryName(
                Path.GetDirectoryName(assembly.Location)
            );
#endif

            return Path.Combine(location, "Layouts");
        }

        #region Helpers
        /// <summary>A KSP data file, with the templates to read it.</summary>
        sealed class DataFile
        {
            public readonly string Name;
            public readonly AssetsFileInstance Assets;
            public readonly AssetTypeTemplateField Sprite;
            public readonly AssetTypeTemplateField Texture;

            public DataFile(
                string name,
                AssetsFileInstance assets,
                AssetTypeTemplateField sprite,
                AssetTypeTemplateField texture
            )
            {
                Name = name;
                Assets = assets;
                Sprite = sprite;
                Texture = texture;
            }
        }

        struct AssetManagerGuard : IDisposable
        {
            AssetsManager manager;

            public AssetManagerGuard(AssetsManager manager)
            {
                this.manager = manager;
            }

            public void Dispose()
            {
                manager?.UnloadAll(true);
                manager = null;
            }
        }
        #endregion
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace UIKit.Editor
{
    /// <summary>A sprite's name and size, which is how KSP's sprites are matched.</summary>
    internal struct SpriteKey : IEquatable<SpriteKey>
    {
        public readonly string Name;
        public readonly int Width;
        public readonly int Height;

        public SpriteKey(string name, int width, int height)
        {
            Name = name;
            Width = width;
            Height = height;
        }

        public bool Equals(SpriteKey other) =>
            Name == other.Name
            && Width == other.Width
            && Height == other.Height;

        public override bool Equals(object obj) =>
            obj is SpriteKey other && Equals(other);

        public override int GetHashCode() =>
            (Name.GetHashCode() * 397 ^ Width) * 397 ^ Height;

        public override string ToString() => $"{Name} ({Width}x{Height})";
    }

    /// <summary>The settings that tell KSP's copies of a sprite apart.</summary>
    internal struct SpriteSettings
    {
        const float Tolerance = 0.001f;

        public readonly float Left;
        public readonly float Bottom;
        public readonly float Right;
        public readonly float Top;
        public readonly float PivotX;
        public readonly float PivotY;
        public readonly float PixelsPerUnit;

        public SpriteSettings(
            float left,
            float bottom,
            float right,
            float top,
            float pivotX,
            float pivotY,
            float pixelsPerUnit
        )
        {
            Left = left;
            Bottom = bottom;
            Right = right;
            Top = top;
            PivotX = pivotX;
            PivotY = pivotY;
            PixelsPerUnit = pixelsPerUnit;
        }

        public static SpriteSettings Read(AssetTypeValueField sprite)
        {
            var border = sprite["m_Border"];
            var pivot = sprite["m_Pivot"];
            return new SpriteSettings(
                border["x"].AsFloat,
                border["y"].AsFloat,
                border["z"].AsFloat,
                border["w"].AsFloat,
                pivot["x"].AsFloat,
                pivot["y"].AsFloat,
                sprite["m_PixelsToUnits"].AsFloat
            );
        }

        public bool Matches(SpriteSettings other) =>
            Near(Left, other.Left)
            && Near(Bottom, other.Bottom)
            && Near(Right, other.Right)
            && Near(Top, other.Top)
            && Near(PivotX, other.PivotX)
            && Near(PivotY, other.PivotY)
            && Near(PixelsPerUnit, other.PixelsPerUnit);

        static bool Near(float a, float b) => Math.Abs(a - b) <= Tolerance;
    }

    /// <summary>A stand-in sprite to find in KSP's data.</summary>
    internal struct SpriteQuery
    {
        public SpriteKey Key;
        public SpriteSettings Settings;
    }

    /// <summary>A texture read from KSP's player data.</summary>
    internal sealed class KspTexture
    {
        public int Width;
        public int Height;

        /// <summary>A <c>UnityEngine.TextureFormat</c> value.</summary>
        public int Format;
        public int MipCount;

        /// <summary>The pixels of every mip level.</summary>
        public byte[] Data;
    }

    /// <summary>Reads the textures of KSP's UI sprites from a KSP install.</summary>
    internal static class KspData
    {
        /// <summary>The player data file that holds KSP's UI sprites.</summary>
        public const string FileName = "sharedassets0.assets";

        /// <summary>
        /// Finds KSP's data folder in a KSP install. Returns null if there isn't one.
        /// </summary>
        /// <param name="folder">The KSP install, or its data folder.</param>
        public static string FindDataFolder(string folder)
        {
            var candidates = new[]
            {
                folder,
                Path.Combine(folder, "KSP_x64_Data"),
                Path.Combine(folder, "KSP_Data"),
                Path.Combine(
                    folder,
                    "KSP.app",
                    "Contents",
                    "Resources",
                    "Data"
                ),
            };
            foreach (var candidate in candidates)
            {
                if (File.Exists(Path.Combine(candidate, FileName)))
                    return candidate;
            }

            return null;
        }

        /// <summary>
        /// Reads the texture of the KSP sprite that each of <paramref name="sprites"/> stands
        /// in for. The result has null where KSP has no such sprite.
        /// </summary>
        /// <param name="layoutBundle">
        /// A bundle that this editor built with a sprite in it. KSP's data has no type trees,
        /// so it is read with the Sprite and Texture2D type trees from this bundle.
        /// tools/ProxyCheck checks that these layouts read KSP's data correctly.
        /// </param>
        /// <param name="dataFolder">KSP's data folder.</param>
        /// <param name="sprites">The sprites to find.</param>
        public static KspTexture[] ReadTextures(
            string layoutBundle,
            string dataFolder,
            IReadOnlyList<SpriteQuery> sprites
        )
        {
            var manager = new AssetsManager();
            try
            {
                return Read(manager, layoutBundle, dataFolder, sprites);
            }
            finally
            {
                manager.UnloadAll(true);
            }
        }

        static KspTexture[] Read(
            AssetsManager manager,
            string layoutBundle,
            string dataFolder,
            IReadOnlyList<SpriteQuery> sprites
        )
        {
            var bundle = manager.LoadBundleFile(layoutBundle, true);
            var layouts = manager.LoadAssetsFileFromBundle(bundle, 0, false);
            var spriteTemplate = Template(layouts, AssetClassID.Sprite);
            var textureTemplate = Template(layouts, AssetClassID.Texture2D);
            var ksp = manager.LoadAssetsFile(
                Path.Combine(dataFolder, FileName),
                false
            );

            var keys = new HashSet<SpriteKey>();
            var names = new HashSet<string>();
            foreach (var sprite in sprites)
            {
                keys.Add(sprite.Key);
                names.Add(sprite.Key.Name);
            }

            var candidates = new Dictionary<SpriteKey, List<KspSprite>>();
            foreach (var info in ksp.file.GetAssetsOfType(AssetClassID.Sprite))
            {
                // Reading only the name first skips the mesh data of the thousands of
                // sprites that we don't need.
                if (!names.Contains(ReadName(ksp, info)))
                    continue;

                var sprite = Read(spriteTemplate, ksp, info);
                var texture = sprite["m_RD"]["texture"];
                if (texture["m_FileID"].AsInt != 0)
                    continue;

                var rect = sprite["m_Rect"];
                var key = new SpriteKey(
                    sprite["m_Name"].AsString,
                    (int)rect["width"].AsFloat,
                    (int)rect["height"].AsFloat
                );
                if (!keys.Contains(key))
                    continue;

                if (!candidates.TryGetValue(key, out var list))
                {
                    list = new List<KspSprite>();
                    candidates[key] = list;
                }

                list.Add(
                    new KspSprite
                    {
                        PathId = info.PathId,
                        TexturePathId = texture["m_PathID"].AsLong,
                        Settings = SpriteSettings.Read(sprite),
                    }
                );
            }

            var result = new KspTexture[sprites.Count];
            for (int i = 0; i < sprites.Count; i++)
            {
                if (!candidates.TryGetValue(sprites[i].Key, out var list))
                    continue;

                var match = Choose(list, sprites[i].Settings);
                var info = ksp.file.GetAssetInfo(match.TexturePathId);
                result[i] = ReadTexture(textureTemplate, ksp, info, dataFolder);
            }

            return result;
        }

        /// <summary>
        /// Chooses the KSP sprite for a stand-in from the KSP sprites with its name and size.
        /// </summary>
        /// <remarks>
        /// KSP has some sprites more than once with the same name and size, and a few of those
        /// copies have different art. The copies differ in their border, pivot or pixels per
        /// unit, and each stand-in has the same ones as the copy it stands in for. If no copy
        /// matches, or several do, the one with the lowest path ID wins. The UIKit mod chooses
        /// the same way.
        /// </remarks>
        static KspSprite Choose(
            List<KspSprite> candidates,
            SpriteSettings settings
        )
        {
            KspSprite best = null;
            foreach (var candidate in candidates)
            {
                if (!candidate.Settings.Matches(settings))
                    continue;

                if (best == null || candidate.PathId < best.PathId)
                    best = candidate;
            }

            if (best != null)
                return best;

            foreach (var candidate in candidates)
            {
                if (best == null || candidate.PathId < best.PathId)
                    best = candidate;
            }

            return best;
        }

        static KspTexture ReadTexture(
            AssetTypeTemplateField template,
            AssetsFileInstance ksp,
            AssetFileInfo info,
            string dataFolder
        )
        {
            var texture = Read(template, ksp, info);
            var data = texture["image data"].AsByteArray;

            // Most of KSP's textures keep their pixels in a separate .resS file.
            var stream = texture["m_StreamData"];
            var size = stream["size"].AsUInt;
            if (size > 0)
            {
                var path = Path.Combine(dataFolder, stream["path"].AsString);
                data = ReadBytes(
                    path,
                    (long)stream["offset"].AsULong,
                    (int)size
                );
            }

            return new KspTexture
            {
                Width = texture["m_Width"].AsInt,
                Height = texture["m_Height"].AsInt,
                Format = texture["m_TextureFormat"].AsInt,
                MipCount = texture["m_MipCount"].AsInt,
                Data = data,
            };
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
            AssetTypeTemplateField template,
            AssetsFileInstance file,
            AssetFileInfo info
        ) =>
            template.MakeValue(
                file.file.Reader,
                info.GetAbsoluteByteOffset(file.file),
                null
            );

        /// <summary>
        /// Reads an object's <c>m_Name</c>, which is the first field of every named object.
        /// </summary>
        static string ReadName(AssetsFileInstance file, AssetFileInfo info)
        {
            var reader = file.file.Reader;
            reader.Position = info.GetAbsoluteByteOffset(file.file);
            return reader.ReadCountStringInt32();
        }

        sealed class KspSprite
        {
            public long PathId;
            public long TexturePathId;
            public SpriteSettings Settings;
        }
    }
}

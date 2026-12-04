using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace UIKit.Tools;

// StandIns <KSP data folder> <classdata.tpk> <sprite list> <Imports folder> <SpriteList.cs>
//
// Writes a stand-in texture for the texture of each KSP sprite in the sprite
// list, and SpriteList.cs, which tells the loader and the editor which KSP
// sprite each stand-in sprite is for. Each stand-in is a plain magenta PNG with the same size as the KSP
// texture, and its .meta file has every KSP sprite that uses that texture,
// with the same rect, border, pivot and pixels per unit. The loader tells
// KSP's copies of a sprite apart by those settings.
//
// Each stand-in goes in a subfolder named after the KSP file that has the
// texture, such as sharedassets0.assets, so the folder says which file holds
// the art. A texture with one sprite that covers all of it becomes a single
// sprite, named after the sprite. A sprite sheet becomes one texture with
// several sprites, named after the KSP texture. If a stand-in's .meta file already
// exists, it keeps its GUID and its sprites keep their IDs, because mod
// bundles refer to the sprites by those.
//
// The textures are RGBA32, because UIKit > Import Textures puts KSP's
// pixels into them, and Unity would otherwise choose a format without alpha
// for a PNG that has no transparent pixels. Run it against KSP 1.12.5, since
// the list uses its file names and path IDs.
static class Program
{
    /// <summary>The ID that Unity gives a single sprite's Sprite object.</summary>
    const long SingleSpriteId = 21300000;

    static int Main(string[] args)
    {
        var dataFolder = args[0];
        var tpk = args[1];
        var listPath = args[2];
        var importsFolder = args[3];
        var spriteListPath = args[4];

        var manager = new AssetsManager();
        manager.LoadClassPackage(tpk);
        var files = LoadKspFiles(manager, dataFolder);
        manager.LoadClassDatabaseFromPackage(
            files[0].Instance.file.Metadata.UnityVersion
        );

        var sprites = ReadSprites(manager, files);
        var textures = ReadTextures(manager, files, sprites);

        int errors = 0;
        var wanted = new List<KspTexture>();
        foreach (var entry in ReadList(listPath))
        {
            var sprite = sprites.FirstOrDefault(s =>
                s.File == entry.File && s.PathId == entry.PathId
            );
            var error = Check(sprite, entry);
            if (error != null)
            {
                Console.WriteLine($"{entry}: {error}");
                errors++;
                continue;
            }

            var texture = textures[sprite.TextureKey()];
            if (!wanted.Contains(texture))
                wanted.Add(texture);
        }

        var written = new Dictionary<string, KspTexture>();
        var usedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var standIns = new List<StandInSprite>();
        foreach (var texture in wanted)
        {
            var signature = texture.Signature();
            if (written.TryGetValue(signature, out var same))
            {
                Console.WriteLine(
                    $"skipped {texture}: it is the same as {same}"
                );
                continue;
            }

            written[signature] = texture;
            standIns.AddRange(Write(texture, importsFolder, usedPaths));
        }

        manager.UnloadAll(true);
        File.WriteAllText(spriteListPath, SpriteListSource(standIns));
        Console.WriteLine(
            $"wrote {written.Count} stand-in textures with {standIns.Count} sprites"
        );
        return errors;
    }

    /// <summary>
    /// Loads resources.assets and every sharedassets file. The sprites of a
    /// sprite sheet can be in a different file from their texture.
    /// </summary>
    static List<KspFile> LoadKspFiles(AssetsManager manager, string dataFolder)
    {
        var paths = new List<string>
        {
            Path.Combine(dataFolder, "resources.assets"),
        };
        paths.AddRange(
            Directory
                .GetFiles(dataFolder, "sharedassets*.assets")
                .OrderBy(FileNumber)
        );

        return paths
            .Select(path => new KspFile
            {
                Name = Path.GetFileName(path),
                Instance = manager.LoadAssetsFile(path, false),
            })
            .ToList();
    }

    static int FileNumber(string path)
    {
        var digits = Regex.Match(Path.GetFileName(path), @"\d+").Value;
        return int.Parse(digits);
    }

    static List<KspSprite> ReadSprites(
        AssetsManager manager,
        List<KspFile> files
    )
    {
        var sprites = new List<KspSprite>();
        foreach (var file in files)
        {
            var inst = file.Instance;
            foreach (var info in inst.file.GetAssetsOfType(AssetClassID.Sprite))
            {
                var sprite = manager.GetBaseField(inst, info);
                var rect = sprite["m_Rect"];
                var border = sprite["m_Border"];
                var pivot = sprite["m_Pivot"];
                var texture = sprite["m_RD"]["texture"];
                sprites.Add(
                    new KspSprite
                    {
                        File = file.Name,
                        PathId = info.PathId,
                        Name = sprite["m_Name"].AsString,
                        X = rect["x"].AsFloat,
                        Y = rect["y"].AsFloat,
                        Width = rect["width"].AsFloat,
                        Height = rect["height"].AsFloat,
                        Left = border["x"].AsFloat,
                        Bottom = border["y"].AsFloat,
                        Right = border["z"].AsFloat,
                        Top = border["w"].AsFloat,
                        PivotX = pivot["x"].AsFloat,
                        PivotY = pivot["y"].AsFloat,
                        PixelsPerUnit = sprite["m_PixelsToUnits"].AsFloat,
                        TextureFile = FileName(file, texture["m_FileID"].AsInt),
                        TexturePathId = texture["m_PathID"].AsLong,
                    }
                );
            }
        }

        return sprites;
    }

    /// <summary>
    /// Reads the texture of every sprite, and lists the sprites that use each
    /// texture.
    /// </summary>
    static Dictionary<(string, long), KspTexture> ReadTextures(
        AssetsManager manager,
        List<KspFile> files,
        List<KspSprite> sprites
    )
    {
        var textures = new Dictionary<(string, long), KspTexture>();
        foreach (var sprite in sprites)
        {
            var key = sprite.TextureKey();
            if (!textures.TryGetValue(key, out var texture))
            {
                var file = files
                    .Find(f => f.Name == sprite.TextureFile)
                    .Instance;
                var field = manager.GetBaseField(
                    file,
                    file.file.GetAssetInfo(sprite.TexturePathId)
                );
                texture = new KspTexture
                {
                    File = sprite.TextureFile,
                    PathId = sprite.TexturePathId,
                    Name = field["m_Name"].AsString,
                    Width = field["m_Width"].AsInt,
                    Height = field["m_Height"].AsInt,
                };
                textures[key] = texture;
            }

            texture.Sprites.Add(sprite);
        }

        foreach (var texture in textures.Values)
            texture.Sprites.Sort(
                (a, b) => string.CompareOrdinal(a.Name, b.Name)
            );

        return textures;
    }

    /// <summary>The name of the file that a PPtr's file ID points at.</summary>
    static string FileName(KspFile file, int fileId)
    {
        if (fileId == 0)
            return file.Name;

        var external = file.Instance.file.Metadata.Externals[fileId - 1];
        return Path.GetFileName(external.PathName);
    }

    static List<ListEntry> ReadList(string path)
    {
        var entries = new List<ListEntry>();
        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#"))
                continue;

            var parts = line.Split(
                (char[])null,
                3,
                StringSplitOptions.RemoveEmptyEntries
            );
            entries.Add(
                new ListEntry
                {
                    File = parts[0],
                    PathId = long.Parse(parts[1]),
                    Name = parts[2],
                }
            );
        }

        return entries;
    }

    /// <summary>
    /// Checks that a list entry is a sprite with the right name. Returns an
    /// error message, or null if it is.
    /// </summary>
    static string Check(KspSprite sprite, ListEntry entry)
    {
        if (sprite == null)
            return "there is no sprite with this path ID";

        if (sprite.Name != entry.Name)
            return $"the sprite is called {sprite.Name}";

        return null;
    }

    /// <summary>
    /// Writes the stand-in for one KSP texture, and returns its sprites.
    /// </summary>
    static List<StandInSprite> Write(
        KspTexture texture,
        string importsFolder,
        HashSet<string> usedPaths
    )
    {
        var folder = Path.Combine(importsFolder, texture.File);
        WriteFolder(folder);

        // Unity names a single sprite after its texture's file. If another
        // stand-in already has that file name, the sprite has to be in a
        // sprite sheet instead, where its name is set in the .meta file.
        bool single = texture.IsSingleSprite();
        var baseName = texture.Name;
        if (single)
            baseName = texture.Sprites[0].Name;

        var pngPath = Path.Combine(folder, baseName + ".png");
        for (int n = 2; usedPaths.Contains(pngPath); n++)
        {
            pngPath = Path.Combine(folder, $"{baseName} {n}.png");
            single = false;
        }

        usedPaths.Add(pngPath);
        var metaPath = pngPath + ".meta";
        var existing = ExistingMeta.Read(metaPath);
        var ids = SpriteIds(texture, existing, single);
        File.WriteAllBytes(pngPath, MagentaPng(texture.Width, texture.Height));
        File.WriteAllText(metaPath, Meta(texture, existing, ids, single));
        Console.WriteLine(
            $"wrote {Path.GetFileName(pngPath)} ({texture.Width}x{texture.Height}, {texture.Sprites.Count} sprites)"
        );

        return texture
            .Sprites.Select(sprite => new StandInSprite
            {
                Guid = existing.Guid,
                FileId = ids[sprite.Name],
                TextureName = Path.GetFileNameWithoutExtension(pngPath),
                KspTextureName = texture.Name,
                Sprite = sprite,
            })
            .ToList();
    }

    /// <summary>
    /// The ID of each sprite in a stand-in. A sprite keeps its ID from the
    /// existing .meta file, because mod bundles refer to the sprite by it.
    /// </summary>
    static Dictionary<string, long> SpriteIds(
        KspTexture texture,
        ExistingMeta existing,
        bool single
    )
    {
        var ids = new Dictionary<string, long>();
        if (single)
        {
            ids[texture.Sprites[0].Name] = SingleSpriteId;
            return ids;
        }

        foreach (var sprite in texture.Sprites)
        {
            if (existing.InternalIds.TryGetValue(sprite.Name, out var id))
                ids[sprite.Name] = id;
        }

        long next = SingleSpriteId;
        foreach (var sprite in texture.Sprites)
        {
            if (ids.ContainsKey(sprite.Name))
                continue;

            while (ids.ContainsValue(next))
                next += 2;

            ids[sprite.Name] = next;
        }

        return ids;
    }

    /// <summary>Creates a folder, with a .meta file that has a fixed GUID.</summary>
    static void WriteFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        var metaPath = folder + ".meta";
        if (File.Exists(metaPath))
            return;

        File.WriteAllText(
            metaPath,
            $"""
            fileFormatVersion: 2
            guid: {Guid.NewGuid():N}
            folderAsset: yes
            DefaultImporter:
              externalObjects: {"{}"}
              userData:
              assetBundleName:
              assetBundleVariant:

            """
        );
    }

    static string Meta(
        KspTexture texture,
        ExistingMeta existing,
        Dictionary<string, long> ids,
        bool single
    )
    {
        var first = texture.Sprites[0];
        int maxSize = 2048;
        while (maxSize < Math.Max(texture.Width, texture.Height))
            maxSize *= 2;

        var meta = new StringBuilder();
        meta.Append(
            $"""
            fileFormatVersion: 2
            guid: {existing.Guid}
            TextureImporter:

            """
        );

        int spriteMode = 1;
        int alignment = 0;
        var sheetSprites = "[]";
        var spriteId = existing.SingleSpriteId;
        if (single)
            alignment = Alignment(first);

        if (!single)
        {
            spriteMode = 2;
            spriteId = "";
            sheetSprites = SheetSprites(texture, existing, ids, meta);
        }

        meta.Append(
            $$"""
              serializedVersion: 11
              mipmaps:
                mipMapMode: 0
                enableMipMap: 0
              isReadable: 0
              textureType: 8
              textureShape: 1
              spriteMode: {{spriteMode}}
              spriteExtrude: 1
              spriteMeshType: 0
              alignment: {{alignment}}
              spritePivot: {x: {{F(first.PivotX)}}, y: {{F(first.PivotY)}}}
              spritePixelsToUnits: {{F(first.PixelsPerUnit)}}
              spriteBorder: {x: {{F(first.Left)}}, y: {{F(
                first.Bottom
            )}}, z: {{F(first.Right)}}, w: {{F(first.Top)}}}
              spriteGenerateFallbackPhysicsShape: 0
              alphaUsage: 1
              alphaIsTransparency: 1
              wrapU: 1
              wrapV: 1
              wrapW: 1
              nPOTScale: 0
              textureFormat: 1
              maxTextureSize: {{maxSize}}
              textureCompression: 0
              platformSettings:
              - serializedVersion: 3
                buildTarget: DefaultTexturePlatform
                maxTextureSize: {{maxSize}}
                textureFormat: -1
                textureCompression: 0
                overridden: 0
              - serializedVersion: 3
                buildTarget: Standalone
                maxTextureSize: {{maxSize}}
                textureFormat: 4
                textureCompression: 0
                overridden: 1
              spriteSheet:
                serializedVersion: 2
                sprites: {{sheetSprites}}
                outline: []
                physicsShape: []
                bones: []
                spriteID: {{spriteId}}
                vertices: []
                indices:
                edges: []
                weights: []
              spritePackingTag:
              userData:
              assetBundleName: uikit-imports.unity3d
              assetBundleVariant:

            """
        );
        return meta.ToString();
    }

    /// <summary>
    /// Writes the sprites of a sprite sheet, and adds the table of sprite IDs
    /// that Unity keeps at the top of the importer's settings to
    /// <paramref name="meta"/>.
    /// </summary>
    static string SheetSprites(
        KspTexture texture,
        ExistingMeta existing,
        Dictionary<string, long> ids,
        StringBuilder meta
    )
    {
        meta.Append("  internalIDToNameTable:\n");
        foreach (var sprite in texture.Sprites)
        {
            meta.Append(
                $"""
                  - first:
                      213: {ids[sprite.Name]}
                    second: {sprite.Name}

                """
            );
        }

        meta.Append("  externalObjects: {}\n");

        var sprites = new StringBuilder();
        foreach (var sprite in texture.Sprites)
        {
            if (!existing.SpriteIds.TryGetValue(sprite.Name, out var spriteId))
                spriteId = Guid.NewGuid().ToString("N");

            sprites.Append(
                $$"""

                    - serializedVersion: 2
                      name: {{sprite.Name}}
                      rect:
                        serializedVersion: 2
                        x: {{F(sprite.X)}}
                        y: {{F(sprite.Y)}}
                        width: {{F(sprite.Width)}}
                        height: {{F(sprite.Height)}}
                      alignment: {{Alignment(sprite)}}
                      pivot: {x: {{F(sprite.PivotX)}}, y: {{F(sprite.PivotY)}}}
                      border: {x: {{F(sprite.Left)}}, y: {{F(
                    sprite.Bottom
                )}}, z: {{F(sprite.Right)}}, w: {{F(sprite.Top)}}}
                      outline: []
                      physicsShape: []
                      tessellationDetail: 0
                      bones: []
                      spriteID: {{spriteId}}
                      internalID: {{ids[sprite.Name]}}
                      vertices: []
                      indices:
                      edges: []
                      weights: []
                """
            );
        }

        return sprites.ToString();
    }

    /// <summary>
    /// Unity's sprite alignment: 0 is the centre and 9 is a custom pivot.
    /// </summary>
    static int Alignment(KspSprite sprite)
    {
        if (sprite.PivotX == 0.5f && sprite.PivotY == 0.5f)
            return 0;

        return 9;
    }

    /// <summary>
    /// Writes SpriteList.cs. The mod and the editor both compile it, so it
    /// has to build with Unity 2019.4's C# 7.3. StandInSprite.cs next to it
    /// has the type of each entry.
    /// </summary>
    static string SpriteListSource(List<StandInSprite> standIns)
    {
        var source = new StringBuilder();
        source.Append(
            """
            // <auto-generated>
            // tools/StandIns writes this file from tools/StandIns/sprites.txt.
            // Don't edit it by hand.
            // </auto-generated>

            namespace UIKit
            {
                internal static class SpriteList
                {
                    /// <summary>Every stand-in sprite in the package.</summary>
                    // csharpier-ignore
                    public static readonly StandInSprite[] Sprites = new StandInSprite[]
                    {

            """
        );

        foreach (var standIn in standIns)
        {
            var s = standIn.Sprite;
            source.Append(
                $"            new StandInSprite({Literal(standIn.Guid)}, {standIn.FileId}, "
                    + $"{Literal(standIn.TextureName)}, {Literal(standIn.KspTextureName)}, "
                    + $"{Literal(s.File)}, {Literal(s.Name)}, "
                    + $"{(int)s.Width}, {(int)s.Height}, "
                    + $"{Float(s.Left)}, {Float(s.Bottom)}, {Float(s.Right)}, {Float(s.Top)}, "
                    + $"{Float(s.PivotX)}, {Float(s.PivotY)}, {Float(s.PixelsPerUnit)}),\n"
            );
        }

        source.Append(
            """
                    };
                }
            }

            """
        );
        return source.ToString();
    }

    static string Literal(string value) =>
        "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    static string Float(float value) => F(value) + "f";

    /// <summary>Formats a float so that Unity reads back the same value.</summary>
    static string F(float value) =>
        value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Encodes a plain magenta RGBA image as a PNG.</summary>
    static byte[] MagentaPng(int width, int height)
    {
        // Each row starts with a filter byte of 0, which means no filter.
        var pixels = new byte[(width * 4 + 1) * height];
        for (int y = 0; y < height; y++)
        {
            int row = y * (width * 4 + 1);
            for (int x = 0; x < width; x++)
            {
                int i = row + 1 + x * 4;
                pixels[i] = 255;
                pixels[i + 1] = 0;
                pixels[i + 2] = 255;
                pixels[i + 3] = 255;
            }
        }

        var header = new byte[13];
        WriteBigEndian(header, 0, (uint)width);
        WriteBigEndian(header, 4, (uint)height);
        header[8] = 8; // bits per channel
        header[9] = 6; // RGBA

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], 0, 8);
        WriteChunk(png, "IHDR", header);
        WriteChunk(png, "IDAT", Zlib(pixels));
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    static byte[] Zlib(byte[] data)
    {
        using var output = new MemoryStream();
        output.WriteByte(0x78);
        output.WriteByte(0xDA);
        using (
            var deflate = new DeflateStream(
                output,
                CompressionLevel.Optimal,
                true
            )
        )
            deflate.Write(data, 0, data.Length);

        uint a = 1;
        uint b = 0;
        foreach (var value in data)
        {
            a = (a + value) % 65521;
            b = (b + a) % 65521;
        }

        var adler = new byte[4];
        WriteBigEndian(adler, 0, (b << 16) | a);
        output.Write(adler, 0, 4);
        return output.ToArray();
    }

    static void WriteChunk(Stream png, string type, byte[] data)
    {
        var length = new byte[4];
        WriteBigEndian(length, 0, (uint)data.Length);
        png.Write(length, 0, 4);

        var body = new byte[4 + data.Length];
        for (int i = 0; i < 4; i++)
            body[i] = (byte)type[i];

        Array.Copy(data, 0, body, 4, data.Length);
        png.Write(body, 0, body.Length);

        var crc = new byte[4];
        WriteBigEndian(crc, 0, Crc32(body));
        png.Write(crc, 0, 4);
    }

    static uint Crc32(byte[] data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (var value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                uint mask = (uint)-(int)(crc & 1);
                crc = (crc >> 1) ^ (0xEDB88320 & mask);
            }
        }

        return ~crc;
    }

    static void WriteBigEndian(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    struct ListEntry
    {
        public string File;
        public long PathId;
        public string Name;

        public override readonly string ToString() =>
            $"{Name} ({File} {PathId})";
    }

    sealed class KspSprite
    {
        public string File;
        public long PathId;
        public string Name;
        public float X;
        public float Y;
        public float Width;
        public float Height;
        public float Left;
        public float Bottom;
        public float Right;
        public float Top;
        public float PivotX;
        public float PivotY;
        public float PixelsPerUnit;
        public string TextureFile;
        public long TexturePathId;

        /// <summary>Identifies the texture of this sprite.</summary>
        public (string, long) TextureKey() => (TextureFile, TexturePathId);
    }

    /// <summary>A sprite in a stand-in texture that this tool wrote.</summary>
    sealed class StandInSprite
    {
        public string Guid;
        public long FileId;

        /// <summary>The stand-in PNG's file name without the extension.</summary>
        public string TextureName;

        /// <summary>The name of KSP's texture.</summary>
        public string KspTextureName;
        public KspSprite Sprite;
    }

    /// <summary>One of KSP's player data files.</summary>
    sealed class KspFile
    {
        /// <summary>The file's name, such as sharedassets0.assets.</summary>
        public string Name;
        public AssetsFileInstance Instance;
    }

    sealed class KspTexture
    {
        public string File;
        public long PathId;
        public string Name;
        public int Width;
        public int Height;
        public List<KspSprite> Sprites = [];

        /// <summary>Whether this is one sprite that covers the whole texture.</summary>
        public bool IsSingleSprite()
        {
            if (Sprites.Count != 1)
                return false;

            var sprite = Sprites[0];
            return sprite.X == 0
                && sprite.Y == 0
                && sprite.Width == Width
                && sprite.Height == Height;
        }

        /// <summary>
        /// Everything that a stand-in for this texture contains. KSP has some
        /// textures more than once, and those copies need only one stand-in.
        /// </summary>
        public string Signature()
        {
            var signature = new StringBuilder($"{Name} {Width}x{Height}");
            foreach (var s in Sprites)
            {
                signature.Append(
                    $"|{s.Name} {F(s.X)} {F(s.Y)} {F(s.Width)} {F(s.Height)} "
                        + $"{F(s.Left)} {F(s.Bottom)} {F(s.Right)} {F(s.Top)} "
                        + $"{F(s.PivotX)} {F(s.PivotY)} {F(s.PixelsPerUnit)}"
                );
            }

            return signature.ToString();
        }

        public override string ToString() => $"{Name} ({File} {PathId})";
    }

    /// <summary>The IDs in a stand-in's .meta file, if it already has one.</summary>
    sealed class ExistingMeta
    {
        public string Guid = System.Guid.NewGuid().ToString("N");
        public string SingleSpriteId = System.Guid.NewGuid().ToString("N");
        public Dictionary<string, long> InternalIds = [];
        public Dictionary<string, string> SpriteIds = [];

        public static ExistingMeta Read(string metaPath)
        {
            var result = new ExistingMeta();
            if (!File.Exists(metaPath))
                return result;

            var text = File.ReadAllText(metaPath);
            result.Guid = Regex
                .Match(text, @"^guid: (\w+)", RegexOptions.Multiline)
                .Groups[1]
                .Value;

            var single = Regex.Match(
                text,
                @"^    spriteID: (\w+)",
                RegexOptions.Multiline
            );
            if (single.Success)
                result.SingleSpriteId = single.Groups[1].Value;

            var sprites = Regex.Matches(
                text,
                @"^      name: (.*)\n(?:.*\n)*?      spriteID: (\w*)\n      internalID: (-?\d+)",
                RegexOptions.Multiline
            );
            foreach (Match sprite in sprites)
            {
                var name = sprite.Groups[1].Value;
                result.SpriteIds[name] = sprite.Groups[2].Value;
                result.InternalIds[name] = long.Parse(sprite.Groups[3].Value);
            }

            return result;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace UIKit.Tools;

// StandIns <KSP data folder> <classdata.tpk> <sprite list> <Sprites folder>
//
// Writes a stand-in sprite for each KSP sprite in the sprite list. Each
// stand-in is a plain magenta PNG with the same size as the KSP sprite. Its
// .meta file has the same border, pivot and pixels per unit, which is how the
// loader tells KSP's copies of a sprite apart. If a stand-in's .meta file
// already exists, it keeps its GUID, because mod bundles refer to the sprite
// by that GUID. The textures are RGBA32, because UIKit > Import KSP Textures
// puts KSP's pixels into them, and Unity would otherwise choose a format
// without alpha for a PNG that has no transparent pixels. Run it against KSP 1.12.5, since the list uses its path IDs.
static class Program
{
    const string KspFileName = "sharedassets0.assets";

    static int Main(string[] args)
    {
        var dataFolder = args[0];
        var tpk = args[1];
        var listPath = args[2];
        var spritesFolder = args[3];

        var manager = new AssetsManager();
        manager.LoadClassPackage(tpk);
        var ksp = manager.LoadAssetsFile(
            Path.Combine(dataFolder, KspFileName),
            false
        );
        manager.LoadClassDatabaseFromPackage(ksp.file.Metadata.UnityVersion);

        int errors = 0;
        foreach (var entry in ReadList(listPath))
        {
            var error = Write(manager, ksp, entry, spritesFolder);
            if (error == null)
                continue;

            Console.WriteLine($"{entry.Name} ({entry.PathId}): {error}");
            errors++;
        }

        manager.UnloadAll(true);
        return errors;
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
                2,
                StringSplitOptions.RemoveEmptyEntries
            );
            entries.Add(
                new ListEntry { PathId = long.Parse(parts[0]), Name = parts[1] }
            );
        }

        return entries;
    }

    /// <summary>
    /// Writes the stand-in for one KSP sprite. Returns an error message, or
    /// null if it worked.
    /// </summary>
    static string Write(
        AssetsManager manager,
        AssetsFileInstance ksp,
        ListEntry entry,
        string spritesFolder
    )
    {
        var info = ksp.file.GetAssetInfo(entry.PathId);
        if (info == null || info.TypeId != (int)AssetClassID.Sprite)
            return "there is no sprite with this path ID";

        var sprite = manager.GetBaseField(ksp, info);
        if (sprite["m_Name"].AsString != entry.Name)
            return $"the sprite is called {sprite["m_Name"].AsString}";

        var textureRef = sprite["m_RD"]["texture"];
        if (textureRef["m_FileID"].AsInt != 0)
            return "the sprite's texture is in another file";

        var texture = manager.GetBaseField(
            ksp,
            ksp.file.GetAssetInfo(textureRef["m_PathID"].AsLong)
        );
        int width = texture["m_Width"].AsInt;
        int height = texture["m_Height"].AsInt;
        var rect = sprite["m_Rect"];
        if (
            rect["x"].AsFloat != 0
            || rect["y"].AsFloat != 0
            || rect["width"].AsFloat != width
            || rect["height"].AsFloat != height
        )
            return "the sprite doesn't cover its whole texture";

        var pngPath = Path.Combine(spritesFolder, entry.Name + ".png");
        File.WriteAllBytes(pngPath, MagentaPng(width, height));
        File.WriteAllText(pngPath + ".meta", Meta(pngPath + ".meta", sprite));
        Console.WriteLine($"wrote {entry.Name} ({width}x{height})");
        return null;
    }

    static string Meta(string metaPath, AssetTypeValueField sprite)
    {
        var guid = Guid.NewGuid().ToString("N");
        var spriteId = Guid.NewGuid().ToString("N");
        if (File.Exists(metaPath))
        {
            var existing = File.ReadAllText(metaPath);
            guid = Regex
                .Match(existing, @"^guid: (\w+)", RegexOptions.Multiline)
                .Groups[1]
                .Value;
            spriteId = Regex
                .Match(existing, @"spriteID: (\w+)")
                .Groups[1]
                .Value;
        }

        var border = sprite["m_Border"];
        var pivot = sprite["m_Pivot"];
        float pivotX = pivot["x"].AsFloat;
        float pivotY = pivot["y"].AsFloat;

        // 0 is the centre and 9 is a custom pivot.
        int alignment = 9;
        if (pivotX == 0.5f && pivotY == 0.5f)
            alignment = 0;

        return $$"""
            fileFormatVersion: 2
            guid: {{guid}}
            TextureImporter:
              serializedVersion: 11
              mipmaps:
                mipMapMode: 0
                enableMipMap: 0
              isReadable: 0
              textureType: 8
              textureShape: 1
              spriteMode: 1
              spriteExtrude: 1
              spriteMeshType: 0
              alignment: {{alignment}}
              spritePivot: {x: {{F(pivotX)}}, y: {{F(pivotY)}}}
              spritePixelsToUnits: {{F(sprite["m_PixelsToUnits"].AsFloat)}}
              spriteBorder: {x: {{F(border["x"].AsFloat)}}, y: {{F(
                border["y"].AsFloat
            )}}, z: {{F(border["z"].AsFloat)}}, w: {{F(border["w"].AsFloat)}}}
              spriteGenerateFallbackPhysicsShape: 0
              alphaUsage: 1
              alphaIsTransparency: 1
              wrapU: 1
              wrapV: 1
              wrapW: 1
              nPOTScale: 0
              textureFormat: 1
              maxTextureSize: 2048
              textureCompression: 0
              platformSettings:
              - serializedVersion: 3
                buildTarget: DefaultTexturePlatform
                maxTextureSize: 2048
                textureFormat: -1
                textureCompression: 0
                overridden: 0
              - serializedVersion: 3
                buildTarget: Standalone
                maxTextureSize: 2048
                textureFormat: 4
                textureCompression: 0
                overridden: 1
              spriteSheet:
                serializedVersion: 2
                sprites: []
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
              assetBundleName: ksp_ui
              assetBundleVariant:

            """;
    }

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
        public long PathId;
        public string Name;
    }
}

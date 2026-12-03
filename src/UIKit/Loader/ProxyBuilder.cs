using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace UIKit.Loader;

/// <summary>
/// The result of <see cref="ProxyBuilder.Build"/>.
/// </summary>
internal sealed class ProxyResult
{
    /// <summary>The proxy bundle, ready for <c>AssetBundle.LoadFromMemory</c>.</summary>
    public byte[] Bundle;

    /// <summary>Stand-in sprites that now use KSP's texture.</summary>
    public List<string> Redirected = [];

    /// <summary>
    /// Stand-in sprites that KSP has no match for. They keep the stand-in
    /// texture.
    /// </summary>
    public List<string> Missing = [];
}

/// <summary>
/// Turns the stand-in ksp_ui bundle into a proxy whose sprites use KSP's own
/// textures.
/// </summary>
/// <remarks>
/// Mod bundles refer to the stand-in sprites by the bundle's internal name and
/// the sprites' path IDs, so the proxy keeps every Sprite object. Only each
/// sprite's texture reference changes: it points into KSP's player data, and
/// the stand-in texture is removed. KSP's sprites are found by name and size,
/// so the same stand-in bundle works with every KSP version and platform.
/// </remarks>
internal static class ProxyBuilder
{
    /// <summary>
    /// The player data file that holds KSP's UI sprites. It belongs to the
    /// loading scene, so the game loads it at startup.
    /// </summary>
    public const string KspFileName = "sharedassets0.assets";

    /// <summary>Builds the proxy bundle.</summary>
    /// <param name="standInPath">The editor-built ksp_ui bundle.</param>
    /// <param name="kspFilePath">The path to KSP's <see cref="KspFileName"/>.</param>
    public static ProxyResult Build(string standInPath, string kspFilePath)
    {
        var manager = new AssetsManager();
        try
        {
            return BuildProxy(manager, standInPath, kspFilePath);
        }
        finally
        {
            manager.UnloadAll(true);
        }
    }

    static ProxyResult BuildProxy(
        AssetsManager manager,
        string standInPath,
        string kspFilePath
    )
    {
        var bundle = manager.LoadBundleFile(standInPath, true);
        var standIn = manager.LoadAssetsFileFromBundle(bundle, 0, false);
        var ksp = manager.LoadAssetsFile(kspFilePath, false);

        var sprites = ReadStandInSprites(manager, standIn);
        var wanted = new HashSet<string>(sprites.Select(sprite => sprite.Name));
        var kspTextures = FindKspTextures(SpriteTemplate(standIn), ksp, wanted);

        var externals = standIn.file.Metadata.Externals;
        externals.Add(
            new AssetsFileExternal
            {
                VirtualAssetPathName = "",
                PathName = KspFileName,
                OriginalPathName = KspFileName,
                Type = AssetsFileExternalType.Normal,
                Guid = default,
            }
        );
        int kspFileId = externals.Count;

        var result = new ProxyResult();

        // Stand-in texture path ID -> KSP texture path ID.
        var redirect = new Dictionary<long, long>();
        foreach (var sprite in sprites)
        {
            var key = new SpriteKey(sprite.Name, sprite.Width, sprite.Height);
            if (!kspTextures.TryGetValue(key, out var match))
            {
                result.Missing.Add(key.ToString());
                continue;
            }

            redirect[sprite.TexturePathId] = match.TexturePathId;
            result.Redirected.Add(key.ToString());
        }

        int texturesLeft = 0;
        foreach (var info in standIn.file.AssetInfos)
        {
            if (redirect.ContainsKey(info.PathId))
            {
                info.SetRemoved();
                continue;
            }

            if (info.TypeId == (int)AssetClassID.Texture2D)
                texturesLeft++;

            var field = manager.GetBaseField(standIn, info);
            if (RedirectPPtrs(field, redirect, kspFileId))
                info.SetNewData(field);
        }

        var dirs = bundle.file.BlockAndDirInfo.DirectoryInfos;
        dirs[0].SetNewData(standIn.file);

        // The .resS entry only holds texture pixels, so it can go once every
        // stand-in texture has been replaced.
        if (texturesLeft == 0)
        {
            foreach (var dir in dirs.Where(IsResourceFile))
                dir.SetRemoved();
        }

        using var stream = new MemoryStream();
        using (var writer = new AssetsFileWriter(stream))
            bundle.file.Write(writer);

        result.Bundle = stream.ToArray();
        return result;
    }

    static bool IsResourceFile(AssetBundleDirectoryInfo dir) =>
        dir.Name.EndsWith(".resS", StringComparison.OrdinalIgnoreCase);

    static List<StandInSprite> ReadStandInSprites(
        AssetsManager manager,
        AssetsFileInstance standIn
    )
    {
        var sprites = new List<StandInSprite>();
        foreach (var info in standIn.file.GetAssetsOfType(AssetClassID.Sprite))
        {
            var sprite = manager.GetBaseField(standIn, info);
            var rect = sprite["m_Rect"];
            var texture = sprite["m_RD"]["texture"];
            sprites.Add(
                new StandInSprite
                {
                    Name = sprite["m_Name"].AsString,
                    Width = (int)rect["width"].AsFloat,
                    Height = (int)rect["height"].AsFloat,
                    TexturePathId = texture["m_PathID"].AsLong,
                }
            );
        }

        return sprites;
    }

    /// <summary>
    /// The Sprite layout from the stand-in bundle's type tree.
    /// </summary>
    /// <remarks>
    /// KSP's player data has no type trees, so its sprites are read with the
    /// layout that Unity 2019.4 wrote into the stand-in bundle. Unity 2019.2,
    /// which older KSP versions use, has the same Sprite layout.
    /// tools/ProxyCheck compares the two on a real install.
    /// </remarks>
    static AssetTypeTemplateField SpriteTemplate(AssetsFileInstance standIn)
    {
        var type = standIn.file.Metadata.FindTypeTreeTypeByID(
            (int)AssetClassID.Sprite
        );
        var template = new AssetTypeTemplateField();
        template.FromTypeTree(type);
        return template;
    }

    /// <summary>
    /// Finds the texture of each KSP sprite whose name is in
    /// <paramref name="wanted"/>.
    /// </summary>
    /// <remarks>
    /// KSP has some sprites more than once with the same name and size. The
    /// one with the lowest path ID wins, so the choice is the same every time.
    /// </remarks>
    static Dictionary<SpriteKey, KspSprite> FindKspTextures(
        AssetTypeTemplateField spriteTemplate,
        AssetsFileInstance ksp,
        HashSet<string> wanted
    )
    {
        var result = new Dictionary<SpriteKey, KspSprite>();
        foreach (var info in ksp.file.GetAssetsOfType(AssetClassID.Sprite))
        {
            // Reading only the name first skips the mesh data of the thousands
            // of sprites that we don't need.
            if (!wanted.Contains(ReadName(ksp, info)))
                continue;

            var sprite = spriteTemplate.MakeValue(
                ksp.file.Reader,
                info.GetAbsoluteByteOffset(ksp.file),
                null
            );
            var texture = sprite["m_RD"]["texture"];
            if (texture["m_FileID"].AsInt != 0)
                continue;

            var rect = sprite["m_Rect"];
            var key = new SpriteKey(
                sprite["m_Name"].AsString,
                (int)rect["width"].AsFloat,
                (int)rect["height"].AsFloat
            );
            if (
                result.TryGetValue(key, out var existing)
                && existing.SpritePathId < info.PathId
            )
                continue;

            result[key] = new KspSprite
            {
                SpritePathId = info.PathId,
                TexturePathId = texture["m_PathID"].AsLong,
            };
        }

        return result;
    }

    /// <summary>
    /// Reads an object's <c>m_Name</c>, which is the first field of every
    /// named object.
    /// </summary>
    static string ReadName(AssetsFileInstance inst, AssetFileInfo info)
    {
        var reader = inst.file.Reader;
        reader.Position = info.GetAbsoluteByteOffset(inst.file);
        return reader.ReadCountStringInt32();
    }

    /// <summary>
    /// Points every reference to a redirected stand-in texture at KSP's
    /// texture instead. Returns whether anything changed.
    /// </summary>
    static bool RedirectPPtrs(
        AssetTypeValueField field,
        Dictionary<long, long> redirect,
        int kspFileId
    )
    {
        if (field.Children == null)
            return false;

        var fileId = field["m_FileID"];
        var pathId = field["m_PathID"];
        if (!fileId.IsDummy && !pathId.IsDummy)
        {
            if (fileId.AsInt != 0)
                return false;

            if (!redirect.TryGetValue(pathId.AsLong, out var target))
                return false;

            fileId.AsInt = kspFileId;
            pathId.AsLong = target;
            return true;
        }

        bool changed = false;
        foreach (var child in field.Children)
            changed |= RedirectPPtrs(child, redirect, kspFileId);

        return changed;
    }

    readonly struct SpriteKey(string name, int width, int height)
        : IEquatable<SpriteKey>
    {
        readonly string name = name;
        readonly int width = width;
        readonly int height = height;

        public bool Equals(SpriteKey other) =>
            name == other.name
            && width == other.width
            && height == other.height;

        public override bool Equals(object obj) =>
            obj is SpriteKey other && Equals(other);

        public override int GetHashCode() =>
            (name.GetHashCode() * 397 ^ width) * 397 ^ height;

        public override string ToString() => $"{name} ({width}x{height})";
    }

    struct StandInSprite
    {
        public string Name;
        public int Width;
        public int Height;
        public long TexturePathId;
    }

    struct KspSprite
    {
        public long SpritePathId;
        public long TexturePathId;
    }
}

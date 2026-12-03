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

    /// <summary>
    /// Stand-in sprites that now use KSP's texture, with the path ID of the
    /// KSP sprite that each one matched.
    /// </summary>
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
        var kspSprites = FindKspSprites(SpriteTemplate(standIn), ksp, wanted);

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
            if (!kspSprites.TryGetValue(key, out var candidates))
            {
                result.Missing.Add(key.ToString());
                continue;
            }

            var match = Choose(candidates, sprite.Settings);
            redirect[sprite.TexturePathId] = match.TexturePathId;
            result.Redirected.Add($"{key}: KSP sprite {match.SpritePathId}");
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
                    Settings = SpriteSettings.Read(sprite),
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
    /// Finds the KSP sprites whose name is in <paramref name="wanted"/>,
    /// grouped by name and size.
    /// </summary>
    static Dictionary<SpriteKey, List<KspSprite>> FindKspSprites(
        AssetTypeTemplateField spriteTemplate,
        AssetsFileInstance ksp,
        HashSet<string> wanted
    )
    {
        var result = new Dictionary<SpriteKey, List<KspSprite>>();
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
            if (!result.TryGetValue(key, out var candidates))
            {
                candidates = [];
                result[key] = candidates;
            }

            candidates.Add(
                new KspSprite
                {
                    SpritePathId = info.PathId,
                    TexturePathId = texture["m_PathID"].AsLong,
                    Settings = SpriteSettings.Read(sprite),
                }
            );
        }

        return result;
    }

    /// <summary>
    /// Chooses the KSP sprite for a stand-in from the KSP sprites with its
    /// name and size.
    /// </summary>
    /// <remarks>
    /// KSP has some sprites more than once with the same name and size, and a
    /// few of those copies have different art. The copies differ in their
    /// border, pivot or pixels per unit, and each stand-in has the same ones as
    /// the copy it stands in for. If no copy matches, or several do, the one
    /// with the lowest path ID wins, so the choice is the same every time.
    /// </remarks>
    static KspSprite Choose(List<KspSprite> candidates, SpriteSettings settings)
    {
        var matching = candidates.Where(c => c.Settings.Matches(settings));
        if (!matching.Any())
            matching = candidates;

        return matching.OrderBy(c => c.SpritePathId).First();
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

    /// <summary>
    /// The settings that tell KSP's copies of a sprite apart.
    /// </summary>
    readonly struct SpriteSettings
    {
        const float Tolerance = 0.001f;

        readonly float left;
        readonly float bottom;
        readonly float right;
        readonly float top;
        readonly float pivotX;
        readonly float pivotY;
        readonly float pixelsPerUnit;

        SpriteSettings(AssetTypeValueField sprite)
        {
            var border = sprite["m_Border"];
            var pivot = sprite["m_Pivot"];
            left = border["x"].AsFloat;
            bottom = border["y"].AsFloat;
            right = border["z"].AsFloat;
            top = border["w"].AsFloat;
            pivotX = pivot["x"].AsFloat;
            pivotY = pivot["y"].AsFloat;
            pixelsPerUnit = sprite["m_PixelsToUnits"].AsFloat;
        }

        public static SpriteSettings Read(AssetTypeValueField sprite) =>
            new(sprite);

        public bool Matches(SpriteSettings other) =>
            Near(left, other.left)
            && Near(bottom, other.bottom)
            && Near(right, other.right)
            && Near(top, other.top)
            && Near(pivotX, other.pivotX)
            && Near(pivotY, other.pivotY)
            && Near(pixelsPerUnit, other.pixelsPerUnit);

        static bool Near(float a, float b) => Math.Abs(a - b) <= Tolerance;
    }

    struct StandInSprite
    {
        public string Name;
        public int Width;
        public int Height;
        public long TexturePathId;
        public SpriteSettings Settings;
    }

    struct KspSprite
    {
        public long SpritePathId;
        public long TexturePathId;
        public SpriteSettings Settings;
    }
}

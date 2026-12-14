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
    /// Stand-in sprites and fonts that keep the stand-in art, because KSP has
    /// no texture or font for them.
    /// </summary>
    public List<string> Missing = [];
}

/// <summary>
/// Turns the stand-in imports bundle into a proxy whose sprites use KSP's own
/// textures.
/// </summary>
/// <remarks>
/// Mod bundles refer to the stand-in sprites by the bundle's internal name and
/// the sprites' path IDs, so the proxy keeps every Sprite object. Only the
/// texture references change. Each stand-in texture that KSP has a texture for
/// is removed, and references to it point at KSP's texture in the player data
/// instead. The others become one 1x1 magenta texture.
/// <see cref="SpriteImporter"/> finds KSP's textures, so the same stand-in
/// bundle works with every KSP version that has a layout template.
/// </remarks>
internal static partial class ProxyBuilder
{
    /// <summary>Builds the proxy bundle.</summary>
    /// <param name="standInPath">The editor-built imports bundle.</param>
    /// <param name="kspdir">
    /// The KSP install, its data folder, or <c>Application.dataPath</c>.
    /// </param>
    public static ProxyResult Build(string standInPath, string kspdir)
    {
        var kspSprites = FindKspSprites(kspdir);
        var resdir = SpriteImporter.FindResourceDir(kspdir);
        var manager = new AssetsManager();
        try
        {
            return BuildProxy(manager, standInPath, resdir, kspSprites);
        }
        finally
        {
            manager.UnloadAll(true);
        }
    }

    /// <summary>
    /// KSP's sprite for each stand-in sprite that KSP has, by the stand-in's
    /// name and size.
    /// </summary>
    static Dictionary<SpriteKey, List<SpriteInfo>> FindKspSprites(string kspdir)
    {
        var matches = SpriteImporter.LoadSprites(kspdir, sprite => sprite);

        var result = new Dictionary<SpriteKey, List<SpriteInfo>>();
        foreach (var match in matches)
        {
            var key = match.StandIn.Query.Key;
            if (!result.TryGetValue(key, out var list))
            {
                list = [];
                result[key] = list;
            }

            list.Add(match);
        }

        return result;
    }

    static ProxyResult BuildProxy(
        AssetsManager manager,
        string standInPath,
        string resdir,
        Dictionary<SpriteKey, List<SpriteInfo>> kspSprites
    )
    {
        var bundle = manager.LoadBundleFile(standInPath, true);
        var standIn = manager.LoadAssetsFileFromBundle(bundle, 0, false);
        var sprites = ReadStandInSprites(manager, standIn);
        var externals = new ExternalFiles(standIn.file.Metadata.Externals);

        // Stand-in texture path ID -> KSP texture. The first sprite on a
        // stand-in texture decides, as in the editor's texture import.
        var redirect = new Dictionary<long, PPtr>();
        var rejected = new HashSet<long>();
        foreach (var sprite in sprites)
        {
            var texture = sprite.TexturePathId;
            if (redirect.ContainsKey(texture) || rejected.Contains(texture))
                continue;

            var found = FindMatch(kspSprites, sprite);
            if (found == null)
                continue;

            var match = found.Value;
            if (
                match.Width != sprite.TextureWidth
                || match.Height != sprite.TextureHeight
            )
            {
                rejected.Add(texture);
                continue;
            }

            redirect[texture] = new PPtr(
                externals.FileId(match.Id.TextureBundle),
                match.Id.TexturePathId
            );
        }

        var result = new ProxyResult();
        foreach (var sprite in sprites)
        {
            if (!redirect.ContainsKey(sprite.TexturePathId))
                result.Missing.Add($"sprite {sprite.Query.Key}");
        }

        var fonts = RedirectFonts(
            manager,
            standIn,
            resdir,
            externals,
            redirect,
            result
        );

        // The stand-in textures are plain magenta, so the ones that KSP has no
        // texture for can all share one 1x1 magenta texture. The sprites look
        // the same, and the proxy doesn't need the stand-in pixels at all.
        long magenta = 0;
        foreach (
            var info in standIn.file.GetAssetsOfType(AssetClassID.Texture2D)
        )
        {
            if (
                redirect.ContainsKey(info.PathId)
                || fonts.KeptAtlases.Contains(info.PathId)
            )
                continue;

            if (magenta == 0)
            {
                magenta = info.PathId;
                continue;
            }

            redirect[info.PathId] = new PPtr(0, magenta);
        }

        foreach (var info in standIn.file.AssetInfos)
        {
            if (redirect.ContainsKey(info.PathId))
            {
                info.SetRemoved();
                continue;
            }

            if (fonts.Replaced.TryGetValue(info.PathId, out var replacement))
            {
                info.SetNewData(replacement);
                continue;
            }

            var field = manager.GetBaseField(standIn, info);
            if (info.PathId == magenta)
            {
                MakeMagentaPixel(field);
                info.SetNewData(field);
                continue;
            }

            if (RedirectPPtrs(field, redirect))
                info.SetNewData(field);
        }

        // The .resS entry only holds the stand-in textures' pixels. The atlases
        // of the stand-in fonts that KSP has no font for still need theirs.
        var dirs = bundle.file.BlockAndDirInfo.DirectoryInfos;
        dirs[0].SetNewData(standIn.file);
        if (fonts.KeptAtlases.Count == 0)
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

    /// <summary>
    /// KSP's sprite for a sprite in the stand-in bundle, or null if KSP has
    /// none. The entry in <see cref="SpriteList"/> has to have the same
    /// texture name, sprite name, size, border, pivot and pixels per unit.
    /// </summary>
    static SpriteInfo? FindMatch(
        Dictionary<SpriteKey, List<SpriteInfo>> kspSprites,
        BundleSprite sprite
    )
    {
        if (!kspSprites.TryGetValue(sprite.Query.Key, out var candidates))
            return null;

        foreach (var candidate in candidates)
        {
            if (candidate.StandIn.TextureName != sprite.TextureName)
                continue;

            if (candidate.StandIn.Query.Matches(sprite.Query))
                return candidate;
        }

        return null;
    }

    /// <summary>
    /// Turns a stand-in texture into a 1x1 magenta RGBA32 texture, with its
    /// pixel in the texture itself rather than in the .resS entry.
    /// </summary>
    static void MakeMagentaPixel(AssetTypeValueField texture)
    {
        const int RGBA32 = 4;

        texture["m_Width"].AsInt = 1;
        texture["m_Height"].AsInt = 1;
        texture["m_CompleteImageSize"].AsInt = 4;
        texture["m_TextureFormat"].AsInt = RGBA32;
        texture["m_MipCount"].AsInt = 1;
        texture["m_StreamingMipmaps"].AsBool = false;
        texture["image data"].AsByteArray = [255, 0, 255, 255];

        var stream = texture["m_StreamData"];
        stream["offset"].AsULong = 0;
        stream["size"].AsUInt = 0;
        stream["path"].AsString = "";
    }

    static bool IsResourceFile(AssetBundleDirectoryInfo dir) =>
        dir.Name.EndsWith(".resS", StringComparison.OrdinalIgnoreCase);

    static List<BundleSprite> ReadStandInSprites(
        AssetsManager manager,
        AssetsFileInstance standIn
    )
    {
        var textures = new Dictionary<long, AssetTypeValueField>();
        foreach (
            var info in standIn.file.GetAssetsOfType(AssetClassID.Texture2D)
        )
            textures[info.PathId] = manager.GetBaseField(standIn, info);

        var sprites = new List<BundleSprite>();
        foreach (var info in standIn.file.GetAssetsOfType(AssetClassID.Sprite))
        {
            var sprite = manager.GetBaseField(standIn, info);
            var texturePathId = sprite["m_RD"]["texture"]["m_PathID"].AsLong;
            if (!textures.TryGetValue(texturePathId, out var texture))
                continue;

            sprites.Add(
                new BundleSprite
                {
                    Query = SpriteQuery.Read(null, sprite),
                    TextureName = texture["m_Name"].AsString,
                    TexturePathId = texturePathId,
                    TextureWidth = texture["m_Width"].AsInt,
                    TextureHeight = texture["m_Height"].AsInt,
                }
            );
        }

        return sprites;
    }

    /// <summary>
    /// Points every reference to a redirected stand-in texture at KSP's
    /// texture instead. Returns whether anything changed.
    /// </summary>
    static bool RedirectPPtrs(
        AssetTypeValueField field,
        Dictionary<long, PPtr> redirect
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

            fileId.AsInt = target.FileId;
            pathId.AsLong = target.PathId;
            return true;
        }

        bool changed = false;
        foreach (var child in field.Children)
            changed |= RedirectPPtrs(child, redirect);

        return changed;
    }

    /// <summary>
    /// The stand-in bundle's external files, with a KSP data file added the
    /// first time a texture in it is used.
    /// </summary>
    sealed class ExternalFiles(List<AssetsFileExternal> externals)
    {
        public int FileId(string file)
        {
            int index = externals.FindIndex(external =>
                external.PathName == file
            );
            if (index >= 0)
                return index + 1;

            externals.Add(
                new AssetsFileExternal
                {
                    VirtualAssetPathName = "",
                    PathName = file,
                    OriginalPathName = file,
                    Type = AssetsFileExternalType.Normal,
                    Guid = default,
                }
            );
            return externals.Count;
        }
    }

    readonly struct PPtr(int fileId, long pathId)
    {
        public readonly int FileId = fileId;
        public readonly long PathId = pathId;
    }

    /// <summary>A sprite in the stand-in bundle, and its texture.</summary>
    struct BundleSprite
    {
        public SpriteQuery Query;

        /// <summary>The stand-in texture's name, which is its file name.</summary>
        public string TextureName;
        public long TexturePathId;
        public int TextureWidth;
        public int TextureHeight;
    }
}

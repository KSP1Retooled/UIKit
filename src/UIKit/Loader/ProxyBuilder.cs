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
    /// Stand-in sprites that now use KSP's texture, with the KSP file and path
    /// ID of that texture.
    /// </summary>
    public List<string> Redirected = [];

    /// <summary>
    /// Stand-in sprites that keep the stand-in art, because KSP has no texture
    /// for them.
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
internal static class ProxyBuilder
{
    /// <summary>Builds the proxy bundle.</summary>
    /// <param name="standInPath">The editor-built imports bundle.</param>
    /// <param name="kspdir">
    /// The KSP install, its data folder, or <c>Application.dataPath</c>.
    /// </param>
    /// <param name="layoutsFolder">
    /// The folder with the layout templates, or null for UIKit's own.
    /// </param>
    public static ProxyResult Build(
        string standInPath,
        string kspdir,
        string layoutsFolder = null
    )
    {
        var kspTextures = FindKspTextures(kspdir, layoutsFolder);
        var manager = new AssetsManager();
        try
        {
            return BuildProxy(manager, standInPath, kspTextures);
        }
        finally
        {
            manager.UnloadAll(true);
        }
    }

    /// <summary>
    /// KSP's texture for each stand-in sprite that KSP has, by the stand-in's
    /// name and size.
    /// </summary>
    static Dictionary<SpriteKey, List<KspTexture>> FindKspTextures(
        string kspdir,
        string layoutsFolder
    )
    {
        var matches = SpriteImporter.LoadSprites(
            kspdir,
            sprite => new KspTexture(
                sprite.StandIn.Query,
                sprite.Id.TextureBundle,
                sprite.Id.TexturePathId,
                sprite.Width,
                sprite.Height
            ),
            layoutsFolder
        );

        var result = new Dictionary<SpriteKey, List<KspTexture>>();
        foreach (var match in matches)
        {
            var key = match.Query.Key;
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
        Dictionary<SpriteKey, List<KspTexture>> kspTextures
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

            var match = FindMatch(kspTextures, sprite);
            if (match == null)
                continue;

            if (
                match.Width != sprite.TextureWidth
                || match.Height != sprite.TextureHeight
            )
            {
                rejected.Add(texture);
                continue;
            }

            redirect[texture] = new PPtr(
                externals.FileId(match.File),
                match.PathId
            );
        }

        var result = new ProxyResult();
        foreach (var sprite in sprites)
        {
            if (!redirect.TryGetValue(sprite.TexturePathId, out var target))
            {
                result.Missing.Add(sprite.Key.ToString());
                continue;
            }

            result.Redirected.Add(
                $"{sprite.Key}: {externals.Name(target.FileId)} texture {target.PathId}"
            );
        }

        // The stand-in textures are plain magenta, so the ones that KSP has no
        // texture for can all share one 1x1 magenta texture. The sprites look
        // the same, and the proxy doesn't need the stand-in pixels at all.
        long magenta = 0;
        foreach (
            var info in standIn.file.GetAssetsOfType(AssetClassID.Texture2D)
        )
        {
            if (redirect.ContainsKey(info.PathId))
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

        // The .resS entry only holds the stand-in textures' pixels.
        var dirs = bundle.file.BlockAndDirInfo.DirectoryInfos;
        dirs[0].SetNewData(standIn.file);
        foreach (var dir in dirs.Where(IsResourceFile))
            dir.SetRemoved();

        using var stream = new MemoryStream();
        using (var writer = new AssetsFileWriter(stream))
            bundle.file.Write(writer);

        result.Bundle = stream.ToArray();
        return result;
    }

    /// <summary>
    /// KSP's texture for a stand-in sprite, or null if KSP has none. KSP's
    /// sprite has to have the same name, size, border, pivot and pixels per
    /// unit.
    /// </summary>
    static KspTexture FindMatch(
        Dictionary<SpriteKey, List<KspTexture>> kspTextures,
        StandInSprite sprite
    )
    {
        if (!kspTextures.TryGetValue(sprite.Key, out var candidates))
            return null;

        return candidates.FirstOrDefault(candidate =>
            candidate.Query.Settings.Matches(sprite.Settings)
        );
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

    static List<StandInSprite> ReadStandInSprites(
        AssetsManager manager,
        AssetsFileInstance standIn
    )
    {
        var textures = new Dictionary<long, AssetTypeValueField>();
        foreach (
            var info in standIn.file.GetAssetsOfType(AssetClassID.Texture2D)
        )
            textures[info.PathId] = manager.GetBaseField(standIn, info);

        var sprites = new List<StandInSprite>();
        foreach (var info in standIn.file.GetAssetsOfType(AssetClassID.Sprite))
        {
            var sprite = manager.GetBaseField(standIn, info);
            var rect = sprite["m_Rect"];
            var texturePathId = sprite["m_RD"]["texture"]["m_PathID"].AsLong;
            if (!textures.TryGetValue(texturePathId, out var texture))
                continue;

            sprites.Add(
                new StandInSprite
                {
                    Key = new SpriteKey(
                        null,
                        sprite["m_Name"].AsString,
                        (int)rect["width"].AsFloat,
                        (int)rect["height"].AsFloat
                    ),
                    Settings = SpriteSettings.Read(sprite),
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

        public string Name(int fileId) => externals[fileId - 1].PathName;
    }

    readonly struct PPtr(int fileId, long pathId)
    {
        public readonly int FileId = fileId;
        public readonly long PathId = pathId;
    }

    sealed class KspTexture(
        SpriteQuery query,
        string file,
        long pathId,
        int width,
        int height
    )
    {
        /// <summary>The stand-in sprite that KSP's sprite matched.</summary>
        public readonly SpriteQuery Query = query;

        /// <summary>The KSP data file that has the texture.</summary>
        public readonly string File = file;
        public readonly long PathId = pathId;
        public readonly int Width = width;
        public readonly int Height = height;
    }

    struct StandInSprite
    {
        public SpriteKey Key;
        public SpriteSettings Settings;
        public long TexturePathId;
        public int TextureWidth;
        public int TextureHeight;
    }
}

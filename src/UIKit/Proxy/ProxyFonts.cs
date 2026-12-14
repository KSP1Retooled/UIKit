using System;
using System.Collections.Generic;
using System.IO;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace UIKit.Loader;

/// <summary>
/// Turns the stand-in TextMesh Pro fonts in the imports bundle into copies of
/// KSP's fonts.
/// </summary>
/// <remarks>
/// Mod text refers to a stand-in font and its material by their path IDs, so
/// the proxy keeps both objects but replaces their data with KSP's. The copy of
/// the font uses KSP's atlas, and the copy of the material uses KSP's shader and
/// atlas. The stand-in atlas is removed.
///
/// When the player changes the language, KSP changes the fallback fonts of its
/// own font. The copy has KSP's font as its only fallback font, so mod text
/// finds the glyphs for the new language there.
/// </remarks>
internal static partial class ProxyBuilder
{
    /// <summary>The changes that <see cref="RedirectFonts"/> makes.</summary>
    sealed class FontChanges
    {
        /// <summary>New data for stand-in objects, by path ID.</summary>
        public readonly Dictionary<long, AssetTypeValueField> Replaced = [];

        /// <summary>
        /// The atlases of the stand-in fonts that KSP has no font for. They
        /// keep their pixels, so that the stand-in fonts still work.
        /// </summary>
        public readonly HashSet<long> KeptAtlases = [];
    }

    /// <summary>A TextMesh Pro font in the stand-in bundle.</summary>
    sealed class StandInFont
    {
        public AssetFileInfo Info;
        public AssetTypeValueField Field;
        public string Name;
        public long MaterialPathId;
        public long AtlasPathId;
    }

    /// <summary>A KSP object, and the KSP data file that it's in.</summary>
    readonly struct KspObject(AssetsFileInstance file, long pathId)
    {
        public readonly AssetsFileInstance File = file;
        public readonly long PathId = pathId;
    }

    /// <summary>
    /// Replaces each stand-in font that KSP has a font for with a copy of
    /// KSP's font, and adds the stand-in atlases to <paramref name="redirect"/>.
    /// </summary>
    static FontChanges RedirectFonts(
        AssetsManager manager,
        AssetsFileInstance standIn,
        string resdir,
        ExternalFiles externals,
        Dictionary<long, PPtr> redirect,
        ProxyResult result
    )
    {
        var changes = new FontChanges();
        var fonts = ReadStandInFonts(manager, standIn);
        var kspFiles = LoadKspFiles(manager, resdir);
        var kspFonts = FindKspFonts(kspFiles, fonts);

        foreach (var font in fonts)
        {
            if (
                !kspFonts.TryGetValue(font.Name, out var kspFont)
                || !CopyFont(
                    manager,
                    standIn,
                    font,
                    kspFont,
                    kspFiles,
                    externals,
                    redirect,
                    changes
                )
            )
            {
                result.Missing.Add($"font {font.Name}");
                changes.KeptAtlases.Add(font.AtlasPathId);
            }
        }

        return changes;
    }

    /// <summary>
    /// Copies KSP's font and its material into the stand-in font and material.
    /// Returns false, and changes nothing, if KSP's font or material doesn't
    /// fit the stand-in's layout.
    /// </summary>
    static bool CopyFont(
        AssetsManager manager,
        AssetsFileInstance standIn,
        StandInFont font,
        KspObject kspFont,
        Dictionary<string, AssetsFileInstance> kspFiles,
        ExternalFiles externals,
        Dictionary<long, PPtr> redirect,
        FontChanges changes
    )
    {
        var fontTemplate = manager.GetTemplateBaseField(standIn, font.Info);
        var fontCopy = ReadKspObject(fontTemplate, kspFont);
        if (fontCopy == null)
            return false;

        var kspMaterial = Resolve(kspFiles, kspFont.File, fontCopy["material"]);
        var kspAtlas = Resolve(kspFiles, kspFont.File, fontCopy["atlas"]);
        if (kspMaterial == null || kspAtlas == null)
            return false;

        var materialInfo = standIn.file.GetAssetInfo(font.MaterialPathId);
        var materialTemplate = manager.GetTemplateBaseField(
            standIn,
            materialInfo
        );
        var materialCopy = ReadKspObject(materialTemplate, kspMaterial.Value);
        if (materialCopy == null)
            return false;

        // The copy gets the stand-in's script below. Clearing KSP's script
        // first keeps PointAtKsp from adding KSP's globalgamemanagers.assets
        // to the proxy's external files.
        SetPPtr(fontCopy["m_Script"], 0, 0);
        PointAtKsp(fontCopy, kspFont.File, externals);
        PointAtKsp(materialCopy, kspMaterial.Value.File, externals);

        // The copies keep the stand-in's script and names.
        CopyPPtr(font.Field["m_GameObject"], fontCopy["m_GameObject"]);
        CopyPPtr(font.Field["m_Script"], fontCopy["m_Script"]);
        fontCopy["m_Name"].AsString = font.Name;
        materialCopy["m_Name"].AsString = manager
            .GetBaseField(standIn, materialInfo)["m_Name"]
            .AsString;

        // Mod text that uses the stand-in material keeps it, because the
        // copy of the material uses the font's atlas.
        SetPPtr(fontCopy["material"], 0, font.MaterialPathId);

        var fallbacks = fontCopy["fallbackFontAssets"]["Array"];
        fallbacks.Children.Clear();
        var fallback = ValueBuilder.DefaultValueFieldFromArrayTemplate(
            fallbacks
        );
        SetPPtr(fallback, externals.FileId(kspFont.File.name), kspFont.PathId);
        fallbacks.Children.Add(fallback);

        changes.Replaced[font.Info.PathId] = fontCopy;
        changes.Replaced[font.MaterialPathId] = materialCopy;
        redirect[font.AtlasPathId] = new PPtr(
            externals.FileId(kspAtlas.Value.File.name),
            kspAtlas.Value.PathId
        );
        return true;
    }

    static List<StandInFont> ReadStandInFonts(
        AssetsManager manager,
        AssetsFileInstance standIn
    )
    {
        var fonts = new List<StandInFont>();
        foreach (
            var info in standIn.file.GetAssetsOfType(AssetClassID.MonoBehaviour)
        )
        {
            var field = manager.GetBaseField(standIn, info);
            var script = manager.GetExtAsset(standIn, field["m_Script"]);
            if (script.baseField["m_ClassName"].AsString != "TMP_FontAsset")
                continue;

            fonts.Add(
                new StandInFont
                {
                    Info = info,
                    Field = field,
                    Name = field["m_Name"].AsString,
                    MaterialPathId = field["material"]["m_PathID"].AsLong,
                    AtlasPathId = field["atlas"]["m_PathID"].AsLong,
                }
            );
        }

        return fonts;
    }

    /// <summary>Loads resources.assets and every sharedassets file, by name.</summary>
    static Dictionary<string, AssetsFileInstance> LoadKspFiles(
        AssetsManager manager,
        string resdir
    )
    {
        var paths = new List<string>
        {
            Path.Combine(resdir, "resources.assets"),
        };
        paths.AddRange(Directory.GetFiles(resdir, "sharedassets*.assets"));

        var files = new Dictionary<string, AssetsFileInstance>();
        foreach (var path in paths)
        {
            var file = manager.LoadAssetsFile(path, false);
            files[file.name] = file;
        }

        return files;
    }

    /// <summary>
    /// Finds the KSP font that has the name of each stand-in font.
    /// </summary>
    static Dictionary<string, KspObject> FindKspFonts(
        Dictionary<string, AssetsFileInstance> kspFiles,
        List<StandInFont> fonts
    )
    {
        var templates = new Dictionary<string, StandInFont>();
        foreach (var font in fonts)
            templates[font.Name] = font;

        var found = new Dictionary<string, KspObject>();
        foreach (var file in kspFiles.Values)
        {
            foreach (
                var info in file.file.GetAssetsOfType(
                    AssetClassID.MonoBehaviour
                )
            )
            {
                var name = ReadMonoBehaviourName(file, info);
                if (!templates.ContainsKey(name) || found.ContainsKey(name))
                    continue;

                found[name] = new KspObject(file, info.PathId);
            }
        }

        return found;
    }

    /// <summary>
    /// Reads a MonoBehaviour's <c>m_Name</c>. Before it come
    /// <c>m_GameObject</c> (12 bytes), <c>m_Enabled</c> (1 byte, padded to
    /// 4) and <c>m_Script</c> (12 bytes).
    /// </summary>
    static string ReadMonoBehaviourName(
        AssetsFileInstance file,
        AssetFileInfo info
    )
    {
        const int NameOffset = 28;

        var reader = file.file.Reader;
        reader.Position = info.GetAbsoluteByteOffset(file.file) + NameOffset;
        return reader.ReadCountStringInt32();
    }

    /// <summary>
    /// Reads a KSP object with the layout of a stand-in object. KSP's data has
    /// no type trees, so this is how the proxy reads KSP's fonts. Returns null
    /// if the layouts differ, which shows when the read doesn't end at the end
    /// of the object.
    /// </summary>
    static AssetTypeValueField ReadKspObject(
        AssetTypeTemplateField template,
        KspObject ksp
    )
    {
        var info = ksp.File.file.GetAssetInfo(ksp.PathId);
        var reader = ksp.File.file.Reader;
        long start = info.GetAbsoluteByteOffset(ksp.File.file);

        AssetTypeValueField value;
        try
        {
            value = template.MakeValue(reader, start);
        }
        catch (Exception)
        {
            // With the wrong layout, a garbage array length can run past the
            // end of the file or ask for more memory than there is.
            return null;
        }

        if (reader.Position - start != info.ByteSize)
            return null;

        return value;
    }

    /// <summary>
    /// The KSP object that a reference in a KSP object points at, or null if
    /// it isn't in resources.assets or a sharedassets file.
    /// </summary>
    static KspObject? Resolve(
        Dictionary<string, AssetsFileInstance> kspFiles,
        AssetsFileInstance from,
        AssetTypeValueField pptr
    )
    {
        var name = KspFileName(from, pptr["m_FileID"].AsInt);
        if (!kspFiles.TryGetValue(name, out var file))
            return null;

        long pathId = pptr["m_PathID"].AsLong;
        if (file.file.GetAssetInfo(pathId) == null)
            return null;

        return new KspObject(file, pathId);
    }

    /// <summary>
    /// The name of the file that a file ID in a KSP data file refers to.
    /// </summary>
    static string KspFileName(AssetsFileInstance file, int fileId)
    {
        if (fileId == 0)
            return file.name;

        return file.file.Metadata.Externals[fileId - 1].PathName;
    }

    /// <summary>
    /// Makes the references in a copy of a KSP object point at KSP's objects,
    /// through the proxy's external files.
    /// </summary>
    static void PointAtKsp(
        AssetTypeValueField field,
        AssetsFileInstance from,
        ExternalFiles externals
    )
    {
        if (field.Children == null)
            return;

        var fileId = field["m_FileID"];
        var pathId = field["m_PathID"];
        if (!fileId.IsDummy && !pathId.IsDummy)
        {
            if (pathId.AsLong == 0)
                return;

            fileId.AsInt = externals.FileId(KspFileName(from, fileId.AsInt));
            return;
        }

        foreach (var child in field.Children)
            PointAtKsp(child, from, externals);
    }

    static void CopyPPtr(AssetTypeValueField from, AssetTypeValueField to) =>
        SetPPtr(to, from["m_FileID"].AsInt, from["m_PathID"].AsLong);

    static void SetPPtr(AssetTypeValueField pptr, int fileId, long pathId)
    {
        pptr["m_FileID"].AsInt = fileId;
        pptr["m_PathID"].AsLong = pathId;
    }
}

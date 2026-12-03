using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using UIKit.Loader;

namespace UIKit.Tools;

// ProxyCheck <imports bundle> <KSP install> <Layouts folder> <classdata.tpk> [out bundle]
//
// KSP's data has no type trees, so the loader reads it with the layout templates
// in the Layouts folder. This reads every Sprite and Texture2D in KSP's data
// files both with those templates and with AssetsTools.NET's class database for
// each file's own Unity version, and fails if any of them differ. It then builds
// the proxy and prints what it matched. classdata.tpk is only needed here, never
// in game.
static class Program
{
    static int Main(string[] args)
    {
        var standInPath = args[0];
        var kspdir = args[1];
        var layoutsFolder = args[2];

        int mismatches = CompareLayouts(kspdir, layoutsFolder, args[3]);
        if (mismatches > 0)
        {
            Console.WriteLine($"FAIL: {mismatches} objects read differently");
            return 1;
        }

        var watch = Stopwatch.StartNew();
        var result = ProxyBuilder.Build(standInPath, kspdir, layoutsFolder);
        watch.Stop();

        foreach (var sprite in result.Redirected)
            Console.WriteLine($"uses KSP's texture: {sprite}");

        foreach (var sprite in result.Missing)
            Console.WriteLine($"keeps the stand-in: {sprite}");

        if (args.Length > 4)
            File.WriteAllBytes(args[4], result.Bundle);

        Console.WriteLine(
            $"{result.Redirected.Count} sprites use KSP's textures, "
                + $"{result.Missing.Count} keep the stand-in"
        );
        Console.WriteLine(
            $"built a {result.Bundle.Length} byte proxy in {watch.ElapsedMilliseconds} ms"
        );
        return 0;
    }

    static int CompareLayouts(string kspdir, string layoutsFolder, string tpk)
    {
        var resdir = SpriteImporter.FindResourceDir(kspdir);
        if (resdir == null)
            throw new DirectoryNotFoundException(
                $"There is no KSP install in {kspdir}"
            );

        var paths = new List<string>
        {
            Path.Combine(resdir, "resources.assets"),
        };
        paths.AddRange(Directory.GetFiles(resdir, "sharedassets*.assets"));

        var manager = new AssetsManager();
        manager.LoadClassPackage(tpk);

        int mismatches = 0;
        foreach (var path in paths)
        {
            var ksp = manager.LoadAssetsFile(path, false);
            var version = ksp.file.Metadata.UnityVersion;
            var layoutPath = Path.Combine(layoutsFolder, version);
            if (!File.Exists(layoutPath))
            {
                Console.WriteLine(
                    $"{ksp.name}: no layout template for Unity {version}, so the loader skips it"
                );
                continue;
            }

            var layout = manager.LoadAssetsFileFromBundle(
                manager.LoadBundleFile(layoutPath, true),
                0,
                false
            );
            manager.LoadClassDatabaseFromPackage(version);
            mismatches +=
                Compare(
                    manager,
                    layout,
                    ksp,
                    AssetClassID.Sprite,
                    DescribeSprite
                )
                + Compare(
                    manager,
                    layout,
                    ksp,
                    AssetClassID.Texture2D,
                    DescribeTexture
                );
        }

        manager.UnloadAll(true);
        return mismatches;
    }

    static int Compare(
        AssetsManager manager,
        AssetsFileInstance layout,
        AssetsFileInstance ksp,
        AssetClassID type,
        Func<AssetTypeValueField, string> describe
    )
    {
        var template = new AssetTypeTemplateField();
        template.FromTypeTree(
            layout.file.Metadata.FindTypeTreeTypeByID((int)type)
        );

        int count = 0;
        int mismatches = 0;
        foreach (var info in ksp.file.GetAssetsOfType(type))
        {
            var expected = describe(manager.GetBaseField(ksp, info));
            var actual = describe(
                template.MakeValue(
                    ksp.file.Reader,
                    info.GetAbsoluteByteOffset(ksp.file),
                    null
                )
            );
            count++;
            if (actual == expected)
                continue;

            mismatches++;
            if (mismatches <= 5)
                Console.WriteLine(
                    $"{type} {info.PathId}: {actual} != {expected}"
                );
        }

        Console.WriteLine(
            $"{ksp.name} (Unity {ksp.file.Metadata.UnityVersion}): read {count} {type} objects, {mismatches} differ"
        );
        return mismatches;
    }

    static string DescribeTexture(AssetTypeValueField texture)
    {
        var stream = texture["m_StreamData"];
        return $"{texture["m_Name"].AsString} "
            + $"{texture["m_Width"].AsInt}x{texture["m_Height"].AsInt} "
            + $"format {texture["m_TextureFormat"].AsInt} "
            + $"mips {texture["m_MipCount"].AsInt} "
            + $"data {texture["image data"].AsByteArray.Length} "
            + $"{stream["path"].AsString}:{stream["offset"].AsULong}+{stream["size"].AsUInt}";
    }

    static string DescribeSprite(AssetTypeValueField sprite)
    {
        var rect = sprite["m_Rect"];
        var border = sprite["m_Border"];
        var pivot = sprite["m_Pivot"];
        var texture = sprite["m_RD"]["texture"];
        return $"{sprite["m_Name"].AsString} "
            + $"{rect["x"].AsFloat},{rect["y"].AsFloat},"
            + $"{rect["width"].AsFloat},{rect["height"].AsFloat} "
            + $"border {border["x"].AsFloat},{border["y"].AsFloat},"
            + $"{border["z"].AsFloat},{border["w"].AsFloat} "
            + $"pivot {pivot["x"].AsFloat},{pivot["y"].AsFloat} "
            + $"ppu {sprite["m_PixelsToUnits"].AsFloat} "
            + $"{texture["m_FileID"].AsInt}:{texture["m_PathID"].AsLong}";
    }
}

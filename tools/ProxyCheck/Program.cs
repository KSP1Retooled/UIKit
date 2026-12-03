using System;
using System.IO;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using UIKit.Loader;

namespace UIKit.Tools;

// ProxyCheck <ksp_ui> <KSP data folder> <classdata.tpk> [out bundle]
//
// The loader reads KSP's sprites with the Sprite type tree from the stand-in
// bundle (Unity 2019.4), and the editor's KSP texture import reads textures
// with the editor's Texture2D type tree. This reads every Sprite and Texture2D
// in the KSP file both that way and with AssetsTools.NET's class database for
// the file's own Unity version, and fails if any of them differ. It then builds the proxy and
// prints what it matched. classdata.tpk is only needed here, never in game.
static class Program
{
    static int Main(string[] args)
    {
        var standInPath = args[0];
        var kspFile = Path.Combine(args[1], ProxyBuilder.KspFileName);

        int mismatches = CompareLayouts(standInPath, kspFile, args[2]);
        if (mismatches > 0)
        {
            Console.WriteLine($"FAIL: {mismatches} sprites read differently");
            return 1;
        }

        var result = ProxyBuilder.Build(standInPath, kspFile);
        foreach (var sprite in result.Redirected)
            Console.WriteLine($"uses KSP's texture: {sprite}");

        foreach (var sprite in result.Missing)
            Console.WriteLine($"keeps the stand-in: {sprite}");

        if (args.Length > 3)
            File.WriteAllBytes(args[3], result.Bundle);

        Console.WriteLine($"proxy is {result.Bundle.Length} bytes");
        return 0;
    }

    static int CompareLayouts(string standInPath, string kspFile, string tpk)
    {
        var manager = new AssetsManager();
        manager.LoadClassPackage(tpk);
        var bundle = manager.LoadBundleFile(standInPath, true);
        var standIn = manager.LoadAssetsFileFromBundle(bundle, 0, false);
        var ksp = manager.LoadAssetsFile(kspFile, false);
        var version = ksp.file.Metadata.UnityVersion;
        manager.LoadClassDatabaseFromPackage(version);

        int mismatches =
            Compare(manager, standIn, ksp, AssetClassID.Sprite, DescribeSprite)
            + Compare(
                manager,
                standIn,
                ksp,
                AssetClassID.Texture2D,
                DescribeTexture
            );
        manager.UnloadAll(true);
        return mismatches;
    }

    static int Compare(
        AssetsManager manager,
        AssetsFileInstance standIn,
        AssetsFileInstance ksp,
        AssetClassID type,
        Func<AssetTypeValueField, string> describe
    )
    {
        var template = new AssetTypeTemplateField();
        template.FromTypeTree(
            standIn.file.Metadata.FindTypeTreeTypeByID((int)type)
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
            $"Unity {ksp.file.Metadata.UnityVersion}: read {count} {type} objects, {mismatches} differ"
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
        var texture = sprite["m_RD"]["texture"];
        return $"{sprite["m_Name"].AsString} "
            + $"{rect["x"].AsFloat},{rect["y"].AsFloat},"
            + $"{rect["width"].AsFloat},{rect["height"].AsFloat} "
            + $"{texture["m_FileID"].AsInt}:{texture["m_PathID"].AsLong}";
    }
}

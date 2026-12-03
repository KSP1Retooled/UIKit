using System;
using System.IO;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using UIKit.Loader;

namespace UIKit.Tools;

// ProxyCheck <ksp_ui> <KSP data folder> <classdata.tpk> [out bundle]
//
// The loader reads KSP's sprites with the Sprite type tree from the stand-in
// bundle (Unity 2019.4). This reads every Sprite in the KSP file both that way
// and with AssetsTools.NET's class database for the file's own Unity version,
// and fails if any name, rect or texture differs. It then builds the proxy and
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

        var template = new AssetTypeTemplateField();
        template.FromTypeTree(
            standIn.file.Metadata.FindTypeTreeTypeByID((int)AssetClassID.Sprite)
        );

        int count = 0;
        int mismatches = 0;
        foreach (var info in ksp.file.GetAssetsOfType(AssetClassID.Sprite))
        {
            var expected = Describe(manager.GetBaseField(ksp, info));
            var actual = Describe(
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
                    $"sprite {info.PathId}: {actual} != {expected}"
                );
        }

        Console.WriteLine(
            $"Unity {version}: read {count} sprites, {mismatches} differ"
        );
        manager.UnloadAll(true);
        return mismatches;
    }

    static string Describe(AssetTypeValueField sprite)
    {
        var rect = sprite["m_Rect"];
        var texture = sprite["m_RD"]["texture"];
        return $"{sprite["m_Name"].AsString} "
            + $"{rect["x"].AsFloat},{rect["y"].AsFloat},"
            + $"{rect["width"].AsFloat},{rect["height"].AsFloat} "
            + $"{texture["m_FileID"].AsInt}:{texture["m_PathID"].AsLong}";
    }
}

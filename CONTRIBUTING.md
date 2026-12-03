# Contributing

## Bug Reports
If you are reporting a bug please make sure to include KSP.log and/or Player.log
along with your current mod list. For best results, follow the instructions at
[How to Get Support][0].

[0]: https://forum.kerbalspaceprogram.com/topic/163863-how-to-get-support/

## Building
In order to build the mod you will need:
- the `dotnet` CLI

Next, you will want to create a `UIKit.props.user` file
in the repository root, like this one:
```xml
<?xml version="1.0" encoding="UTF-8"?>

<Project ToolsVersion="Current" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
    <PropertyGroup>
        <ReferencePath>$KSP_ROOT_PATH</ReferencePath>
    </PropertyGroup>
</Project>
```

Make sure to replace `$KSP_ROOT_PATH` with the path to your KSP installation.
If you have an install made via steam then you might be able to skip this step.

To build for both stock KSP and KSP Retooled, set both of these in the same
`PropertyGroup` instead:
```xml
<KSPBT_StockGameRoot>$KSP_ROOT_PATH</KSPBT_StockGameRoot>
<KSPBT_RetooledGameRoot>$RETOOLED_ROOT_PATH</KSPBT_RetooledGameRoot>
```

This adds a `.zRetooled.dll` next to each DLL in `Plugins`. Each game loads
the one built for it. Code specific to Retooled goes behind `#if UNITY_6_7`.

Finally, you can build by running either:
- `dotnet build` (for a debug build), or,
- `dotnet build -c Release` (for a release build)

This will create a `GameData\UIKit` folder which you can then drop
into your KSP install's `GameData` folder.

> ### Linking the output into your `GameData` folder
> If you're iterating on patches/code/whatever then you'll find that manually
> copying stuff into the `GameData` folder will get old really quickly. You can
> instead create a junction (on windows) or a symlink (on mac/linux) so that
> KSP will just look into the build artifact directory.
>
> To do this you will need to run the following command in an admin `cmd.exe`
> prompt (for windows) in your `GameData` directory:
> ```batch
> mklink /j UIKit C:\path\to\UIKit\repo\GameData\UIKit
> ```
>
> On Linux or MacOS you should be able to accomplish the same thing using `ln`.

## The Unity package
The Unity package that mods use is `unity/Packages/io.github.ksp1retooled.uikit`.
It's embedded in the Unity 2019.4.18f1 project in `unity`, so you can open
that project to work on it. Keep its `version` in `package.json` the same as
`Version` in `Directory.Build.props`.

## The `ksp_ui` bundle
The stand-in sprites are in the package's `Sprites` folder. After you change
them, rebuild `src/GameData/ksp_ui` and commit it. If you have imported KSP's
textures, use **UIKit > Development > Remove KSP Textures** first, so that
the bundle doesn't contain KSP's art. The build stops if you forget. In the
editor, use
**UIKit > Development > Build ksp_ui Bundle**, or run:
```sh
Unity -batchmode -quit -nographics -projectPath unity -executeMethod UIKit.Development.BuildKspUiBundle.Build
```

Mod bundles refer to these sprites by the bundle name and the GUIDs in their
`.meta` files. Changing either breaks every mod that uses them.

The stand-ins are the sprites that KSP's UI skins use. Each one is a plain
magenta PNG with the same size as its KSP sprite. Its `.meta` file has the
same border, pivot and pixels per unit as the KSP sprite. KSP has some sprites
more than once under the same name and size, and those settings tell UIKit
which copy a stand-in is for.

To add a stand-in, add the KSP sprite's path ID in KSP 1.12.5's
`sharedassets0.assets` to `tools/StandIns/sprites.txt`, then run:
```sh
dotnet run --project tools/StandIns -- <KSP 1.12.5>/KSP_x64_Data <classdata.tpk> tools/StandIns/sprites.txt unity/Packages/io.github.ksp1retooled.uikit/Sprites
```

This writes a PNG and `.meta` file for each sprite in the list. Stand-ins that
already exist keep their GUIDs. After that, rebuild `ksp_ui`.

To check the loader against a KSP install without starting the game, run
`tools/ProxyCheck`:
```sh
dotnet run --project tools/ProxyCheck -- src/GameData/ksp_ui <KSP>/KSP_x64_Data <classdata.tpk>
```

Both tools need AssetsTools.NET's `classdata.tpk`, which UIKit doesn't ship
because of its licence. It reads every sprite and texture in KSP's data with the
layouts that the loader and the editor's texture import use, compares the
results with the class database, and then lists the KSP sprite that each
stand-in matched.

## Formatting
We use `csharpier` to format C# code. You can first install it by running
```sh
dotnet tool restore
```

Once you have done that you can then format everything by running
```sh
dotnet csharpier format .
```

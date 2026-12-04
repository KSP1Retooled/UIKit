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

For your code editor to see the package's code, Unity has to generate a C#
project for it. In **Edit > Preferences > External Tools**, tick **Embedded
packages** and **Local packages** under **Generate .csproj files for**. This
setting applies to every Unity project on your computer.

## The imports bundle
The stand-in sprites are in the package's `Imports` folder. After you change
them, rebuild `src/GameData/uikit-imports.unity3d` and commit it. If you have imported KSP's
textures, use **UIKit > Development > Remove KSP Textures** first, so that
the bundle doesn't contain KSP's art. The build stops if you forget. In the
editor, use
**UIKit > Development > Build Imports Bundle**, or run:
```sh
Unity -batchmode -quit -nographics -projectPath unity -executeMethod UIKit.Development.BuildKspUiBundle.Build
```

Mod bundles refer to these sprites by the bundle name and the GUIDs in their
`.meta` files. Changing either breaks every mod that uses them.

There is a stand-in for every sprite in KSP's data files. Each stand-in is a
plain magenta PNG with the same size as the KSP texture. Its `.meta` file has
every KSP sprite on that texture, with the same rect, border, pivot and pixels
per unit. So a KSP sprite sheet becomes one stand-in with several sprites. KSP
has some sprites more than once under the same name and size, and those
settings tell UIKit which copy a stand-in is for. Unity names a single sprite
after its file, so if two stand-ins would have the same file name, the second
one gets a number and its sprite is set up like a sheet.

Each stand-in is in a subfolder named after the KSP file that has its texture,
such as `Imports/sharedassets0.assets`.

To add a stand-in, add the KSP sprite's file, path ID and name in KSP 1.12.5
to `tools/StandIns/sprites.txt`, then run:
```sh
dotnet run --project tools/StandIns -- <KSP 1.12.5>/KSP_x64_Data <classdata.tpk> tools/StandIns/sprites.txt unity/Packages/io.github.ksp1retooled.uikit/Imports unity/Packages/io.github.ksp1retooled.uikit/Editor/Shared/SpriteList.cs
```

This writes a PNG and `.meta` file for the texture of each sprite in the list.
Stand-ins that already exist keep their GUIDs and sprite IDs. It also writes
`Editor/Shared/SpriteList.cs`, which lists every stand-in sprite with the KSP
file, name, size and settings of the KSP sprite it stands in for. Each entry
also has the names of the stand-in's texture and KSP's texture, because KSP
has a few sprites that only differ in their texture. The files in
`Editor/Shared` have to build with Unity 2019.4's C# 7.3, because the editor
compiles them. After that, rebuild the imports bundle.

To check the loader against a KSP install without starting the game, run
`tools/ProxyCheck`:
```sh
dotnet run --project tools/ProxyCheck -- src/GameData/uikit-imports.unity3d <KSP> <classdata.tpk>
```

Both tools need AssetsTools.NET's `classdata.tpk`, which UIKit doesn't ship
because of its licence. ProxyCheck reads every sprite and texture in KSP's data
files with the layout templates that the loader uses, and compares the results
with the class database. Then it builds the proxy and lists the stand-in
sprites that KSP has no texture for. ProxyCheck also needs
`UnityEngine.CoreModule.dll` from the KSP install in your `UIKit.props.user`.

## Layout templates
KSP's data has no type trees, so UIKit reads KSP's sprites and textures with
the type trees from a template bundle. Each Unity version that KSP uses needs
its own template: 2019.2.2f1 for KSP 1.8 to 1.11, and 2019.4.18f1 for KSP
1.12. The templates are in the package's `Layouts` folder, named after the
Unity version. To rebuild one, run this with that version of Unity:
```sh
Unity -batchmode -quit -nographics -projectPath tools/LayoutTemplates -executeMethod BuildLayoutTemplate.Build
```

The project in `tools/LayoutTemplates` was saved with Unity 2019.4.18f1. For
2019.2.2f1, copy its `Assets` folder and `Packages/manifest.json` to a new
folder, and run the command on that folder with
`-layoutsFolder <UIKit>/unity/Packages/io.github.ksp1retooled.uikit/Layouts`
added.

## Formatting
We use `csharpier` to format C# code. You can first install it by running
```sh
dotnet tool restore
```

Once you have done that you can then format everything by running
```sh
dotnet csharpier format .
```

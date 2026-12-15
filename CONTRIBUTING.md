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
The actual editor package is in `unity/Packages/io.github.ksp1retooled.uikit`.
The `unity` folder is a Unity 2019.4.18f1 project, which you can use to work
on the package itself.

### Placeholder Textures
We can't directly ship KSP's in the package, so instead we include a bunch of
placeholder textures that have the same size and dimensions but are otherwise
just magenta placeholders.

These get (in the editor) replaced by KSP's extracted textures by
`TexturePostprocessor`. You shouldn't ever have to regenerate these, but if
necessary you can do so by running

```bash
dotnet run --project tools/StandIns -- \
    <KSP>/KSP_x64_Data \
    <classdata.tpk> \
    tools/StandIns/sprites.txt \
    unity/Packages/io.github.ksp1retooled.uikit/Imports \
    unity/Packages/io.github.ksp1retooled.uikit/Editor/Shared/SpriteList.cs
```

You can validate that we have the right textures by running
```bash
dotnet run --project tools/ProxyCheck -- src/GameData/uikit-imports.unity3d <KSP> <classdata.tpk>
```

### Template Bundles
KSP's resource files have no type trees, so in order to generate the bundles we
need a "donor" bundle with the right type trees. That is 2019.2.2f1 for KSP 1.8
to 1.11 and 2019.4.18f1 for 1.12. Again, you should not need to rebuild these,
but you can run
```bash
Unity -batchmode -quit -nographics -projectPath tools/LayoutTemplates -executeMethod BuildLayoutTemplate.Build
```

with the right unity version to do so.

## Formatting
We use `csharpier` to format C# code. You can first install it by running
```sh
dotnet tool restore
```

Once you have done that you can then format everything by running
```sh
dotnet csharpier format .
```

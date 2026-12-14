# UIKit
UIKit is a UI toolkit library for Kerbal Space Program mods. It allows you to
create uGUI UIs that directly reuse KSP's existing assets without needing to
distribute said assets as part of your mod.

It also (in the future will) provide a component library you can use to build
your own UI libraries.

## Using KSP's UI sprites
Your mod's asset bundles can use KSP's own UI sprites without shipping them:

1. Add the UIKit package to your Unity 2019.4.18f1 project. In
   `Packages/manifest.json`, add the KSP1Retooled registry and the package:
   ```json
   {
     "scopedRegistries": [
       {
         "name": "KSP1Retooled",
         "url": "https://ksp1retooled.github.io/upm/",
         "scopes": ["io.github.ksp1retooled"]
       }
     ],
     "dependencies": {
       "io.github.ksp1retooled.uikit": "0.1.0"
     }
   }
   ```
2. Build your UI with the sprites in `Packages/UIKit/Imports`. They are
   magenta stand-ins for KSP's UI sprites.
3. To see KSP's art in the editor, use **UIKit > Import Textures** and
   pick your KSP install. UIKit saves the textures in your project's `Library`
   folder, so they don't get committed or shipped.
4. Build your bundles with **UIKit > Build Asset Bundles...**. Your bundles
   then depend on UIKit's imports bundle, `uikit-imports.unity3d`, and the
   command leaves that bundle out of the output.
5. Ship your bundles, and add the UIKit mod as a dependency.

When KSP starts, UIKit loads its own imports bundle. In that bundle, every
sprite uses KSP's texture, so your UI shows KSP's art. If UIKit can't find a
sprite in KSP, it uses its stand-in art for that sprite instead.

UIKit loads the imports bundle from a `Startup.Instantly` addon. If your code loads
bundles before that, call `UIKit.Loader.ProxyBundle.Load()` first.

## Using your own scripts in prefabs
For each script on a prefab, your bundle stores the name of the script's
assembly, its namespace and its class name. KSP finds the script by those names
when it loads the bundle. So:

1. Put the scripts that your prefabs use in an assembly definition (`.asmdef`).
   Give it the same name as the DLL that your mod ships with those scripts.
2. Don't leave these scripts outside an assembly definition. Unity then compiles
   them into an assembly called `Assembly-CSharp`. In KSP, `Assembly-CSharp` is
   KSP's own code, so KSP won't find your scripts.
3. The DLL that your mod ships needs the same namespaces and class names, and
   the same serialized fields.

## Using TextMesh Pro
UIKit includes TextMesh Pro 1.2.2, which is the version that KSP uses. Your
bundles can use TextMesh Pro's components, and in KSP they use KSP's own copy of
TextMesh Pro.

1. Remove Unity's TextMesh Pro package, `com.unity.textmeshpro`, from your
   project. New Unity 2019.4 projects include it. It uses the same namespace and
   the same script GUIDs as UIKit's copy, so you can't have both in one project.
2. Use **Window > TextMeshPro > Import TMP Essential Resources**. This adds
   TextMesh Pro's shaders, settings and default font to your project, in the
   `Assets/TextMesh Pro` folder.
3. Build your UI with TextMesh Pro's components as usual, for example from
   **GameObject > UI > TextMeshPro - Text**. Your bundles include the font assets
   that your UI uses.
4. If your scripts use TextMesh Pro's types, add `UIKit.TextMeshPro` to the
   references in your assembly definition. When you build your mod's DLL against
   KSP, use the `TMPro` types in KSP's `Assembly-CSharp`.

## Dependencies
None yet.

## Building
See [CONTRIBUTING.md](CONTRIBUTING.md).

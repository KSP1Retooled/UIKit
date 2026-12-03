# UIKit
UIKit is a UI toolkit library for Kerbal Space Program mods.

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
2. Build your UI with the sprites in `Packages/UIKit/Sprites`. They are
   magenta stand-ins for the sprites that KSP's UI skins use.
3. To see KSP's art in the editor, use **UIKit > Import KSP Textures...** and
   pick your KSP install. UIKit saves the textures in your project's `Library`
   folder, so they don't get committed or shipped. **UIKit > Remove KSP
   Textures** puts the stand-ins back.
4. Build your bundles with **UIKit > Build Asset Bundles...**. Your bundles
   then depend on UIKit's `ksp_ui` bundle, and the command leaves `ksp_ui` out
   of the output.
5. Ship your bundles, and add the UIKit mod as a dependency.

When KSP starts, UIKit loads its own `ksp_ui` bundle. In that bundle, every
sprite uses KSP's texture, so your UI shows KSP's art. If UIKit can't find a
sprite in KSP, it uses its stand-in art for that sprite instead.

UIKit loads `ksp_ui` from a `Startup.Instantly` addon. If your code loads
bundles before that, call `UIKit.Loader.ProxyBundle.Load()` first.

## Dependencies
None yet.

## Building
See [CONTRIBUTING.md](CONTRIBUTING.md).

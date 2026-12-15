# UIKit
UIKit is a UI toolkit library for Kerbal Space Program mods. It allows you to
create uGUI UIs that directly reuse KSP's existing assets without needing to
distribute said assets as part of your mod.

It also (in the future will) provide a component library you can use to build
your own UI libraries.

## Getting Started
1. Add the UIKit package to your Unity project. In `Packages/manifest.json`,
   add the KSP1Retooled registry and the package:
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
   You can also do this through the package manager window.
2. Run **UIKit > Import Textures**.
3. Look in Packages/io.github.ksp1retooled.uikit/Imports to see all available KSP
   textures.

Once you have this you can create your own assets, prefabs, uGUI UIs, etc. Any
asset bundles you build that use KSP's assets will refer to UIKit's
`uikit-imports.unity3d` bundle. You then just add a dependency on UIKit and
off you go.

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

Note that we haven't quite figured out a good way to make your classes use KSP's
code and types in the editor yet. In the meantime, you can split your component
definitions up using partial classes.

Declare the data parts of the class in your unity project
```cs
partial class MyUiComponent : MonoBehaviour
{
   public string TheThing;
}
```

then declare the actual code part in your project
```cs
partial class MyUiComponent
{
   void Awake()
   {
      Debug.Log(Localizer.Format(TheThing));
   }
}
```

and finally configure your project to include both files.

Unity only cares about the serializable fields on the class (and its base class)
so as long as it sees that you should be able to assemble components in the
editor, though you won't be able to test the behaviour of them without booting
up KSP.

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

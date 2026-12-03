using UnityEditor;

namespace UIKit.Development
{
    // Puts the stand-in art back after UIKit > Import Textures, so that the imports
    // bundle can be rebuilt without KSP's art in it.
    public static class RemoveKspTextures
    {
        [MenuItem("UIKit/Development/Remove KSP Textures")]
        static void Remove() => UIKit.Editor.TextureImporter.Remove();

        [MenuItem("UIKit/Development/Remove KSP Textures", true)]
        static bool CanRemove() => UIKit.Editor.TextureImporter.Imported;
    }
}

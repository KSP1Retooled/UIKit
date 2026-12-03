using UIKit.Editor;
using UnityEditor;

namespace UIKit.Development
{
    // Puts the stand-in art back after UIKit > Import KSP Textures, so that
    // ksp_ui can be rebuilt without KSP's art in it.
    public static class RemoveKspTextures
    {
        [MenuItem("UIKit/Development/Remove KSP Textures")]
        static void Remove() => KspTextures.Remove();

        [MenuItem("UIKit/Development/Remove KSP Textures", true)]
        static bool CanRemove() => KspTextures.Imported;
    }
}

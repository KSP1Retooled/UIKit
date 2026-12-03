using System;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace UIKit.Loader;

/// <summary>
/// The imports bundle, which mod bundles depend on for KSP's UI sprites.
/// </summary>
/// <remarks>
/// <para>
/// Mods build their UI against UIKit's stand-in sprites, which are in the
/// imports bundle. At runtime UIKit loads a proxy of that bundle instead, in
/// which every sprite uses KSP's own texture. Mod bundles that depend on
/// the imports bundle then show KSP's art, although no mod ships it.
/// </para>
/// <para>
/// If the proxy can't be built, UIKit loads the stand-in bundle as it is, so
/// mod UIs still work but show the stand-in art.
/// </para>
/// </remarks>
public static class ProxyBundle
{
    /// <summary>The file name of the stand-in bundle in GameData/UIKit.</summary>
    public const string FileName = "uikit-imports.unity3d";

    static bool attempted;

    /// <summary>
    /// The loaded imports bundle, or null if <see cref="Load"/> hasn't run yet
    /// or failed.
    /// </summary>
    public static AssetBundle Bundle { get; private set; }

    /// <summary>
    /// Loads the imports bundle if it isn't loaded yet, and returns it.
    /// </summary>
    /// <remarks>
    /// UIKit calls this when KSP starts, so most mods never need to. Call it
    /// yourself before you load a bundle that depends on the imports bundle from code that
    /// may run earlier, such as another <c>Startup.Instantly</c> addon.
    /// </remarks>
    public static AssetBundle Load()
    {
        if (attempted)
            return Bundle;

        attempted = true;
        var standIn = Path.Combine(ModDirectory, FileName);
        Bundle = LoadProxy(standIn);
        if (Bundle != null)
            return Bundle;

        Debug.LogWarning(
            "[UIKit] Loading the stand-in UI sprites instead of KSP's own"
        );
        Bundle = AssetBundle.LoadFromFile(standIn);
        return Bundle;
    }

    static string ModDirectory =>
        Path.GetDirectoryName(
            Path.GetDirectoryName(typeof(ProxyBundle).Assembly.Location)
        );

    static AssetBundle LoadProxy(string standIn)
    {
#if UNITY_6_7
        // Retooled builds its own player data, so the proxy needs work there.
        Debug.Log(
            "[UIKit] The imports bundle proxy isn't supported on Retooled yet"
        );
        return null;
#else
        if (SpriteImporter.FindResourceDir(Application.dataPath) == null)
        {
            Debug.LogWarning(
                $"[UIKit] Could not find the game's data folder in {Application.dataPath}"
            );
            return null;
        }

        ProxyResult result;
        var watch = Stopwatch.StartNew();
        try
        {
            result = ProxyBuilder.Build(standIn, Application.dataPath);
        }
        catch (Exception e)
        {
            Debug.LogError("[UIKit] Failed to build the imports bundle proxy");
            Debug.LogException(e);
            return null;
        }

        var bundle = AssetBundle.LoadFromMemory(result.Bundle);
        if (bundle == null)
        {
            Debug.LogError(
                "[UIKit] Unity could not load the imports bundle proxy"
            );
            return null;
        }

        Debug.Log(
            $"[UIKit] Built the imports bundle proxy in {watch.ElapsedMilliseconds} ms. "
                + $"Sprites using KSP's textures: {result.Redirected.Count}"
        );
        if (result.Missing.Count > 0)
        {
            Debug.LogWarning(
                "[UIKit] KSP has no sprite to match these stand-ins, so they "
                    + $"keep the stand-in art: {string.Join(", ", result.Missing)}"
            );
        }

        return bundle;
#endif
    }
}

using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace UIKit.Loader;

/// <summary>
/// Loads the proxy of the imports bundle, which mod bundles depend on for
/// KSP's UI sprites and fonts.
/// </summary>
/// <remarks>
/// Mods build their UI against UIKit's stand-in sprites and fonts, which are in
/// the imports bundle. At runtime UIKit loads a proxy of that bundle instead,
/// which uses KSP's own textures and fonts. Mod bundles that depend on the
/// imports bundle then show KSP's art, although no mod ships it.
/// </remarks>
public static class ProxyBundle
{
    /// <summary>The file name of the stand-in bundle in GameData/UIKit.</summary>
    public const string FileName = "uikit-imports.unity3d";

    static Task<ProxyResult> build;
    static AssetBundle bundle;

    /// <summary>The path of the stand-in bundle.</summary>
    internal static string StandInPath =>
        Path.Combine(
            Path.GetDirectoryName(
                Path.GetDirectoryName(typeof(ProxyBundle).Assembly.Location)
            ),
            FileName
        );

    /// <summary>
    /// Loads the imports bundle, unless it's loaded already, and returns it.
    /// </summary>
    /// <remarks>
    /// UIKit loads the imports bundle before it loads <c>.uikit</c> bundles.
    /// If your code loads bundles that use UIKit's sprites or fonts before
    /// then, call this first. Call it from the main thread.
    /// </remarks>
    public static AssetBundle Load()
    {
        if (bundle != null)
            return bundle;

        StartBuild();
        bundle = LoadProxy();
        if (bundle == null)
            bundle = LoadStandIn();

        return bundle;
    }

    /// <summary>
    /// Starts building the proxy on a background thread, unless it's started
    /// already. Call this from the main thread.
    /// </summary>
    internal static void StartBuild()
    {
        if (build == null)
            build = BuildAsync();
    }

    /// <summary>
    /// Waits for the proxy build to finish, without blocking the main thread.
    /// </summary>
    internal static IEnumerator WaitForBuild()
    {
        StartBuild();
        while (!build.IsCompleted)
            yield return null;
    }

    /// <summary>
    /// Builds the proxy on a background thread. The task fails if the proxy
    /// can't be built, and then the stand-in bundle can be loaded as it is.
    /// </summary>
    static Task<ProxyResult> BuildAsync()
    {
#if UNITY_6_7
        // Retooled builds its own player data, so the proxy needs work there.
        return Task.FromException<ProxyResult>(
            new NotSupportedException(
                "The imports bundle proxy isn't supported on Retooled yet"
            )
        );
#else
        // Application.dataPath only works on the main thread.
        var standIn = StandInPath;
        var dataPath = Application.dataPath;
        return Task.Run(() => ProxyBuilder.Build(standIn, dataPath));
#endif
    }

    /// <summary>
    /// Waits for the proxy build and loads the proxy. Returns null if the
    /// proxy can't be built or loaded.
    /// </summary>
    static AssetBundle LoadProxy()
    {
        try
        {
            build.Wait();
        }
        catch (AggregateException e)
        {
            Debug.LogError(
                "[UIKit] Couldn't build the proxy of the imports bundle, so UIs use the stand-in art"
            );
            Debug.LogException(e.InnerException);
            return null;
        }

        var result = build.Result;
        foreach (var missing in result.Missing)
            Debug.Log(
                $"[UIKit] KSP has no {missing}, so UIKit uses its stand-in"
            );

        var proxy = AssetBundle.LoadFromMemory(result.Bundle);
        if (proxy == null)
            Debug.LogError(
                "[UIKit] Couldn't load the proxy of the imports bundle, so UIs use the stand-in art"
            );

        return proxy;
    }

    static AssetBundle LoadStandIn()
    {
        var standIn = AssetBundle.LoadFromFile(StandInPath);
        if (standIn == null)
            Debug.LogError(
                $"[UIKit] Couldn't load the stand-in bundle at {StandInPath}"
            );

        return standIn;
    }
}

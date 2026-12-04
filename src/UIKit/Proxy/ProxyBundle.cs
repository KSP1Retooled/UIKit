using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace UIKit.Loader;

/// <summary>
/// Builds the proxy of the imports bundle, which mod bundles depend on for
/// KSP's UI sprites.
/// </summary>
/// <remarks>
/// Mods build their UI against UIKit's stand-in sprites, which are in the
/// imports bundle. At runtime UIKit loads a proxy of that bundle instead, in
/// which every sprite uses KSP's own texture. Mod bundles that depend on the
/// imports bundle then show KSP's art, although no mod ships it.
/// </remarks>
internal static class ProxyBundle
{
    /// <summary>The file name of the stand-in bundle in GameData/UIKit.</summary>
    public const string FileName = "uikit-imports.unity3d";

    /// <summary>The path of the stand-in bundle.</summary>
    public static string StandInPath =>
        Path.Combine(
            Path.GetDirectoryName(
                Path.GetDirectoryName(typeof(ProxyBundle).Assembly.Location)
            ),
            FileName
        );

    /// <summary>
    /// Builds the proxy on a background thread. The task fails if the proxy
    /// can't be built, and then the stand-in bundle can be loaded as it is.
    /// </summary>
    /// <remarks>Call this from the main thread.</remarks>
    public static Task<ProxyResult> BuildAsync()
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
}

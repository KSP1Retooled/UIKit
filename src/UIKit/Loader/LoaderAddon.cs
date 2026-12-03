using UnityEngine;

namespace UIKit.Loader;

/// <summary>
/// Loads the imports bundle as early as possible, before mods load bundles
/// that depend on it.
/// </summary>
[KSPAddon(KSPAddon.Startup.Instantly, once: true)]
internal class LoaderAddon : MonoBehaviour
{
    void Awake() => ProxyBundle.Load();
}

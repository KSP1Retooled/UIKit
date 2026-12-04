using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using KSP.Localization;
using UIKit.Loader;
using UnityEngine;

namespace UIKit;

[KSPAddon(KSPAddon.Startup.Instantly, once: true)]
public sealed class UIKitDatabase : MonoBehaviour
{
    // User asset bundles that have been loaded.
    internal static readonly Dictionary<string, AssetBundle> Bundles = [];

    /// <summary>
    /// This event is called when bundles are reloaded. Use it to support UI
    /// hot-reloading in your mod.
    /// </summary>
    public static event Action OnBundlesReloaded;

    /// <summary>
    /// Get a loaded `.uikit` asset bundle.
    /// </summary>
    /// <param name="path">A path under GameData</param>
    /// <returns>The asset bundle, if present, or null otherwise.</returns>
    public static AssetBundle GetBundle(string path)
    {
        if (!Bundles.TryGetValue(path, out var bundle))
            return null;
        return bundle;
    }

    /// <summary>
    /// Unload all the asset bundles then load them again from disk.
    /// </summary>
    public static void ReloadAllBundles()
    {
        foreach (var (_, bundle) in Bundles)
            bundle.Unload(false);

        foreach (var (path, bundle) in Bundles)
            Bundles[path] = AssetBundle.LoadFromFile(path);

        OnBundlesReloaded?.Invoke();
    }

    void Start()
    {
        var loaders = LoadingScreen.Instance.loaders;
        int index = loaders.FindIndex(loader => loader is GameDatabase);
        loaders.Insert(
            index + 1,
            gameObject.AddComponent<UIKitLoadingSystem>()
        );
    }
}

[DatabaseLoaderAttrib(["uikit"])]
public sealed class DatabaseLoaderTexture_UIKIT : DatabaseLoader<AssetBundle>
{
    internal struct Entry
    {
        public string path;
        public AssetBundleCreateRequest request;
    }

    internal static Task<ProxyResult> task;
    internal static AssetBundle proxy;
    internal static List<Entry> entries = [];

    public DatabaseLoaderTexture_UIKIT()
    {
        if (task != null)
            return;

        task = ProxyBundle.BuildAsync();
    }

    public override IEnumerator Load(UrlDir.UrlFile urlfile, FileInfo file)
    {
        if (proxy == null)
            yield return LoadProxy();

        var request = AssetBundle.LoadFromFileAsync(urlfile.fullPath);
        entries.Add(new() { path = urlfile._path, request = request });
    }

    IEnumerator LoadProxy()
    {
        if (!task.IsCompleted)
            yield return new WaitUntil(() => task.IsCompleted);

        if (task.IsFaulted)
        {
            Debug.LogError("[UIKit] Failed to build the proxy asset bundle.");
            Debug.LogException(task.Exception.InnerException);
            yield return LoadStandIn();
            yield break;
        }

        var result = task.Result;
        var proxyreq = AssetBundle.LoadFromMemoryAsync(result.Bundle);

        foreach (var missing in result.Missing)
            Debug.Log(
                $"[UIKit] Texture {missing} is not available in this KSP version"
            );

        yield return proxyreq;

        proxy = proxyreq.assetBundle;
        if (proxy != null)
            yield break;

        Debug.LogError(
            "[UIKit] Failed to load KSP asset bundle. UIs will use placeholder assets."
        );
        yield return LoadStandIn();
    }

    IEnumerator LoadStandIn()
    {
        var request = AssetBundle.LoadFromFileAsync(ProxyBundle.StandInPath);
        yield return request;

        proxy = request.assetBundle;
        if (proxy == null)
            Debug.LogError(
                $"[UIKit] Failed to load the stand-in bundle at {ProxyBundle.StandInPath}"
            );
    }

    internal static void Cleanup()
    {
        task = null;
        entries.Clear();
    }
}

internal sealed class UIKitLoadingSystem : LoadingSystem
{
    int progress = 0;
    bool done = false;

    IEnumerator Load()
    {
        try
        {
            foreach (var entry in DatabaseLoaderTexture_UIKIT.entries)
            {
                var path = entry.path;
                var request = entry.request;

                if (!request.isDone)
                    yield return request;

                progress += 1;

                var bundle = request.assetBundle;
                if (bundle == null)
                {
                    Debug.LogError(
                        $"[UIKit] Failed to load uikit bundle at {path}"
                    );
                    continue;
                }

                Debug.Log($"[UIKit] Loaded uikit bundle {path}");
                UIKitDatabase.Bundles.Add(path, bundle);
            }
        }
        finally
        {
            done = true;
            DatabaseLoaderTexture_UIKIT.Cleanup();
        }
    }

    public override void StartLoad()
    {
        GameDatabase.Instance.StartCoroutine(Load());
    }

    public override bool IsReady() => done;

    public override float LoadWeight() => 0.1f;

    public override float ProgressFraction() =>
        (float)progress / DatabaseLoaderTexture_UIKIT.entries.Count;

    public override string ProgressTitle() =>
        Localizer.Format("#LOC_UIKit_LoadingScreenTitle");
}

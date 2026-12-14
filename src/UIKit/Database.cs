using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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

    void Awake()
    {
        ProxyBundle.StartBuild();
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

/// <summary>
/// Loads the imports bundle, then every <c>.uikit</c> bundle in GameData. It
/// runs after KSP's GameDatabase, which lists the files in GameData.
/// </summary>
/// <remarks>
/// KSP only creates database loaders for audio, textures and models, so UIKit
/// can't load its bundles with one.
/// </remarks>
internal sealed class UIKitLoadingSystem : LoadingSystem
{
    const string Extension = "uikit";

    int total;
    int progress;
    bool done;

    IEnumerator Load()
    {
        try
        {
            yield return ProxyBundle.WaitForBuild();
            ProxyBundle.Load();

            var files = GameDatabase
                .Instance.root.AllFiles.Where(file =>
                    string.Equals(
                        file.fileExtension,
                        Extension,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                .ToList();
            total = files.Count;

            var requests = files
                .Select(file => AssetBundle.LoadFromFileAsync(file.fullPath))
                .ToList();
            for (int i = 0; i < files.Count; i++)
            {
                var path = files[i].fullPath;
                var request = requests[i];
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
        }
    }

    public override void StartLoad()
    {
        GameDatabase.Instance.StartCoroutine(Load());
    }

    public override bool IsReady() => done;

    public override float LoadWeight() => 0.1f;

    public override float ProgressFraction()
    {
        if (total == 0)
            return 0;

        return (float)progress / total;
    }

    public override string ProgressTitle() =>
        Localizer.Format("#LOC_UIKit_LoadingScreenTitle");
}

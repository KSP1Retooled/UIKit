using UnityEngine;

namespace UIKit;

[KSPAddon(KSPAddon.Startup.Instantly, once: true)]
internal class Loader : MonoBehaviour
{
    void Awake()
    {
        Debug.Log("[UIKit] Loaded");
    }
}

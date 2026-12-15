using UnityEngine;
using UnityEngine.EventSystems;

namespace UIKit.UI;

public sealed partial class InputBlocker
    : MonoBehaviour,
        IPointerEnterHandler,
        IPointerExitHandler
{
    static int NextBlockerID = 0;

    string id;

    void Awake()
    {
        var name = gameObject.name;
        if (string.IsNullOrEmpty(name))
            name = "InputBlocker";

        id = $"{name}:{NextBlockerID++}";
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        InputLockManager.SetControlLock(ControlTypes.ALLBUTCAMERAS, id);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        InputLockManager.RemoveControlLock(id);
    }

    void OnDisable()
    {
        InputLockManager.RemoveControlLock(id);
    }

    void OnDestroy()
    {
        InputLockManager.RemoveControlLock(id);
    }
}

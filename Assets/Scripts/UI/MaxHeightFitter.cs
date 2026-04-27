using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Clamps a RectTransform's height to a maximum, while letting it shrink to fit content.
/// Attach alongside a Content Size Fitter on the same object, or attach to a parent
/// that holds a layout group + CSF that drives its own preferred size.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(RectTransform))]
public class MaxHeightFitter : MonoBehaviour {
    public float maxHeight = 900f;

    RectTransform rt;

    void OnEnable() {
        rt = GetComponent<RectTransform>();
    }

    void LateUpdate() {
        if (rt == null) rt = GetComponent<RectTransform>();
        var size = rt.sizeDelta;
        if (rt.rect.height > maxHeight) {
            // Only clamp if we're actually oversize.
            size.y = maxHeight;
            rt.sizeDelta = size;
        }
    }
}

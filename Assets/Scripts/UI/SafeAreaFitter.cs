using UnityEngine;

[RequireComponent(typeof(RectTransform))]
public class SafeAreaFitter : MonoBehaviour {
    RectTransform rt;
    Rect lastSafeArea;
    ScreenOrientation lastOrientation;
    Vector2Int lastScreenSize;

    void Awake() {
        rt = GetComponent<RectTransform>();
        Apply();
    }

    void Update() {
        if (Screen.safeArea != lastSafeArea
            || Screen.orientation != lastOrientation
            || Screen.width != lastScreenSize.x
            || Screen.height != lastScreenSize.y) {
            Apply();
        }
    }

    void Apply() {
        var safe = Screen.safeArea;
        Vector2 min = safe.position;
        Vector2 max = safe.position + safe.size;
        min.x /= Screen.width;
        max.x /= Screen.width;
        min.y /= Screen.height;
        max.y /= Screen.height;

        rt.anchorMin = min;
        rt.anchorMax = max;

        lastSafeArea = safe;
        lastOrientation = Screen.orientation;
        lastScreenSize = new Vector2Int(Screen.width, Screen.height);
    }
}

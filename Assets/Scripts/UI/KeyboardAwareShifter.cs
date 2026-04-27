using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shifts a RectTransform upward when a TMP_InputField is focused so the
/// field stays visible above the on-screen keyboard. Uses focus state
/// rather than TouchScreenKeyboard.area (which is unreliable on Android).
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class KeyboardAwareShifter : MonoBehaviour
{
    [Tooltip("Input field to watch. When focused, the bar shifts up.")]
    public TMP_InputField watchedInput;

    [Tooltip("How far to shift upward (in canvas reference pixels) when focused.")]
    public float shiftAmount = 900f;

    [Tooltip("How quickly the bar slides.")]
    public float lerpSpeed = 18f;

    RectTransform rt;
    float basePosY;
    float targetPosY;
    bool initialized;

    void Awake()
    {
        rt = GetComponent<RectTransform>();
    }

    IEnumerator Start()
    {
        yield return null;
        LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
        basePosY = rt.anchoredPosition.y;
        targetPosY = basePosY;
        initialized = true;
    }

    void LateUpdate()
    {
        if (!initialized) return;

        bool focused = watchedInput != null && watchedInput.isFocused;
        targetPosY = focused ? basePosY + shiftAmount : basePosY;

        var p = rt.anchoredPosition;
        p.y = Mathf.Lerp(p.y, targetPosY, Time.unscaledDeltaTime * lerpSpeed);
        rt.anchoredPosition = p;
    }
}

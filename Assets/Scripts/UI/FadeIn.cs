using System.Collections;
using UnityEngine;

[RequireComponent(typeof(CanvasGroup))]
public class FadeIn : MonoBehaviour {
    public float duration = 0.6f;
    public float delay = 0f;
    public AnimationCurve curve = AnimationCurve.EaseInOut(0, 0, 1, 1);

    CanvasGroup group;

    void Awake() {
        group = GetComponent<CanvasGroup>();
        group.alpha = 0f;
    }

    void OnEnable() => StartCoroutine(Run());

    IEnumerator Run() {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        float t = 0f;
        while (t < duration) {
            t += Time.unscaledDeltaTime;
            group.alpha = curve.Evaluate(Mathf.Clamp01(t / duration));
            yield return null;
        }
        group.alpha = 1f;
    }
}

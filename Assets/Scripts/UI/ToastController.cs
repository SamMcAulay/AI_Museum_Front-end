using System.Collections;
using TMPro;
using UnityEngine;

[RequireComponent(typeof(CanvasGroup))]
public class ToastController : MonoBehaviour {
    public TMP_Text label;
    public GameObject spinner;
    public float fadeDuration = 0.25f;
    public float defaultHoldSeconds = 2f;

    CanvasGroup group;
    Coroutine active;

    void Awake() {
        group = GetComponent<CanvasGroup>();
        group.alpha = 0f;
        gameObject.SetActive(false);
    }

    /// <summary>Show a transient toast that auto-hides.</summary>
    public void Show(string message, float? holdSeconds = null, bool showSpinner = false) {
        if (active != null) StopCoroutine(active);
        active = StartCoroutine(Run(message, holdSeconds ?? defaultHoldSeconds, showSpinner));
    }

    /// <summary>Show a sticky toast that stays until HideSticky is called.</summary>
    public void ShowSticky(string message, bool showSpinner = true) {
        if (active != null) StopCoroutine(active);
        active = StartCoroutine(RunSticky(message, showSpinner));
    }

    public void HideSticky() {
        if (active != null) StopCoroutine(active);
        active = StartCoroutine(FadeOut());
    }

    IEnumerator Run(string message, float hold, bool showSpinner) {
        yield return FadeIn(message, showSpinner);
        yield return new WaitForSeconds(hold);
        yield return FadeOut();
    }

    IEnumerator RunSticky(string message, bool showSpinner) {
        yield return FadeIn(message, showSpinner);
    }

    IEnumerator FadeIn(string message, bool showSpinner) {
        gameObject.SetActive(true);
        if (label) label.text = message;
        if (spinner) spinner.SetActive(showSpinner);

        float t = 0f;
        while (t < fadeDuration) {
            t += Time.unscaledDeltaTime;
            group.alpha = Mathf.Clamp01(t / fadeDuration);
            yield return null;
        }
        group.alpha = 1f;
    }

    IEnumerator FadeOut() {
        float t = 0f;
        float start = group.alpha;
        while (t < fadeDuration) {
            t += Time.unscaledDeltaTime;
            group.alpha = Mathf.Lerp(start, 0f, t / fadeDuration);
            yield return null;
        }
        group.alpha = 0f;
        gameObject.SetActive(false);
        active = null;
    }
}

using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Attach to the Live API Toggle in the startup scene. Pushes the toggle's
/// initial value to GameManager on Start, since Unity's Toggle does not fire
/// OnValueChanged for its default state.
/// </summary>
[RequireComponent(typeof(Toggle))]
public class LiveApiToggleSync : MonoBehaviour
{
    private void Start()
    {
        var toggle = GetComponent<Toggle>();
        if (GameManager.Instance != null)
            GameManager.Instance.SetLiveApiEnabled(toggle.isOn);
    }
}

using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class StatusIndicator : MonoBehaviour {
    public enum State { Disconnected, Connecting, Connected, Error }

    [Header("Refs")]
    public Image dot;
    public TMP_Text label;

    [Header("Colors")]
    public Color disconnectedColor = new Color(0.6f, 0.6f, 0.6f);
    public Color connectingColor   = new Color(0.95f, 0.72f, 0.30f);
    public Color connectedColor    = new Color(0.29f, 0.87f, 0.50f);
    public Color errorColor        = new Color(0.95f, 0.30f, 0.30f);

    [Header("Pulse While Connecting")]
    public float pulseSpeed = 3f;
    public float pulseMin = 0.4f;

    State current;

    void Awake() => SetState(State.Disconnected);

    void Update() {
        if (current == State.Connecting && dot) {
            float a = Mathf.Lerp(pulseMin, 1f, (Mathf.Sin(Time.time * pulseSpeed) + 1f) * 0.5f);
            var c = dot.color;
            c.a = a;
            dot.color = c;
        }
    }

    public void SetState(State state, string customLabel = null) {
        current = state;
        Color c = disconnectedColor;
        string text = "Disconnected";

        switch (state) {
            case State.Connecting:   c = connectingColor;   text = "Connecting…"; break;
            case State.Connected:    c = connectedColor;    text = "Connected";   break;
            case State.Error:        c = errorColor;        text = "Error";       break;
        }

        if (dot)   dot.color = c;
        if (label) label.text = customLabel ?? text;
    }
}

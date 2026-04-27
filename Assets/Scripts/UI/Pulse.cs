using UnityEngine;

public class Pulse : MonoBehaviour {
    public float speed = 2f;
    public float amount = 0.03f;

    Vector3 baseScale;

    void OnEnable() {
        baseScale = transform.localScale;
    }

    void Update() {
        float s = 1f + Mathf.Sin(Time.time * speed) * amount;
        transform.localScale = baseScale * s;
    }

    void OnDisable() {
        transform.localScale = baseScale;
    }
}

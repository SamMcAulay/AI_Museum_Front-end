using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[AddComponentMenu("UI/Effects/UI Gradient")]
public class UIGradient : BaseMeshEffect {
    public Color topColor    = Color.white;
    public Color bottomColor = Color.black;
    public bool  horizontal  = false;

    [Header("Optional Mid Stop")]
    public bool useMidColor = false;
    public Color midColor = Color.gray;
    [Range(0f, 1f)] public float midPoint = 0.5f;

    public override void ModifyMesh(VertexHelper vh) {
        if (!IsActive() || vh.currentVertCount == 0) return;

        var rect = graphic.rectTransform.rect;
        var verts = new List<UIVertex>();
        vh.GetUIVertexStream(verts);

        for (int i = 0; i < verts.Count; i++) {
            var v = verts[i];
            float t = horizontal
                ? Mathf.InverseLerp(rect.xMin, rect.xMax, v.position.x)
                : Mathf.InverseLerp(rect.yMin, rect.yMax, v.position.y);

            Color c;
            if (useMidColor) {
                c = t < midPoint
                    ? Color.Lerp(bottomColor, midColor, t / Mathf.Max(0.0001f, midPoint))
                    : Color.Lerp(midColor, topColor, (t - midPoint) / Mathf.Max(0.0001f, 1f - midPoint));
            } else {
                c = Color.Lerp(bottomColor, topColor, t);
            }

            v.color *= c;
            verts[i] = v;
        }

        vh.Clear();
        vh.AddUIVertexTriangleStream(verts);
    }
}

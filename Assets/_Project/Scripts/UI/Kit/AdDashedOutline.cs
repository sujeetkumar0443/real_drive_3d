using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>Draws a dashed rectangle outline as ONE mesh (no sprite, no per-frame work; rebuilt only when the rect changes). Dashes restart on every edge so each corner is closed.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class AdDashedOutline : MaskableGraphic
    {
        public float thickness = 2.5f, dash = 11f, gap = 7f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect(); float h = thickness * 0.5f;
            float x0 = r.xMin + h, x1 = r.xMax - h, y0 = r.yMin + h, y1 = r.yMax - h;
            Edge(vh, x0, y0, x1, y0, true); Edge(vh, x0, y1, x1, y1, true);
            Edge(vh, x0, y0, x0, y1, false); Edge(vh, x1, y0, x1, y1, false);
        }

        void Edge(VertexHelper vh, float ax, float ay, float bx, float by, bool horizontal)
        {
            float len = horizontal ? bx - ax : by - ay; if (len <= 0f) return;
            int n = Mathf.Max(1, Mathf.RoundToInt((len + gap) / (dash + gap)));
            float d = n == 1 ? len : (len - (n - 1) * gap) / n, step = d + gap, h = thickness * 0.5f;
            for (int i = 0; i < n; i++)
            {
                float s = i * step, e = s + d;
                if (horizontal) Quad(vh, ax + s, ay - h, ax + e, ay + h); else Quad(vh, ax - h, ay + s, ax + h, ay + e);
            }
        }

        void Quad(VertexHelper vh, float x0, float y0, float x1, float y1)
        {
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(x0, y0), color, Vector2.zero); vh.AddVert(new Vector3(x0, y1), color, Vector2.zero);
            vh.AddVert(new Vector3(x1, y1), color, Vector2.zero); vh.AddVert(new Vector3(x1, y0), color, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i + 2, i + 3, i);
        }
    }
}

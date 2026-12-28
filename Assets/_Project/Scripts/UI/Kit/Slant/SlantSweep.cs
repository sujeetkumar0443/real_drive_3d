using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// The light sweep over a glass panel or card: a soft band, cut to the slanted shape of its rect by geometry. No mask (a mask costs two extra draw calls and breaks the batch); the mesh is only rebuilt while the band is crossing.
    /// The gold main buttons keep <see cref="UIShimmer"/>, which has its own limits and tests.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SlantSweep : MaskableGraphic, ISlantTimed
    {
        const float Tilt = 0.404f;   // tan 22 degrees
        public float slant, width = 112f, start, period = 4f, duration = 0.7f;
        float _k = -1f;
        static readonly Vector2[] A = new Vector2[12], B = new Vector2[12];
        public float Progress => _k;

        public void Step(float time)
        {
            float t = time - start, k = !UIShimmer.Enabled || t < 0f ? -1f : Mathf.Repeat(t, period) / duration; if (k > 1f) k = -1f;
            if (Mathf.Approximately(k, _k)) return;
            _k = k; SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); if (_k < 0f) return;
            var r = rectTransform.rect; float lean = r.height * Tilt, x = Mathf.Lerp(r.xMin - width - lean, r.xMax + lean, _k), half = width * 0.5f;
            Half(vh, r, x, x + half, lean, 0f, 1f); Half(vh, r, x + half, x + width, lean, 1f, 0f);
        }

        /// <summary>One half of the band (alpha a0 to a1 from left to right), clipped by the left and right edge of the plate.</summary>
        void Half(VertexHelper vh, Rect r, float x0, float x1, float lean, float a0, float a1)
        {
            A[0] = new Vector2(x0, r.yMin); A[1] = new Vector2(x0 + lean, r.yMax); A[2] = new Vector2(x1 + lean, r.yMax); A[3] = new Vector2(x1, r.yMin);
            int n = Clip(A, 4, B, r, r.xMin, 1f); n = Clip(B, n, A, r, r.xMax - slant, -1f); if (n < 3) return;
            int at = vh.currentVertCount;
            for (int i = 0; i < n; i++)
            {
                float along = (A[i].x - lean * (A[i].y - r.yMin) / r.height - x0) / (x1 - x0); Color c = color; c.a *= Mathf.Lerp(a0, a1, along);
                vh.AddVert(A[i], c, new Vector2(0.5f, 0.5f));
            }
            for (int i = 2; i < n; i++) vh.AddTriangle(at, at + i - 1, at + i);
        }

        /// <summary>Keeps the part on the inner side of the slanted line that starts at `foot` on the bottom edge.</summary>
        int Clip(Vector2[] from, int n, Vector2[] to, Rect r, float foot, float side)
        {
            int m = 0; float Dist(Vector2 p) => side * (p.x - foot - slant * (p.y - r.yMin) / r.height);
            for (int i = 0; i < n; i++)
            {
                Vector2 a = from[i], b = from[(i + 1) % n]; float da = Dist(a), db = Dist(b);
                if (da >= 0f) to[m++] = a;
                if (da >= 0f != db >= 0f) to[m++] = Vector2.Lerp(a, b, da / (da - db));
            }
            return m;
        }
    }
}

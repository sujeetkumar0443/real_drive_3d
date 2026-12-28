using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// The road behind the level badges: ONE UI graphic (one draw call, vertex colours only, no texture). Soft shadow, light edge, dark asphalt and a gold dashed centre line that runs forward; the part after the current badge has a dimmer line.
    /// <see cref="SlantFx"/> steps it: the road draws itself from left to right when the screen opens, then only the dashes move. The curve is computed once and shared; a rebuild allocates nothing.
    /// The graphic's rect is the whole 1920x1080 content block (pivot top-left), so vertices are reference pixels with y pointing down.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LevelRoadGraphic : MaskableGraphic, ISlantTimed
    {
        public const int SamplesPerBadge = 14, Samples = (LevelSelectionFlow.PerPage - 1) * SamplesPerBadge + 1;
        public const float Dash = 22.5f, DashWidth = 5f, DashSpeed = 45f, EdgeWidth = 5f, ShadowWidth = 72.5f, ShadowDrop = 12.5f, RevealStart = 0.35f, RevealSeconds = 1.1f;
        static readonly Color Shadow = new Color(0f, 0f, 0f, 0.7f), Asphalt = SlantKit.Hex(0x191d26), Edge = SlantKit.Hex(0x8a919e), Gold = SlantKit.Hex(0xffc21a), GoldAhead = SlantKit.Hex(0xffc21a, 0.45f);

        static Vector2[] _p, _n; static float[] _len;   // points, normals, length up to each point
        float _completedT, _reveal = 1f, _shift;
        public int VertexCount { get; private set; }
        public float Reveal => _reveal;

        /// <summary>Badge index (0-9) up to which the centre line is bright; 0 or less = nothing.</summary>
        public void SetCompletedUpTo(float badgeIndex)
        {
            badgeIndex = Mathf.Clamp(badgeIndex, 0f, LevelSelectionFlow.PerPage - 1);
            if (Mathf.Approximately(badgeIndex, _completedT) && VertexCount > 0) return;
            _completedT = badgeIndex; SetVerticesDirty();
        }

        public float CompletedUpTo => _completedT;

        public void Step(float time) { _reveal = Mathf.Clamp01((time - RevealStart) / RevealSeconds); _shift = Mathf.Repeat(time * DashSpeed, 2f * Dash); SetVerticesDirty(); }

        static void Curve()
        {
            if (_p != null) return;
            var p = new Vector2[Samples]; _n = new Vector2[Samples]; _len = new float[Samples];
            for (int i = 0; i < Samples; i++) { float t = (float)i / SamplesPerBadge; p[i] = new Vector2(LevelSelectionFlow.RoadX(t), -LevelSelectionFlow.RoadY(t)); if (i > 0) _len[i] = _len[i - 1] + (p[i] - p[i - 1]).magnitude; }
            for (int i = 0; i < Samples; i++) { var d = (p[Mathf.Min(i + 1, Samples - 1)] - p[Mathf.Max(i - 1, 0)]).normalized; _n[i] = new Vector2(-d.y, d.x); }
            _p = p;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); Curve(); VertexCount = 0; if (_reveal <= 0f) return;
            float end = _len[Samples - 1] * _reveal, half = LevelSelectionFlow.RoadWidth * 0.5f;
            Ribbon(vh, end, ShadowWidth * 0.5f, Shadow, new Vector2(0f, -ShadowDrop)); Ribbon(vh, end, half, Edge, Vector2.zero); Ribbon(vh, end, half - EdgeWidth, Asphalt, Vector2.zero);

            float lit = _len[Mathf.Min(Samples - 1, Mathf.RoundToInt(_completedT * SamplesPerBadge))]; int seg = 0;
            for (float from = _shift - 2f * Dash; from < end; from += 2f * Dash)
            {
                float a = Mathf.Max(0f, from), b = Mathf.Min(end, from + Dash); if (b <= a) continue;
                while (seg < Samples - 2 && _len[seg + 1] < a) seg++;
                Vector2 pa = At(a, seg, out var na), pb = At(b, seg, out var nb); na *= DashWidth * 0.5f; nb *= DashWidth * 0.5f; var c = (a + b) * 0.5f <= lit ? Gold : GoldAhead; int k = vh.currentVertCount;
                Add(vh, pa + na, c); Add(vh, pa - na, c); Add(vh, pb + nb, c); Add(vh, pb - nb, c); vh.AddTriangle(k, k + 2, k + 1); vh.AddTriangle(k + 1, k + 2, k + 3);
            }
            VertexCount = vh.currentVertCount;
        }

        static Vector2 At(float d, int seg, out Vector2 normal)
        {
            while (seg < Samples - 2 && _len[seg + 1] < d) seg++;
            float k = Mathf.InverseLerp(_len[seg], _len[seg + 1], d); normal = Vector2.Lerp(_n[seg], _n[seg + 1], k); return Vector2.Lerp(_p[seg], _p[seg + 1], k);
        }

        static void Ribbon(VertexHelper vh, float end, float half, Color c, Vector2 shift)
        {
            int at = vh.currentVertCount, rows = 0;
            for (int i = 0; i < Samples; i++)
            {
                bool last = _len[i] >= end; Vector2 p = _p[i], n = _n[i]; if (last && i > 0) p = At(end, i - 1, out n);
                Add(vh, p + shift + n * half, c); Add(vh, p + shift - n * half, c); rows++; if (last) break;
            }
            for (int i = 0; i < rows - 1; i++) { int k = at + i * 2; vh.AddTriangle(k, k + 2, k + 1); vh.AddTriangle(k + 1, k + 2, k + 3); }
        }

        static void Add(VertexHelper vh, Vector2 pos, Color c) => vh.AddVert(pos, c, Vector2.zero);
    }
}

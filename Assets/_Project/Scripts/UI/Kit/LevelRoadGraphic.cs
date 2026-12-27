using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// The road behind the level badges: ONE UI graphic (one draw call, vertex colours only, no texture). Dark asphalt strip with a darker outline and a white dashed centre line;
    /// the part up to the current badge gets a glowing yellow line. The mesh is rebuilt only when <see cref="SetCompletedUpTo"/> changes the value (page change), never per frame.
    /// The graphic's rect is the whole 1920x1080 content block (pivot top-left), so vertices are reference pixels with y pointing down.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LevelRoadGraphic : MaskableGraphic
    {
        public const int SamplesPerBadge = 14;
        public const float DashLength = 24f, DashGap = 20f, DashWidth = 5f, OutlineExtra = 12f, GlowWidth = 40f;
        static readonly Color Outline = new Color(0.02f, 0.04f, 0.09f, 0.95f), Asphalt = new Color(0.17f, 0.21f, 0.29f, 0.97f), Edge = new Color(0.29f, 0.35f, 0.46f, 0.97f);
        static readonly Color White = new Color(0.95f, 0.97f, 1f, 0.85f), Yellow = new Color(1f, 0.86f, 0.22f, 1f), YellowGlow = new Color(1f, 0.8f, 0.15f, 0.4f);

        float _completedT;
        public int VertexCount { get; private set; }

        /// <summary>Badge index (0-9) up to which the road is lit yellow; 0 or less = nothing lit.</summary>
        public void SetCompletedUpTo(float badgeIndex)
        {
            badgeIndex = Mathf.Clamp(badgeIndex, 0f, LevelSelectionFlow.PerPage - 1);
            if (Mathf.Approximately(badgeIndex, _completedT) && VertexCount > 0) return;
            _completedT = badgeIndex; SetVerticesDirty();
        }

        public float CompletedUpTo => _completedT;

        static Vector2 Point(float t) => new Vector2(LevelSelectionFlow.RoadX(t), -LevelSelectionFlow.RoadY(t));   // local space: y down in the design, up in the rect

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            int n = (LevelSelectionFlow.PerPage - 1) * SamplesPerBadge + 1;
            float tMax = LevelSelectionFlow.PerPage - 1;
            var p = new Vector2[n]; var nr = new Vector2[n];
            for (int i = 0; i < n; i++) p[i] = Point(tMax * i / (n - 1));
            for (int i = 0; i < n; i++)
            {
                Vector2 d = (i == 0 ? p[1] - p[0] : i == n - 1 ? p[n - 1] - p[n - 2] : p[i + 1] - p[i - 1]).normalized;
                nr[i] = new Vector2(-d.y, d.x);
            }
            float half = LevelSelectionFlow.RoadWidth * 0.5f;
            Ribbon(vh, p, nr, half + OutlineExtra * 0.5f, Outline, n);
            Ribbon(vh, p, nr, half, Edge, n);
            Ribbon(vh, p, nr, half - 3f, Asphalt, n);
            int lit = Mathf.Min(n - 1, Mathf.RoundToInt(_completedT * SamplesPerBadge));
            if (lit > 0) Ribbon(vh, p, nr, GlowWidth * 0.5f, YellowGlow, lit + 1);

            // dashed centre line, white; yellow and a little thicker over the lit part
            float cursor = 0f;
            for (int i = 0; i < n - 1; i++)
            {
                Vector2 a = p[i], b = p[i + 1]; float len = (b - a).magnitude; if (len < 0.001f) continue;
                Vector2 dir = (b - a) / len, side = new Vector2(-dir.y, dir.x);
                bool isLit = i < lit; float w = (isLit ? DashWidth + 2f : DashWidth) * 0.5f; var col = isLit ? Yellow : White;
                float s = 0f;
                while (s < len)
                {
                    float cyc = Mathf.Repeat(cursor + s, DashLength + DashGap);
                    if (cyc < DashLength) { float e = Mathf.Min(len, s + (DashLength - cyc)); Quad(vh, a + dir * s, a + dir * e, side * w, col); s = e; }
                    else s += DashLength + DashGap - cyc;
                }
                cursor += len;
            }
            VertexCount = vh.currentVertCount;
        }

        static void Ribbon(VertexHelper vh, Vector2[] p, Vector2[] nr, float half, Color c, int count)
        {
            int baseIdx = vh.currentVertCount;
            for (int i = 0; i < count; i++) { AddVert(vh, p[i] + nr[i] * half, c); AddVert(vh, p[i] - nr[i] * half, c); }
            for (int i = 0; i < count - 1; i++) { int k = baseIdx + i * 2; vh.AddTriangle(k, k + 2, k + 1); vh.AddTriangle(k + 1, k + 2, k + 3); }
        }

        static void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 off, Color c)
        {
            int k = vh.currentVertCount;
            AddVert(vh, a + off, c); AddVert(vh, a - off, c); AddVert(vh, b + off, c); AddVert(vh, b - off, c);
            vh.AddTriangle(k, k + 2, k + 1); vh.AddTriangle(k + 1, k + 2, k + 3);
        }

        static void AddVert(VertexHelper vh, Vector2 pos, Color c) { vh.AddVert(pos, c * 1f, Vector2.zero); }
    }
}

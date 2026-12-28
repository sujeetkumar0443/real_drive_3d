using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>Level Complete: gold and white paper falling once: one mesh, no particle system, no allocation. The same 90 pieces every time. Numbers are layout pixels (1536x864).</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SlantConfetti : MaskableGraphic, ISlantTimed
    {
        public const int Count = 90; public const float Start = 1.6f, Life = 5f, FadeSeconds = 0.8f; const float W = 1536f, H = 864f;
        struct Piece { public float x, y, speed, sway, phase, turn; public int colour; }
        static readonly Color32[] Colours = { new Color32(0xff, 0xd4, 0x4a, 255), new Color32(0xff, 0xf3, 0xb0, 255), new Color32(0xff, 0x9a, 0x1f, 255), new Color32(255, 255, 255, 255) };
        static Piece[] _pieces; float _time = -1f; bool _drawn;

        static Piece[] Pieces()
        {
            if (_pieces != null) return _pieces;
            long r = 11; float R() { r = r * 16807 % 2147483647; return r / 2147483647f; }
            _pieces = new Piece[Count];
            for (int i = 0; i < Count; i++) _pieces[i] = new Piece { x = R() * W, y = R() * H, speed = 0.6f + R() * 0.8f, sway = 1.5f + R() * 2.5f, phase = R() * 6.28f, turn = 2f + R() * 6f, colour = i % Colours.Length };
            return _pieces;
        }

        /// <summary>Something is in the air `time` seconds after the screen appeared.</summary>
        public static bool Falling(float time) => time > Start && time < Start + Life + FadeSeconds + 0.5f;

        public void Step(float time) { _time = time; if (Falling(time) || _drawn) SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); _drawn = false; if (!Falling(_time)) return;
            var r = rectTransform.rect; var p = Pieces(); float sx = r.width / W, sy = r.height / H;
            for (int i = 0; i < Count; i++)
            {
                var q = p[i]; float d = _time - Start - (i % 10) * 0.05f; if (d <= 0f) continue;
                float alpha = Mathf.Clamp01(1f - (d - Life) / FadeSeconds); if (alpha <= 0f) continue;
                float y = q.y * 0.4f - 200f + d * 220f * q.speed; if (y < -10f || y > H + 10f) continue;
                float x = q.x + 30f * Mathf.Sin(d * q.sway + q.phase), a = d * q.turn + q.phase, w = 10f * sy * 0.5f, h = (5f + 3f * Mathf.Sin(a * 1.7f)) * sy * 0.5f;
                var c = new Vector2(r.xMin + x * sx, r.yMax - y * sy); Vector2 u = new Vector2(Mathf.Cos(a), Mathf.Sin(a)), v = new Vector2(-u.y, u.x); u *= w; v *= h;
                Color32 col = Colours[q.colour]; col.a = (byte)(alpha * 255f); int at = vh.currentVertCount;
                vh.AddVert(c - u - v, col, Vector2.zero); vh.AddVert(c - u + v, col, Vector2.zero); vh.AddVert(c + u + v, col, Vector2.zero); vh.AddVert(c + u - v, col, Vector2.zero);
                vh.AddTriangle(at, at + 1, at + 2); vh.AddTriangle(at, at + 2, at + 3); _drawn = true;
            }
        }
    }
}

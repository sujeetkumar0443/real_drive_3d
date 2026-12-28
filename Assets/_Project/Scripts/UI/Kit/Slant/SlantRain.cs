using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>Level Failed: slanted rain over the night picture: one mesh, no allocation. Numbers are layout pixels (1536x864).</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SlantRain : MaskableGraphic, ISlantTimed
    {
        public const int Count = 260; const float W = 1536f, H = 864f;
        struct Drop { public float x, y, speed; }
        static Drop[] _drops; float _time = -1f;

        static Drop[] Drops()
        {
            if (_drops != null) return _drops;
            long r = 23; float R() { r = r * 16807 % 2147483647; return r / 2147483647f; }
            _drops = new Drop[Count];
            for (int i = 0; i < Count; i++) _drops[i] = new Drop { x = R() * W * 1.15f, y = R() * H, speed = 0.5f + R() };
            return _drops;
        }

        public void Step(float time) { _time = time; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); if (_time < 0f) return;
            var r = rectTransform.rect; var d = Drops(); float sx = r.width / W, sy = r.height / H;
            for (int i = 0; i < Count; i++)
            {
                var q = d[i]; float y = Mathf.Repeat(q.y + _time * 900f * q.speed, H), x = Mathf.Repeat(q.x - _time * 120f * q.speed, W * 1.15f), len = 24f * q.speed;
                Vector2 a = new Vector2(r.xMin + x * sx, r.yMax - y * sy), b = a + new Vector2(-len * 0.133f * sx, -len * sy), n = new Vector2(0.8f * sy, 0f); int at = vh.currentVertCount; Color head = color, tail = color; tail.a *= 0.2f;
                vh.AddVert(a - n, tail, Vector2.zero); vh.AddVert(a + n, tail, Vector2.zero); vh.AddVert(b + n, head, Vector2.zero); vh.AddVert(b - n, head, Vector2.zero);
                vh.AddTriangle(at, at + 1, at + 2); vh.AddTriangle(at, at + 2, at + 3);
            }
        }
    }
}

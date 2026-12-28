using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>Slowly rising warm light dots over the whole screen: one mesh, no particle system, no allocation. The same 46 dots every time.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SlantParticles : MaskableGraphic, ISlantTimed
    {
        public const int Count = 46; const float Loop = 8f, W = 1536f, H = 864f, Unit = 1.25f;
        struct Dot { public float x, y, size, phase, alpha; public int speed; }

        public Sprite dot;
        [Range(0f, 1f)] public float strength = 1f;
        float _time = -1f; static Dot[] _dots;
        public override Texture mainTexture => dot != null ? dot.texture : base.mainTexture;

        static Dot[] Dots()
        {
            if (_dots != null) return _dots;
            long r = 7; float R() { r = r * 16807 % 2147483647; return r / 2147483647f; }
            _dots = new Dot[Count];
            for (int i = 0; i < Count; i++) _dots[i] = new Dot { x = R() * W, y = R() * H, size = 0.6f + R() * 2.2f, speed = 1 + (int)(R() * 2f), phase = R() * 6.28f, alpha = 0.15f + R() * 0.55f };
            return _dots;
        }

        public void Step(float time) { _time = time; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); if (_time < 0f || dot == null) return;
            var r = rectTransform.rect; var uv = UnityEngine.Sprites.DataUtility.GetOuterUV(dot); float show = strength * Mathf.Clamp01(_time / 1.5f), turn = 2f * Mathf.PI * _time / Loop; var d = Dots();
            for (int i = 0; i < Count; i++)
            {
                var q = d[i]; float y = Mathf.Repeat(q.y - _time / Loop * H * q.speed * 0.5f, H) / H, x = q.x / W, s = q.size * 3f * Unit;
                var c = new Vector2(r.xMin + x * r.width + 18f * Unit * Mathf.Sin(turn * q.speed + q.phase), r.yMax - y * r.height); Color col = color; col.a *= q.alpha * show; int at = vh.currentVertCount;
                vh.AddVert(new Vector3(c.x - s, c.y - s), col, new Vector2(uv.x, uv.y)); vh.AddVert(new Vector3(c.x - s, c.y + s), col, new Vector2(uv.x, uv.w));
                vh.AddVert(new Vector3(c.x + s, c.y + s), col, new Vector2(uv.z, uv.w)); vh.AddVert(new Vector3(c.x + s, c.y - s), col, new Vector2(uv.z, uv.y));
                vh.AddTriangle(at, at + 1, at + 2); vh.AddTriangle(at, at + 2, at + 3);
            }
        }
    }
}

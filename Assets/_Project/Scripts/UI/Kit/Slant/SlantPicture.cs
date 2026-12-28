using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// A picture in the slanted shape of a card: covers its rect without being stretched, slowly breathes (zoom), darkens towards the bottom so the text stays readable, soft edges. One mesh, no mask.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SlantPicture : MaskableGraphic, ISlantTimed
    {
        const float Feather = 1.2f, Period = 8f;
        static readonly float[] Rows = { 0f, 0.24f, 0.5f, 1f };

        [SerializeField] Sprite _sprite;
        public float slant, phase;
        [Tooltip("Which part stays visible when the picture is cropped (0..1, y up).")] public Vector2 focus = new Vector2(0.5f, 0.5f);
        [Tooltip("Brightness of the picture at the bottom edge and at a quarter of the height.")] public float bottomLight = 0.05f, quarterLight = 0.45f;
        float _zoom = 1.03f;

        public Sprite sprite { get => _sprite; set { if (_sprite == value) return; _sprite = value; SetAllDirty(); } }
        public override Texture mainTexture => _sprite != null ? _sprite.texture : base.mainTexture;
        public float Zoom => _zoom;

        public void Step(float time)
        {
            float z = 1.03f + 0.025f * (1f - Mathf.Cos(2f * Mathf.PI * (time / Period + phase)));
            if (Mathf.Abs(z - _zoom) < 0.0002f) return;
            _zoom = z; SetVerticesDirty();
        }

        /// <summary>The part of the picture (0..1) that covers an area of `size` without stretching.</summary>
        public static Rect Crop(Vector2 size, float pictureAspect, Vector2 focus, float zoom)
        {
            float area = size.x / Mathf.Max(size.y, 0.01f); var part = area > pictureAspect ? new Vector2(1f, pictureAspect / area) : new Vector2(area / pictureAspect, 1f);
            var full = new Vector2((1f - part.x) * focus.x, (1f - part.y) * focus.y); var centre = full + part * 0.5f; part /= zoom;
            return new Rect(centre - part * 0.5f, part);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); if (_sprite == null) return;
            var r = rectTransform.rect; if (r.width <= 0f || r.height <= 0f) return;
            var uv = UnityEngine.Sprites.DataUtility.GetOuterUV(_sprite); var crop = Crop(r.size, _sprite.rect.width / _sprite.rect.height, focus, _zoom);
            for (int y = 0; y < Rows.Length + 2; y++)
            {
                bool lower = y == 0, upper = y == Rows.Length + 1; float v = lower ? 0f : upper ? 1f : Rows[y - 1];
                float py = Mathf.Lerp(r.yMin, r.yMax, v) + (lower ? -Feather : upper ? Feather : 0f), light = v <= 0f ? bottomLight : v < 0.3f ? quarterLight : 1f;
                float left = r.xMin + slant * v, right = r.xMax - slant * (1f - v);
                for (int x = 0; x < 4; x++)
                {
                    float px = x == 0 ? left - Feather : x == 1 ? left : x == 2 ? right : right + Feather;
                    var c = new Color(color.r * light, color.g * light, color.b * light, lower || upper || x == 0 || x == 3 ? 0f : color.a);
                    float u = crop.x + crop.width * (px - r.xMin) / r.width, w = crop.y + crop.height * (py - r.yMin) / r.height;
                    vh.AddVert(new Vector3(px, py), c, new Vector2(Mathf.Lerp(uv.x, uv.z, u), Mathf.Lerp(uv.y, uv.w, w)));
                }
            }
            for (int y = 0; y < Rows.Length + 1; y++) for (int x = 0; x < 3; x++) { int k = y * 4 + x; vh.AddTriangle(k, k + 4, k + 5); vh.AddTriangle(k, k + 5, k + 1); }
        }
    }
}

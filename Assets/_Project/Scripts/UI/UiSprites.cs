using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>Small procedural white sprites (arrow, disc), generated once. PLACEHOLDER art: tinted through Image.color.</summary>
    public static class UiSprites
    {
        static Sprite _arrow, _disc;

        /// <summary>Arrow pointing up.</summary>
        public static Sprite Arrow
        {
            get
            {
                if (_arrow != null) return _arrow;
                const int n = 64; var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float fx = (x + 0.5f) / n - 0.5f, fy = (y + 0.5f) / n;   // fx -0.5..0.5, fy 0..1 (up)
                        bool shaft = Mathf.Abs(fx) < 0.11f && fy > 0.05f && fy < 0.58f;
                        bool head = fy >= 0.5f && fy < 0.97f && Mathf.Abs(fx) < (0.97f - fy) * 0.55f;
                        px[y * n + x] = shaft || head ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                    }
                _arrow = Make(px, n, "UiArrow");
                return _arrow;
            }
        }

        public static Sprite Disc
        {
            get
            {
                if (_disc != null) return _disc;
                const int n = 32; var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float fx = (x + 0.5f) / n - 0.5f, fy = (y + 0.5f) / n - 0.5f; float d = Mathf.Sqrt(fx * fx + fy * fy);
                        byte a = (byte)(255f * Mathf.Clamp01((0.5f - d) * n * 0.5f));
                        px[y * n + x] = new Color32(255, 255, 255, a);
                    }
                _disc = Make(px, n, "UiDisc");
                return _disc;
            }
        }

        static Sprite Make(Color32[] px, int n, string name)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(px); t.Apply(false, true);
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        }
    }
}

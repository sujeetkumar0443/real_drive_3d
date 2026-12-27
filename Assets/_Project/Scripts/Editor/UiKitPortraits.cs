using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Original placeholder driver busts for the gender screen, drawn with the kit painter (flat shapes, dark outline). Three layers per gender so the avatar colour can tint them at runtime:
    /// jacket (grey, tinted with the avatar colour), skin (fixed colours, on top of the jacket) and hair (grey, tinted darker). Replaceable per card through GenderCardView.portraitSprite.
    /// </summary>
    public static class UiKitPortraits
    {
        const int S = 256;
        static bool Ell(float u, float v, float cx, float cy, float rx, float ry) { float a = (u - cx) / rx, b = (v - cy) / ry; return a * a + b * b <= 1f; }
        static bool Bx(float u, float v, float cx, float cy, float hw, float hh) => Mathf.Abs(u - cx) <= hw && Mathf.Abs(v - cy) <= hh;
        static Color G(float g) => new Color(g, g, g, 1f);

        public static Texture2D Make(string name)
        {
            bool f = name.EndsWith("_f");
            Texture2D raw = name.StartsWith("portrait_jacket") ? Jacket(f) : name.StartsWith("portrait_skin") ? Skin(f) : Hair(f);
            var o = UiKitPaint.Outlined(raw, 3, UiKitPaint.Navy);
            Object.DestroyImmediate(raw);
            return o;
        }

        static Texture2D Jacket(bool f)
        {
            float rx = f ? 0.40f : 0.46f, ry = f ? 0.36f : 0.40f;
            return UiKitPaint.Paint(S, S, (x, y) =>
            {
                float u = x / S, v = y / S;
                bool collar = Ell(u, v, 0.5f, 0.335f, 0.2f, 0.08f);
                bool body = Ell(u, v, 0.5f, 0f, rx, ry);
                if (!body && !collar) return UiKitPaint.Clear;
                if (collar && v > 0.28f) return G(1f);                                  // racing collar: lightest band
                float g = Mathf.Lerp(0.68f, 0.95f, Mathf.Clamp01(v / ry));
                if ((v > 0.13f && v < 0.16f) || (v > 0.19f && v < 0.205f)) g = 0.4f;    // chest stripes
                return G(g);
            });
        }

        static Texture2D Skin(bool f)
        {
            Color skin = new Color(0.96f, 0.77f, 0.62f), neck = new Color(0.84f, 0.62f, 0.5f), dark = UiKitPaint.Navy;
            float rx = f ? 0.155f : 0.17f, ry = f ? 0.19f : 0.2f;
            return UiKitPaint.Paint(S, S, (x, y) =>
            {
                float u = x / S, v = y / S;
                bool eyes = Ell(u, v, 0.5f - 0.066f, 0.6f, 0.017f, 0.024f) || Ell(u, v, 0.5f + 0.066f, 0.6f, 0.017f, 0.024f);
                bool brows = !f ? (Bx(u, v, 0.5f - 0.066f, 0.645f, 0.03f, 0.007f) || Bx(u, v, 0.5f + 0.066f, 0.645f, 0.03f, 0.007f)) : false;
                bool mouth = Bx(u, v, 0.5f, 0.505f, f ? 0.028f : 0.034f, 0.006f);
                if (eyes || brows || mouth) return dark;
                if (Ell(u, v, 0.5f, 0.6f, rx, ry) || Ell(u, v, 0.5f - rx, 0.6f, 0.032f, 0.045f) || Ell(u, v, 0.5f + rx, 0.6f, 0.032f, 0.045f)) return skin;   // head + ears
                if (Bx(u, v, 0.5f, 0.38f, f ? 0.07f : 0.08f, 0.14f)) return neck;
                return UiKitPaint.Clear;
            });
        }

        static Texture2D Hair(bool f)
        {
            return UiKitPaint.Paint(S, S, (x, y) =>
            {
                float u = x / S, v = y / S;
                bool hair;
                if (!f)
                {
                    // short crop: cap over the head with a curved hairline, plus sideburns
                    bool cap = Ell(u, v, 0.5f, 0.64f, 0.195f, 0.215f) && v > 0.665f + 0.05f * Mathf.Abs(u - 0.5f) / 0.19f;
                    bool side = Bx(u, v, 0.5f - 0.152f, 0.645f, 0.014f, 0.04f) || Bx(u, v, 0.5f + 0.152f, 0.645f, 0.014f, 0.04f);
                    hair = cap || side;
                }
                else
                {
                    // long hair framing the face, falling to the shoulders, with a side fringe
                    bool big = Ell(u, v, 0.5f, 0.57f, 0.235f, 0.275f);
                    bool face = Ell(u, v, 0.5f, 0.585f, 0.152f, 0.175f);
                    bool neckGap = Mathf.Abs(u - 0.5f) < 0.1f && v < 0.47f;
                    bool fringe = v > 0.7f - 0.07f * (u - 0.5f) / 0.2f;
                    hair = big && ((!face && !neckGap) || (fringe && Ell(u, v, 0.5f, 0.6f, 0.17f, 0.2f)));
                }
                if (!hair) return UiKitPaint.Clear;
                return G(Mathf.Lerp(0.62f, 1f, Mathf.Clamp01((v - 0.3f) / 0.5f)));
            });
        }
    }
}

using RealDrive.UI;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>Procedural art of the gameplay HUD (our own, no outside images): dark glass pad with a light-blue border, soft shadow, ring, pill, bar, arc, needle, ground ring, light beam and the placeholder horn. 3x3 supersampled through <see cref="UiKitPaint.Paint"/>.</summary>
    public static class HudPaint
    {
        static readonly Color Clear = new Color(0f, 0f, 0f, 0f);
        static Color C(float r, float g, float b, float a) => new Color(r / 255f, g / 255f, b / 255f, a);

        /// <summary>Distance (px) from a point to the edge of a rounded rectangle, positive inside.</summary>
        static float Inside(float x, float y, float w, float h, float r, float inset = 0f)
        {
            float hw = w * 0.5f - inset, hh = h * 0.5f - inset, rr = Mathf.Max(0f, r - inset);
            float qx = Mathf.Abs(x - w * 0.5f) - (hw - rr), qy = Mathf.Abs(y - h * 0.5f) - (hh - rr);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - rr;
            return -outside;
        }

        /// <summary>The pad: vertical gradient (14,44,86,0.78) to (5,18,42,0.82), 3 px border (110,200,255,0.7).</summary>
        public static Texture2D Pad(int s, float radius) => UiKitPaint.Paint(s, s, (x, y) =>
        {
            float d = Inside(x, y, s, s, radius);
            if (d <= 0f) return Clear;
            if (d < 3f) return C(110, 200, 255, 0.7f);
            float u = Mathf.Clamp01(1f - y / s);   // 0 at the top
            return Color.Lerp(C(14, 44, 86, 0.78f), C(5, 18, 42, 0.82f), u);
        });

        /// <summary>Soft shadow: the pad shape inset by `inset` px, fading out over that distance.</summary>
        public static Texture2D Shadow(int s, float radius, float inset) => UiKitPaint.Paint(s, s, (x, y) =>
        {
            float d = Inside(x, y, s, s, radius + inset, inset);   // > 0 inside the pad rectangle
            float a = d >= 0f ? 0.5f : 0.5f * Mathf.Pow(Mathf.Clamp01(1f + d / inset), 2f);
            return a <= 0.002f ? Clear : new Color(0f, 0f, 0.03f, a);
        });

        public static Texture2D Ring(int s, float radius, float thickness) => UiKitPaint.Paint(s, s, (x, y) =>
        {
            float d = Inside(x, y, s, s, radius);
            if (d <= 0f || d >= thickness) return Clear;
            float a = Mathf.Clamp01(Mathf.Min(d, thickness - d) / 1.5f);
            return new Color(1f, 1f, 1f, a);
        });

        /// <summary>PROMPT_53: soft ring on the steering wheel's outer rim (white, tinted by the HUD).</summary>
        public static Texture2D WheelRim(int s) => UiKitPaint.Paint(s, s, (x, y) =>
        {
            float r = new Vector2(x - s * 0.5f, y - s * 0.5f).magnitude / s;
            float a = 1f - Mathf.Clamp01(Mathf.Abs(r - 0.482f) / 0.017f);
            return a <= 0f ? Clear : new Color(1f, 1f, 1f, a);
        });

        /// <summary>PROMPT_53: a tilted phone between two curved strokes (recalibrate tilt).</summary>
        public static Texture2D TiltIcon(int s) => UiKitPaint.Paint(s, s, (x, y) =>
        {
            float u = (x - s * 0.5f) / s, v = (y - s * 0.5f) / s;
            const float c = 0.9397f, sn = 0.3420f;   // 20 degrees
            float px = u * c + v * sn, py = -u * sn + v * c;
            // phone: rounded rectangle outline
            float dx = Mathf.Abs(px) - 0.28f, dy = Mathf.Abs(py) - 0.14f;
            float d = new Vector2(Mathf.Max(dx, 0f), Mathf.Max(dy, 0f)).magnitude + Mathf.Min(Mathf.Max(dx, dy), 0f) - 0.04f;
            float a = Mathf.Clamp01((0.028f - Mathf.Abs(d)) * s / 1.5f);
            // strokes above and below
            float r = Mathf.Sqrt(u * u + v * v), ang = Mathf.Abs(Mathf.Atan2(u, Mathf.Abs(v)) * Mathf.Rad2Deg);
            if (ang < 42f) a = Mathf.Max(a, Mathf.Clamp01((0.026f - Mathf.Abs(r - 0.41f)) * s / 1.5f));
            return a <= 0f ? Clear : new Color(1f, 1f, 1f, a);
        });

        public static Texture2D Pill(int w, int h) => UiKitPaint.Paint(w, h, (x, y) =>
        {
            float d = Inside(x, y, w, h, h * 0.5f);
            if (d <= 0f) return Clear;
            if (d < 2f) return C(90, 170, 235, 0.85f);
            return Color.Lerp(C(10, 28, 58, 0.92f), C(4, 12, 30, 0.92f), Mathf.Clamp01(1f - y / h));
        });

        // ---- PROMPT_63: distance plate, progress ring, slanted plate
        /// <summary>Solid dark blue rounded plate.</summary>
        public static Texture2D RoundPlate(int s, float radius) => UiKitPaint.Paint(s, s, (x, y) => Inside(x, y, s, s, radius) <= 0f ? Clear : Color.Lerp(C(11, 18, 48, 1f), C(17, 32, 78, 1f), y / s));
        public static Texture2D RoundPlateRing(int s, float radius, float thickness) => UiKitPaint.Paint(s, s, (x, y) => { float d = Inside(x, y, s, s, radius); return d <= 0f || d > thickness ? Clear : Color.white; });

        const float ZoneOuter = 0.485f, ZoneInner = 0.375f;
        static float Radius(float x, float y, int s) => new Vector2(x - s * 0.5f, y - s * 0.5f).magnitude / s;
        /// <summary>Dark disc with the grey track of the progress ring.</summary>
        public static Texture2D ZoneDisc(int s) => UiKitPaint.Paint(s, s, (x, y) => { float r = Radius(x, y, s); return r > 0.5f ? Clear : r > ZoneOuter ? C(10, 16, 38, 0.95f) : r > ZoneInner ? C(74, 82, 108, 0.95f) : C(14, 22, 52, 0.94f); });
        public static Texture2D ZoneRing(int s) => UiKitPaint.Paint(s, s, (x, y) => { float r = Radius(x, y, s); return r <= ZoneOuter && r >= ZoneInner ? Color.white : Clear; });
        public static Texture2D Person(int s) => UiKitPaint.Paint(s, s, (x, y) => { float u = x / s - 0.5f, v = y / s; bool head = new Vector2(u, v - 0.72f).magnitude < 0.20f, body = v > 0.10f && new Vector2(u / 0.36f, (v - 0.10f) / 0.36f).magnitude < 1f; return head || body ? Color.white : Clear; });
        /// <summary>Checkered flag on a pole: white, with the dark fields in the colour of the disc.</summary>
        public static Texture2D Flag(int s) => UiKitPaint.Paint(s, s, (x, y) =>
        {
            float u = x / s, v = y / s; if (u > 0.12f && u < 0.19f && v > 0.08f && v < 0.92f) return Color.white; if (u < 0.19f || u > 0.91f || v < 0.42f || v > 0.90f) return Clear;
            int a = (int)((u - 0.19f) / 0.18f), b = (int)((v - 0.42f) / 0.16f); return (a + b) % 2 == 0 ? Color.white : C(6, 10, 24, 1f);
        });
        /// <summary>A plate leaning to the right by `slant` pixels: ring = 0 the dark face, otherwise only a white border of that thickness.</summary>
        public static Texture2D Slanted(int w, int h, float slant, float ring) => UiKitPaint.Paint(w, h, (x, y) =>
        {
            float side = Mathf.Cos(Mathf.Atan2(slant, h)), left = (x - slant * y / h) * side, right = (w - slant + slant * y / h - x) * side, d = Mathf.Min(Mathf.Min(left, right), Mathf.Min(y, h - y)); if (d <= 0f) return Clear;
            if (ring > 0f) return d < ring ? Color.white : Clear; return Color.Lerp(C(9, 14, 36, 0.96f), C(16, 27, 62, 0.96f), y / h);
        });

        // ---- PROMPT_64: map box and digital speedometer
        /// <summary>A smaller copy: every new pixel is the mean of the old ones under it (colours weighted by their opacity). Keeps the proportions, centred.</summary>
        public static Texture2D Scaled(Texture2D from, int w, int h)
        {
            var px = from.GetPixels(); int fw = from.width, fh = from.height; UnityEngine.Object.DestroyImmediate(from); var r = new Color[w * h]; float k = Mathf.Max(fw / (float)w, fh / (float)h), ox = (fw - w * k) * 0.5f, oy = (fh - h * k) * 0.5f;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    float a = 0f, cr = 0f, cg = 0f, cb = 0f, sum = 0f; float x0 = ox + x * k, y0 = oy + y * k, x1 = x0 + k, y1 = y0 + k;
                    for (int v = Mathf.FloorToInt(y0); v < y1; v++) for (int u = Mathf.FloorToInt(x0); u < x1; u++)
                        {
                            float part = (Mathf.Min(x1, u + 1) - Mathf.Max(x0, u)) * (Mathf.Min(y1, v + 1) - Mathf.Max(y0, v)); if (part <= 0f) continue; sum += part; if (u < 0 || v < 0 || u >= fw || v >= fh) continue; var c = px[v * fw + u]; a += c.a * part; cr += c.r * c.a * part; cg += c.g * c.a * part; cb += c.b * c.a * part;
                        }
                    r[y * w + x] = a > 1e-5f ? new Color(cr / a, cg / a, cb / a, a / sum) : Color.clear;
                }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false); t.SetPixels(r); t.Apply(); return t;
        }

        public const int DigitPad = 18;
        /// <summary>The ten digits of the kit (cells of 110 x 170 in a row) as 5 x 2 cells of 146 x 206, 0-4 above, with a thin dark edge and a soft blue light around them.</summary>
        public static Texture2D Digits(Texture2D row)
        {
            const int cw = 110, ch = 170; int w = cw + 2 * DigitPad, h = ch + 2 * DigitPad; var src = row.GetPixels(); int sw = row.width; UnityEngine.Object.DestroyImmediate(row); var t = new Texture2D(5 * w, 2 * h, TextureFormat.RGBA32, false); var px = new Color[5 * w * 2 * h];
            for (int d = 0; d < 10; d++)
            {
                float A(int x, int y) { x -= DigitPad; y -= DigitPad; return x < 0 || y < 0 || x >= cw || y >= ch ? 0f : src[y * sw + d * cw + x].a; }
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                    {
                        float near = 99f; for (int v = -18; v <= 18; v += 2) for (int u = -18; u <= 18; u += 2) { float l = Mathf.Sqrt(u * u + v * v); if (l < near && A(x + u, y + v) > 0.5f) near = l; }
                        float halo = 0.42f * Mathf.Pow(Mathf.Clamp01(1f - near / 18f), 1.9f), a = A(x, y), all = a + halo * (1f - a); var glow = Color.Lerp(C(16, 86, 140, 1f), C(30, 150, 225, 1f), Mathf.Clamp01((near - 2f) / 9f));
                        var c = all > 1e-4f ? (Color.white * a + glow * (halo * (1f - a))) / all : Color.clear; c.a = all; px[((d < 5 ? h : 0) + y) * 5 * w + d % 5 * w + x] = c;
                    }
            }
            t.SetPixels(px); t.Apply(); return t;
        }

        /// <summary>One block of the arc (11.6 x 16 of 28 x 32) with a faint light around it; white, tinted by the HUD.</summary>
        public static Texture2D SpeedBlock(int w, int h) => UiKitPaint.Paint(w, h, (x, y) =>
        {
            float hx = w * 0.5f * SpeedArc.BlockWidth / SpeedArc.PictureWidth, hy = h * 0.25f, dx = Mathf.Abs(x - w * 0.5f) - hx, dy = Mathf.Abs(y - h * 0.5f) - hy; if (dx <= 0f && dy <= 0f) return Color.white;
            float d = new Vector2(Mathf.Max(0f, dx), Mathf.Max(0f, dy)).magnitude; return new Color(1f, 1f, 1f, 0.24f * Mathf.Pow(Mathf.Clamp01(1f - d / 15f), 2f));
        });
        /// <summary>Soft dark shade behind the speedometer, without an edge.</summary>
        public static Texture2D SpeedShade(int w, int h) => UiKitPaint.Paint(w, h, (x, y) =>
        {
            float u = (x / w - 0.5f) * 2f, v = (y / h - 0.5f) * 2f, r = Mathf.Pow(Mathf.Pow(Mathf.Abs(u), 2.4f) + Mathf.Pow(Mathf.Abs(v), 2.4f), 1f / 2.4f), k = Mathf.Clamp01((1f - r) / 0.62f); return new Color(0.02f, 0.03f, 0.07f, 0.66f * k * k * (3f - 2f * k));
        });
        public static Texture2D GearBox(int w, int h) => UiKitPaint.Paint(w, h, (x, y) => Inside(x, y, w, h, 15f) > 0f ? Color.white : Clear);

        /// <summary>Round orange icon with a white ring for a kind of place.</summary>
        public static Texture2D PlaceIcon(int s, MapPlaceKind kind) => UiKitPaint.Paint(s, s, (x, y) =>
        {
            float u = x / s * 2f - 1f, v = y / s * 2f - 1f, r = Mathf.Sqrt(u * u + v * v); if (r > 0.97f) return Clear; if (r > 0.82f) return Color.white; return Glyph(kind, u / 0.92f, v / 0.92f) ? Color.white : C(250, 146, 22, 1f);
        });
        static bool Box(float u, float v, float x0, float x1, float y0, float y1) => u >= x0 && u <= x1 && v >= y0 && v <= y1;
        static bool Dot(float u, float v, float x, float y, float r) => (u - x) * (u - x) + (v - y) * (v - y) <= r * r;
        static bool Star(float u, float v, float r) { float a = Mathf.Repeat(Mathf.Atan2(u, v) * Mathf.Rad2Deg + 36f, 72f) - 36f, l = Mathf.Sqrt(u * u + v * v), x = l * Mathf.Cos(a * Mathf.Deg2Rad), y = l * Mathf.Abs(Mathf.Sin(a * Mathf.Deg2Rad)), ix = r * 0.42f * 0.80902f, iy = r * 0.42f * 0.58779f; return (ix - r) * y - iy * (x - r) >= 0f; }
        static bool Glyph(MapPlaceKind kind, float u, float v)
        {
            float a = Mathf.Abs(u);
            switch (kind)
            {
                case MapPlaceKind.Fuel: return (Box(u, v, -0.42f, 0.14f, -0.48f, 0.52f) && !Box(u, v, -0.29f, 0.01f, 0.12f, 0.38f)) || Box(u, v, -0.52f, 0.24f, -0.6f, -0.46f) || Box(u, v, 0.30f, 0.41f, -0.36f, 0.30f) || Box(u, v, 0.12f, 0.41f, -0.36f, -0.25f);
                case MapPlaceKind.Hospital: return (a < 0.18f && Mathf.Abs(v) < 0.56f) || (a < 0.56f && Mathf.Abs(v) < 0.18f);
                case MapPlaceKind.Hotel: return Box(u, v, -0.62f, -0.49f, -0.42f, 0.36f) || Box(u, v, -0.62f, 0.62f, -0.24f, -0.04f) || Dot(u, v, -0.30f, 0.12f, 0.14f) || Box(u, v, -0.08f, 0.62f, -0.04f, 0.18f) || Box(u, v, 0.49f, 0.62f, -0.42f, -0.2f);
                case MapPlaceKind.Police: { float wide = v > 0f ? 0.48f : 0.48f * Mathf.Sqrt(Mathf.Max(0f, 1f - v * v / 0.4f)); return a < wide && v < 0.52f && !Star(u, v - 0.06f, 0.30f); }
                case MapPlaceKind.Clock: { float r = Mathf.Sqrt(u * u + v * v); return (r < 0.6f && r > 0.46f) || Box(u, v, -0.07f, 0.07f, -0.07f, 0.34f) || Box(u, v, -0.07f, 0.27f, -0.07f, 0.07f); }
                case MapPlaceKind.Fire: return Flame(u, v, 0.42f, 0.95f, -0.2f) && !Flame(u, v, 0.18f, 0.45f, -0.32f);
                case MapPlaceKind.Bus: return (Box(u, v, -0.44f, 0.44f, -0.38f, 0.5f) && !Box(u, v, -0.32f, 0.32f, 0.04f, 0.34f) && !Dot(u, v, -0.27f, -0.18f, 0.08f) && !Dot(u, v, 0.27f, -0.18f, 0.08f)) || (a > 0.2f && a < 0.37f && v < -0.36f && v > -0.54f);
                case MapPlaceKind.Train: return (a < 0.36f && v < 0.54f && v > -0.26f && !Box(u, v, -0.24f, 0.24f, 0.08f, 0.36f) && !Dot(u, v, 0f, -0.1f, 0.09f)) || (v <= -0.26f && v > -0.58f && Mathf.Abs(a - (0.22f - (v + 0.26f) * 0.8f)) < 0.07f);
                case MapPlaceKind.Airport: return (a < 0.09f && v < 0.6f && v > -0.55f) || (a < 0.62f && Mathf.Abs(v - (0.14f - a * 0.45f)) < 0.11f) || (a < 0.26f && Mathf.Abs(v - (-0.40f - a * 0.45f)) < 0.07f);
                case MapPlaceKind.Shop: { float r = Mathf.Sqrt(u * u + (v - 0.18f) * (v - 0.18f)); return (v < 0.2f && v > -0.52f && a < 0.42f + (0.2f - v) * 0.1f) || (v >= 0.18f && r < 0.32f && r > 0.2f); }
                case MapPlaceKind.School: return a / 0.68f + Mathf.Abs(v - 0.16f) / 0.32f < 1f || (a < 0.32f && v < -0.04f && v > -0.38f) || Box(u, v, 0.5f, 0.58f, -0.3f, 0.16f);
                default: return Star(u, v, 0.62f);
            }
        }
        static bool Flame(float u, float v, float half, float height, float mid) { if (v <= mid) return u * u + (v - mid) * (v - mid) < half * half; float t = (v - mid) / (height * 0.85f); return t < 1f && Mathf.Abs(u) < half * Mathf.Pow(1f - t, 0.75f) * (1f + 0.15f * t); }

        public static Texture2D MoodTrack(int w, int h) => UiKitPaint.Paint(w, h, (x, y) =>
        {
            float d = Inside(x, y, w, h, h * 0.5f);
            if (d <= 0f) return Clear;
            if (d < 1.6f) return C(72, 170, 240, 1f);
            return Color.Lerp(C(20, 46, 100, 1f), C(3, 10, 34, 1f), Mathf.Clamp01(y / h));   // darker at the top: a groove
        });

        public static Texture2D MoodFill(int w, int h) => UiKitPaint.Paint(w, h, (x, y) => Inside(x, y, w, h, h * 0.5f) > 0f ? Color.white : Clear);

        /// <summary>Over the coloured fill: a soft gloss in the upper part and a thin dark line along the bottom edge.</summary>
        public static Texture2D MoodGloss(int w, int h) => UiKitPaint.Paint(w, h, (x, y) =>
        {
            float d = Inside(x, y, w, h, h * 0.5f);
            if (d <= 0f) return Clear;
            float u = y / h;                                        // 0 bottom .. 1 top
            if (d < 1.8f && u < 0.5f) return new Color(0f, 0.04f, 0f, 0.45f);
            float gw = w - 10f, gh = h * 0.36f, gy = h * 0.55f;
            if (Inside(x - 5f, y - gy, gw, gh, gh * 0.5f) > 0f) return new Color(1f, 1f, 1f, Mathf.Lerp(0.12f, 0.42f, (y - gy) / gh));
            return Clear;
        });

        /// <summary>Full white ring (the HUD tints it and uses Image Filled Radial 360).</summary>
        public static Texture2D Arc(int s, float outer, float inner) => UiKitPaint.Paint(s, s, (x, y) =>
        {
            float cx = s * 0.5f, cy = s * 0.5f; float r = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
            if (r > outer || r < inner) return Clear;
            float edge = Mathf.Min(outer - r, r - inner);
            return new Color(1f, 1f, 1f, Mathf.Clamp01(edge / 1.2f));
        });

        /// <summary>Thin orange spike pointing up from the bottom; the HUD turns it around a pivot 10% above its base.</summary>
        public static Texture2D Needle(int w, int h) => UiKitPaint.Paint(w, h, (x, y) =>
        {
            float t = y / h;                                   // 0 base .. 1 tip
            float half = Mathf.Lerp(w * 0.42f, 1.2f, Mathf.Pow(t, 0.8f));
            float dx = Mathf.Abs(x - w * 0.5f);
            if (dx > half) return Clear;
            if (dx > half - 2f || t < 0.012f) return C(70, 28, 6, 1f);
            return Color.Lerp(C(255, 215, 130, 1f), C(255, 110, 20, 1f), t);
        });

        public static Texture2D GroundRing(int s) => UiKitPaint.Paint(s, s, (x, y) =>
        {
            float cx = s * 0.5f, cy = s * 0.5f; float r = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
            float outer = s * 0.48f, mid = s * 0.45f, inner = s * 0.40f;
            if (r > outer || r < inner) return Clear;
            float a = r >= mid ? Mathf.Clamp01((outer - r) / 1.5f) : Mathf.Clamp01((r - inner) / (mid - inner)) * 0.5f + 0.5f * Mathf.Clamp01((r - inner) / 3f);
            return new Color(1f, 1f, 1f, a);
        });

        /// <summary>Soft light beam: wide at the bottom, narrower at the top, brightest at the ground and fading up; soft sides.</summary>
        public static Texture2D Beam(int w, int h) => UiKitPaint.Paint(w, h, (x, y) =>
        {
            float t = y / h;                                   // 0 bottom .. 1 top
            float half = Mathf.Lerp(w * 0.5f, w * 0.3f, t);
            float dx = Mathf.Abs(x - w * 0.5f);
            if (dx >= half) return Clear;
            float side = 1f - dx / half;
            float a = Mathf.Pow(1f - t, 1.4f) * Mathf.Clamp01(side * 2.2f) * 0.85f;
            return new Color(1f, 1f, 1f, a);
        });

        /// <summary>PLACEHOLDER horn icon until icon_horn.png exists: a yellow megaphone with two sound arcs and a dark outline.</summary>
        public static Texture2D HornPlaceholder(int s)
        {
            bool Body(float u, float v)
            {
                if (u >= 0.10f && u <= 0.30f && v >= 0.38f && v <= 0.62f) return true;                 // mouthpiece
                if (u >= 0.16f && u <= 0.28f && v >= 0.18f && v <= 0.40f) return true;                 // handle
                if (u >= 0.30f && u <= 0.60f)                                                           // cone
                {
                    float k = (u - 0.30f) / 0.30f, half = Mathf.Lerp(0.10f, 0.30f, k);
                    if (Mathf.Abs(v - 0.5f) <= half) return true;
                }
                float dx = u - 0.58f, dy = v - 0.5f, r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                if (Mathf.Abs(ang) <= 38f && ((r >= 0.25f && r <= 0.30f) || (r >= 0.35f && r <= 0.40f))) return true;   // two sound arcs
                return false;
            }
            return UiKitPaint.Paint(s, s, (x, y) =>
            {
                float u = x / s, v = y / s;
                if (Body(u, v)) return Color.Lerp(C(255, 235, 110, 1f), C(255, 175, 20, 1f), 1f - v);
                float o = 4f / s;
                for (int i = 0; i < 8; i++) { float a = i * Mathf.PI / 4f; if (Body(u + Mathf.Cos(a) * o, v + Mathf.Sin(a) * o)) return C(60, 38, 0, 1f); }
                return Clear;
            });
        }
    }
}

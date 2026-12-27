using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Procedural painter for the game-style kit (Phase 17): slanted layered buttons, cut-corner frames, slanted pills / tracks.
    /// Layers from outside in: near-black outline, bright gradient rim, dark inner line, face (gradient + faint stripes + gloss), plus a 3D bottom band for buttons.
    /// 3x3 supersampled; pure functions, no scene access.
    /// </summary>
    public static class UiKitPaint
    {
        public static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        public struct Pal { public Color light, mid, dark; public Pal(string l, string m, string d) { light = Hex(l); mid = Hex(m); dark = Hex(d); } }

        public static readonly Dictionary<string, Pal> Pals = new Dictionary<string, Pal>
        {
            { "green", new Pal("#6BF7BD", "#14B87E", "#0A6B52") },
            { "orange", new Pal("#FFC27A", "#FF6A1F", "#A63A08") },
            { "yellow", new Pal("#FFF08A", "#FFB300", "#B36B00") },
            { "blue", new Pal("#7EC4FF", "#2A6BFF", "#10308F") },
            { "red", new Pal("#FF8A8A", "#E02A3A", "#7E0F1D") },
            { "indigo", new Pal("#A9A8FF", "#4B45D6", "#1E1878") },
            { "grey", new Pal("#C4CBD8", "#69748A", "#363E50") },
            { "pink", new Pal("#FF8FDA", "#D81B9A", "#7A0A5C") },
            { "purple", new Pal("#B48CFF", "#6A2FD0", "#351078") },
            { "gold", new Pal("#FFEFA0", "#F2B90C", "#9A6A00") },
            { "greygreen", new Pal("#B5CFC3", "#5F8575", "#33503F") },
        };

        public static readonly Color Black = Hex("#03070F"), Navy = Hex("#0B1730"), Navy2 = Hex("#02050C"), Clear = new Color(0, 0, 0, 0);

        public delegate Color Shade(float x, float y);

        public static Texture2D Paint(int w, int h, Shade f)
        {
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    for (int j = 0; j < 3; j++)
                        for (int i = 0; i < 3; i++)
                        {
                            Color c = f(x + (i + 0.5f) / 3f, y + (j + 0.5f) / 3f);
                            r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; a += c.a;
                        }
                    if (a <= 0f) { px[y * w + x] = new Color32(0, 0, 0, 0); continue; }
                    px[y * w + x] = new Color(r / a, g / a, b / a, a / 9f);
                }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(px); t.Apply();
            return t;
        }

        public sealed class Style
        {
            public float outline = 5, rim = 4, inner = 4;
            public Color rimA, rimB, rimC; public float rimMid = 0.3f;
            public Color innerA = Navy, innerB = Navy2;
            public Color faceA, faceB, faceC; public float faceMid = 0.55f;
            public float stripeAlpha, stripeOn = 9, stripeOff = 11, stripeDeg = 115;
            public float gloss, glossEnd = 0.06f, glossFrac = 0.45f;
            public float Total => outline + rim + inner;
        }

        static Color Grad3(Color a, Color b, Color c, float mid, float u) => u < mid ? Color.Lerp(a, b, u / mid) : Color.Lerp(b, c, (u - mid) / (1f - mid));

        static Color Layers(Style s, float d, float u, float lx, float x, float y, bool pressed)
        {
            u = Mathf.Clamp01(u);
            if (d < s.outline) return Black;
            if (d < s.outline + s.rim) return Grad3(s.rimA, s.rimB, s.rimC, s.rimMid, u);
            if (d < s.Total) return Color.Lerp(s.innerA, s.innerB, u);
            Color c = Grad3(s.faceA, s.faceB, s.faceC, s.faceMid, u);
            if (s.stripeAlpha > 0f)
            {
                float rad = s.stripeDeg * Mathf.Deg2Rad;
                float p = x * Mathf.Sin(rad) - y * Mathf.Cos(rad);
                if (Mathf.Repeat(p, s.stripeOn + s.stripeOff) < s.stripeOn) c = Color.Lerp(c, Color.white, s.stripeAlpha);
            }
            if (s.gloss > 0f && d > s.Total + 3f && u < s.glossFrac - 0.08f * lx)
                c = Color.Lerp(c, Color.white, Mathf.Lerp(s.gloss, s.glossEnd, Mathf.Clamp01(u / s.glossFrac)));
            if (pressed) c = Color.Lerp(c, Black, 0.12f);
            return new Color(c.r, c.g, c.b, 1f);
        }

        // ------------------------------------------------------------------ slanted (parallelogram)
        public static Style ButtonStyle(Pal p, float k, bool stripes = true) => new Style
        {
            outline = 5 * k, rim = 4 * k, inner = 4 * k,
            rimA = Color.white, rimB = p.light, rimC = p.dark, rimMid = 0.25f,
            faceA = p.light, faceB = p.mid, faceC = p.dark, faceMid = 0.55f,
            stripeAlpha = stripes ? 0.10f : 0f, stripeOn = 9, stripeOff = 11, stripeDeg = 115, gloss = 0.85f, glossEnd = 0.06f, glossFrac = 0.45f,
        };

        /// <summary>Core slanted painter. state 0 normal, 1 pressed (body moves down, band almost gone). `band` = height of the solid 3D bottom edge.</summary>
        public static Texture2D Slanted(int w, int h, float slant, float band, int state, Style st, Color bandColor)
        {
            const float margin = 1f;
            float bodyH = h - band - 2 * margin, hh = bodyH / 2f;
            float cyN = h - margin - hh, shift = state == 1 ? band * 0.8f : 0f, cy = cyN - shift, cyB = cyN - band;
            float cx = w / 2f, hw = w / 2f - margin - slant / 2f, shear = slant / (2f * hh), ca = 1f / Mathf.Sqrt(1f + shear * shear);
            return Paint(w, h, (x, y) =>
            {
                float xs = x - (y - cy) * shear;
                float d = Mathf.Min((hw - Mathf.Abs(xs - cx)) * ca, hh - Mathf.Abs(y - cy));
                if (d > 0f) return Layers(st, d, (cy + hh - y) / bodyH, (xs - cx) / hw, x, y, state == 1);
                if (band > 0f)
                {
                    float xb = x - (y - cyB) * shear;
                    float db = Mathf.Min((hw - Mathf.Abs(xb - cx)) * ca, hh - Mathf.Abs(y - cyB));
                    if (db > 0f) return db < st.outline ? Black : bandColor;
                }
                return Clear;
            });
        }

        /// <summary>Game button: state 0 normal, 1 pressed, 2 disabled (grey). k scales the layer thickness for small sprites.</summary>
        public static Texture2D Button(int w, int h, float slant, string variant, int state, float k = 1f, float bandPx = 8f)
        {
            var pal = Pals[state == 2 ? "grey" : variant];
            return Slanted(w, h, slant, bandPx * k, state == 1 ? 1 : 0, ButtonStyle(pal, k), Color.Lerp(pal.dark, Black, 0.45f));
        }

        public static Style FrameStyle(bool selected, float k = 1f) => new Style
        {
            outline = 4 * k, rim = 7 * k, inner = 4 * k,
            rimA = Hex(selected ? "#D2FFE6" : "#B9F4FF"), rimB = Hex(selected ? "#22D98A" : "#2A8CF0"), rimC = Hex(selected ? "#0A7A4E" : "#0B3A9A"), rimMid = 0.4f,
            innerA = Black, innerB = Black,
            faceA = Hex("#1D4090"), faceB = Color.Lerp(Hex("#1D4090"), Hex("#0B1C4A"), 0.5f), faceC = Hex("#0B1C4A"), faceMid = 0.5f,
            stripeAlpha = 0.04f, stripeOn = 14, stripeOff = 14, stripeDeg = 135,
        };

        /// <summary>Slanted version of the frame (coin bar / top bar pill).</summary>
        public static Texture2D SlantedFrame(int w, int h, float slant, float k) => Slanted(w, h, slant, 0f, 0, FrameStyle(false, k), Clear);

        /// <summary>Dark slanted track (progress bar, slider).</summary>
        public static Texture2D Track(int w, int h, float slant)
        {
            var st = new Style
            {
                outline = 2, rim = 2, inner = 0, rimA = Hex("#8FD6FF"), rimB = Hex("#2A6AB0"), rimC = Hex("#123A6A"), rimMid = 0.4f,
                faceA = Hex("#02050C"), faceB = Hex("#05101F"), faceC = Hex("#0A1A33"), faceMid = 0.5f,
            };
            return Slanted(w, h, slant, 0f, 0, st, Clear);
        }

        /// <summary>Slanted fill with the same slant (yellow or green gradient).</summary>
        public static Texture2D Fill(int w, int h, float slant, string variant)
        {
            var p = Pals[variant];
            var st = new Style { outline = 2, rim = 0, inner = 0, faceA = p.light, faceB = p.mid, faceC = p.dark, faceMid = 0.5f, gloss = 0.5f, glossEnd = 0.05f, glossFrac = 0.5f, rimA = p.light, rimB = p.mid, rimC = p.dark };
            return Slanted(w, h, slant, 0f, 0, st, Clear);
        }

        // ------------------------------------------------------------------ cut-corner
        static float OctD(float x, float y, float cx, float cy, float hw, float hh, float cut)
        {
            float dx = Mathf.Abs(x - cx), dy = Mathf.Abs(y - cy);
            return Mathf.Min(Mathf.Min(hw - dx, hh - dy), (hw + hh - cut - dx - dy) / 1.4142136f);
        }

        /// <summary>Rectangle with all four corners cut at 45 degrees, layered like the buttons.</summary>
        public static Texture2D CutFrame(int w, int h, float cut, Style st)
        {
            float cx = w / 2f, cy = h / 2f, hw = w / 2f - 1f, hh = h / 2f - 1f;
            return Paint(w, h, (x, y) =>
            {
                float d = OctD(x, y, cx, cy, hw, hh, cut);
                if (d <= 0f) return Clear;
                return Layers(st, d, (h - 1f - y) / (h - 2f), 0f, x, y, false);
            });
        }

        /// <summary>Solid white cut-corner (tint it): replaces the old rounded rectangle.</summary>
        public static Texture2D CutSolid(int w, int h, float cut)
        {
            float cx = w / 2f, cy = h / 2f, hw = w / 2f - 1f, hh = h / 2f - 1f;
            return Paint(w, h, (x, y) => OctD(x, y, cx, cy, hw, hh, cut) > 0f ? Color.white : Clear);
        }

        // ------------------------------------------------------------------ rounded square (country screen)
        /// <summary>Distance from the edge to the inside of a rounded rectangle (positive inside, 0 on the edge, negative outside). Pixel coordinates, 1 px margin kept free.</summary>
        static float RoundD(float x, float y, float w, float h, float r)
        {
            float hw = w / 2f - 1f, hh = h / 2f - 1f;
            float qx = Mathf.Abs(x - w / 2f) - (hw - r), qy = Mathf.Abs(y - h / 2f) - (hh - r);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
            return -outside;
        }

        /// <summary>Filled rounded rectangle with the same layers as the buttons (outline, rim, inner line, face). Used for the scrollbar track and handle.</summary>
        public static Texture2D RoundFrame(int w, int h, float radius, Style st)
        {
            return Paint(w, h, (x, y) =>
            {
                float d = RoundD(x, y, w, h, radius);
                if (d <= 0f) return Clear;
                return Layers(st, d, (h - 1f - y) / (h - 2f), 0f, x, y, false);
            });
        }

        /// <summary>Ring only (the centre is transparent): dark outline, bright rim, thin dark inner line. The flag sits under it, so the ring must be thick enough to hide the flag's square corners (>= 0.29 x radius).</summary>
        public static Texture2D FlagRing(int size, float radius, bool selected, float k = 1f)
        {
            var st = new Style
            {
                outline = 5 * k, rim = 6 * k, inner = 3 * k,
                rimA = Hex(selected ? "#FFFFFF" : "#CFEAFF"), rimB = Hex(selected ? "#7DF4FF" : "#4AA8FF"), rimC = Hex(selected ? "#17BDE8" : "#1B5CC4"), rimMid = 0.45f,
                innerA = Navy2, innerB = Navy2,
            };
            return Paint(size, size, (x, y) =>
            {
                float d = RoundD(x, y, size, size, radius);
                if (d <= 0f || d >= st.Total) return Clear;
                return Layers(st, d, (size - 1f - y) / (size - 2f), 0f, x, y, false);
            });
        }

        /// <summary>White gloss over the top half of the tile, clipped to the rounded inside of the ring (starts after the ring thickness).</summary>
        public static Texture2D FlagGloss(int size, float radius, float ringThickness)
        {
            return Paint(size, size, (x, y) =>
            {
                float d = RoundD(x, y, size, size, radius);
                if (d < ringThickness) return Clear;
                float top = (size - y) / size;   // 0 at the top edge, 1 at the bottom
                if (top > 0.5f) return Clear;
                float a = Mathf.Lerp(0.55f, 0.04f, Mathf.SmoothStep(0f, 1f, top / 0.5f));
                return new Color(1f, 1f, 1f, a);
            });
        }

        // ------------------------------------------------------------------ day card (daily reward)
        /// <summary>Day card frame: square-ish cut corners, white-to-variant rim, diagonal stripes and a darker bottom band behind the amount. variant: blue, gold or green. 9-sliced by the caller.</summary>
        public static Texture2D DayCard(int size, string variant)
        {
            Color a, b, c, ra, rb, rc;
            switch (variant)
            {
                case "gold": a = Hex("#FFDB62"); b = Hex("#EBA81C"); c = Hex("#B9760A"); ra = Hex("#FFF6C8"); rb = Hex("#FFD54A"); rc = Hex("#C98A10"); break;
                case "green": a = Hex("#52E6A8"); b = Hex("#1DB67F"); c = Hex("#0D6E53"); ra = Hex("#E6FFF3"); rb = Hex("#7BEBB8"); rc = Hex("#1E9E70"); break;
                default: a = Hex("#4A96FF"); b = Hex("#2158D8"); c = Hex("#10338F"); ra = Color.white; rb = Hex("#A6D0FF"); rc = Hex("#3A6FD0"); break;
            }
            var st = new Style
            {
                outline = 3, rim = 4, inner = 2, rimA = ra, rimB = rb, rimC = rc, rimMid = 0.4f, innerA = Navy2, innerB = Navy2,
                faceA = a, faceB = b, faceC = c, faceMid = 0.55f, stripeAlpha = 0.07f, stripeOn = 12, stripeOff = 12, stripeDeg = 135,
            };
            float cx = size / 2f, hw = size / 2f - 1f;
            return Paint(size, size, (x, y) =>
            {
                float d = OctD(x, y, cx, cx, hw, hw, 8f);
                if (d <= 0f) return Clear;
                Color col = Layers(st, d, (size - 1f - y) / (size - 2f), 0f, x, y, false);
                if (d >= st.Total && y < size * 0.27f) col = Color.Lerp(col, Black, 0.28f);
                return col;
            });
        }

        /// <summary>Title banner of the result screens: the slanted button look without the 3D band. variant = "green" (Level Complete) or "red" (Level Failed); drawn at 2x (1120x200 for 560x100 reference px).</summary>
        public static Texture2D Banner(string variant, int w = 1120, int h = 200) => Slanted(w, h, 50f, 0f, 0, ButtonStyle(Pals[variant], 2f), Clear);

        // ------------------------------------------------------------------ star (level complete)
        /// <summary>Five-point star with the button layers (dark outline, bright rim, face gradient) and a light / dark facet on each arm. on = gold, off = dark blue-grey (not earned). Transparent outside; 256 px is enough for 210 px on screen.</summary>
        public static Texture2D Star(int size, bool on)
        {
            Style st = on
                ? new Style { outline = size * 0.028f, rim = size * 0.036f, inner = size * 0.008f, rimA = Hex("#FFF6B0"), rimB = Hex("#FFCB24"), rimC = Hex("#C47600"), rimMid = 0.4f, innerA = Hex("#8A4A00"), innerB = Hex("#8A4A00"),
                              faceA = Hex("#FFE864"), faceB = Hex("#FFBE14"), faceC = Hex("#E58E00"), faceMid = 0.55f, gloss = 0.35f, glossEnd = 0.02f, glossFrac = 0.5f }
                : new Style { outline = size * 0.028f, rim = size * 0.03f, inner = size * 0.008f, rimA = Hex("#53668F"), rimB = Hex("#33436A"), rimC = Hex("#1F2A48"), rimMid = 0.4f, innerA = Hex("#0A1020"), innerB = Hex("#0A1020"),
                              faceA = Hex("#2E3C60"), faceB = Hex("#212C4A"), faceC = Hex("#18213A"), faceMid = 0.55f };
            float R = size / 2f - 2f, r = R * 0.45f, cx = size / 2f, cy = size / 2f - 0.0955f * R;   // polygon centre a little below the box centre so the star looks centred
            var vx = new float[10]; var vy = new float[10];
            for (int i = 0; i < 10; i++) { float a = (90f + 36f * i) * Mathf.Deg2Rad, rad = i % 2 == 0 ? R : r; vx[i] = cx + Mathf.Cos(a) * rad; vy[i] = cy + Mathf.Sin(a) * rad; }
            return Paint(size, size, (x, y) =>
            {
                float best = float.MaxValue; bool inside = false;
                for (int i = 0, j = 9; i < 10; j = i++)
                {
                    float ex = vx[i] - vx[j], ey = vy[i] - vy[j], px = x - vx[j], py = y - vy[j];
                    float t = Mathf.Clamp01((px * ex + py * ey) / (ex * ex + ey * ey));
                    float dx = px - ex * t, dy = py - ey * t; best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dy * dy));
                    if ((vy[i] > y) != (vy[j] > y) && x < (vx[j] - vx[i]) * (y - vy[i]) / (vy[j] - vy[i]) + vx[i]) inside = !inside;
                }
                if (!inside) return Clear;
                Color c = Layers(st, best, (size - 1f - y) / (size - 2f), 0f, x, y, false);
                if (best >= st.Total)
                {
                    float th = Mathf.Atan2(y - cy, x - cx) * Mathf.Rad2Deg; int k = Mathf.RoundToInt((th - 90f) / 72f); float phi = th - (90f + 72f * k);   // -36..36 around the nearest tip
                    c = phi > 0f ? Color.Lerp(c, Color.white, on ? 0.20f : 0.06f) : Color.Lerp(c, Black, on ? 0.10f : 0.12f);
                }
                return new Color(c.r, c.g, c.b, 1f);
            });
        }

        // ------------------------------------------------------------------ glyph helpers
        static float SegD(float px, float py, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay, t = Mathf.Clamp01(((px - ax) * dx + (py - ay) * dy) / (dx * dx + dy * dy));
            float qx = ax + t * dx - px, qy = ay + t * dy - py; return Mathf.Sqrt(qx * qx + qy * qy);
        }

        /// <summary>White beamed pair of eighth notes with a dark outline (Pause screen MUSIC icon). Transparent outside.</summary>
        public static Texture2D MusicNote(int s)
        {
            var white = NoteGlyph(s);
            var o = Outlined(white, Mathf.Max(2, s / 32), Navy); Object.DestroyImmediate(white); return o;
        }

        /// <summary>The white beamed notes without outline (also the Settings MUSIC glyph).</summary>
        public static Texture2D NoteGlyph(int s)
        {
            return Paint(s, s, (x, y) =>
            {
                float u = x / s, v = y / s;
                bool head1 = (Mathf.Pow((u - 0.30f) / 0.17f, 2) + Mathf.Pow((v - 0.24f) / 0.12f, 2)) <= 1f;
                bool head2 = (Mathf.Pow((u - 0.68f) / 0.17f, 2) + Mathf.Pow((v - 0.18f) / 0.12f, 2)) <= 1f;
                bool stem1 = SegD(u, v, 0.425f, 0.26f, 0.425f, 0.80f) < 0.035f, stem2 = SegD(u, v, 0.805f, 0.20f, 0.805f, 0.74f) < 0.035f;
                bool beam = SegD(u, v, 0.425f, 0.78f, 0.805f, 0.72f) < 0.06f;
                return head1 || head2 || stem1 || stem2 || beam ? Color.white : Clear;
            });
        }

        /// <summary>Diagonal "off" line (top-left to bottom-right) for a muted toggle: white with a dark outline, transparent outside.</summary>
        public static Texture2D Slash(int s)
        {
            return Paint(s, s, (x, y) =>
            {
                float d = SegD(x / s, y / s, 0.18f, 0.82f, 0.82f, 0.18f);
                if (d < 0.045f) return Color.white;
                if (d < 0.075f) return Navy;
                return Clear;
            });
        }

        // ------------------------------------------------------------------ Settings screen (Phase 30)
        static Color White(bool on) => on ? Color.white : Clear;
        static float BoxD(float u, float v, float cx, float cy, float hw, float hh) => Mathf.Max(Mathf.Abs(u - cx) - hw, Mathf.Abs(v - cy) - hh);   // < 0 inside
        static float RRectD(float u, float v, float cx, float cy, float hw, float hh, float r)
        {
            float qx = Mathf.Abs(u - cx) - (hw - r), qy = Mathf.Abs(v - cy) - (hh - r);
            return new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;   // < 0 inside
        }

        /// <summary>Dark inset behind a settings row: near-black outline, a thin blue rim, deep navy face. 9-slice friendly (corner radius 20).</summary>
        public static Texture2D RowInset(int w, int h) => RoundFrame(w, h, 20f, new Style
        {
            outline = 2, rim = 2, inner = 0, rimA = Hex("#3A6FB8"), rimB = Hex("#1F4580"), rimC = Hex("#12305C"), rimMid = 0.4f,
            faceA = Hex("#0B1A3A"), faceB = Hex("#07122B"), faceC = Hex("#040A1B"), faceMid = 0.5f,
        });

        /// <summary>Blue rounded tile behind a row icon.</summary>
        public static Texture2D IconTile(int s) => RoundFrame(s, s, s * 0.24f, new Style
        {
            outline = s * 0.035f, rim = s * 0.03f, inner = s * 0.015f, rimA = Hex("#CFE8FF"), rimB = Hex("#6FB4FF"), rimC = Hex("#2A5FD0"), rimMid = 0.4f,
            innerA = Hex("#0B2A7A"), innerB = Hex("#0B2A7A"), faceA = Hex("#4C9BFF"), faceB = Hex("#2A68E8"), faceC = Hex("#1A3FB0"), faceMid = 0.5f, gloss = 0.35f, glossEnd = 0.02f, glossFrac = 0.5f,
        });

        /// <summary>Dark track with a blue border that holds the 3-part selector.</summary>
        public static Texture2D SelectorTrack(int w, int h) => RoundFrame(w, h, 18f, new Style
        {
            outline = 2, rim = 3, inner = 1, rimA = Hex("#7CC4FF"), rimB = Hex("#2F86E8"), rimC = Hex("#1A4FA8"), rimMid = 0.45f,
            innerA = Black, innerB = Black, faceA = Hex("#0B1B3C"), faceB = Hex("#071530"), faceC = Hex("#040C20"), faceMid = 0.5f,
        });

        /// <summary>Selected option: glossy gold. Unselected: dark blue.</summary>
        public static Texture2D Segment(int w, int h, bool selected) => RoundFrame(w, h, 14f, selected
            ? new Style { outline = 2, rim = 3, inner = 1, rimA = Hex("#FFF6B8"), rimB = Hex("#FFD23A"), rimC = Hex("#C98600"), rimMid = 0.4f, innerA = Hex("#7A4300"), innerB = Hex("#7A4300"),
                          faceA = Hex("#FFE75E"), faceB = Hex("#FFBE12"), faceC = Hex("#E08C00"), faceMid = 0.55f, gloss = 0.55f, glossEnd = 0.04f, glossFrac = 0.5f }
            : new Style { outline = 2, rim = 2, inner = 0, rimA = Hex("#3E6FB8"), rimB = Hex("#25508F"), rimC = Hex("#183766"), rimMid = 0.4f,
                          faceA = Hex("#1D3F7C"), faceB = Hex("#15316A"), faceC = Hex("#0F2552"), faceMid = 0.5f, gloss = 0.10f, glossEnd = 0.0f, glossFrac = 0.4f });

        public static Texture2D SliderTrack(int w, int h) => RoundFrame(w, h, h / 2f, new Style
        {
            outline = 2, rim = 2, inner = 0, rimA = Hex("#8FD6FF"), rimB = Hex("#2F86E8"), rimC = Hex("#1A4FA8"), rimMid = 0.4f,
            faceA = Hex("#030A1A"), faceB = Hex("#06122A"), faceC = Hex("#0A1B3A"), faceMid = 0.5f,
        });

        /// <summary>Mint-to-cyan fill (no border; the track's border stays visible around it).</summary>
        public static Texture2D SliderFill(int w, int h) => RoundFrame(w, h, h / 2f, new Style
        {
            outline = 0, rim = 0, inner = 0, rimA = Color.white, rimB = Color.white, rimC = Color.white,
            faceA = Hex("#B6FFE4"), faceB = Hex("#4FEFC6"), faceC = Hex("#1CB8E2"), faceMid = 0.5f, gloss = 0.35f, glossEnd = 0.02f, glossFrac = 0.5f,
        });

        /// <summary>White-to-pale-blue rounded handle with a blue rim.</summary>
        public static Texture2D SliderHandle(int w, int h) => RoundFrame(w, h, w * 0.26f, new Style
        {
            outline = w * 0.05f, rim = w * 0.07f, inner = 0, rimA = Hex("#CFEAFF"), rimB = Hex("#7EC4FF"), rimC = Hex("#3A78D8"), rimMid = 0.5f,
            faceA = Color.white, faceB = Hex("#DDEEFF"), faceC = Hex("#A9D2F8"), faceMid = 0.55f, gloss = 0.25f, glossEnd = 0.0f, glossFrac = 0.45f,
        });

        /// <summary>Speaker with two sound waves (white).</summary>
        public static Texture2D GlyphSpeaker(int s) => Paint(s, s, (x, y) =>
        {
            float u = x / s, v = y / s;
            bool body = BoxD(u, v, 0.23f, 0.5f, 0.10f, 0.13f) < 0f;
            float half = 0.13f + 0.17f * (u - 0.32f) / 0.22f;   // the cone widens towards the right
            bool cone = u > 0.32f && u < 0.54f && Mathf.Abs(v - 0.5f) < half;
            float du = u - 0.5f, dv = v - 0.5f, r = Mathf.Sqrt(du * du + dv * dv), ang = Mathf.Atan2(dv, du) * Mathf.Rad2Deg;
            bool wave = u > 0.55f && Mathf.Abs(ang) < 42f && (Mathf.Abs(r - 0.22f) < 0.032f || Mathf.Abs(r - 0.36f) < 0.032f);
            return White(body || cone || wave);
        });

        public static Texture2D GlyphNote(int s) => NoteGlyph(s);

        /// <summary>Phone outline with vibration marks on both sides.</summary>
        public static Texture2D GlyphVibration(int s) => Paint(s, s, (x, y) =>
        {
            float u = x / s, v = y / s;
            float d = RRectD(u, v, 0.5f, 0.5f, 0.15f, 0.34f, 0.05f);
            bool phone = Mathf.Abs(d) < 0.036f || (Mathf.Abs(u - 0.5f) < 0.05f && Mathf.Abs(v - 0.66f) < 0.014f);
            bool marks = false;
            foreach (float sx in new[] { -1f, 1f })
            {
                marks |= SegD(u, v, 0.5f + sx * 0.25f, 0.40f, 0.5f + sx * 0.25f, 0.60f) < 0.032f;
                marks |= SegD(u, v, 0.5f + sx * 0.37f, 0.34f, 0.5f + sx * 0.37f, 0.66f) < 0.032f;
            }
            return White(phone || marks);
        });

        /// <summary>Monitor on a stand.</summary>
        public static Texture2D GlyphMonitor(int s) => Paint(s, s, (x, y) =>
        {
            float u = x / s, v = y / s;
            bool screen = Mathf.Abs(RRectD(u, v, 0.5f, 0.56f, 0.38f, 0.26f, 0.06f)) < 0.04f;
            bool neck = BoxD(u, v, 0.5f, 0.27f, 0.05f, 0.05f) < 0f, foot = RRectD(u, v, 0.5f, 0.19f, 0.2f, 0.035f, 0.03f) < 0f;
            return White(screen || neck || foot);
        });

        /// <summary>Game controller with a d-pad and two buttons cut out of the body.</summary>
        public static Texture2D GlyphGamepad(int s) => Paint(s, s, (x, y) =>
        {
            float u = x / s, v = y / s;
            bool body = SegD(u, v, 0.30f, 0.56f, 0.70f, 0.56f) < 0.19f || Vector2.Distance(new Vector2(u, v), new Vector2(0.21f, 0.38f)) < 0.14f || Vector2.Distance(new Vector2(u, v), new Vector2(0.79f, 0.38f)) < 0.14f;
            bool cut = (BoxD(u, v, 0.30f, 0.56f, 0.085f, 0.026f) < 0f) || (BoxD(u, v, 0.30f, 0.56f, 0.026f, 0.085f) < 0f)
                       || Vector2.Distance(new Vector2(u, v), new Vector2(0.67f, 0.61f)) < 0.045f || Vector2.Distance(new Vector2(u, v), new Vector2(0.76f, 0.51f)) < 0.045f;
            return White(body && !cut);
        });

        /// <summary>Double arrow (left-right) for the sensitivity row.</summary>
        public static Texture2D GlyphArrows(int s) => Paint(s, s, (x, y) =>
        {
            float u = x / s, v = y / s;
            bool line = SegD(u, v, 0.16f, 0.5f, 0.84f, 0.5f) < 0.04f;
            bool heads = SegD(u, v, 0.12f, 0.5f, 0.33f, 0.71f) < 0.04f || SegD(u, v, 0.12f, 0.5f, 0.33f, 0.29f) < 0.04f
                         || SegD(u, v, 0.88f, 0.5f, 0.67f, 0.71f) < 0.04f || SegD(u, v, 0.88f, 0.5f, 0.67f, 0.29f) < 0.04f;
            return White(line || heads);
        });

        /// <summary>Adds a dark outline (radius r px) around the non-transparent shape.</summary>
        public static Texture2D Outlined(Texture2D src, int r, Color outline)
        {
            int w = src.width, h = src.height; var s = src.GetPixels32(); var o = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float maxA = 0f;
                    for (int j = -r; j <= r; j++)
                        for (int i = -r; i <= r; i++)
                        {
                            if (i * i + j * j > r * r + 1) continue;
                            int xx = x + i, yy = y + j; if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                            maxA = Mathf.Max(maxA, s[yy * w + xx].a / 255f);
                        }
                    Color top = s[y * w + x]; float ta = top.a;
                    Color res = ta >= 0.999f ? top : (Color)Color.Lerp(new Color(outline.r, outline.g, outline.b, maxA), new Color(top.r, top.g, top.b, 1f), ta);
                    float ra = ta + (1f - ta) * maxA;
                    res.a = Mathf.Clamp01(ra);
                    o[y * w + x] = res;
                }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false); t.SetPixels32(o); t.Apply(); return t;
        }

        /// <summary>Draws `top` (optionally tinted) over `bottom`, offset in pixels. Returns a new texture.</summary>
        public static Texture2D Over(Texture2D bottom, Texture2D top, int ox, int oy, Color tint)
        {
            int w = bottom.width, h = bottom.height; var b = bottom.GetPixels(); var t = top.GetPixels();
            for (int y = 0; y < top.height; y++)
                for (int x = 0; x < top.width; x++)
                {
                    int bx = x + ox, by = y + oy; if (bx < 0 || by < 0 || bx >= w || by >= h) continue;
                    Color c = t[y * top.width + x]; c.r *= tint.r; c.g *= tint.g; c.b *= tint.b;
                    Color d = b[by * w + bx]; float a = c.a + d.a * (1f - c.a);
                    if (a <= 0f) continue;
                    b[by * w + bx] = new Color((c.r * c.a + d.r * d.a * (1f - c.a)) / a, (c.g * c.a + d.g * d.a * (1f - c.a)) / a, (c.b * c.a + d.b * d.a * (1f - c.a)) / a, a);
                }
            var res = new Texture2D(w, h, TextureFormat.RGBA32, false); res.SetPixels(b); res.Apply(); return res;
        }

        /// <summary>Soft white diagonal streak for the shimmer: 70 px wide centre line, skewed 22 degrees, white 90% at the centre, transparent at the edges.</summary>
        public static Texture2D Streak(int w, int h)
        {
            float tan = Mathf.Tan(22f * Mathf.Deg2Rad), half = 35f;
            return Paint(w, h, (x, y) =>
            {
                float c = w / 2f + (y - h / 2f) * tan;   // leans right at the top
                float a = Mathf.Clamp01(1f - Mathf.Abs(x - c) / half);
                a = 0.9f * a * a * (3f - 2f * a);
                return new Color(1f, 1f, 1f, a);
            });
        }
    }
}

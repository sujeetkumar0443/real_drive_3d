using System;
using System.Collections.Generic;
using RealDrive.Crowd;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_45: art polish applied while the crowd meshes and atlas are built. No new triangles, meshes or materials:
    /// ten different women's outfits painted into the shared atlas, two-tone strand shading on the women's hair, a rounder hair cap and smoother men's jackets.
    /// Mesh space is the source's: z up, x left-right.
    /// </summary>
    public static class CrowdPolish
    {
        // ------------------------------------------------------------------ source UV regions of the female atlases
        static readonly Vector2 SwatchUv = new Vector2(0.08f, 0.92f);
        static readonly Rect ShirtUv = new Rect(0.75f, 0.25f, 0.25f, 0.25f), ShortsUv = new Rect(0.5f, 0.5f, 0.25f, 0.25f);

        public enum Legs { Bare, Capri, Long }
        public enum Pattern { Solid, Stripes, Dots, Block }

        public readonly struct Outfit
        {
            public readonly Legs legs; public readonly bool midriff, sleeves; public readonly Pattern pattern; public readonly Color32 legColour, second;
            public Outfit(Legs legs, bool midriff, bool sleeves, Pattern pattern, Color32 legColour, Color32 second)
            { this.legs = legs; this.midriff = midriff; this.sleeves = sleeves; this.pattern = pattern; this.legColour = legColour; this.second = second; }
            /// <summary>A dress: the shorts take the colour of the top.</summary>
            public bool Dress => legs == Legs.Bare && midriff && legColour.a == 0;
        }

        static Color32 C(byte r, byte g, byte b, byte a = 255) => new Color32(r, g, b, a);
        static readonly Color32 Keep = new Color32(0, 0, 0, 1);   // bare legs, shorts keep their own denim

        /// <summary>One per female model (slot 10..19).</summary>
        public static readonly Outfit[] Women =
        {
            new Outfit(Legs.Bare,  false, false, Pattern.Stripes, Keep,               C(34, 52, 100)),    // striped crop top, shorts
            new Outfit(Legs.Long,  true,  false, Pattern.Solid,   C(30, 30, 34),      Keep),              // tee, black trousers
            new Outfit(Legs.Bare,  true,  false, Pattern.Dots,    C(0, 0, 0, 0),      C(245, 245, 240)),  // dotted dress
            new Outfit(Legs.Long,  true,  false, Pattern.Solid,   C(52, 86, 140),     Keep),              // tee, blue jeans
            new Outfit(Legs.Long,  true,  true,  Pattern.Solid,   C(158, 134, 96),    Keep),              // long sleeves, khaki trousers
            new Outfit(Legs.Long,  false, false, Pattern.Solid,   C(40, 40, 46),      Keep),              // crop top, leggings
            new Outfit(Legs.Bare,  false, false, Pattern.Dots,    Keep,               C(250, 250, 250)),  // dotted crop top, shorts
            new Outfit(Legs.Bare,  true,  false, Pattern.Stripes, C(196, 170, 130),   C(240, 236, 226)),  // striped tee, beige shorts
            new Outfit(Legs.Long,  true,  true,  Pattern.Block,   C(58, 60, 70),      C(236, 232, 224)),  // two-colour sweater, grey trousers
            new Outfit(Legs.Capri, false, false, Pattern.Block,   C(92, 36, 70),      C(36, 40, 52)),     // two-colour crop top, plum capri
        };

        // ------------------------------------------------------------------ meshes

        /// <summary>Changes positions / normals (LOD0 only) and the hair UVs (both LODs). `uv` is the source UV (before the atlas remap).</summary>
        public static void Shape(int slot, int lod, Vector3[] pos, Vector3[] nrm, Vector2[] uv, int[] tris)
        {
            bool female = CrowdRules.IsFemale(slot);
            var weld = Weld(pos, out int count);
            var comp = Components(weld, count, tris);
            if (female)
            {
                var hair = new bool[pos.Length]; bool any = false;
                for (int i = 0; i < pos.Length; i++) { hair[i] = (uv[i] - SwatchUv).sqrMagnitude < 1e-4f; any |= hair[i]; }
                if (!any) return;
                if (lod == 0)
                {
                    // the hair shell = the welded pieces made of hair vertices only (the painted scalp is joined to the face)
                    var shell = new bool[count]; var mixed = new HashSet<int>();
                    for (int i = 0; i < pos.Length; i++) if (!hair[i]) mixed.Add(comp[weld[i]]);
                    for (int i = 0; i < pos.Length; i++) shell[weld[i]] = !mixed.Contains(comp[weld[i]]);
                    Smooth(pos, nrm, weld, count, tris, shell, 4);
                }
                Vector3 lo = Vector3.one * 9f, hi = Vector3.one * -9f;
                for (int i = 0; i < pos.Length; i++) if (hair[i]) { lo = Vector3.Min(lo, pos[i]); hi = Vector3.Max(hi, pos[i]); }
                RoundCap(pos, hair, lo, hi);
                for (int i = 0; i < pos.Length; i++)
                {
                    if (!hair[i]) continue;
                    float u = Mathf.InverseLerp(lo.x, hi.x, pos[i].x), v = Mathf.InverseLerp(lo.z, hi.z, pos[i].z);
                    uv[i] = new Vector2(Mathf.Lerp(0.035f, 0.125f, u), Mathf.Lerp(0.875f, 0.965f, v));   // inside the painted swatch
                }
            }
            else if (lod == 0)
            {
                // the jacket = the welded pieces as wide as the arms
                var min = new float[count]; var max = new float[count];
                for (int i = 0; i < count; i++) { min[i] = 9f; max[i] = -9f; }
                for (int i = 0; i < pos.Length; i++) { int c = comp[weld[i]]; min[c] = Mathf.Min(min[c], pos[i].x); max[c] = Mathf.Max(max[c], pos[i].x); }
                var jacket = new bool[count];
                for (int i = 0; i < pos.Length; i++) { int c = comp[weld[i]]; jacket[weld[i]] = max[c] - min[c] > 1.0f; }
                // round the padded shoulder corners (plain smoothing there: it is meant to take a little off)
                var shoulder = new bool[count];
                for (int i = 0; i < pos.Length; i++) shoulder[weld[i]] = jacket[weld[i]] && pos[i].z > 1.34f && Mathf.Abs(pos[i].x) < 0.4f && Mathf.Abs(pos[i].x) > 0.12f;
                Smooth(pos, nrm, weld, count, tris, shoulder, 1, 0f);
                Smooth(pos, nrm, weld, count, tris, jacket, 4);
            }
        }

        /// <summary>The flat-topped box of the cut becomes a dome: above a line 16 cm under the crown the hair is drawn in towards an elliptical cap, and the crown's rim comes down.</summary>
        static void RoundCap(Vector3[] pos, bool[] hair, Vector3 lo, Vector3 hi)
        {
            const float Cap = 0.16f;
            Vector3 c = (lo + hi) * 0.5f;
            float ax = Mathf.Max(0.01f, (hi.x - lo.x) * 0.5f), ay = Mathf.Max(0.01f, (hi.y - lo.y) * 0.5f);
            for (int i = 0; i < pos.Length; i++)
            {
                if (!hair[i] || pos[i].z <= hi.z - Cap) continue;
                float h = Mathf.InverseLerp(hi.z - Cap, hi.z, pos[i].z);
                float dx = pos[i].x - c.x, dy = pos[i].y - c.y, r = Mathf.Sqrt(dx * dx / (ax * ax) + dy * dy / (ay * ay));
                float front = Mathf.Clamp01(1f + 2f * dy / ay);        // the face looks to -y: the hairline stays where it is, or the scalp shows through
                h *= front;
                float most = Mathf.Sqrt(1f - 0.5f * h * h);
                if (r > most) { float k = most / r; pos[i].x = c.x + dx * k; pos[i].y = c.y + dy * k; }
                pos[i].z -= 0.018f * h * Mathf.Clamp01(r);
            }
        }

        static int[] Weld(Vector3[] pos, out int count)
        {
            var map = new Dictionary<Vector3Int, int>(); var w = new int[pos.Length];
            for (int i = 0; i < pos.Length; i++)
            {
                var k = Vector3Int.RoundToInt(pos[i] * 2000f);
                if (!map.TryGetValue(k, out int id)) map[k] = id = map.Count;
                w[i] = id;
            }
            count = map.Count;
            return w;
        }

        static int[] Components(int[] weld, int count, int[] tris)
        {
            var parent = new int[count]; for (int i = 0; i < count; i++) parent[i] = i;
            int Find(int a) { while (parent[a] != a) a = parent[a] = parent[parent[a]]; return a; }
            for (int t = 0; t < tris.Length; t += 3) { parent[Find(weld[tris[t]])] = Find(weld[tris[t + 1]]); parent[Find(weld[tris[t]])] = Find(weld[tris[t + 2]]); }
            var c = new int[count]; for (int i = 0; i < count; i++) c[i] = Find(i);
            return c;
        }

        /// <summary>Taubin smoothing (rounds corners without shrinking) of the selected welded points, open edges held, then averaged normals.</summary>
        static void Smooth(Vector3[] pos, Vector3[] nrm, int[] weld, int count, int[] tris, bool[] pick, int rounds, float back = -0.57f)
        {
            var p = new Vector3[count]; for (int i = 0; i < pos.Length; i++) p[weld[i]] = pos[i];
            var edges = new Dictionary<long, int>();
            for (int t = 0; t < tris.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = weld[tris[t + e]], b = weld[tris[t + (e + 1) % 3]];
                    long k = ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
                    edges.TryGetValue(k, out int n); edges[k] = n + 1;
                }
            var near = new List<int>[count]; for (int i = 0; i < count; i++) near[i] = new List<int>();
            var held = new bool[count];
            foreach (var kv in edges)
            {
                int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xffffffff);
                near[a].Add(b); near[b].Add(a);
                if (kv.Value == 1) held[a] = held[b] = true;
            }
            var next = new Vector3[count];
            for (int r = 0; r < rounds * 2; r++)
            {
                float k = r % 2 == 0 ? 0.55f : back;
                for (int i = 0; i < count; i++)
                {
                    next[i] = p[i];
                    if (!pick[i] || held[i] || near[i].Count == 0) continue;
                    Vector3 avg = Vector3.zero; foreach (int j in near[i]) avg += p[j];
                    next[i] = p[i] + (avg / near[i].Count - p[i]) * k;
                }
                Array.Copy(next, p, count);
            }
            var normal = new Vector3[count];
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = weld[tris[t]], b = weld[tris[t + 1]], c = weld[tris[t + 2]];
                var n = Vector3.Cross(p[b] - p[a], p[c] - p[a]);   // area weighted
                normal[a] += n; normal[b] += n; normal[c] += n;
            }
            for (int i = 0; i < pos.Length; i++)
            {
                int w = weld[i];
                if (!pick[w]) continue;
                pos[i] = p[w];
                var n = normal[w].normalized;
                if (n.sqrMagnitude > 0.5f) nrm[i] = Vector3.Dot(n, nrm[i]) >= 0f ? n : -n;
            }
        }

        // ------------------------------------------------------------------ atlas

        /// <summary>The hair swatch: darker below, lighter on top, with strands.</summary>
        public static Color32 HairTexel(Color colour, float u01, float v01)
        {
            int strand = Mathf.FloorToInt(u01 * 22f);
            float noise = Mathf.Repeat(Mathf.Sin(strand * 12.9898f) * 43758.5453f, 1f);
            float k = Mathf.Lerp(0.72f, 1.25f, v01) * (0.86f + 0.28f * noise);
            float lift = 0.035f * v01;   // black hair still shows a highlight
            return new Color(Mathf.Clamp01(colour.r * k + lift), Mathf.Clamp01(colour.g * k + lift), Mathf.Clamp01(colour.b * k + lift), 1f);
        }

        struct Point { public Vector2 px; public Vector3 pos; }

        /// <summary>Paints the outfit of a woman into her atlas cell, from her mesh (`uv` = source UV before the atlas remap).</summary>
        public static void Dress(Color32[] atlas, int slot, Vector3[] pos, Vector2[] uv, Vector2[] atlasUv, int[] tris, string[] boneOfVertex)
        {
            var o = Women[slot - CrowdRules.ModelCount / 2];
            var cell = CrowdAtlas.CellPixels(slot);
            var original = new Color32[cell.width * cell.height];
            for (int y = 0; y < cell.height; y++) Array.Copy(atlas, (cell.y + y) * CrowdAtlas.Size + cell.x, original, y * cell.width, cell.width);

            // the colour of her top, and the height range of the top and the legs
            float r = 0f, g = 0f, b = 0f; int n = 0; float topLo = 9f, topHi = -9f;
            for (int i = 0; i < pos.Length; i++)
            {
                if (!ShirtUv.Contains(uv[i])) continue;
                var c = atlas[Mathf.Clamp((int)(atlasUv[i].y * CrowdAtlas.Size), 0, CrowdAtlas.Size - 1) * CrowdAtlas.Size + Mathf.Clamp((int)(atlasUv[i].x * CrowdAtlas.Size), 0, CrowdAtlas.Size - 1)];
                r += c.r; g += c.g; b += c.b; n++; topLo = Mathf.Min(topLo, pos[i].z); topHi = Mathf.Max(topHi, pos[i].z);
            }
            if (n == 0) return;
            var top = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 255);
            // the middle of the shirt's texture, for the two-colour pattern
            float yLo = 1f, yHi = 0f;
            for (int i = 0; i < pos.Length; i++) if (ShirtUv.Contains(uv[i])) { yLo = Mathf.Min(yLo, atlasUv[i].y); yHi = Mathf.Max(yHi, atlasUv[i].y); }
            float yMid = (yLo + yHi) * 0.5f * CrowdAtlas.Size;
            const float Waist = 0.93f;   // mesh metres: below this skin is leg, above it midriff

            var p = new Point[3];
            foreach (int pass in new[] { 0, 1, 2, 3 })   // 0 torso and arms, 1 legs (they win the seams), 2 bare skin gets back what a neighbour's seam margin painted over, 3 every skin triangle's own inside has the last word
            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector2 centre = (uv[tris[t]] + uv[tris[t + 1]] + uv[tris[t + 2]]) / 3f;
                bool shirt = ShirtUv.Contains(centre), shorts = ShortsUv.Contains(centre);
                if (!shirt && !shorts && centre.y > 0.5f) continue;                       // eyes, hair, shoes
                if (shorts && o.legColour.Equals(Keep)) continue;
                string bone = boneOfVertex[tris[t]];
                bool hand = bone.EndsWith("Hand"), armBone = bone.EndsWith("Arm"), head = bone == "Head" || bone == "Neck";
                if (!shirt && !shorts && (hand || head)) continue;

                for (int k = 0; k < 3; k++) p[k] = new Point { px = atlasUv[tris[t + k]] * CrowdAtlas.Size, pos = pos[tris[t + k]] };
                if (pass > 0 && (shirt || shorts)) continue;
                bool legLevel = !shirt && !shorts && !armBone && (pos[tris[t]].z + pos[tris[t + 1]].z + pos[tris[t + 2]].z) / 3f < Waist;
                Raster(p, cell, pass == 3 || pass == 2 && !legLevel ? 0f : 1.5f, (x, y, at) =>
                {
                    var was = original[(y - cell.y) * cell.width + (x - cell.x)];
                    float grain = 0.93f + 0.07f * Mathf.Repeat(Mathf.Sin(x * 12.9898f + y * 78.233f) * 43758.5453f, 1f);
                    Color32 c;
                    if (shirt)
                    {
                        // patterns in texture space: clean shapes whatever the simplified triangles do
                        bool second = o.pattern == Pattern.Stripes ? (y / 8) % 2 == 0
                            : o.pattern == Pattern.Dots ? Dot(x, y)
                            : o.pattern == Pattern.Block && y > yMid;
                        float fold = Mathf.Clamp(Luma(was) / Mathf.Max(0.05f, Luma(top)), 0.85f, 1.08f);
                        c = Scale(second ? o.second : top, fold);
                    }
                    else if (shorts) c = Scale(o.Dress ? top : o.legColour, Mathf.Clamp(0.75f + 0.5f * Luma(was), 0.75f, 1.15f) * grain);
                    else if (armBone)
                    {
                        if (!o.sleeves || Mathf.Abs(at.x) > 0.6f) { Bare(); return; }
                        c = Scale(top, grain);
                    }
                    else if (at.z < Waist)
                    {
                        if (o.legs == Legs.Bare || Mathf.Abs(at.x) > 0.4f || at.z < (o.legs == Legs.Long ? 0.03f : 0.34f)) { Bare(); return; }
                        c = Scale(o.legColour, grain);
                    }
                    else
                    {
                        if (!o.midriff || at.z > topLo + 0.06f) { Bare(); return; }
                        c = Scale(top, grain);
                    }
                    if (pass == 3 || pass == (legLevel ? 1 : 0)) atlas[y * CrowdAtlas.Size + x] = c;
                    void Bare() { if (pass >= 2) atlas[y * CrowdAtlas.Size + x] = was; }
                });
            }
        }

        static bool Dot(int x, int y)
        {
            const int Pitch = 16;
            int row = y / Pitch, dx = (x + (row % 2) * Pitch / 2) % Pitch - Pitch / 2, dy = y % Pitch - Pitch / 2;
            return dx * dx + dy * dy < 20;
        }

        static float Luma(Color32 c) => (0.3f * c.r + 0.59f * c.g + 0.11f * c.b) / 255f;
        static Color32 Scale(Color32 c, float k) => new Color32((byte)Mathf.Clamp(c.r * k, 0f, 255f), (byte)Mathf.Clamp(c.g * k, 0f, 255f), (byte)Mathf.Clamp(c.b * k, 0f, 255f), 255);

        /// <summary>Every texel of the triangle (grown by `grow` px against seams), inside the cell, with its interpolated mesh position.</summary>
        static void Raster(Point[] p, RectInt cell, float grow, Action<int, int, Vector3> paint)
        {
            Vector2 a = p[0].px, b = p[1].px, c = p[2].px;
            float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
            if (Mathf.Abs(area) < 1e-3f) return;
            int x0 = Mathf.Max(cell.xMin, (int)Mathf.Min(a.x, b.x, c.x) - 2), x1 = Mathf.Min(cell.xMax - 1, (int)Mathf.Max(a.x, b.x, c.x) + 2);
            int y0 = Mathf.Max(cell.yMin, (int)Mathf.Min(a.y, b.y, c.y) - 2), y1 = Mathf.Min(cell.yMax - 1, (int)Mathf.Max(a.y, b.y, c.y) + 2);
            float sign = Mathf.Sign(area);
            float Edge(Vector2 u, Vector2 v, Vector2 q) => sign * ((v.x - u.x) * (q.y - u.y) - (q.x - u.x) * (v.y - u.y)) / Mathf.Max(1e-4f, (v - u).magnitude);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var q = new Vector2(x + 0.5f, y + 0.5f);
                    if (Edge(a, b, q) < -grow || Edge(b, c, q) < -grow || Edge(c, a, q) < -grow) continue;
                    float wa = Mathf.Clamp01(((b.x - q.x) * (c.y - q.y) - (c.x - q.x) * (b.y - q.y)) / area);
                    float wb = Mathf.Clamp01(((c.x - q.x) * (a.y - q.y) - (a.x - q.x) * (c.y - q.y)) / area);
                    paint(x, y, p[0].pos * wa + p[1].pos * wb + p[2].pos * Mathf.Clamp01(1f - wa - wb));
                }
        }
    }
}

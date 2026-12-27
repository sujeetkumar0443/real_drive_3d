using System;
using System.Collections.Generic;
using System.IO;
using RealDrive.World;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Generates the PLACEHOLDER map textures procedurally (asphalt with lane markings, crosswalk, concrete, grass, dirt, window
    /// facade, sign atlas with a built-in 5x7 pixel font) and writes them as PNGs under Art/Generated/Textures. Deterministic.
    /// </summary>
    public static class MapTextureFactory
    {
        public const string Dir = "Assets/_Project/Art/Generated/Textures";

        public const string RoadStreet = Dir + "/PLACEHOLDER_Road_Street.png";
        public const string RoadRing = Dir + "/PLACEHOLDER_Road_Ring.png";
        public const string Asphalt = Dir + "/PLACEHOLDER_Asphalt.png";
        public const string Crosswalk = Dir + "/PLACEHOLDER_Crosswalk.png";
        public const string Concrete = Dir + "/PLACEHOLDER_Concrete.png";
        public const string Grass = Dir + "/PLACEHOLDER_Grass.png";
        public const string Dirt = Dir + "/PLACEHOLDER_Dirt.png";
        public const string Facade = Dir + "/PLACEHOLDER_Facade.png";
        public const string Signs = Dir + "/PLACEHOLDER_Signs.png";

        // ------------------------------------------------------------ noise

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 1274126177;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }

        /// <summary>Value noise tiling every `period` cells.</summary>
        static float TileNoise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int xa = ((x0 % period) + period) % period, xb = (xa + 1) % period;
            int ya = ((y0 % period) + period) % period, yb = (ya + 1) % period;
            float a = Mathf.Lerp(Hash(xa, ya, seed), Hash(xb, ya, seed), fx);
            float b = Mathf.Lerp(Hash(xa, yb, seed), Hash(xb, yb, seed), fx);
            return Mathf.Lerp(a, b, fy);
        }

        /// <summary>Fractal noise (0..1) over a tile of `size` pixels with `baseFreq` cells across.</summary>
        static float Fbm(int px, int py, int size, int baseFreq, int octaves, int seed)
        {
            float n = 0f, amp = 0.5f, total = 0f; int freq = baseFreq;
            for (int o = 0; o < octaves; o++)
            {
                n += amp * TileNoise(px / (float)size * freq, py / (float)size * freq, freq, seed + o * 31);
                total += amp; amp *= 0.5f; freq *= 2;
            }
            return n / total;
        }

        static Color32 C(float r, float g, float b, float a = 1f) =>
            new Color32((byte)Mathf.Clamp(r * 255f, 0, 255), (byte)Mathf.Clamp(g * 255f, 0, 255), (byte)Mathf.Clamp(b * 255f, 0, 255), (byte)Mathf.Clamp(a * 255f, 0, 255));

        static Color32 AsphaltPixel(int x, int y, int size, bool wear, float u)
        {
            float grain = Hash(x, y, 3) * 0.05f - 0.025f;
            float blotch = (Fbm(x, y, size, 4, 4, 11) - 0.5f) * 0.07f;
            float v = 0.215f + grain + blotch;
            if (wear)
            {
                // darker polished wheel tracks near the middle of each lane, lighter in between
                float d1 = Mathf.Abs(Mathf.Repeat(u * 2f, 1f) - 0.5f);
                v += (d1 < 0.22f && d1 > 0.1f) ? -0.018f : 0.006f;
            }
            return C(v, v * 1.02f, v * 1.06f);
        }

        // ------------------------------------------------------------ textures

        static Color32[] RoadTexture(int size, bool ring)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    var c = AsphaltPixel(x, y, size, true, u);
                    float paint = 0f; Color32 paintCol = new Color32(236, 236, 228, 255);
                    float edgeW = ring ? 0.0107f : 0.015f;                       // 0.15 m
                    float edgeIn = ring ? 0.032f : 0.23f;                        // ring 0.45 m from the kerb; street 2.3 m: the parking strip (PROMPT_39)
                    if ((u > edgeIn && u < edgeIn + edgeW) || (u < 1f - edgeIn && u > 1f - edgeIn - edgeW)) paint = 1f;
                    bool dash = v < 3f / 8f;                                     // 3 m dash, 5 m gap per 8 m tile
                    if (!ring)
                    {
                        if (dash && Mathf.Abs(u - 0.5f) < 0.008f) paint = 1f;
                    }
                    else
                    {
                        float gap = 0.0054f, w = 0.0107f;
                        if ((u > 0.5f - gap - w && u < 0.5f - gap) || (u > 0.5f + gap && u < 0.5f + gap + w)) { paint = 1f; paintCol = new Color32(232, 190, 40, 255); }
                        if (dash && (Mathf.Abs(u - 0.25f) < 0.0055f || Mathf.Abs(u - 0.75f) < 0.0055f)) paint = 1f;
                    }
                    if (paint > 0f)
                    {
                        float wearA = 0.78f + 0.22f * Fbm(x, y, size, 8, 3, 29);   // paint wears unevenly
                        if (Hash(x, y, 91) > 0.97f) wearA *= 0.6f;
                        c = Color32.Lerp(c, paintCol, wearA);
                    }
                    px[y * size + x] = c;
                }
            return px;
        }

        static Color32[] AsphaltTexture(int size)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) px[y * size + x] = AsphaltPixel(x, y, size, false, 0f);
            return px;
        }

        static Color32[] CrosswalkTexture(int size)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    bool stripe = u < 0.5f && u > 0.02f;
                    float a = stripe ? 0.86f + 0.14f * Fbm(x, y, size, 4, 3, 5) : 0f;
                    if (stripe && Hash(x, y, 17) > 0.96f) a *= 0.4f;
                    px[y * size + x] = new Color32(238, 238, 230, (byte)(a * 255f));
                }
            return px;
        }

        static Color32[] ConcreteTexture(int size)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float v = 0.60f + (Hash(x, y, 7) - 0.5f) * 0.05f + (Fbm(x, y, size, 4, 4, 13) - 0.5f) * 0.08f;
                    // expansion joints: one per tile edge and one in the middle (tile = 3 m)
                    float jx = Mathf.Min(x, Mathf.Abs(x - size / 2), size - 1 - x), jy = Mathf.Min(y, Mathf.Abs(y - size / 2), size - 1 - y);
                    if (jx < 1.5f || jy < 1.5f) v -= 0.09f;
                    px[y * size + x] = C(v, v, v * 0.98f);
                }
            return px;
        }

        static Color32[] GrassTexture(int size)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float macro = Fbm(x, y, size, 3, 4, 41);          // large patches
                    float meso = Fbm(x, y, size, 12, 3, 53);
                    float fine = Hash(x, y, 61);
                    float g = 0.36f + (macro - 0.5f) * 0.20f + (meso - 0.5f) * 0.10f + (fine - 0.5f) * 0.07f;
                    float dry = Mathf.Clamp01((Fbm(x, y, size, 2, 3, 71) - 0.55f) * 3f);   // dry yellowish patches
                    px[y * size + x] = C(0.20f + dry * 0.13f + (g - 0.36f) * 0.7f, g + 0.02f - dry * 0.04f, 0.10f + (g - 0.36f) * 0.4f);
                }
            return px;
        }

        static Color32[] DirtTexture(int size)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float macro = Fbm(x, y, size, 3, 4, 81), fine = Hash(x, y, 83);
                    float v = 0.42f + (macro - 0.5f) * 0.22f + (fine - 0.5f) * 0.10f;
                    if (Hash(x / 3, y / 3, 85) > 0.985f) v += 0.12f;      // pebbles
                    px[y * size + x] = C(v * 1.02f, v * 0.80f, v * 0.56f);
                }
            return px;
        }

        /// <summary>One facade tile = one bay (3.5 m) x one floor (3.5 m). RGB = wall/frame (near white, the vertex colour tints it); A = window glass mask.</summary>
        static Color32[] FacadeTexture(int size)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    float wall = 0.86f + (Hash(x, y, 5) - 0.5f) * 0.04f + (Fbm(x, y, size, 4, 3, 9) - 0.5f) * 0.05f;
                    Color32 c = C(wall, wall, wall);
                    byte a = 0;
                    if (v < 0.07f) c = C(wall * 0.78f, wall * 0.78f, wall * 0.78f);            // floor slab
                    bool frame = u > 0.20f && u < 0.80f && v > 0.22f && v < 0.80f;
                    bool glass = u > 0.235f && u < 0.765f && v > 0.255f && v < 0.765f;
                    if (frame) c = C(0.95f, 0.95f, 0.93f);
                    if (glass)
                    {
                        bool mullion = Mathf.Abs(u - 0.5f) < 0.012f || Mathf.Abs(v - 0.51f) < 0.010f;
                        if (mullion) c = C(0.9f, 0.9f, 0.88f);
                        else
                        {
                            float refl = Mathf.Clamp01((u + v - 0.5f) * 0.9f);
                            c = C(0.17f + refl * 0.12f, 0.24f + refl * 0.14f, 0.32f + refl * 0.18f);
                            a = 255;
                        }
                    }
                    px[y * size + x] = new Color32(c.r, c.g, c.b, a);
                }
            return px;
        }

        // ------------------------------------------------------------ sign atlas + pixel font

        static readonly Dictionary<char, string[]> Font = BuildFont();

        static Dictionary<char, string[]> BuildFont()
        {
            string src =
                "A:01110,10001,10001,11111,10001,10001,10001;B:11110,10001,10001,11110,10001,10001,11110;C:01110,10001,10000,10000,10000,10001,01110;" +
                "D:11110,10001,10001,10001,10001,10001,11110;E:11111,10000,10000,11110,10000,10000,11111;F:11111,10000,10000,11110,10000,10000,10000;" +
                "G:01110,10001,10000,10111,10001,10001,01111;H:10001,10001,10001,11111,10001,10001,10001;I:01110,00100,00100,00100,00100,00100,01110;" +
                "J:00111,00010,00010,00010,00010,10010,01100;K:10001,10010,10100,11000,10100,10010,10001;L:10000,10000,10000,10000,10000,10000,11111;" +
                "M:10001,11011,10101,10101,10001,10001,10001;N:10001,11001,10101,10011,10001,10001,10001;O:01110,10001,10001,10001,10001,10001,01110;" +
                "P:11110,10001,10001,11110,10000,10000,10000;Q:01110,10001,10001,10001,10101,10010,01101;R:11110,10001,10001,11110,10100,10010,10001;" +
                "S:01111,10000,10000,01110,00001,00001,11110;T:11111,00100,00100,00100,00100,00100,00100;U:10001,10001,10001,10001,10001,10001,01110;" +
                "V:10001,10001,10001,10001,10001,01010,00100;W:10001,10001,10001,10101,10101,10101,01010;X:10001,10001,01010,00100,01010,10001,10001;" +
                "Y:10001,10001,01010,00100,00100,00100,00100;Z:11111,00001,00010,00100,01000,10000,11111;" +
                "0:01110,10001,10011,10101,11001,10001,01110;1:00100,01100,00100,00100,00100,00100,01110;2:01110,10001,00001,00010,00100,01000,11111;" +
                "3:11110,00001,00001,01110,00001,00001,11110;4:00010,00110,01010,10010,11111,00010,00010;5:11111,10000,11110,00001,00001,10001,01110;" +
                "6:00110,01000,10000,11110,10001,10001,01110;7:11111,00001,00010,00100,01000,01000,01000;8:01110,10001,10001,01110,10001,10001,01110;" +
                "9:01110,10001,10001,01111,00001,00010,01100;-:00000,00000,00000,11111,00000,00000,00000";
            var d = new Dictionary<char, string[]>();
            foreach (var entry in src.Split(';'))
            {
                var kv = entry.Split(':');
                d[kv[0][0]] = kv[1].Split(',');
            }
            return d;
        }

        struct SignStyle { public string text; public Color32 bg, fg; }

        static SignStyle Style(SignKind k)
        {
            var green = new Color32(18, 104, 64, 255); var white = new Color32(250, 250, 246, 255);
            var blue = new Color32(24, 78, 150, 255); var red = new Color32(186, 28, 32, 255);
            switch (k)
            {
                case SignKind.Stop: return new SignStyle { text = "STOP", bg = red, fg = white };
                case SignKind.NoExit: return new SignStyle { text = "NO EXIT", bg = new Color32(244, 204, 40, 255), fg = new Color32(20, 20, 20, 255) };
                case SignKind.Bus: return new SignStyle { text = "BUS", bg = blue, fg = white };
                case SignKind.Speed30: return new SignStyle { text = "SPEED 30", bg = white, fg = new Color32(20, 20, 20, 255) };
                case SignKind.Speed50: return new SignStyle { text = "SPEED 50", bg = white, fg = new Color32(20, 20, 20, 255) };
                case SignKind.Oak: return new SignStyle { text = "OAK ST", bg = green, fg = white };
                case SignKind.Pine: return new SignStyle { text = "PINE AVE", bg = green, fg = white };
                case SignKind.Maple: return new SignStyle { text = "MAPLE ST", bg = green, fg = white };
                case SignKind.Elm: return new SignStyle { text = "ELM RD", bg = green, fg = white };
                case SignKind.Cedar: return new SignStyle { text = "CEDAR ST", bg = green, fg = white };
                case SignKind.Birch: return new SignStyle { text = "BIRCH AVE", bg = green, fg = white };
                case SignKind.CityCentre: return new SignStyle { text = "CITY CTR", bg = green, fg = white };
                case SignKind.Highway: return new SignStyle { text = "HIGHWAY", bg = blue, fg = white };
                case SignKind.Hotel: return new SignStyle { text = "GRAND\nHOTEL", bg = new Color32(214, 170, 52, 255), fg = new Color32(54, 34, 8, 255) };
                case SignKind.Office: return new SignStyle { text = "SKY\nOFFICE", bg = new Color32(30, 52, 84, 255), fg = new Color32(220, 236, 250, 255) };
                case SignKind.Home: return new SignStyle { text = "SWEET\nHOME", bg = new Color32(240, 232, 204, 255), fg = new Color32(120, 56, 40, 255) };
                case SignKind.Factory: return new SignStyle { text = "IRON\nWORKS", bg = new Color32(244, 204, 40, 255), fg = new Color32(24, 24, 26, 255) };
                case SignKind.Hospital: return new SignStyle { text = "CITY\nHOSPITAL", bg = white, fg = new Color32(196, 30, 36, 255) };
                case SignKind.Mall: return new SignStyle { text = "CITY\nMALL", bg = new Color32(176, 40, 80, 255), fg = new Color32(255, 240, 220, 255) };
                case SignKind.ShopCafe: return new SignStyle { text = "CAFE", bg = new Color32(96, 60, 40, 255), fg = new Color32(250, 230, 190, 255) };
                case SignKind.ShopMarket: return new SignStyle { text = "MARKET", bg = new Color32(46, 120, 70, 255), fg = white };
                case SignKind.ShopBank: return new SignStyle { text = "BANK", bg = new Color32(30, 60, 110, 255), fg = new Color32(240, 220, 140, 255) };
                case SignKind.ShopPizza: return new SignStyle { text = "PIZZA", bg = red, fg = new Color32(255, 240, 200, 255) };
                case SignKind.DropRing: return new SignStyle { text = "", bg = new Color32(255, 206, 40, 255), fg = new Color32(255, 206, 40, 255) };
                default: return new SignStyle { text = "EXIT 1", bg = green, fg = white };
            }
        }

        static Color32[] SignAtlas(int w, int h)
        {
            var px = new Color32[w * h];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(40, 40, 44, 255);
            int cw = w / 4, ch = h / MapMeshBuilder.SignRows;
            for (int k = 0; k < (int)SignKind.Count; k++)
            {
                var st = Style((SignKind)k);
                int col = k % 4, row = k / 4;
                int x0 = col * cw, yTop = h - row * ch;       // texture y grows upwards; row 0 is the top row
                for (int y = 0; y < ch; y++)
                    for (int x = 0; x < cw; x++)
                    {
                        bool solid = (SignKind)k == SignKind.DropRing;
                        bool edge = !solid && (x < 3 || y < 3 || x >= cw - 3 || y >= ch - 3);
                        bool rim = !solid && !edge && (x < 9 || y < 9 || x >= cw - 9 || y >= ch - 9) && (x >= 5 && y >= 5 && x < cw - 5 && y < ch - 5);
                        px[(yTop - 1 - y) * w + x0 + x] = edge ? new Color32(30, 30, 32, 255) : (rim ? st.fg : st.bg);
                    }
                // text: one or two lines (a '\n' splits them), centred, as large as the cell allows
                var lines = st.text.Split('\n');
                int longest = 1; foreach (var ln in lines) longest = Mathf.Max(longest, ln.Length);
                int scale = Mathf.Clamp(Mathf.Min((cw - 40) / (longest * 6 - 1), (ch - 28) / (7 * lines.Length + (lines.Length - 1))), 2, 16);
                int totalH = (7 * lines.Length + (lines.Length - 1)) * scale;
                for (int li = 0; li < lines.Length; li++)
                {
                    string t = lines[li];
                    if (t.Length == 0) continue;
                    int tw = (t.Length * 6 - 1) * scale;
                    int tx = x0 + (cw - tw) / 2;
                    int ty = yTop - ch + (ch + totalH) / 2 - (li + 1) * 7 * scale - li * scale;     // bottom of this line in texture space (y grows upwards)
                    for (int ci = 0; ci < t.Length; ci++)
                    {
                        if (!Font.TryGetValue(t[ci], out var rows)) continue;
                        for (int ry = 0; ry < 7; ry++)
                            for (int rx = 0; rx < 5; rx++)
                            {
                                if (rows[ry][rx] != '1') continue;
                                for (int sy = 0; sy < scale; sy++)
                                    for (int sx = 0; sx < scale; sx++)
                                    {
                                        int X = tx + ci * 6 * scale + rx * scale + sx;
                                        int Y = ty + (6 - ry) * scale + sy;
                                        px[Y * w + X] = st.fg;
                                    }
                            }
                    }
                }
            }
            return px;
        }

        // ------------------------------------------------------------ writing

        static void Write(string path, int w, int h, Color32[] px, Action<TextureImporter> configure)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(px);
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            if (File.Exists(path) && FileEquals(path, png)) { Configure(path, configure); return; }
            File.WriteAllBytes(path, png);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            Configure(path, configure);
        }

        static bool FileEquals(string path, byte[] data)
        {
            var existing = File.ReadAllBytes(path);
            if (existing.Length != data.Length) return false;
            for (int i = 0; i < data.Length; i++) if (existing[i] != data[i]) return false;
            return true;
        }

        static void Configure(string path, Action<TextureImporter> configure)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            if (imp == null) return;
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = true;
            imp.mipmapEnabled = true;
            imp.filterMode = FilterMode.Trilinear;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.anisoLevel = 4;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = false;
            imp.maxTextureSize = 1024;
            imp.textureCompression = TextureImporterCompression.Compressed;
            configure?.Invoke(imp);
            imp.SaveAndReimport();
        }

        /// <summary>PROMPT_39: only the street texture changed (the parking strip).</summary>
        public static void WriteRoadStreet() => Write(RoadStreet, 256, 256, RoadTexture(256, false), i => { i.anisoLevel = 8; i.wrapMode = TextureWrapMode.Repeat; });

        public static void GenerateAll()
        {
            Write(RoadStreet, 256, 256, RoadTexture(256, false), i => { i.anisoLevel = 8; i.wrapMode = TextureWrapMode.Repeat; });
            Write(RoadRing, 256, 256, RoadTexture(256, true), i => { i.anisoLevel = 8; });
            Write(Asphalt, 256, 256, AsphaltTexture(256), null);
            Write(Crosswalk, 64, 64, CrosswalkTexture(64), i => { i.alphaIsTransparency = true; i.anisoLevel = 8; });
            Write(Concrete, 128, 128, ConcreteTexture(128), null);
            Write(Grass, 512, 512, GrassTexture(512), null);
            Write(Dirt, 256, 256, DirtTexture(256), null);
            Write(Facade, 128, 128, FacadeTexture(128), i => { i.wrapMode = TextureWrapMode.Repeat; });
            Write(Signs, 1024, 1024, SignAtlas(1024, 1024), i => { i.mipmapEnabled = false; i.filterMode = FilterMode.Bilinear; i.wrapMode = TextureWrapMode.Clamp; i.anisoLevel = 1; });
        }
    }
}

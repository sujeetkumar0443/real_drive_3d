using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using RealDrive.UI;
using TMPro;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.U2D;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Real Drive > UI > Build Slant Style (PROMPT_73): copies the approved background and the Barlow Condensed fonts into the project, paints every sprite of the slanted style from the numbers in Documentation/NewUI/layout_*.html,
    /// makes the font assets and text materials, and fills Resources/SlantArt.asset. "Build Slant Screens" then saves the prefabs and scenes of the Main Menu, Mode Selection and Level Selection.
    /// The project renders in linear colour, the layouts blend in gamma: the opacity of dark layers is converted with <see cref="Dark"/> so they look the same.
    /// </summary>
    public static class SlantArtBuilder
    {
        const string Source = "Documentation/NewUI", Dir = "Assets/_Project/Art/UI/Slant", Sprites = Dir + "/Sprites", FontDir = "Assets/_Project/Art/UI/Fonts", ArtPath = "Assets/_Project/Resources/SlantArt.asset";
        const string Chars = " ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789.,:;!?+-%/()'\"#&*_=<>$@[]|";

        [MenuItem("Real Drive/UI/Build Slant Style")]
        public static void BuildArt()
        {
            Directory.CreateDirectory(Sprites); AssetDatabase.Refresh();
            var art = AssetDatabase.LoadAssetAtPath<SlantArt>(ArtPath);
            if (art == null) { art = ScriptableObject.CreateInstance<SlantArt>(); AssetDatabase.CreateAsset(art, ArtPath); }
            Fonts(art); Plates(art); Glows(art); Road(art); Icons(art); Backgrounds(art); Pages(art); Results(art); FirstStart(art); Atlas(); Metal(art); ResultMetals(art);
            EditorUtility.SetDirty(art); AssetDatabase.SaveAssets(); if (!File.ReadAllText(FontDir + "/BarlowCondensed Metal.mat").Contains(AssetDatabase.AssetPathToGUID(Dir + "/metal_face.png"))) throw new Exception("the metal picture was not saved in the material");
            foreach (var f in typeof(SlantArt).GetFields()) if (typeof(UnityEngine.Object).IsAssignableFrom(f.FieldType) && !(f.GetValue(art) as UnityEngine.Object)) throw new Exception("SlantArt." + f.Name + " is empty");
            Debug.Log("[RealDrive] Slant style built.");
        }

        [MenuItem("Real Drive/UI/Build Slant Screens")]
        public static void BuildScreens()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset"); var log = new System.Text.StringBuilder();
            UiKitBuilder.BuildMainMenuScreen(theme, log, false); ModeSelectionBuilder.BuildScreen(theme, log); LevelSelectionBuilder.BuildScreen(theme, log); AssetDatabase.SaveAssets(); Debug.Log("[RealDrive] " + log);
        }

        // ------------------------------------------------------------------ saving
        static Sprite Save(string name, Texture2D tex, float border = 0f, bool atlas = true)
        {
            string path = $"{(atlas ? Sprites : Dir)}/{name}.png"; File.WriteAllBytes(path, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex); return Import(path, border, false);
        }

        static Sprite Import(string path, float border, bool photo)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate); var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single; imp.spritePixelsPerUnit = 100f; imp.mipmapEnabled = false; imp.isReadable = false; imp.sRGBTexture = true;
            imp.filterMode = FilterMode.Bilinear; imp.wrapMode = TextureWrapMode.Clamp; imp.alphaIsTransparency = !photo; imp.spriteBorder = new Vector4(border, 0f, border, 0f); imp.maxTextureSize = 2048;
            var s = new TextureImporterSettings(); imp.ReadTextureSettings(s); s.spriteMeshType = SpriteMeshType.FullRect; s.spriteGenerateFallbackPhysicsShape = false; imp.SetTextureSettings(s);
            imp.textureCompression = photo ? TextureImporterCompression.Compressed : TextureImporterCompression.Uncompressed;
            if (photo) imp.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 2048, format = TextureImporterFormat.ASTC_6x6, compressionQuality = 50 });
            imp.SaveAndReimport(); return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static void Atlas()
        {
            string path = Dir + "/Slant.spriteatlas"; var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(path);
            if (atlas == null) { atlas = new SpriteAtlas(); AssetDatabase.CreateAsset(atlas, path); }
            var p = atlas.GetPackingSettings(); p.enableRotation = false; p.enableTightPacking = false; p.padding = 4; atlas.SetPackingSettings(p);
            atlas.SetPlatformSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 2048, format = TextureImporterFormat.ASTC_4x4, compressionQuality = 50 });
            if (atlas.GetPackables().Length == 0) atlas.Add(new[] { AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(Sprites) });
            EditorUtility.SetDirty(atlas);
        }

        // ------------------------------------------------------------------ colour
        static Color C(int rgb, float a = 1f) => SlantKit.Hex(rgb, a);
        /// <summary>Opacity of a dark layer that darkens in linear colour as much as `a` does in gamma (a browser).</summary>
        static float Dark(float a) => 1f - Mathf.Pow(1f - a, 2.2f);
        static readonly Color None = new Color(0f, 0f, 0f, 0f);

        /// <summary>Gradient through (position, colour) stops.</summary>
        static Color Grad(float t, params (float at, Color c)[] stops)
        {
            if (t <= stops[0].at) return stops[0].c;
            for (int i = 1; i < stops.Length; i++) if (t <= stops[i].at) return Color.Lerp(stops[i - 1].c, stops[i].c, (t - stops[i - 1].at) / Mathf.Max(1e-5f, stops[i].at - stops[i - 1].at));
            return stops[stops.Length - 1].c;
        }

        // ------------------------------------------------------------------ plates
        /// <summary>Slanted plate, 3-sliced; the shade gets u (0..1 left to right) and d (0..1 top to bottom).</summary>
        static Sprite Plate(string name, Func<float, float, Color> shade)
        {
            const int W = 256, H = 160; const float S = SlantArt.SlantPixels;
            return Save(name, UiKitPaint.Paint(W, H, (x, y) => { float v = y / H; return x < S * v || x > W - S * (1f - v) ? None : shade(Mathf.InverseLerp(S, W - S, x), 1f - v); }), S);
        }

        static void Plates(SlantArt a)
        {
            Color glass = C(0x0e1420), panel = C(0x0c1220);
            a.glass = Plate("glass", (u, d) => new Color(glass.r, glass.g, glass.b, Dark(Mathf.Lerp(0.82f, 0.38f, u))));
            a.glassDark = Plate("glass_dark", (u, d) => new Color(panel.r, panel.g, panel.b, Dark(Mathf.Lerp(0.95f, 0.78f, u))));
            a.gold = Plate("gold", (u, d) => Grad(d, (0f, C(0xffdc55)), (0.48f, C(0xffb400)), (0.52f, C(0xf29a00)), (1f, C(0xffb81c))));
            a.goldDisabled = Plate("gold_disabled", (u, d) => Grad(d, (0f, C(0x9a9488)), (0.48f, C(0x7d776b)), (0.52f, C(0x6b665c)), (1f, C(0x7d776b))));
            a.goldEdge = Plate("gold_edge", (u, d) => Color.Lerp(C(0xfff0b0), C(0xc47d00), d));
            a.cardEdge = Plate("card_edge", (u, d) => Color.Lerp(C(0xffe08a), C(0xb97a00), d));
            a.steelEdge = Plate("steel_edge", (u, d) => Color.Lerp(C(0x8b96a8), C(0x353d4b), d));
            a.plate = Plate("plate", (u, d) => Grad(d, (0f, C(0xffe27a)), (0.55f, C(0xffbe0b)), (1f, C(0xd98f00))));
            a.bluePlate = Plate("blue_plate", (u, d) => Grad(d, (0f, C(0x40aaff)), (1f, C(0x0e56be))));
            a.purplePlate = Plate("purple_plate", (u, d) => Grad(d, (0f, C(0xba6eff)), (1f, C(0x6424b2))));
            Sprite Head(string name, int top, int bottom) => Save(name, UiKitPaint.Paint(8, 64, (x, y) => Color.Lerp(C(bottom), C(top), y / 64f)));
            a.greenHead = Head("green_head", 0x46d76e, 0x0c843e); a.purpleHead = Head("purple_head", 0xba6eff, 0x6424b2); a.goldHead = Head("gold_head", 0xffd63c, 0xf5a000);
            a.white = Save("white", UiKitPaint.Paint(8, 8, (x, y) => Color.white));
            a.fadeRight = Plate("fade_right", (u, d) => new Color(1f, 1f, 1f, 1f - u));
            a.fadeDown = Save("fade_down", UiKitPaint.Paint(8, 128, (x, y) => new Color(1f, 1f, 1f, y / 128f)));
            a.topLine = Save("top_line", UiKitPaint.Paint(128, 4, (x, y) => C(0xffd257, Mathf.Lerp(1f, 0.1f, x / 128f))));
            a.rowAccent = Save("row_accent", UiKitPaint.Paint(52, 184, (x, y) => { float left = 45f * y / 184f; return x >= left && x <= left + 7f ? C(0xffc21a) : None; }));   // 2 texels per unit: 22.5 units of slant, 3.5 wide
            a.checker = Save("checker", UiKitPaint.Paint(185, 165, (x, y) => (((int)(x / 27.5f) + (int)((165f - y) / 27.5f)) & 1) == 1 ? C(0xffc21a) : C(0x10131a)));
            a.chevron = Save("chevron", Shape("M 0 0 h 18 l 22 24 l -22 24 H 0 l 22 -24 z", 0f, 0f, 40f, 48f, 2.5f, (x, y) => C(0x15110a)));
            a.streak = Save("streak", UiKitPaint.Paint(128, 8, (x, y) => new Color(1f, 1f, 1f, 1f - Mathf.Abs(x / 64f - 1f))));
            a.dot = Save("dot", UiKitPaint.Paint(32, 32, (x, y) => new Color(1f, 1f, 1f, Mathf.Clamp01(1f - new Vector2(x - 16f, y - 16f).magnitude / 15f))));
            a.flare = Save("flare", UiKitPaint.Paint(128, 128, (x, y) => { float r = new Vector2(x - 64f, y - 64f).magnitude / 64f; return new Color(1f, 1f, 1f, r < 0.2f ? Mathf.Lerp(1f, 0.16f, r / 0.2f) : Mathf.Lerp(0.16f, 0f, (r - 0.2f) / 0.62f)); }));
        }

        // ------------------------------------------------------------------ glows
        static float Cdf(float x) => 1f / (1f + Mathf.Exp(-1.702f * x));   // close to the normal distribution

        /// <summary>A blurred slanted plate in white (tinted by the Image). Sizes in layout pixels.</summary>
        static Texture2D Glow(float w, float h, float margin, float slant, float blur, float scale)
        {
            int W = Mathf.RoundToInt((w + 2f * margin) * scale), H = Mathf.RoundToInt((h + 2f * margin) * scale);
            return UiKitPaint.Paint(W, H, (px, py) =>
            {
                float x = px / scale - margin, y = py / scale - margin, lean = slant * Mathf.Clamp01(y / h);
                float a = (Cdf((x - lean) / blur) - Cdf((x - (w - slant + lean)) / blur)) * (Cdf(y / blur) - Cdf((y - h) / blur));
                float edge = Mathf.Min(Mathf.Min(px, W - px), Mathf.Min(py, H - py)) / (margin * scale * 0.5f);   // fades to nothing before the picture ends
                return new Color(1f, 1f, 1f, a * Mathf.SmoothStep(0f, 1f, edge));
            });
        }

        static void Glows(SlantArt a)
        {
            a.startGlow = Save("start_glow", Glow(452f, 140f, 75f, 38f, 30f, 0.4f));
            a.cardGlow = Save("card_glow", Glow(838f, 540f, 60f, 34f, 17f, 0.25f));
        }

        // ------------------------------------------------------------------ level road
        static List<Vector2> Hex(float cx, float cy, float rx, float ry) => new List<Vector2> { new Vector2(cx - rx * 0.5f, cy - ry), new Vector2(cx + rx * 0.5f, cy - ry), new Vector2(cx + rx, cy), new Vector2(cx + rx * 0.5f, cy + ry), new Vector2(cx - rx * 0.5f, cy + ry), new Vector2(cx - rx, cy) };

        static Sprite HexBadge(string name, float rx, float ry, Color[] rim, Color[] face)
        {
            const float S = 2.5f; int W = Mathf.RoundToInt(rx * 2f * S), H = Mathf.RoundToInt(ry * 2f * S); var outer = new List<List<Vector2>> { Hex(rx, ry, rx, ry) }; float ix = rx - 7.7f, iy = ix * ry / rx; var inner = new List<List<Vector2>> { Hex(rx, ry, ix, iy) };
            return Save(name, UiKitPaint.Paint(W, H, (px, py) =>
            {
                var p = new Vector2(px / S, (H - py) / S); if (!Inside(outer, p)) return None;
                return Inside(inner, p) ? Three(face, (p.y - ry + iy) / (2f * iy)) : Three(rim, p.y / (2f * ry));
            }));
        }
        static Color Three(Color[] c, float t) => Grad(t, (0f, c[0]), (0.5f, c[1]), (1f, c[2]));

        static Sprite HexLine(string name, float rx, float ry, float line, Color colour)
        {
            const float S = 2f; float m = line * 0.6f; int W = Mathf.RoundToInt((rx + m) * 2f * S), H = Mathf.RoundToInt((ry + m) * 2f * S); var hex = new List<List<Vector2>> { Hex(rx + m, ry + m, rx, ry) };
            return Save(name, UiKitPaint.Paint(W, H, (px, py) => Distance(hex, new Vector2(px / S, (H - py) / S)) <= line * 0.5f ? colour : None));
        }

        const string StarPath = "M 0 -12 L 3.5 -4 L 12 -3.7 L 5.5 2.2 L 7.4 11 L 0 6.2 L -7.4 11 L -5.5 2.2 L -12 -3.7 L -3.5 -4 z";
        static Sprite Star(string name, Func<float, Color> fill, Color line)
        {
            const float S = 4f; var star = Parse(StarPath);
            return Save(name, UiKitPaint.Paint(104, 104, (px, py) => { var p = new Vector2(px / S - 13f, (104f - py) / S - 13.5f); if (Distance(star, p) <= 0.5f) return line; return Inside(star, p) ? fill((p.y + 12f) / 23f) : None; }));
        }

        static void Road(SlantArt a)
        {
            var gold = new[] { C(0xfff0a8), C(0xffc21a), C(0xb56f00) }; Color Mid(int x, int y) => Color.Lerp(C(x), C(y), 0.5f);
            a.hexDone = HexBadge("hex_done", 48.4f, 41.8f, gold, new[] { C(0x2b3754), Mid(0x2b3754, 0x0b1020), C(0x0b1020) });
            a.hexCurrent = HexBadge("hex_current", 68.2f, 58.9f, gold, new[] { C(0xffdc55), C(0xffae00), C(0xffc21a) });
            a.hexLocked = HexBadge("hex_locked", 48.4f, 41.8f, new[] { C(0xaab4c6), Mid(0xaab4c6, 0x3b4355), C(0x3b4355) }, new[] { C(0x232a38), Mid(0x232a38, 0x0d1119), C(0x0d1119) });
            a.hexRing = HexLine("hex_ring", 68.2f, 58.9f, 3f, C(0xffc21a)); a.hexSelect = HexLine("hex_select", 56f, 48.4f, 2.2f, C(0xffd65a));
            a.shadow = Save("shadow", UiKitPaint.Paint(110, 26, (x, y) => { float r = new Vector2((x - 55f) / 54f, (y - 13f) / 12f).magnitude; return new Color(0f, 0f, 0f, Dark(0.55f) * Mathf.Clamp01((1f - r) * 5f)); }));
            a.starGold = Star("star_gold", d => Three(gold, d), C(0x7a4b00)); a.starEmpty = Star("star_empty", d => C(0x1c2230), C(0x6b7488));
            var tip = Parse("M -13 40 L 0 58 L 13 40 z");
            a.cabSign = Save("cab_sign", UiKitPaint.Paint(260, 160, (px, py) =>   // 104x64 layout pixels, from (-52,-6)
            {
                var p = new Vector2(px / 2.5f - 52f, (160f - py) / 2.5f - 6f); float qx = Mathf.Abs(p.x) - 40f, qy = Mathf.Abs(p.y - 19f) - 13f, d = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - 10f;
                if (Mathf.Abs(d) <= 1.5f) return C(0x15110a); if (d < 0f) return Three(gold, (p.y + 4f) / 46f); return Inside(tip, p) ? C(0xffc21a) : None;
            }));
        }

        // ------------------------------------------------------------------ icons
        static void Icons(SlantArt a)
        {
            Color gold = C(0xffc21a); Texture2D Svg(string path, float w, float h, float scale, Color c) => Shape(path, 0f, 0f, w, h, scale, (x, y) => c);
            a.iconGarage = Save("icon_garage", Svg("M 2 9 l 10 -6 l 10 6 v 12 h -3 v -9 H 5 v 9 H 2 z M 7 14 h 10 v 7 h -2 v -2 H 9 v 2 H 7 z", 24f, 24f, 5f, gold)); a.iconGarageWhite = Save("icon_garage_white", Svg("M 2 9 l 10 -6 l 10 6 v 12 h -3 v -9 H 5 v 9 H 2 z M 7 14 h 10 v 7 h -2 v -2 H 9 v 2 H 7 z", 24f, 24f, 5f, Color.white));
            a.iconGift = Save("icon_gift", Svg("M 3 8 h 18 v 4 H 3 z M 4 13 h 7 v 9 H 4 z M 13 13 h 7 v 9 h -7 z M 12 7 C 9 0 3 4 8 7 z M 12 7 c 3 -7 9 -3 4 0 z", 24f, 24f, 5f, gold)); a.iconGiftWhite = Save("icon_gift_white", Svg("M 3 8 h 18 v 4 H 3 z M 4 13 h 7 v 9 H 4 z M 13 13 h 7 v 9 h -7 z M 12 7 C 9 0 3 4 8 7 z M 12 7 c 3 -7 9 -3 4 0 z", 24f, 24f, 5f, Color.white));
            a.iconVideo = Save("icon_video", Svg("M 2 5 h 20 v 14 H 2 z M 10 8 v 8 l 6 -4 z", 24f, 24f, 5f, gold)); a.iconVideoWhite = Save("icon_video_white", Svg("M 2 5 h 20 v 14 H 2 z M 10 8 v 8 l 6 -4 z", 24f, 24f, 5f, Color.white));
            a.iconBack = Save("icon_back", Svg("M 16 0 L 0 16 l 16 16 v -10 h 20 V 10 H 16 z", 36f, 32f, 2.5f, gold));
            a.iconNext = Save("icon_next", Svg("M 20 0 L 36 16 l -16 16 v -10 H 0 V 10 H 20 z", 36f, 32f, 2.5f, gold));
            const string Lock = "M 3 13 V 9 a 9 9 0 0 1 18 0 v 4 h 2 v 17 H 1 V 13 z M 7 13 h 10 V 9 A 5 5 0 0 0 7 9 z";
            a.iconLock = Save("icon_lock", Svg(Lock, 24f, 30f, 3f, gold)); a.iconLockGrey = Save("icon_lock_grey", Svg(Lock, 24f, 31f, 3f, C(0x8f9ab0)));
            a.iconPlus = Save("icon_plus", Svg("M 9.5 3 h 5 v 6.5 h 6.5 v 5 h -6.5 v 6.5 h -5 v -6.5 H 3 v -5 h 6.5 z", 24f, 24f, 3f, C(0x15110a)));
            var body = Parse("M 7 34 c 2 -9 24 -9 26 0 z"); a.iconPerson = Save("icon_person", UiKitPaint.Paint(100, 100, (x, y) => { var p = new Vector2(x / 2.5f, (100f - y) / 2.5f); return (p - new Vector2(20f, 15f)).magnitude <= 7f || Inside(body, p) ? Color.white : None; }));
            a.iconCoin = Save("icon_coin", UiKitPaint.Paint(108, 108, (x, y) => { float r = new Vector2(x - 54f, y - 54f).magnitude / 3f; return r > 17f ? None : Mathf.Abs(r - 12f) <= 1.5f ? C(0xa96c00) : gold; }));
            var star = Parse(StarPath); a.iconStar = Save("icon_star", UiKitPaint.Paint(104, 104, (x, y) => Inside(star, new Vector2(x / 4f - 13f, (104f - y) / 4f - 13.5f)) ? gold : None));
            var rays = new List<List<Vector2>>(); foreach (var s in new[] { new[] { 12f, 2f, 12f, 6f }, new[] { 12f, 18f, 12f, 22f }, new[] { 2f, 12f, 6f, 12f }, new[] { 18f, 12f, 22f, 12f }, new[] { 5f, 5f, 8f, 8f }, new[] { 16f, 16f, 19f, 19f }, new[] { 5f, 19f, 8f, 16f }, new[] { 16f, 8f, 19f, 5f } })
            { Vector2 p = new Vector2(s[0], s[1]), q = new Vector2(s[2], s[3]), n = (q - p).normalized; n = new Vector2(-n.y, n.x); rays.Add(new List<Vector2> { p + n, q + n, q - n, p - n }); }
            a.iconGear = Save("icon_gear", UiKitPaint.Paint(96, 96, (x, y) => { var p = new Vector2(x / 4f, (96f - y) / 4f); return Mathf.Abs((p - new Vector2(12f, 12f)).magnitude - 3f) <= 1f || Inside(rays, p) ? Color.white : None; }));
        }

        // ------------------------------------------------------------------ small vector painter (y down, as in the layouts)
        static Texture2D Shape(string path, float x0, float y0, float w, float h, float scale, Func<float, float, Color> shade)
        {
            var s = Parse(path); int W = Mathf.RoundToInt(w * scale), H = Mathf.RoundToInt(h * scale);
            return UiKitPaint.Paint(W, H, (px, py) => { var p = new Vector2(x0 + px / scale, y0 + (H - py) / scale); return Inside(s, p) ? shade(p.x, p.y) : None; });
        }

        static bool Inside(List<List<Vector2>> shape, Vector2 p)
        {
            bool inside = false;
            foreach (var g in shape) for (int i = 0, j = g.Count - 1; i < g.Count; j = i++) if (g[i].y > p.y != g[j].y > p.y && p.x < (g[j].x - g[i].x) * (p.y - g[i].y) / (g[j].y - g[i].y) + g[i].x) inside = !inside;
            return inside;
        }

        static float Distance(List<List<Vector2>> shape, Vector2 p)
        {
            float best = float.MaxValue;
            foreach (var g in shape) for (int i = 0, j = g.Count - 1; i < g.Count; j = i++) { var d = g[j] - g[i]; if (d.sqrMagnitude < 1e-8f) continue; best = Mathf.Min(best, (g[i] + d * Mathf.Clamp01(Vector2.Dot(p - g[i], d) / d.sqrMagnitude) - p).magnitude); }
            return best;
        }

        /// <summary>SVG path with blanks between all parts: M L H V C A(circles) Z, upper and lower case. Curves become short lines.</summary>
        static List<List<Vector2>> Parse(string path)
        {
            var t = path.Split(' '); var all = new List<List<Vector2>>(); List<Vector2> now = null; var p = Vector2.zero; int i = 0; float N() => float.Parse(t[i++], CultureInfo.InvariantCulture);
            while (i < t.Length)
            {
                char c = t[i++][0]; bool rel = char.IsLower(c); var from = rel ? p : Vector2.zero; Vector2 P() { float x = N(); return from + new Vector2(x, N()); }
                switch (char.ToUpperInvariant(c))
                {
                    case 'M': now = new List<Vector2>(); all.Add(now); p = P(); now.Add(p); break;
                    case 'L': p = P(); now.Add(p); break;
                    case 'H': p = new Vector2(from.x + N(), p.y); now.Add(p); break;
                    case 'V': p = new Vector2(p.x, from.y + N()); now.Add(p); break;
                    case 'C': { Vector2 a = p, b = P(), d = P(), e = P(); for (int k = 1; k <= 16; k++) { float s = k / 16f, r = 1f - s; now.Add(r * r * r * a + 3f * r * r * s * b + 3f * r * s * s * d + s * s * s * e); } p = e; break; }
                    case 'A':
                    {
                        float radius = N(); N(); N(); bool large = N() > 0f, sweep = N() > 0f; Vector2 a = p, e = P(), m = (a + e) * 0.5f, d = e - a; float half = d.magnitude * 0.5f; radius = Mathf.Max(radius, half);
                        var side = new Vector2(-d.y, d.x).normalized * Mathf.Sqrt(Mathf.Max(0f, radius * radius - half * half)); var o = large == sweep ? m - side : m + side;
                        float a0 = Mathf.Atan2(a.y - o.y, a.x - o.x), a1 = Mathf.Atan2(e.y - o.y, e.x - o.x); if (sweep && a1 <= a0) a1 += 2f * Mathf.PI; if (!sweep && a1 >= a0) a1 -= 2f * Mathf.PI;
                        for (int k = 1; k <= 24; k++) { float q = Mathf.Lerp(a0, a1, k / 24f); now.Add(o + radius * new Vector2(Mathf.Cos(q), Mathf.Sin(q))); } p = e; break;
                    }
                    case 'Z': p = now[0]; break;
                    default: throw new Exception("path command " + c);
                }
            }
            return all;
        }

        // ------------------------------------------------------------------ backgrounds
        static void Backgrounds(SlantArt a)
        {
            string photo = Dir + "/menu_background.jpg"; File.Copy(Source + "/menu_background.jpg", photo, true); a.menuBackground = Import(photo, 0f, true);
            a.menuShade = Save("menu_shade", UiKitPaint.Paint(256, 144, (x, y) =>
            {
                float u = x / 256f, up = y / 144f, left = u < 0.25f ? Mathf.Lerp(0.88f, 0.55f, u / 0.25f) : Mathf.Lerp(0.55f, 0f, (u - 0.25f) / 0.21f), low = Mathf.Lerp(0.7f, 0f, up / 0.24f), top = Mathf.Lerp(0.6f, 0f, (1f - up) / 0.16f);
                var c = C(0x03060c); c.a = Dark(1f - (1f - left) * (1f - low) * (1f - top)); return c;
            }), 0f, false);
            a.levelShade = Save("level_shade", UiKitPaint.Paint(16, 256, (x, y) => { float d = 1f - y / 256f; var c = C(0x020409); c.a = Dark(d < 0.22f ? Mathf.Lerp(0.7f, 0f, d / 0.22f) : Mathf.Lerp(0f, 0.75f, (d - 0.55f) / 0.45f)); return c; }), 0f, false);

            var src = new Texture2D(2, 2, TextureFormat.RGB24, false); src.LoadImage(File.ReadAllBytes(photo)); const int W = 384, H = 216, R = 11; var px = new Color[W * H]; var tmp = new Color[W * H]; var k = new float[R + 1]; float sum = 0f;
            for (int i = 0; i <= R; i++) { k[i] = Mathf.Exp(-i * i / (2f * 3.5f * 3.5f)); sum += i == 0 ? k[i] : 2f * k[i]; }   // 14 px blur at 1536
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { var c = Color.clear; for (int j = 0; j < 4; j++) for (int i = 0; i < 4; i++) c += src.GetPixel(x * 4 + i, y * 4 + j); px[y * W + x] = c / 16f; }
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { var c = Color.clear; for (int i = -R; i <= R; i++) c += px[y * W + Mathf.Clamp(x + i, 0, W - 1)] * k[Mathf.Abs(i)]; tmp[y * W + x] = c / sum; }
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { var c = Color.clear; for (int i = -R; i <= R; i++) c += tmp[Mathf.Clamp(y + i, 0, H - 1) * W + x] * k[Mathf.Abs(i)]; c *= 0.34f / sum; c.a = 1f; px[y * W + x] = c; }
            UnityEngine.Object.DestroyImmediate(src); var blur = new Texture2D(W, H, TextureFormat.RGB24, false); blur.SetPixels(px); blur.Apply(); a.menuBackgroundBlur = Save("menu_background_blur", blur, 0f, false);
        }

        // ------------------------------------------------------------------ Daily Reward, Free Coins, Settings (PROMPT_74)
        static void Pages(SlantArt a)
        {
            Color gold = C(0xffc21a);
            Sprite Shade(string name, float top, float middle, float bottom) => Save(name, UiKitPaint.Paint(16, 256, (x, y) => { float d = 1f - y / 256f; var c = C(0x020306); c.a = Dark(d < 0.4f ? Mathf.Lerp(top, middle, d / 0.4f) : Mathf.Lerp(middle, bottom, (d - 0.4f) / 0.6f)); return c; }), 0f, false);
            a.pageShade = Shade("page_shade", 0.75f, 0.35f, 0.8f); a.dailyShade = Shade("daily_shade", 0.6f, 0.15f, 0.7f);

            // day / offer cards: 9-sliced boxes with a line around them, one texel per layout pixel
            Sprite Box(string name, float line, Color edge, Color top, Color bottom)
            {
                const int W = 32, H = 128;
                Save(name, UiKitPaint.Paint(W, H, (x, y) => x < line || y < line || x > W - line || y > H - line ? edge : Color.Lerp(bottom, top, y / H)));
                return Sliced($"{Sprites}/{name}.png", Mathf.Ceil(line) + 1f);
            }
            a.cardBox = Box("card_box", 2f, C(0x6d778c), C(0x242c3e, 0.96f), C(0x080b13, 0.95f));
            a.cardBoxOn = Box("card_box_on", 3f, gold, C(0x6e4e08, 0.96f), C(0x140e04, 0.96f));
            const float Margin = 50f, Blur = 14f; const int N = 200;
            Save("box_glow", UiKitPaint.Paint(N, N, (x, y) => { float a1 = (Cdf((x - Margin) / Blur) - Cdf((x - (N - Margin)) / Blur)) * (Cdf((y - Margin) / Blur) - Cdf((y - (N - Margin)) / Blur)); return new Color(1f, 1f, 1f, a1 * Mathf.SmoothStep(0f, 1f, Mathf.Min(Mathf.Min(x, N - x), Mathf.Min(y, N - y)) / 20f)); }));
            a.boxGlow = Sliced($"{Sprites}/box_glow.png", 90f);
            a.goldFade = Save("gold_fade", UiKitPaint.Paint(128, 4, (x, y) => C(0xffc21a, 1f - Mathf.Abs(x / 64f - 1f))));

            // settings
            a.tile = Plate("tile", (u, d) => Color.Lerp(C(0x222a3c, 0.96f), C(0x090d16, 0.95f), d));
            a.settingsRow = Plate("settings_row", (u, d) => Color.Lerp(C(0x222a3c, 0.95f), C(0x090d16, 0.90f), u));
            a.segmentOff = Plate("segment_off", (u, d) => C(0x131a29));
            a.sliderFill = Save("slider_gold", UiKitPaint.Paint(128, 8, (x, y) => Color.Lerp(C(0xf29a00), C(0xffdc55), x / 128f)));
            Sprite Pill(string name, Color edge, Color top, Color bottom) => Save(name, UiKitPaint.Paint(272, 88, (x, y) =>   // 136x44 layout pixels
            {
                float d = new Vector2(x - Mathf.Clamp(x, 44f, 228f), y - 44f).magnitude; return d > 44f ? None : d > 40f ? edge : Color.Lerp(bottom, top, y / 88f);
            }));
            a.switchOn = Pill("switch_on", C(0xfff0b0), C(0xf29a00), C(0xffdc55)); a.switchOff = Pill("switch_off", C(0x59637a), C(0x1a2130), C(0x1a2130));
            a.knob = Save("knob", UiKitPaint.Paint(80, 80, (x, y) => new Vector2(x - 40f, y - 40f).magnitude > 39f ? None : Color.Lerp(Color.white, C(0x8a93a5), new Vector2(x - 28f, y - 52f).magnitude / 52f)));

            Sprite Lines(string name, float box, float width, Color colour, params string[] paths)
            {
                const float S = 3f; var all = new List<List<Vector2>>(); foreach (var p in paths) all.AddRange(Parse(p)); int n = Mathf.RoundToInt(box * S);
                return Save(name, UiKitPaint.Paint(n, n, (px, py) => Open(all, new Vector2(px / S, (n - py) / S)) <= width * 0.5f ? colour : None));
            }
            string Ring(float x, float y, float r) => FormattableString.Invariant($"M {x - r} {y} A {r} {r} 0 0 1 {x + r} {y} A {r} {r} 0 0 1 {x - r} {y}");
            a.iconCheck = Lines("icon_check", 24f, 4.2f, C(0x15110a), "M 3 13 L 9 19 L 21 5");
            a.iconClose = Lines("icon_close", 24f, 4.5f, gold, "M 4 4 L 20 20", "M 20 4 L 4 20");
            a.iconSound = Lines("icon_sound", 48f, 4f, gold, "M 7 19 h 8 l 14 -9 v 28 l -14 -9 H 7 L 7 19", "M 35 17 C 39 21 39 27 35 31", "M 40 12 C 47 19 47 29 40 36");
            a.iconMusic = Lines("icon_music", 48f, 4f, gold, "M 18 36 V 10 l 22 -4 v 26", Ring(12f, 36f, 6f), Ring(34f, 32f, 6f));
            a.iconVibration = Lines("icon_vibration", 48f, 4f, gold, "M 16 6 h 16 v 36 H 16 L 16 6", "M 8 16 v 16", "M 40 16 v 16");
            a.iconGraphics = Lines("icon_graphics", 48f, 4f, gold, "M 5 8 h 38 v 26 H 5 L 5 8", "M 16 42 h 16", "M 24 34 v 8");
            a.iconControls = Lines("icon_controls", 48f, 4f, gold, Ring(24f, 24f, 19f), Ring(24f, 24f, 5f), "M 5 22 h 14", "M 29 22 h 14", "M 24 29 v 14");
            a.iconSensitivity = Lines("icon_sensitivity", 48f, 4f, gold, "M 5 24 h 38", "M 13 15 l -9 9 l 9 9", "M 35 15 l 9 9 l -9 9");

            Sprite Copy(string from, string name) { string to = $"{Sprites}/{name}.png"; File.Copy($"{Source}/{from}.png", to, true); return Import(to, 0f, false); }
            a.coin = Copy("coin", "coin"); a.coinStack = Copy("stack", "coin_stack"); a.pouch = Copy("pouch", "pouch"); a.camera = Copy("camera", "camera");
            a.cityTaxi = CityTaxi();
        }

        /// <summary>Cuts away the empty margin, so the car fills the box it is given.</summary>
        static Texture2D Trim(Texture2D t)
        {
            var p = t.GetPixels32(); int x0 = t.width, y0 = t.height, x1 = 0, y1 = 0;
            for (int y = 0; y < t.height; y++) for (int x = 0; x < t.width; x++) if (p[y * t.width + x].a > 8) { x0 = Mathf.Min(x0, x); y0 = Mathf.Min(y0, y); x1 = Mathf.Max(x1, x); y1 = Mathf.Max(y1, y); }
            if (x1 <= x0 || y1 <= y0) throw new Exception("the car picture came out empty");
            var cut = new Texture2D(x1 - x0 + 1, y1 - y0 + 1, TextureFormat.RGBA32, false); cut.SetPixels(t.GetPixels(x0, y0, cut.width, cut.height)); cut.Apply(); UnityEngine.Object.DestroyImmediate(t); return cut;
        }

        static Sprite Sliced(string path, float border)
        {
            var imp = (TextureImporter)AssetImporter.GetAtPath(path); imp.spriteBorder = new Vector4(border, border, border, border); imp.SaveAndReimport(); return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>Distance to the strokes of a path: unlike <see cref="Distance"/> the last point is not joined to the first.</summary>
        static float Open(List<List<Vector2>> shape, Vector2 p)
        {
            float best = float.MaxValue;
            foreach (var g in shape) for (int i = 1; i < g.Count; i++) { var d = g[i] - g[i - 1]; if (d.sqrMagnitude < 1e-8f) continue; best = Mathf.Min(best, (g[i - 1] + d * Mathf.Clamp01(Vector2.Dot(p - g[i - 1], d) / d.sqrMagnitude) - p).magnitude); }
            return best;
        }

        /// <summary>The garage's own City Taxi, rendered like its thumbnail but twice as large (the thumbnail is too small for the cards).</summary>
        static Sprite CityTaxi()
        {
            var car = AssetDatabase.LoadAssetAtPath<RealDrive.Levels.CarInfo>("Assets/_Project/Data/Vehicles/Garage/urban.asset");
            if (car == null || car.previewPrefab == null) throw new Exception("City Taxi (urban) is missing");
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            try
            {
                var sun = new GameObject("Sun", typeof(Light)); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(sun, scene);
                var l = sun.GetComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.5f; sun.transform.rotation = Quaternion.Euler(40f, -25f, 0f);
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.7f, 0.72f, 0.76f);
                ShaderUtil.allowAsyncCompilation = false;
                UnityEngine.Object.DestroyImmediate(GarageCarViewer.Snapshot(car.previewPrefab, 64, 40, scene));   // warm-up: the first batch render comes out unlit
                return Save("city_taxi", Trim(GarageCarViewer.Snapshot(car.previewPrefab, 512, 320, scene)));
            }
            finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
        }

        // ------------------------------------------------------------------ Pause, Level Complete, Level Failed (PROMPT_75)
        /// <summary>Only the PROMPT_75 pictures and title materials; everything built before stays as it is.</summary>
        public static void BuildResultArt()
        {
            var art = SlantArt.Need(); Results(art); Atlas(); ResultMetals(art); EditorUtility.SetDirty(art); AssetDatabase.SaveAssets();
            foreach (var f in typeof(SlantArt).GetFields()) if (typeof(UnityEngine.Object).IsAssignableFrom(f.FieldType) && !(f.GetValue(art) as UnityEngine.Object)) throw new Exception("SlantArt." + f.Name + " is empty");
        }

        // ------------------------------------------------------------------ first start and pop-ups (PROMPT_76)
        /// <summary>Only the PROMPT_76 pictures; everything built before stays as it is.</summary>
        public static void BuildFirstStartArt()
        {
            var art = SlantArt.Load(); if (art == null) throw new Exception("SlantArt.asset is missing");
            FirstStart(art); Atlas(); EditorUtility.SetDirty(art); AssetDatabase.SaveAssets();
            foreach (var f in typeof(SlantArt).GetFields()) if (typeof(UnityEngine.Object).IsAssignableFrom(f.FieldType) && !(f.GetValue(art) as UnityEngine.Object)) throw new Exception("SlantArt." + f.Name + " is empty");
        }

        /// <summary>Signed distance to a rounded rectangle of w x h from its own centre.</summary>
        static float Round(float x, float y, float w, float h, float radius)
        {
            float qx = Mathf.Abs(x - w * 0.5f) - w * 0.5f + radius, qy = Mathf.Abs(y - h * 0.5f) - h * 0.5f + radius;
            return new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        static void FirstStart(SlantArt a)
        {
            Color gold = C(0xffc21a), steel = C(0x59637a);
            // the box of the pop-ups, 9-sliced: a grey line around it, a gold one on top (one texel per unit)
            Save("dialog_box", UiKitPaint.Paint(32, 128, (x, y) => y > 124f ? gold : x < 2.5f || y < 2.5f || x > 29.5f ? C(0x6d778c) : Color.Lerp(C(0x070a11, 0.985f), C(0x1e2638, 0.985f), y / 128f)));
            a.dialogBox = Sliced($"{Sprites}/dialog_box.png", 6f);
            a.redButton = Plate("red_button", (u, d) => Grad(d, (0f, C(0xff6b5e)), (0.5f, C(0xd22f22)), (1f, C(0x9e1a10))));

            Sprite Portrait(string name, Color line) => Save(name, UiKitPaint.Paint(330, 500, (x, y) =>
            {
                if (x < 3f || y < 3f || x > 327f || y > 497f) return line;
                var e = new Vector2((x - 165f) / 233f, (y - 350f) / 495f);   // the ellipse of the layout: centre at 30 % from the top
                return Color.Lerp(C(0x33405c), C(0x090d16), Mathf.Clamp01(e.magnitude / 0.75f));
            }), 0f, false);
            a.portraitBox = Portrait("portrait_box", steel); a.portraitBoxOn = Portrait("portrait_box_on", gold);

            Sprite Ring(string name, Color line)
            {
                Save(name, UiKitPaint.Paint(64, 64, (x, y) => Round(x, y, 64f, 64f, 14f) <= 0f && Round(x - 5f, y - 5f, 54f, 54f, 9f) > 0f ? line : None));
                return Sliced($"{Sprites}/{name}.png", 16f);
            }
            a.flagRing = Ring("flag_ring", steel); a.flagRingOn = Ring("flag_ring_on", gold);
            a.flagGloss = Save("flag_gloss", UiKitPaint.Paint(128, 96, (x, y) =>
            {
                float t = (96f - y) / 96f * 0.8f + x / 128f * 0.2f;   // 165 degrees: nearly from the top
                return t < 0.42f ? new Color(1f, 1f, 1f, Mathf.Lerp(0.3f, 0.07f, t / 0.42f)) : new Color(0f, 0f, 0f, Mathf.Lerp(0f, 0.25f, (t - 0.43f) / 0.57f));
            }), 0f, false);
            a.dotGloss = Save("dot_gloss", UiKitPaint.Paint(80, 80, (x, y) => { float r = new Vector2(x - 40f, y - 40f).magnitude; return r > 39f ? None : new Color(1f, 1f, 1f, 0.55f * Mathf.Clamp01(1f - new Vector2(x - 28f, y - 52f).magnitude / 36f)); }));
            a.dotRing = Save("dot_ring", UiKitPaint.Paint(104, 104, (x, y) => { float r = new Vector2(x - 52f, y - 52f).magnitude; return r <= 51f && r >= 45f ? Color.white : None; }));

            var shield = Parse("M 24 1 L 45 9 V 24 C 45 38 36 47 24 52 C 12 47 3 38 3 24 V 9 z"); var tick = new List<List<Vector2>> { new List<Vector2> { new Vector2(13f, 26f), new Vector2(21f, 34f), new Vector2(36f, 18f) } };
            a.iconShield = Save("icon_shield", UiKitPaint.Paint(192, 212, (px, py) => { var p = new Vector2(px / 4f, (212f - py) / 4f); return !Inside(shield, p) ? None : Open(tick, p) <= 3f ? C(0x15110a) : gold; }));
            Sprite Stroke(string name, float width, params string[] paths)
            {
                var all = new List<List<Vector2>>(); foreach (var p in paths) all.AddRange(Parse(p));
                return Save(name, UiKitPaint.Paint(96, 96, (px, py) => Open(all, new Vector2(px / 4f, (96f - py) / 4f)) <= width * 0.5f ? Color.white : None));
            }
            a.iconCross = Stroke("icon_cross", 4.5f, "M 4 4 L 20 20", "M 20 4 L 4 20");
            a.iconLeft = Stroke("icon_left", 5f, "M 15 4 L 8 12 L 15 20"); a.iconRight = Stroke("icon_right", 5f, "M 9 4 L 16 12 L 9 20");
        }

        const string ResultStarPath = "M 0 -50 L 14.7 -15.5 L 52 -12.5 L 23.5 12 L 32 48 L 0 29 L -32 48 L -23.5 12 L -52 -12.5 L -14.7 -15.5 z";

        static void Results(SlantArt a)
        {
            a.pauseRow = Plate("pause_row", (u, d) => Color.Lerp(C(0x283246, 0.96f), C(0x0e1420, 0.93f), d));
            a.statRow = Plate("stat_plate", (u, d) => Color.Lerp(C(0x1e2638, 0.96f), C(0x0a0e18, 0.91f), d));
            a.darkButton = Plate("dark_button", (u, d) => Color.Lerp(C(0x465065), C(0x141927), d));
            a.greenButton = Plate("green_button", (u, d) => Grad(d, (0f, C(0x59f08f)), (0.48f, C(0x1fbf57)), (0.52f, C(0x149a40)), (1f, C(0x1fb653))));

            Sprite Round(string name, Color edge) => Save(name, UiKitPaint.Paint(128, 128, (x, y) =>   // 88 layout pixels
            {
                float r = new Vector2(x - 64f, y - 64f).magnitude; if (r > 63f) return None;
                return r > 58.6f ? edge : Color.Lerp(C(0x465065), C(0x0b0e16), new Vector2(x - 56f, y - 84f).magnitude / 82f);
            }));
            a.roundButton = Round("round_button", C(0xffc21a)); a.roundButtonOff = Round("round_button_off", C(0x6b7488));

            // the silver frame around the square ad: two texels per three layout pixels, corners cut top left and bottom right
            a.adFrame = Save("ad_frame", UiKitPaint.Paint(450, 375, (x, y) =>
            {
                const float W = 450f, H = 375f, Cut = 19f, In = 6f; float top = H - y;
                if (x + top < Cut || (W - x) + y < Cut) return None;
                if (x > In && x < W - In && y > In && y < H - In && x + top >= Cut + In * 1.4f && (W - x) + y >= Cut + In * 1.4f) return C(0x0a0d15);
                return Grad((x / W * 0.45f + top / H * 0.55f), (0f, C(0xf3f6fa)), (0.35f, C(0x5b6475)), (0.6f, C(0xcfd6e1)), (1f, C(0x2e3543)));
            }), 0f, false);

            Sprite SideShade(string name, float from, float middle, float at) => Save(name, UiKitPaint.Paint(256, 4, (x, y) => { float u = x / 256f; var c = C(0x030509); c.a = Dark(u < at ? Mathf.Lerp(from, middle, u / at) : Mathf.Lerp(middle, 0f, (u - at) / (1f - at))); return c; }), 0f, false);
            a.sideShadePause = SideShade("side_shade_pause", 0.85f, 0.5f, 0.75f); a.sideShadeResult = SideShade("side_shade_result", 0.82f, 0.6f, 0.7f);

            var star = Parse(ResultStarPath); const float S = 2.5f; const int N = 290;   // 116 path units, centre (0,-1)
            Vector2 At(float px, float py) => new Vector2(px / S - 58f, (N - py) / S - 59f);
            a.resultStarOn = Save("result_star_on", UiKitPaint.Paint(N, N, (px, py) => { var p = At(px, py); if (Distance(star, p) <= 2f) return C(0xfff3b0); return Inside(star, p) ? Grad((p.y + 50f) / 98f, (0f, C(0xfff3a8)), (0.5f, C(0xffc21a)), (1f, C(0xb56f00))) : None; }));
            a.resultStarOff = Save("result_star_off", UiKitPaint.Paint(N, N, (px, py) => { var p = At(px, py); if (Distance(star, p) <= 2f) return C(0x59637a); return Inside(star, p) ? C(0x161c29) : None; }));
            a.resultStarGlow = Save("result_star_glow", UiKitPaint.Paint(128, 128, (px, py) => { var p = new Vector2(px / 0.75f - 85.3f, (128f - py) / 0.75f - 86.3f); float g = Inside(star, p) ? 1f : Mathf.Clamp01(1f - Distance(star, p) / 30f); return new Color(1f, 1f, 1f, g * g); }));

            Sprite Icon(string name, string path, float w) => Save(name, Shape(path, 0f, 0f, w, 24f, 5f, (x, y) => Color.white));
            a.iconPlay = Icon("icon_play", "M 5 2 L 22 12 L 5 22 z", 24f);
            a.iconHome = Icon("icon_home", "M 1 11 L 12 1 L 23 11 L 20 11 L 20 22 L 14.5 22 L 14.5 15 L 9.5 15 L 9.5 22 L 4 22 L 4 11 z", 24f);
            a.iconAdVideo = Icon("icon_ad_video", "M 1 4 h 22 v 16 H 1 z M 9 7.5 v 9 l 7.5 -4.5 z", 24f);
            a.iconChevrons = Icon("icon_chevrons", "M 2 3 h 6 l 9 9 l -9 9 H 2 l 9 -9 z M 13 3 h 6 l 9 9 l -9 9 h -6 l 9 -9 z", 30f);
            var head = Parse("M 14.5 8.5 L 23 9.5 L 22 1 z");
            a.iconRetry = Save("icon_retry", UiKitPaint.Paint(120, 120, (px, py) =>
            {
                var p = new Vector2(px / 5f, (120f - py) / 5f); var d = p - new Vector2(12f, 12f); float angle = Mathf.Atan2(-d.y, d.x) * Mathf.Rad2Deg;   // 0 = right, 90 = up
                return (Mathf.Abs(d.magnitude - 8.5f) <= 1.8f && !(angle > 0f && angle < 55f)) || Inside(head, p) ? Color.white : None;
            }));
            var slash = new List<List<Vector2>> { new List<Vector2> { new Vector2(5f, 4f), new Vector2(19f, 20f) } };
            a.iconMuteSlash = Save("icon_mute_slash", UiKitPaint.Paint(96, 96, (px, py) => { float d = Open(slash, new Vector2(px / 4f, (96f - py) / 4f)); return d <= 1.3f ? C(0xff5a4a) : d <= 2.3f ? C(0x0b0e16) : None; }));
        }

        /// <summary>The gold and the red title: the metal material with another picture.</summary>
        static void ResultMetals(SlantArt a)
        {
            a.metalGold = MetalCopy(a, "Gold", (0f, Color.white), (0.45f, C(0xfff3b0)), (0.52f, C(0xd99a00)), (0.8f, C(0xffd44a)), (1f, C(0xfff3b0)));
            a.metalRed = MetalCopy(a, "Red", (0f, Color.white), (0.45f, C(0xffd2cc)), (0.52f, C(0xc8271b)), (0.8f, C(0xff7a6c)), (1f, C(0xffd2cc)));
            EditorUtility.SetDirty(a); AssetDatabase.SaveAssets();
        }

        static Material MetalCopy(SlantArt a, string name, params (float at, Color c)[] stops)
        {
            const int W = 512, H = 64; const float Tan = 0.268f;
            var tex = UiKitPaint.Paint(W, H, (x, y) => Color.Lerp(Grad(1f - y / H, stops), Color.white, Mathf.Clamp01(1f - Mathf.Abs(x - W * 0.5f - (y - H * 0.5f) * Tan * 0.3f) / (0.09f * W * SlantMetalTitle.Tiling))));
            string path = $"{Dir}/metal_face_{name.ToLowerInvariant()}.png"; File.WriteAllBytes(path, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex); AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate); var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default; imp.sRGBTexture = true; imp.mipmapEnabled = false; imp.npotScale = TextureImporterNPOTScale.None; imp.wrapModeU = TextureWrapMode.Repeat; imp.wrapModeV = TextureWrapMode.Clamp; imp.filterMode = FilterMode.Bilinear; imp.textureCompression = TextureImporterCompression.Uncompressed; imp.SaveAndReimport();
            string mat = $"{FontDir}/BarlowCondensed Metal {name}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(mat);
            if (m == null) { m = new Material(a.metal); m.name = "BarlowCondensed Metal " + name; AssetDatabase.CreateAsset(m, mat); } else { m.shader = a.metal.shader; m.CopyPropertiesFromMaterial(a.metal); }
            var face = AssetDatabase.LoadAssetAtPath<Texture2D>(path); m.SetTexture("_FaceTex", face); m.SetTextureScale("_FaceTex", new Vector2(SlantMetalTitle.Tiling, 1f)); m.SetTextureOffset("_FaceTex", new Vector2(SlantMetalTitle.Rest, 0f));
            EditorUtility.SetDirty(m); AssetDatabase.SaveAssetIfDirty(m); if (!File.ReadAllText(mat).Contains(AssetDatabase.AssetPathToGUID(path))) throw new Exception("the " + name + " metal picture was not saved in the material"); return m;
        }

        // ------------------------------------------------------------------ fonts
        static TMP_FontAsset Font(string weight)
        {
            string name = "BarlowCondensed-Italic" + weight, ttf = $"{FontDir}/{name}.ttf", path = $"{FontDir}/{name} SDF.asset";
            var old = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path); if (old != null) return old;
            File.Copy($"{Source}/{name}.ttf", ttf, true); AssetDatabase.ImportAsset(ttf, ImportAssetOptions.ForceUpdate); var font = AssetDatabase.LoadAssetAtPath<Font>(ttf); if (font == null) throw new Exception("Font missing: " + ttf);
            var fa = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true); fa.name = name + " SDF"; AssetDatabase.CreateAsset(fa, path);
            fa.material.name = name + " Material"; AssetDatabase.AddObjectToAsset(fa.material, fa); foreach (var tex in fa.atlasTextures) { tex.name = name + " Atlas"; AssetDatabase.AddObjectToAsset(tex, fa); }
            if (!fa.TryAddCharacters(Chars, out string missing)) Debug.LogWarning("[RealDrive] " + name + " has no glyph for: " + missing);
            var russo = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontDir + "/RussoOne SDF.asset"); if (russo != null) fa.fallbackFontAssetTable = new List<TMP_FontAsset> { russo };   // letters of player names that Barlow does not have
            EditorUtility.SetDirty(fa); return fa;
        }

        static Material TextMaterial(string name, Material from, string shader)
        {
            string path = $"{FontDir}/{name}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path); if (m == null) { m = new Material(Shader.Find(shader)); AssetDatabase.CreateAsset(m, path); }
            m.name = name; m.SetTexture("_MainTex", from.GetTexture("_MainTex")); foreach (var p in new[] { "_TextureWidth", "_TextureHeight", "_GradientScale", "_WeightNormal", "_WeightBold" }) m.SetFloat(p, from.GetFloat(p));   // no CopyPropertiesFromMaterial: another shader's property list drops _FaceTex
            m.EnableKeyword("UNDERLAY_ON"); m.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.8f)); m.SetFloat("_UnderlayOffsetX", 0f); m.SetFloat("_UnderlayOffsetY", -0.55f); m.SetFloat("_UnderlayDilate", 0.1f); m.SetFloat("_UnderlaySoftness", 0.55f);
            EditorUtility.SetDirty(m); return m;
        }

        static void Fonts(SlantArt a)
        {
            File.Copy(Source + "/BarlowCondensed-LICENSE.txt", FontDir + "/BarlowCondensed-OFL.txt", true);
            a.semiBold = Font("600"); a.bold = Font("700"); a.black = Font("900"); AssetDatabase.SaveAssets();
            a.blackShadow = TextMaterial("BarlowCondensed Shadow", a.black.material, a.black.material.shader.name); a.metal = TextMaterial("BarlowCondensed Metal", a.black.material, "TextMeshPro/Distance Field");
            const int W = 512, H = 64; const float Tan = 0.268f;   // 15 degrees; the text covers a quarter of the width (SlantMetalTitle.Tiling)
            var tex = UiKitPaint.Paint(W, H, (x, y) =>
            {
                float d = 1f - y / H; var c = Grad(d, (0f, Color.white), (0.45f, C(0xeef2f8)), (0.52f, C(0x8f9bb0)), (0.8f, C(0xdfe5ef)), (1f, Color.white));
                return Color.Lerp(c, Color.white, Mathf.Clamp01(1f - Mathf.Abs(x - W * 0.5f - (y - H * 0.5f) * Tan * 0.3f) / (0.09f * W * SlantMetalTitle.Tiling)));
            });
            string path = Dir + "/metal_face.png"; File.WriteAllBytes(path, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex); AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate); var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default; imp.sRGBTexture = true; imp.mipmapEnabled = false; imp.npotScale = TextureImporterNPOTScale.None; imp.wrapModeU = TextureWrapMode.Repeat; imp.wrapModeV = TextureWrapMode.Clamp; imp.filterMode = FilterMode.Bilinear; imp.textureCompression = TextureImporterCompression.Uncompressed; imp.SaveAndReimport();
            AssetDatabase.SaveAssets();
        }

        /// <summary>Last step: gives the title material its picture (after all imports, so the reference is saved).</summary>
        static void Metal(SlantArt a)
        {
            var face = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/metal_face.png"); if (face == null) throw new Exception("metal_face.png is not imported");
            string mat = FontDir + "/BarlowCondensed Metal.mat"; AssetDatabase.SaveAssets(); Resources.UnloadAsset(a.metal); AssetDatabase.ImportAsset(mat, ImportAssetOptions.ForceUpdate);   // a material whose properties were just copied from another shader drops the picture: load it fresh
            a.metal = AssetDatabase.LoadAssetAtPath<Material>(mat); a.metal.SetTexture("_FaceTex", face); a.metal.SetTextureScale("_FaceTex", new Vector2(SlantMetalTitle.Tiling, 1f)); a.metal.SetTextureOffset("_FaceTex", new Vector2(SlantMetalTitle.Rest, 0f)); EditorUtility.SetDirty(a.metal); AssetDatabase.SaveAssetIfDirty(a.metal);
        }
    }
}

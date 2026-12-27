using System;
using System.IO;
using RealDrive.Core;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Real Drive > UI > Build Menu Art (flag Logs/rd_menuart.flag): imports the owner's icons (Sprite, ASTC 6x6 on Android), fills Resources/IconLibrary.asset, draws the main-menu frames
    /// (banner cards, START, small buttons, top bar parts; our own procedural art at 2x) into Art/UI/Menu, fills Resources/MenuArt.asset and then rebuilds the Main Menu screen.
    /// </summary>
    [InitializeOnLoad]
    public static class MenuArtBuilder
    {
        const string IconDir = "Assets/_Project/Art/Icons";
        const string ArtDir = "Assets/_Project/Art/UI/Menu";
        public const string IconLibraryPath = "Assets/_Project/Resources/IconLibrary.asset";
        public const string MenuArtPath = "Assets/_Project/Resources/MenuArt.asset";
        static double _next;

        static MenuArtBuilder() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            const string flag = "Logs/rd_menuart.flag";
            if (!File.Exists(flag)) return;
            File.Delete(flag);
            try { BuildAll(); } catch (Exception e) { Debug.LogError("[RealDrive] Menu art build failed: " + e); File.WriteAllText("Logs/ui_menuart.txt", "FAILED: " + e); }
        }

        [MenuItem("Real Drive/UI/Build Menu Art")]
        public static void BuildAll()
        {
            var log = new System.Text.StringBuilder();
            Directory.CreateDirectory(ArtDir); Directory.CreateDirectory("Assets/_Project/Resources"); Directory.CreateDirectory("Logs");
            AssetDatabase.Refresh();
            BuildIcons(log);
            BuildArt(log);
            AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/ui_menuart.txt", log.ToString());
            UiKitBuilder.BuildMainMenu();
        }

        // ================================================================ icons
        static string IconFile(IconId id)
        {
            switch (id)
            {
                case IconId.CarGarage: return "icon_car_garage"; case IconId.CoinBag: return "icon_coin_bag"; case IconId.Cart: return "icon_cart"; case IconId.VideoCoins: return "icon_video_coins";
                case IconId.Coin: return "icon_coin"; case IconId.Gear: return "icon_gear"; case IconId.Shield: return "icon_shield";
                case IconId.Star: return "icon_star"; default: return "icon_gamepad";
            }
        }

        static void BuildIcons(System.Text.StringBuilder log)
        {
            var lib = AssetDatabase.LoadAssetAtPath<IconLibrary>(IconLibraryPath);
            if (lib == null) { lib = ScriptableObject.CreateInstance<IconLibrary>(); AssetDatabase.CreateAsset(lib, IconLibraryPath); }
            int ok = 0;
            foreach (IconId id in Enum.GetValues(typeof(IconId)))
            {
                if (IconIds.IsGameplay(id)) continue;   // the gameplay HUD icons are imported by GameplayHudBuilder
                string path = $"{IconDir}/{IconFile(id)}.png";
                if (!File.Exists(path)) { log.AppendLine("MISSING icon file " + path); continue; }
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var imp = (TextureImporter)AssetImporter.GetAtPath(path);
                imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single; imp.spritePixelsPerUnit = 100f;
                imp.alphaIsTransparency = true; imp.sRGBTexture = true; imp.mipmapEnabled = false; imp.isReadable = false;
                imp.maxTextureSize = 512; imp.filterMode = FilterMode.Bilinear; imp.wrapMode = TextureWrapMode.Clamp; imp.npotScale = TextureImporterNPOTScale.None;
                imp.textureCompression = TextureImporterCompression.Compressed;
                imp.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 512, format = TextureImporterFormat.ASTC_6x6, compressionQuality = 50 });
                imp.SaveAndReimport();
                var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                lib.Set(id, sp); if (sp != null) ok++;
            }
            EditorUtility.SetDirty(lib);
            log.AppendLine($"icons: {ok} of {(int)IconIds.FirstGameplay} slots filled");
        }

        // ================================================================ drawing
        delegate Color Shade(float x, float y);
        static readonly Color Clear = new Color(0, 0, 0, 0);
        static Color Rgb(float r, float g, float b, float a = 1f) => new Color(r, g, b, a);
        static Color Mix(Color a, Color b, float t) => Color.Lerp(a, b, Mathf.Clamp01(t));
        static Color Over(Color under, Color over, float a) { a = Mathf.Clamp01(a) * over.a; return new Color(under.r + (over.r - under.r) * a, under.g + (over.g - under.g) * a, under.b + (over.b - under.b) * a, under.a); }
        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        static Texture2D Paint(int w, int h, Shade f)
        {
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    for (int j = 0; j < 2; j++)
                        for (int i = 0; i < 2; i++)
                        {
                            Color c = f(x + (i + 0.5f) / 2f, y + (j + 0.5f) / 2f);
                            r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; a += c.a;
                        }
                    px[y * w + x] = a <= 0f ? new Color32(0, 0, 0, 0) : (Color32)new Color(r / a, g / a, b / a, a / 4f);
                }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(px); t.Apply();
            return t;
        }

        /// <summary>Sheared banner (top edge shifted right by `slant`): triple border (dark outline, light line, dark gap, thin inner line), vertical gradient, diagonal stripes, top gloss, bottom bevel.</summary>
        static Texture2D Banner(int w, int h, float slant, Color top, Color bottom, float stripes, float gloss, bool streaks = false, float chamfer = 0f)
        {
            Color outline = Rgb(0.02f, 0.03f, 0.1f), light = Mix(top, Color.white, 0.6f), gap = Mix(bottom, Color.black, 0.55f), inner = Mix(top, Color.white, 0.25f);
            return Paint(w, h, (x, y) =>
            {
                float sx = x - slant * (y / h), wp = w - slant;
                float d = Mathf.Min(Mathf.Min(sx, wp - sx), Mathf.Min(y, h - y));
                if (chamfer > 0f) { float cx = Mathf.Min(sx, wp - sx) + Mathf.Min(y, h - y); d = Mathf.Min(d, (cx - chamfer) * 0.7071f * 1.4f + 0f); }
                if (d < 0f) return Clear;
                Color c;
                if (d < 6f) c = outline;
                else if (d < 12f) c = Mix(light, Mix(light, top, 0.4f), (y / h));
                else if (d < 17f) c = gap;
                else if (d < 20f) c = inner;
                else
                {
                    float v = y / h; c = Mix(bottom, top, v);
                    if (stripes > 0f && Mathf.Repeat((sx + y) / 26f, 1f) < 0.5f) c = Over(c, Color.white, stripes);
                    if (gloss > 0f) c = Over(c, Color.white, gloss * Smooth(0.5f, 0.95f, v) * 0.9f + (v > 0.5f ? gloss * 0.35f : 0f));
                    if (streaks) { float s1 = Mathf.Abs((sx + y * 0.45f) - wp * 0.40f), s2 = Mathf.Abs((sx + y * 0.45f) - wp * 0.62f); if (s1 < 22f) c = Over(c, Color.white, 0.28f * (1f - s1 / 22f)); if (s2 < 10f) c = Over(c, Color.white, 0.22f * (1f - s2 / 10f)); }
                    if (d < 30f) c = Mix(c, Color.black, 0.22f * (1f - (d - 20f) / 10f) * (y < h * 0.5f ? 1f : 0.35f));   // inner bevel shade
                }
                return c;
            });
        }

        static Texture2D TopBar(int w, int h)
        {
            int shadow = 28, rightCut = 140; float cut = 58f;
            return Paint(w, h, (x, y) =>
            {
                float bottomY = shadow + (x > w - rightCut ? cut * (x - (w - rightCut)) / rightCut : 0f);   // the bar's lower edge; rises at the right end
                if (y < bottomY)
                {
                    float sd = (bottomY - y) / shadow; return Rgb(0f, 0f, 0.03f, 0.45f * Mathf.Pow(Mathf.Clamp01(1f - sd), 2f));   // drop shadow under the bar
                }
                float d = y - bottomY;
                float v = (h - y) / (h - shadow);
                if (d < 6f) return Rgb(0.02f, 0.05f, 0.14f);
                if (d < 12f) return Rgb(0.45f, 0.95f, 1f);
                if (d < 16f) return Rgb(0.1f, 0.5f, 0.78f);
                Color c = Mix(Rgb(0.2f, 0.52f, 0.86f), Rgb(0.03f, 0.1f, 0.3f), v * 1.1f);
                c = Over(c, Color.white, 0.12f * (1f - Smooth(0f, 0.35f, v)));
                if (v > 0.9f) c = Over(c, Color.black, 0.2f);
                return c;
            });
        }

        static Texture2D Frame(int s, float border, Color line, Color fill)
        {
            return Paint(s, s, (x, y) =>
            {
                float d = Mathf.Min(Mathf.Min(x, s - x), Mathf.Min(y, s - y));
                if (d < 4f) return Rgb(0.02f, 0.05f, 0.14f);
                if (d < border) return Mix(line, Mix(line, Color.white, 0.45f), y / s);
                if (d < border + 3f) return Rgb(0.02f, 0.05f, 0.14f);
                return fill;
            });
        }

        static Texture2D GreenPlus(int s)
        {
            return Paint(s, s, (x, y) =>
            {
                float d = Mathf.Min(Mathf.Min(x, s - x), Mathf.Min(y, s - y)); float v = y / s;
                float cx = s * 0.5f, cy = s * 0.5f, arm = s * 0.27f, th = s * 0.075f;
                bool plus = (Mathf.Abs(x - cx) < arm && Mathf.Abs(y - cy) < th) || (Mathf.Abs(y - cy) < arm && Mathf.Abs(x - cx) < th);
                if (d < 4f) return Rgb(0.02f, 0.07f, 0.04f);
                if (d < 12f) return Mix(Rgb(0.55f, 1f, 0.6f), Rgb(0.3f, 0.85f, 0.4f), 1f - v);
                if (d < 16f) return Rgb(0.04f, 0.3f, 0.1f);
                if (plus) return Color.white;
                Color c = Mix(Rgb(0.08f, 0.55f, 0.18f), Rgb(0.2f, 0.85f, 0.35f), v);
                return Over(c, Color.white, 0.16f * Smooth(0.5f, 1f, v));
            });
        }

        static bool SegHit(float u, float v, float ax, float ay, float bx, float by, float th)
        {
            float abx = bx - ax, aby = by - ay, l2 = abx * abx + aby * aby; float t = Mathf.Clamp01(((u - ax) * abx + (v - ay) * aby) / l2);
            float dx = ax + abx * t - u, dy = ay + aby * t - v; return dx * dx + dy * dy <= th * th;
        }

        /// <summary>Black double chevron (two thick ">" shapes).</summary>
        static Texture2D Chevron(int w, int h)
        {
            return Paint(w, h, (x, y) =>
            {
                float th = h * 0.11f; bool hit = false;
                foreach (float ox in new[] { 0.14f, 0.52f })
                {
                    float x0 = w * ox, x1 = w * (ox + 0.30f);
                    hit |= SegHit(x, y, x0, h * 0.14f, x1, h * 0.5f, th) || SegHit(x, y, x0, h * 0.86f, x1, h * 0.5f, th);
                }
                return hit ? Rgb(0.02f, 0.04f, 0.03f) : Clear;
            });
        }

        static Texture2D Fade(int w, int h) => Paint(w, h, (x, y) => Rgb(0f, 0f, 0.02f, Mathf.Pow(1f - x / w, 1.6f)));

        // ================================================================ build
        static Sprite Save(string name, Texture2D tex, Vector4 border)
        {
            string path = $"{ArtDir}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = 200f; imp.mipmapEnabled = false; imp.filterMode = FilterMode.Bilinear; imp.alphaIsTransparency = true; imp.isReadable = false;
            imp.wrapMode = TextureWrapMode.Clamp; imp.spriteBorder = border; imp.maxTextureSize = 1024; imp.npotScale = TextureImporterNPOTScale.None;
            imp.textureCompression = TextureImporterCompression.Compressed;
            imp.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 1024, format = TextureImporterFormat.ASTC_6x6, compressionQuality = 50 });
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static void BuildArt(System.Text.StringBuilder log)
        {
            var art = AssetDatabase.LoadAssetAtPath<MenuArt>(MenuArtPath);
            if (art == null) { art = ScriptableObject.CreateInstance<MenuArt>(); AssetDatabase.CreateAsset(art, MenuArtPath); }
            Color Purple = Rgb(0.62f, 0.38f, 1f), PurpleD = Rgb(0.28f, 0.12f, 0.6f);
            Color Gold = Rgb(0.98f, 0.78f, 0.16f), GoldD = Rgb(0.76f, 0.42f, 0.02f);
            Color Blue = Rgb(0.28f, 0.56f, 1f), BlueD = Rgb(0.08f, 0.2f, 0.72f);
            Color Indigo = Rgb(0.34f, 0.36f, 0.95f), IndigoD = Rgb(0.1f, 0.1f, 0.5f);
            Color Green = Rgb(0.3f, 0.95f, 0.68f), GreenD = Rgb(0.04f, 0.6f, 0.38f);
            var none = Vector4.zero;

            // reference sizes x2: cards 460x146 -> 920x292, garage 465x184 -> 930x368, start 510x156 -> 1020x312, small 300x106 -> 600x212
            art.cardPurple = Save("menu_card_purple", Banner(920, 292, 60f, Purple, PurpleD, 0.07f, 0.16f), none);
            art.cardGold = Save("menu_card_gold", Banner(920, 332, 60f, Gold, GoldD, 0.10f, 0.20f), none);
            art.cardBlue = Save("menu_card_blue", Banner(920, 292, 60f, Blue, BlueD, 0.07f, 0.16f), none);
            art.garageCard = Save("menu_card_garage", Banner(930, 368, 70f, Blue, BlueD, 0.06f, 0.14f, true), none);
            art.startButton = Save("menu_start", Banner(1020, 312, 84f, Green, GreenD, 0.10f, 0.20f), none);
            art.indigoButton = Save("menu_btn_indigo", Banner(600, 212, 40f, Indigo, IndigoD, 0.06f, 0.14f), none);
            art.readyBadge = Save("menu_ready", Banner(300, 80, 14f, Rgb(0.35f, 0.95f, 0.4f), Rgb(0.05f, 0.5f, 0.15f), 0.05f, 0.14f), none);
            art.backButton = Save("menu_back", Banner(320, 264, 40f, Rgb(0.95f, 0.28f, 0.3f), Rgb(0.55f, 0.04f, 0.1f), 0.12f, 0.12f), none);
            art.levelChip = Save("menu_level_chip", Banner(560, 84, 22f, Rgb(0.3f, 0.82f, 0.98f), Rgb(0.1f, 0.5f, 0.85f), 0f, 0.12f), none);
            art.coinsPill = Save("menu_coins_pill", Paint(640, 130, (x, y) =>
            {
                float d = Mathf.Min(Mathf.Min(x, 640 - x), Mathf.Min(y, 130 - y)); float v = y / 130f;
                if (d < 0f) return Clear; if (d < 5f) return Rgb(0.02f, 0.05f, 0.14f); if (d < 11f) return Mix(Rgb(0.2f, 0.45f, 0.7f), Rgb(0.55f, 0.85f, 1f), v);
                if (d < 14f) return Rgb(0.02f, 0.05f, 0.14f); return Mix(Rgb(0.05f, 0.1f, 0.2f), Rgb(0.01f, 0.03f, 0.08f), 1f - v);
            }), new Vector4(40, 40, 40, 40));
            art.avatarFrame = Save("menu_avatar_frame", Frame(200, 14f, Rgb(0.3f, 0.85f, 1f), Rgb(0.04f, 0.1f, 0.2f)), new Vector4(24, 24, 24, 24));
            art.plusButton = Save("menu_plus", GreenPlus(160), none);
            art.chevron = Save("menu_chevron", Chevron(200, 160), none);
            art.topBar = Save("menu_topbar", TopBar(1024, 336), new Vector4(60, 0, 160, 0));
            art.edgeFade = Save("menu_edge_fade", Fade(128, 8), none);
            EditorUtility.SetDirty(art);
            log.AppendLine("menu art: 16 sprites in " + ArtDir);
        }
    }
}




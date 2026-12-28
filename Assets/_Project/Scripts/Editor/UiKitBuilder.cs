using System;
using System.Collections.Generic;
using System.IO;
using RealDrive.Core;
using RealDrive.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.U2D;
using UnityEngine.UI;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Real Drive > UI > Build UI Kit. Draws every kit sprite procedurally (our own art, no outside images) at 2x, saves PNGs with 9-slice borders, packs them in a sprite atlas, creates the TMP font asset (Russo One, OFL),
    /// the UITheme asset, the kit prefabs, the Splash and UI_KitPreview scenes and the build settings entry. Flag: Logs/rd_ui_kit.flag. Report: Logs/ui_kit.txt.
    /// </summary>
    [InitializeOnLoad]
    public static class UiKitBuilder
    {
        const string FontDir = "Assets/_Project/Art/UI/Fonts";
        const string ThemePath = "Assets/_Project/Resources/UITheme.asset";
        const string PrefabDir = "Assets/_Project/Prefabs/UI";
        const string SceneDir = "Assets/_Project/Scenes";
        public const string BackgroundDir = "Assets/_Project/Art/UI/Backgrounds";
        static double _next;

        static UiKitBuilder() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            const string loadingFlag = "Logs/rd_loading.flag";
            if (File.Exists(loadingFlag))
            {
                File.Delete(loadingFlag);
                try { BuildLoadingOnly(); } catch (Exception e) { Debug.LogError("[RealDrive] Loading screen build failed: " + e); File.WriteAllText("Logs/ui_loading_build.txt", "FAILED: " + e); }
                return;
            }
            const string profileFlag = "Logs/rd_profile.flag";
            if (File.Exists(profileFlag))
            {
                File.Delete(profileFlag);
                try { BuildProfileOnly(); } catch (Exception e) { Debug.LogError("[RealDrive] Profile screen build failed: " + e); File.WriteAllText("Logs/ui_profile_build.txt", "FAILED: " + e); }
                return;
            }
            const string mainMenuFlag = "Logs/rd_mainmenu.flag";
            if (File.Exists(mainMenuFlag))
            {
                File.Delete(mainMenuFlag);
                try { BuildMainMenu(); } catch (Exception e) { Debug.LogError("[RealDrive] Main menu build failed: " + e); File.WriteAllText("Logs/ui_mainmenu_build.txt", "FAILED: " + e); }
                return;
            }
            const string genderFlag = "Logs/rd_gender.flag";
            if (File.Exists(genderFlag))
            {
                File.Delete(genderFlag);
                try { BuildGenderOnly(); } catch (Exception e) { Debug.LogError("[RealDrive] Gender screen build failed: " + e); File.WriteAllText("Logs/ui_gender_build.txt", "FAILED: " + e); }
                return;
            }
            const string flag = "Logs/rd_ui_kit.flag";
            if (!File.Exists(flag)) return;
            File.Delete(flag);
            try { Build(); } catch (Exception e) { Debug.LogError("[RealDrive] UI kit build failed: " + e); File.WriteAllText("Logs/ui_kit.txt", "FAILED: " + e); }
        }

        [MenuItem("Real Drive/UI/Build Loading Screen")]
        internal static void BuildLoadingOnly()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            if (theme == null || theme.backgroundGradient == null) throw new Exception("Run Real Drive > UI > Build UI Kit first (the theme needs the background gradient).");
            var log = new System.Text.StringBuilder();
            BuildLoading(theme, log); SetBuildScenes();
            File.WriteAllText("Logs/ui_loading_build.txt", log.ToString());
        }

        [MenuItem("Real Drive/UI/Build Profile Screen")]
        static void BuildProfileOnly()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            var missing = new List<string>();
            if (theme == null || !theme.Validate(missing)) throw new Exception("Run Real Drive > UI > Build UI Kit first (theme incomplete: " + string.Join(", ", missing) + ").");
            var log = new System.Text.StringBuilder();
            Directory.CreateDirectory(PrefabDir); Directory.CreateDirectory("Logs");
            BuildProfile(theme, log); SetBuildScenes();
            File.WriteAllText("Logs/ui_profile_build.txt", log.ToString());
            Debug.Log("[RealDrive] Profile screen built.\n" + log);
        }

        [MenuItem("Real Drive/UI/Build Main Menu Screen")]
        public static void BuildMainMenu()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            var missing = new List<string>();
            if (theme == null || !theme.Validate(missing)) throw new Exception("Run Real Drive > UI > Build UI Kit first (theme incomplete: " + string.Join(", ", missing) + ").");
            var log = new System.Text.StringBuilder();
            Directory.CreateDirectory(PrefabDir); Directory.CreateDirectory("Logs");
            BuildMainMenuScreen(theme, log); SetBuildScenes();
            File.WriteAllText("Logs/ui_mainmenu_build.txt", log.ToString());
            Debug.Log("[RealDrive] Main menu screen built.\n" + log);
        }

        [MenuItem("Real Drive/UI/Build Gender Screen")]
        static void BuildGenderOnly()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            var missing = new List<string>();
            if (theme == null || !theme.Validate(missing)) throw new Exception("Run Real Drive > UI > Build UI Kit first (theme incomplete: " + string.Join(", ", missing) + ").");
            var log = new System.Text.StringBuilder();
            Directory.CreateDirectory(PrefabDir); Directory.CreateDirectory("Logs");
            BuildGender(theme, log); SetBuildScenes();
            File.WriteAllText("Logs/ui_gender_build.txt", log.ToString());
            Debug.Log("[RealDrive] Gender screen built.\n" + log);
        }

        [MenuItem("Real Drive/UI/Build UI Kit")]
        static void Menu() => Build();

        // ================================================================ drawing
        delegate Color Shade(float x, float y);

        static Texture2D Paint(int w, int h, Shade f)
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

        static float SdRoundBox(float px, float py, float cx, float cy, float hw, float hh, float r)
        {
            float qx = Mathf.Abs(px - cx) - (hw - r), qy = Mathf.Abs(py - cy) - (hh - r);
            return Mathf.Sqrt(Mathf.Max(qx, 0) * Mathf.Max(qx, 0) + Mathf.Max(qy, 0) * Mathf.Max(qy, 0)) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        static readonly Color Clear = new Color(0, 0, 0, 0);
        static Color Mix(Color a, Color b, float t) => Color.Lerp(a, b, Mathf.Clamp01(t));
        static Color Rgb(float r, float g, float b, float a = 1f) => new Color(r, g, b, a);

        static bool Box(float u, float v, float cx, float cy, float hw, float hh) => Mathf.Abs(u - cx) <= hw && Mathf.Abs(v - cy) <= hh;
        static bool Circ(float u, float v, float cx, float cy, float r) => (u - cx) * (u - cx) + (v - cy) * (v - cy) <= r * r;
        static bool Ring(float u, float v, float cx, float cy, float r0, float r1) { float d2 = (u - cx) * (u - cx) + (v - cy) * (v - cy); return d2 >= r0 * r0 && d2 <= r1 * r1; }
        static bool Seg(float u, float v, float ax, float ay, float bx, float by, float th)
        {
            float abx = bx - ax, aby = by - ay, l2 = abx * abx + aby * aby; float t = l2 < 1e-6f ? 0 : Mathf.Clamp01(((u - ax) * abx + (v - ay) * aby) / l2);
            float dx = ax + abx * t - u, dy = ay + aby * t - v; return dx * dx + dy * dy <= th * th;
        }
        static bool Tri(float u, float v, float ax, float ay, float bx, float by, float cx, float cy)
        {
            float d1 = (u - bx) * (ay - by) - (ax - bx) * (v - by), d2 = (u - cx) * (by - cy) - (bx - cx) * (v - cy), d3 = (u - ax) * (cy - ay) - (cx - ax) * (v - ay);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0; return !(neg && pos);
        }

        static Texture2D White(int s, Func<float, float, bool> shape) => Paint(s, s, (x, y) => shape(x / s, y / s) ? Color.white : Clear);

        static Texture2D Glyph(string name)
        {
            switch (name)
            {
                case "back": return White(64, (u, v) => Seg(u, v, 0.78f, 0.5f, 0.26f, 0.5f, 0.09f) || Seg(u, v, 0.26f, 0.5f, 0.5f, 0.74f, 0.09f) || Seg(u, v, 0.26f, 0.5f, 0.5f, 0.26f, 0.09f));
                case "settings": return White(64, (u, v) => { float dx = u - 0.5f, dy = v - 0.5f, r = Mathf.Sqrt(dx * dx + dy * dy), a = Mathf.Atan2(dy, dx); return (r < 0.32f && r > 0.14f) || (r <= 0.43f && r >= 0.3f && Mathf.Cos(8f * a) > 0.1f); });
                case "garage": return White(64, (u, v) => Tri(u, v, 0.1f, 0.58f, 0.9f, 0.58f, 0.5f, 0.92f) || (Box(u, v, 0.5f, 0.35f, 0.34f, 0.23f) && !(Box(u, v, 0.5f, 0.3f, 0.22f, 0.16f) && !(Box(u, v, 0.5f, 0.24f, 0.22f, 0.025f) || Box(u, v, 0.5f, 0.34f, 0.22f, 0.025f)))));
                case "play": return White(64, (u, v) => Tri(u, v, 0.3f, 0.18f, 0.3f, 0.82f, 0.82f, 0.5f));
                case "pause": return White(64, (u, v) => Box(u, v, 0.36f, 0.5f, 0.09f, 0.28f) || Box(u, v, 0.64f, 0.5f, 0.09f, 0.28f));
                case "home": return White(64, (u, v) => Tri(u, v, 0.08f, 0.52f, 0.92f, 0.52f, 0.5f, 0.9f) || Box(u, v, 0.78f, 0.78f, 0.05f, 0.1f) || (Box(u, v, 0.5f, 0.32f, 0.3f, 0.2f) && !Box(u, v, 0.5f, 0.26f, 0.09f, 0.14f)));
                case "retry": return White(64, (u, v) => { float dx = u - 0.5f, dy = v - 0.5f; float a = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg; bool gap = a > 15f && a < 75f; return (Ring(u, v, 0.5f, 0.5f, 0.2f, 0.32f) && !gap) || Tri(u, v, 0.74f, 0.82f, 0.9f, 0.5f, 0.56f, 0.56f); });
                case "next": return White(64, (u, v) => Seg(u, v, 0.2f, 0.78f, 0.46f, 0.5f, 0.09f) || Seg(u, v, 0.2f, 0.22f, 0.46f, 0.5f, 0.09f) || Seg(u, v, 0.5f, 0.78f, 0.76f, 0.5f, 0.09f) || Seg(u, v, 0.5f, 0.22f, 0.76f, 0.5f, 0.09f));
                case "gift": return White(64, (u, v) => ((Box(u, v, 0.5f, 0.36f, 0.3f, 0.24f) || Box(u, v, 0.5f, 0.68f, 0.36f, 0.08f)) && !Box(u, v, 0.5f, 0.5f, 0.045f, 0.5f)) || Ring(u, v, 0.38f, 0.84f, 0.05f, 0.12f) || Ring(u, v, 0.62f, 0.84f, 0.05f, 0.12f));
                case "store": return White(64, (u, v) => Box(u, v, 0.5f, 0.78f, 0.42f, 0.1f) || (Box(u, v, 0.5f, 0.38f, 0.34f, 0.26f) && !Box(u, v, 0.5f, 0.3f, 0.09f, 0.17f) && !Box(u, v, 0.74f, 0.46f, 0.07f, 0.09f)));
                case "shop": return White(64, (u, v) => Box(u, v, 0.5f, 0.38f, 0.3f, 0.28f) || (Ring(u, v, 0.5f, 0.62f, 0.13f, 0.2f) && v > 0.62f));
                case "sound": return White(64, (u, v) => Box(u, v, 0.26f, 0.5f, 0.09f, 0.13f) || Tri(u, v, 0.3f, 0.64f, 0.3f, 0.36f, 0.56f, 0.2f) || Tri(u, v, 0.3f, 0.64f, 0.56f, 0.82f, 0.56f, 0.2f) || (Ring(u, v, 0.5f, 0.5f, 0.3f, 0.37f) && u > 0.62f) || (Ring(u, v, 0.5f, 0.5f, 0.42f, 0.49f) && u > 0.66f));
                case "car": return White(64, (u, v) => Box(u, v, 0.5f, 0.4f, 0.42f, 0.12f) || Tri(u, v, 0.22f, 0.5f, 0.34f, 0.7f, 0.46f, 0.5f) || Box(u, v, 0.55f, 0.6f, 0.18f, 0.1f) || Circ(u, v, 0.28f, 0.28f, 0.11f) || Circ(u, v, 0.72f, 0.28f, 0.11f));
                case "trash": return White(64, (u, v) => Box(u, v, 0.5f, 0.8f, 0.34f, 0.045f) || Box(u, v, 0.5f, 0.88f, 0.1f, 0.04f) || (Box(u, v, 0.5f, 0.42f, 0.26f, 0.32f) && !(Box(u, v, 0.37f, 0.4f, 0.03f, 0.2f) || Box(u, v, 0.5f, 0.4f, 0.03f, 0.2f) || Box(u, v, 0.63f, 0.4f, 0.03f, 0.2f))));
                case "person": return White(64, (u, v) => Circ(u, v, 0.5f, 0.7f, 0.19f) || ((u - 0.5f) * (u - 0.5f) / (0.34f * 0.34f) + (v - 0.17f) * (v - 0.17f) / (0.31f * 0.31f) < 1f));
                case "check": return White(64, (u, v) => Seg(u, v, 0.2f, 0.5f, 0.42f, 0.28f, 0.1f) || Seg(u, v, 0.42f, 0.28f, 0.8f, 0.72f, 0.1f));
                case "close": return White(64, (u, v) => Seg(u, v, 0.26f, 0.26f, 0.74f, 0.74f, 0.09f) || Seg(u, v, 0.26f, 0.74f, 0.74f, 0.26f, 0.09f));
                case "plus": return White(64, (u, v) => Box(u, v, 0.5f, 0.5f, 0.32f, 0.075f) || Box(u, v, 0.5f, 0.5f, 0.075f, 0.32f));
            }
            return White(64, (u, v) => false);
        }

        static Texture2D Make(string name)
        {
            const string sq = "btn_square_red_";
            if (name.StartsWith(sq)) return UiKitPaint.Button(112, 112, 16f, "red", Array.IndexOf(UiKitSpec.States, name.Substring(sq.Length)));
            if (name.StartsWith("btn_"))
            {
                foreach (var v in UiKitSpec.Variants)
                    if (name.StartsWith("btn_" + v + "_")) return UiKitPaint.Button(256, 112, 30f, v, Array.IndexOf(UiKitSpec.States, name.Substring(("btn_" + v + "_").Length)));
            }
            if (name.StartsWith("icon_"))
            {
                string n = name.Substring(5);
                Texture2D raw;
                switch (n)
                {
                    case "coin": return Paint(64, 64, (x, y) => { float dx = x - 32f, dy = y - 32f, r = Mathf.Sqrt(dx * dx + dy * dy); if (r > 28f) return Clear; Color c = Mix(Rgb(1f, 0.95f, 0.5f), Rgb(0.95f, 0.6f, 0.05f), (32f - y + 28f) / 56f); if (r > 24.5f) c = Rgb(0.75f, 0.42f, 0.02f); else if (r > 18.5f && r < 20.5f) c = Mix(c, Rgb(0.8f, 0.45f, 0.03f), 0.8f); else if (Mathf.Abs(dx) < 3f && Mathf.Abs(dy) < 11f) c = Rgb(0.8f, 0.45f, 0.03f); return c; });
                    case "star": raw = Paint(64, 64, (x, y) => { float u = x / 64f, v = y / 64f; if (!StarShape(u, v)) return Clear; return Mix(Rgb(1f, 0.95f, 0.4f), Rgb(1f, 0.65f, 0.05f), 1f - v); }); break;
                    case "lock": raw = Paint(64, 64, (x, y) => { float u = x / 64f, v = y / 64f; bool body = Box(u, v, 0.5f, 0.34f, 0.3f, 0.24f) && !Circ(u, v, 0.5f, 0.36f, 0.05f) && !Box(u, v, 0.5f, 0.29f, 0.025f, 0.07f); bool shackle = Ring(u, v, 0.5f, 0.62f, 0.14f, 0.23f) && v > 0.58f; return body || shackle ? Mix(Rgb(0.85f, 0.9f, 0.95f), Rgb(0.5f, 0.58f, 0.68f), 1f - v) : Clear; }); break;
                    default: raw = Glyph(n); break;
                }
                return UiKitPaint.Outlined(raw, 2, UiKitPaint.Navy);   // every white glyph gets the dark navy outline
            }
            switch (name)
            {
                case "rounded_rect": return UiKitPaint.CutSolid(128, 128, 24f);   // cut-corner solid (kept under the old name so fields keep working)
                case "panel": return UiKitPaint.CutFrame(256, 256, 30f, UiKitPaint.FrameStyle(false));
                case "card_frame": return UiKitPaint.CutFrame(256, 320, 30f, UiKitPaint.FrameStyle(false));
                case "card_frame_selected": return UiKitPaint.CutFrame(256, 320, 30f, UiKitPaint.FrameStyle(true));
                case "tag": return UiKitPaint.Button(192, 64, 16f, "green", 0, 0.6f, 5f);
                case "slider_track": return UiKitPaint.Track(128, 32, 10f);
                case "slider_fill": return UiKitPaint.Fill(128, 32, 10f, "yellow");
                case "slider_handle": return UiKitPaint.Button(64, 64, 12f, "yellow", 0, 0.6f, 4f);
                case "selector_off": return UiKitPaint.Button(96, 64, 14f, "blue", 0, 0.6f, 5f);
                case "selector_on": return UiKitPaint.Button(96, 64, 14f, "red", 0, 0.6f, 5f);
                case "progress_track": return UiKitPaint.Track(128, 24, 8f);
                case "progress_fill": return UiKitPaint.Fill(128, 24, 8f, "green");
                case "topbar_band": return Paint(64, 128, (x, y) => { if (y < 6f) return Rgb(0.65f, 0.97f, 1f); if (y < 10f) return Rgb(0.2f, 0.55f, 0.75f); return Mix(Rgb(0.09f, 0.16f, 0.34f), Rgb(0.02f, 0.04f, 0.1f), (y - 10f) / 118f); });
                case "coin_pill": return UiKitPaint.SlantedFrame(192, 64, 16f, 0.6f);
                case "plus_button": return UiKitPaint.Over(UiKitPaint.Button(64, 64, 12f, "yellow", 0, 0.6f, 4f), UiKitPaint.Outlined(White(64, (u, v) => { u = (u - 0.5f) / 0.5f + 0.5f; v = (v - 0.5f) / 0.5f + 0.5f; return Box(u, v, 0.5f, 0.5f, 0.32f, 0.08f) || Box(u, v, 0.5f, 0.5f, 0.08f, 0.32f); }), 2, UiKitPaint.Navy), 0, 2, Color.white);
                case "avatar_frame": return UiKitPaint.Over(UiKitPaint.CutFrame(96, 96, 14f, UiKitPaint.FrameStyle(false, 0.5f)), UiKitPaint.Outlined(Glyph("person"), 2, UiKitPaint.Navy), 16, 14, new Color(0.7f, 0.85f, 1f));
                case "portrait_jacket_m": case "portrait_skin_m": case "portrait_hair_m": case "portrait_jacket_f": case "portrait_skin_f": case "portrait_hair_f": return UiKitPortraits.Make(name);
                case "circle": return Paint(128, 128, (x, y) => Mathf.Sqrt((x - 64) * (x - 64) + (y - 64) * (y - 64)) < 62f ? Color.white : Clear);
                case "shimmer_streak": return UiKitPaint.Streak(128, 112);
                case "glow": return Paint(128, 128, (x, y) => { float d = Mathf.Sqrt((x - 64) * (x - 64) + (y - 64) * (y - 64)) / 64f; float a = Mathf.Pow(Mathf.Clamp01(1f - d), 2.2f); return Rgb(1f, 1f, 1f, a); });
                case "bg_gradient": return Paint(64, 256, (x, y) => Mix(Rgb(0.07f, 0.13f, 0.28f), Rgb(0.02f, 0.04f, 0.10f), y / 256f));
                case "light_streak": return Paint(256, 64, (x, y) => { float sx = x - (y - 32f) * 0.35f; float a = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(sx - 128f) / 128f), 1.3f) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(y - 32f) / 32f), 1.6f); return Rgb(1f, 1f, 1f, a); });
            }
            throw new ArgumentException("no painter for " + name);
        }

        static bool StarShape(float u, float v)
        {
            var p = new Vector2[10];
            for (int i = 0; i < 10; i++) { float a = Mathf.PI / 2f + i * Mathf.PI / 5f; float r = i % 2 == 0 ? 0.46f : 0.2f; p[i] = new Vector2(0.5f + Mathf.Cos(a) * r, 0.52f + Mathf.Sin(a) * r); }
            bool inside = false;
            for (int i = 0, j = 9; i < 10; j = i++) if ((p[i].y > v) != (p[j].y > v) && u < (p[j].x - p[i].x) * (v - p[i].y) / (p[j].y - p[i].y) + p[i].x) inside = !inside;
            return inside;
        }

        // ================================================================ build
        static Sprite Save(UiKitSpec.Entry e, Texture2D tex)
        {
            string path = $"{UiKitSpec.Folder}/{e.name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = 100f; imp.mipmapEnabled = false; imp.filterMode = FilterMode.Bilinear; imp.alphaIsTransparency = true;
            imp.spriteBorder = e.border; imp.maxTextureSize = 512;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        public static void Build()
        {
            var log = new System.Text.StringBuilder();
            Directory.CreateDirectory(UiKitSpec.Folder); Directory.CreateDirectory(PrefabDir); Directory.CreateDirectory(BackgroundDir); Directory.CreateDirectory("Assets/_Project/Resources"); Directory.CreateDirectory("Logs");
            AssetDatabase.Refresh();

            var sprites = new Dictionary<string, Sprite>();
            foreach (var e in UiKitSpec.All()) sprites[e.name] = Save(e, Make(e.name));
            log.AppendLine($"sprites: {sprites.Count}");

            var font = BuildFont(log);
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            if (theme == null) { theme = ScriptableObject.CreateInstance<UITheme>(); AssetDatabase.CreateAsset(theme, ThemePath); }
            theme.font = font;
            ButtonSet Set(string v) => new ButtonSet { normal = sprites[$"btn_{v}_normal"], pressed = sprites[$"btn_{v}_pressed"], disabled = sprites[$"btn_{v}_disabled"] };
            theme.green_ = Set("green"); theme.orange_ = Set("orange"); theme.yellow_ = Set("yellow"); theme.blue_ = Set("blue"); theme.red_ = Set("red"); theme.squareRed_ = Set("square_red");
            theme.roundedRect = sprites["rounded_rect"]; theme.panel = sprites["panel"]; theme.cardFrame = sprites["card_frame"]; theme.cardFrameSelected = sprites["card_frame_selected"]; theme.tag = sprites["tag"];
            theme.sliderTrack = sprites["slider_track"]; theme.sliderFill = sprites["slider_fill"]; theme.sliderHandle = sprites["slider_handle"];
            theme.selectorOff = sprites["selector_off"]; theme.selectorOn = sprites["selector_on"]; theme.progressTrack = sprites["progress_track"]; theme.progressFill = sprites["progress_fill"];
            theme.topBarBand = sprites["topbar_band"]; theme.coinPill = sprites["coin_pill"]; theme.plusButton = sprites["plus_button"]; theme.avatarFrame = sprites["avatar_frame"];
            theme.circle = sprites["circle"]; theme.portraits = new Sprite[6]; for (int k = 0; k < 6; k++) theme.portraits[k] = sprites[UiKitSpec.PortraitNames[k]]; theme.shimmerStreak = sprites["shimmer_streak"];
            theme.shimmerEnabled = true; theme.textOutline = UiKitPaint.Navy; theme.buttonTextSize = 38; theme.glow = sprites["glow"]; theme.lightStreak = sprites["light_streak"]; theme.backgroundGradient = sprites["bg_gradient"];
            theme.icons = new Sprite[Enum.GetNames(typeof(UiIcon)).Length - 1];
            foreach (UiIcon i in Enum.GetValues(typeof(UiIcon))) if (i != UiIcon.None) theme.icons[(int)i] = sprites["icon_" + i.ToString().ToLowerInvariant()];
            theme.logo = BrandBuilder.ImportLogo();
            EditorUtility.SetDirty(theme);

            string atlasPath = "Assets/_Project/Art/UI/UIKit.spriteatlas";
            var atlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(atlasPath);
            if (atlas == null) { atlas = new SpriteAtlas(); AssetDatabase.CreateAsset(atlas, atlasPath); }
            var packing = atlas.GetPackingSettings(); packing.enableRotation = false; packing.padding = 4; atlas.SetPackingSettings(packing);
            var folder = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(UiKitSpec.Folder);
            if (atlas.GetPackables().Length == 0) atlas.Add(new[] { folder });
            EditorUtility.SetDirty(atlas);
            AssetDatabase.SaveAssets();

            BuildPrefabs(theme, log);
            AssetDatabase.SaveAssets();
            BuildScenes(theme, log);

            var missing = new List<string>(); bool ok = theme.Validate(missing);
            log.AppendLine("theme complete: " + ok + (ok ? "" : " missing: " + string.Join(", ", missing)));
            File.WriteAllText("Logs/ui_kit.txt", log.ToString());
            Debug.Log("[RealDrive] UI kit built.\n" + log);
        }

        static TMP_FontAsset BuildFont(System.Text.StringBuilder log)
        {
            string ttf = $"{FontDir}/RussoOne-Regular.ttf", assetPath = $"{FontDir}/RussoOne SDF.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null) return existing;
            var font = AssetDatabase.LoadAssetAtPath<Font>(ttf);
            if (font == null) throw new Exception("Font missing: " + ttf);
            var fa = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            fa.name = "RussoOne SDF";
            AssetDatabase.CreateAsset(fa, assetPath);
            fa.material.name = "RussoOne SDF Material"; AssetDatabase.AddObjectToAsset(fa.material, fa);
            foreach (var tex in fa.atlasTextures) { tex.name = "RussoOne Atlas"; AssetDatabase.AddObjectToAsset(tex, fa); }
            fa.TryAddCharacters(" ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789.,:;!?+-%/()'\"#&*_=<>$@[]|");
            EditorUtility.SetDirty(fa); AssetDatabase.SaveAssets();
            log.AppendLine("font asset created: " + assetPath);
            return fa;
        }

        static void BuildPrefabs(UITheme t, System.Text.StringBuilder log)
        {
            var host = new GameObject("PrefabHost", typeof(RectTransform));
            host.AddComponent<Canvas>(); host.AddComponent<CanvasScaler>();
            void SavePrefab(GameObject go, string name) { PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/{name}.prefab"); }
            foreach (ButtonVariant v in Enum.GetValues(typeof(ButtonVariant)))
            {
                var b = KitFactory.Button(t, "UIButton_" + v, host.transform, v.ToString().ToUpperInvariant(), v, new Vector2(v == ButtonVariant.SquareRed ? 100 : 320, 100));
                SavePrefab(b.gameObject, "UIButton_" + v);
            }
            SavePrefab(KitFactory.CreateTopBar(t, host.transform).gameObject, "TopBar");
            SavePrefab(KitFactory.TitleBanner(t, host.transform, "TITLE", "SUBTITLE").gameObject, "TitleBanner");
            SavePrefab(KitFactory.Panel(t, "Panel", host.transform, new Vector2(800, 500)).gameObject, "Panel");
            SavePrefab(KitFactory.Progress(t, "ProgressBar", host.transform, new Vector2(600, 14)).gameObject, "ProgressBar");
            SavePrefab(KitFactory.CreatePopup(t, host.transform).gameObject, "PopupDialog");
            UnityEngine.Object.DestroyImmediate(host);
            log.AppendLine("prefabs saved in " + PrefabDir);
        }

        static void BuildScenes(UITheme theme, System.Text.StringBuilder log)
        {
            if (!File.Exists($"{SceneDir}/{SceneNames.Splash}.unity"))
            {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("Splash"); var sp = go.AddComponent<SplashScreen>();
            var so = new SerializedObject(sp); so.FindProperty("theme").objectReferenceValue = theme; so.ApplyModifiedPropertiesWithoutUndo();
            var cam = new GameObject("Camera", typeof(Camera)); cam.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor; cam.GetComponent<Camera>().backgroundColor = Color.black;
            EditorSceneManager.SaveScene(scene, $"{SceneDir}/{SceneNames.Splash}.unity");
            }

            if (!File.Exists($"{SceneDir}/UI_KitPreview.unity"))
            {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var kp = new GameObject("KitPreview").AddComponent<KitPreview>();
            var so2 = new SerializedObject(kp); so2.FindProperty("theme").objectReferenceValue = theme; so2.ApplyModifiedPropertiesWithoutUndo();
            var cam2 = new GameObject("Camera", typeof(Camera)); cam2.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor; cam2.GetComponent<Camera>().backgroundColor = Color.black;
            EditorSceneManager.SaveScene(scene, $"{SceneDir}/UI_KitPreview.unity");
            }

            string bootPath = $"{SceneDir}/{SceneNames.Bootstrap}.unity";
            var boot = EditorSceneManager.OpenScene(bootPath, OpenSceneMode.Single);
            var gb = UnityEngine.Object.FindAnyObjectByType<RealDrive.Gameplay.GameBootstrap>();
            if (gb != null) { var so3 = new SerializedObject(gb); so3.FindProperty("firstScene").stringValue = SceneNames.Splash; so3.ApplyModifiedPropertiesWithoutUndo(); EditorSceneManager.MarkSceneDirty(boot); EditorSceneManager.SaveScene(boot); }

            BuildLoading(theme, log);
            BuildProfile(theme, log);
            BuildGender(theme, log);
            BuildMainMenuScreen(theme, log);
            SetBuildScenes();
            log.AppendLine("scenes: Splash, UI_KitPreview (created only if missing); Bootstrap -> Splash -> Loading -> MainMenu; build settings updated");
        }

        internal static void SetBuildScenes()
        {
            var list = new List<EditorBuildSettingsScene>();
            // flow order: Splash -> Loading -> Privacy (until ACCEPT; listed before Loading only because Country stays directly after it) -> Country (first launch) -> Profile -> Gender -> MainMenu
            foreach (var n in new[] { SceneNames.Bootstrap, SceneNames.Splash, SceneNames.Privacy, SceneNames.Loading, SceneNames.Country, SceneNames.Profile, SceneNames.Gender, SceneNames.DailyReward, SceneNames.MainMenu, SceneNames.Settings, SceneNames.Garage, SceneNames.ModeSelection, SceneNames.LevelSelection, SceneNames.LevelComplete, SceneNames.LevelFailed, SceneNames.GameWorld })
                if (File.Exists($"{SceneDir}/{n}.unity")) list.Add(new EditorBuildSettingsScene($"{SceneDir}/{n}.unity", true));
            EditorBuildSettings.scenes = list.ToArray();
        }

        /// <summary>LoadingScreen prefab (foreground only; the Background image shows the theme gradient until a sprite is set on the screen) and the Loading scene.</summary>
        static void BuildLoading(UITheme theme, System.Text.StringBuilder log)
        {
            var host = new GameObject("PrefabHost", typeof(RectTransform)); host.AddComponent<Canvas>(); host.AddComponent<CanvasScaler>();
            var screen = LoadingScreen.Build(theme, host.transform);
            string prefabPath = $"{PrefabDir}/LoadingScreen.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(screen.gameObject, prefabPath);
            UnityEngine.Object.DestroyImmediate(host);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvas = UiFactory.CreateCanvas("LoadingCanvas", 0);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, canvas.transform);
            var cam = new GameObject("Camera", typeof(Camera)); cam.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor; cam.GetComponent<Camera>().backgroundColor = Color.black;
            EditorSceneManager.SaveScene(scene, $"{SceneDir}/{SceneNames.Loading}.unity");
            log.AppendLine("loading screen: prefab " + prefabPath + " and scene Loading");
        }

        /// <summary>ProfileScreen prefab (foreground only, replaceable background) and the Profile scene (canvas, screen, screen manager, camera).</summary>
        static void BuildProfile(UITheme theme, System.Text.StringBuilder log)
        {
            var host = new GameObject("PrefabHost", typeof(RectTransform)); host.AddComponent<Canvas>(); host.AddComponent<CanvasScaler>();
            var screen = ProfileScreen.Build(theme, host.transform);
            string prefabPath = $"{PrefabDir}/ProfileScreen.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(screen.gameObject, prefabPath);
            UnityEngine.Object.DestroyImmediate(host);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvas = UiFactory.CreateCanvas("ProfileCanvas", 0);
            PrefabUtility.InstantiatePrefab(prefab, canvas.transform);
            new GameObject("UIScreenManager").AddComponent<UIScreenManager>();
            var cam = new GameObject("Camera", typeof(Camera)); cam.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor; cam.GetComponent<Camera>().backgroundColor = Color.black;
            EditorSceneManager.SaveScene(scene, $"{SceneDir}/{SceneNames.Profile}.unity");
            log.AppendLine("profile screen: prefab " + prefabPath + " and scene Profile");
        }

        /// <summary>PROMPT_54 in one Unity run: the libraries without the Spin entries, the menu prefab and scene, stills.</summary>
        public static void BatchMainMenu54()
        {
            try
            {
                foreach (var path in new[] { "Assets/_Project/Resources/IconLibrary.asset", "Assets/_Project/Resources/MenuArt.asset" }) EditorUtility.SetDirty(AssetDatabase.LoadMainAssetAtPath(path));
                AssetDatabase.SaveAssets(); BuildMainMenu(); UiStills.RenderPhase54(); File.WriteAllText("Logs/p54_build.txt", "OK");
            }
            catch (Exception e) { Debug.LogError("[RealDrive] PROMPT_54 build failed: " + e); File.WriteAllText("Logs/p54_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
        }

        /// <summary>PROMPT_62 Part C in one Unity run: prefabs and scenes of Country, Profile and Gender, then the stills.</summary>
        public static void BatchOptional62()
        {
            try
            {
                var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath); var log = new System.Text.StringBuilder();
                CountryBuilder.BuildCountry(theme, log); BuildProfile(theme, log); BuildGender(theme, log); AssetDatabase.SaveAssets();
                SkipDemo62.Run(); UiStills.RenderPhase62(); File.WriteAllText("Logs/p62_build.txt", "OK\n" + log);
            }
            catch (Exception e) { Debug.LogError("[RealDrive] PROMPT_62 build failed: " + e); File.WriteAllText("Logs/p62_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
        }

        /// <summary>PROMPT_60 in one Unity run: the Get Coins prefab, the menu prefab and scene, stills.</summary>
        public static void BatchGetCoins60()
        {
            try { BuildMainMenu(); UiStills.RenderPhase60(); File.WriteAllText("Logs/p60_build.txt", "OK"); }
            catch (Exception e) { Debug.LogError("[RealDrive] PROMPT_60 build failed: " + e); File.WriteAllText("Logs/p60_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
        }

        /// <summary>MainMenuScreen prefab (kit pieces only) and the MainMenu scene (canvas, screen, screen manager, camera). Replaces the old placeholder menu scene.</summary>
        internal static void BuildMainMenuScreen(UITheme theme, System.Text.StringBuilder log, bool rebuildCoins = true)
        {
            var host = new GameObject("PrefabHost", typeof(RectTransform)); host.AddComponent<Canvas>(); host.AddComponent<CanvasScaler>();
            var screen = MainMenuScreen.Build(theme, host.transform);
            var daily = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/DailyRewardScreen.prefab"); if (daily == null) throw new Exception("Run Real Drive > UI > Build Daily Reward Screen first."); screen.dailyPopupPrefab = daily.GetComponent<DailyRewardScreen>();
            if (!rebuildCoins) screen.getCoinsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/GetCoinsScreen.prefab").GetComponent<GetCoinsScreen>();
            else
            {
            var coinsHost = new GameObject("CoinsHost", typeof(RectTransform)); coinsHost.AddComponent<Canvas>(); coinsHost.AddComponent<CanvasScaler>();
            screen.getCoinsPrefab = PrefabUtility.SaveAsPrefabAsset(GetCoinsScreen.Build(theme, coinsHost.transform).gameObject, $"{PrefabDir}/GetCoinsScreen.prefab").GetComponent<GetCoinsScreen>(); UnityEngine.Object.DestroyImmediate(coinsHost);
            }
            string prefabPath = $"{PrefabDir}/MainMenuScreen.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(screen.gameObject, prefabPath);
            UnityEngine.Object.DestroyImmediate(host);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvas = UiFactory.CreateCanvas("MainMenuCanvas", 0);
            PrefabUtility.InstantiatePrefab(prefab, canvas.transform);
            new GameObject("UIScreenManager").AddComponent<UIScreenManager>();
            var cam = new GameObject("Camera", typeof(Camera)); cam.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor; cam.GetComponent<Camera>().backgroundColor = Color.black;
            EditorSceneManager.SaveScene(scene, $"{SceneDir}/{SceneNames.MainMenu}.unity");
            log.AppendLine("main menu screen: prefab " + prefabPath + " and scene MainMenu");
        }

        /// <summary>GenderScreen prefab (foreground only, replaceable background) and the Gender scene.</summary>
        internal static void BuildGender(UITheme theme, System.Text.StringBuilder log)
        {
            var host = new GameObject("PrefabHost", typeof(RectTransform)); host.AddComponent<Canvas>(); host.AddComponent<CanvasScaler>();
            var screen = GenderScreen.Build(theme, host.transform);
            string prefabPath = $"{PrefabDir}/GenderScreen.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(screen.gameObject, prefabPath);
            UnityEngine.Object.DestroyImmediate(host);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvas = UiFactory.CreateCanvas("GenderCanvas", 0);
            PrefabUtility.InstantiatePrefab(prefab, canvas.transform);
            new GameObject("UIScreenManager").AddComponent<UIScreenManager>();
            var cam = new GameObject("Camera", typeof(Camera)); cam.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor; cam.GetComponent<Camera>().backgroundColor = Color.black;
            EditorSceneManager.SaveScene(scene, $"{SceneDir}/{SceneNames.Gender}.unity");
            log.AppendLine("gender screen: prefab " + prefabPath + " and scene Gender");
        }
    }
}


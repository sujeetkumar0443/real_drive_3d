using System;
using System.Collections.Generic;
using System.IO;
using RealDrive.Core;
using RealDrive.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Real Drive > UI > Build Level Selection Screen: paints the round level badges (UiKitPaint, no outside art), fills Resources/LevelArt.asset, saves the LevelSelectionScreen prefab and the LevelSelection scene
    /// and sets the build settings (... ModeSelection, LevelSelection, World_Test). Needs the UI kit, MenuArt and IconLibrary. Batch: -executeMethod RealDrive.EditorTools.LevelSelectionBuilder.BatchBuildPhase26.
    /// </summary>
    public static class LevelSelectionBuilder
    {
        const string ArtDir = "Assets/_Project/Art/UI/Level", PrefabDir = "Assets/_Project/Prefabs/UI", SceneDir = "Assets/_Project/Scenes", ThemePath = "Assets/_Project/Resources/UITheme.asset", ArtPath = "Assets/_Project/Resources/LevelArt.asset";

        [MenuItem("Real Drive/UI/Build Level Selection Screen")]
        static void Menu() => Build();

        public static void BatchBuildPhase26()
        {
            try { Build(); }
            catch (Exception e) { Debug.LogError("[RealDrive] Level selection build failed: " + e); File.WriteAllText("Logs/ui_level_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
        }

        const string SourceDir = "Documentation/Art50";

        /// <summary>Copies an owner-supplied PNG from Documentation/Art50 into the project and sets its import settings (also used by the Mode Selection builder).</summary>
        internal static Sprite ImportArt(string name, string dir, Vector4 border = default)
        {
            string path = $"{dir}/{name}.png";
            Directory.CreateDirectory(dir);
            File.Copy($"{SourceDir}/{name}.png", path, true);
            return ImportSprite(path, border);
        }

        /// <summary>Sprite, no mipmaps, bilinear, clamp, max 1024, ASTC 6x6 on Android.</summary>
        internal static Sprite ImportSprite(string path, Vector4 border = default)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single; imp.spritePixelsPerUnit = 100f; imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Bilinear; imp.wrapMode = TextureWrapMode.Clamp; imp.alphaIsTransparency = true; imp.spriteBorder = border; imp.maxTextureSize = 1024;
            imp.textureCompression = TextureImporterCompression.Compressed;
            imp.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = "Android", overridden = true, maxTextureSize = 1024, format = TextureImporterFormat.ASTC_6x6, compressionQuality = 50 });
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>Writes a copy of a PNG with another saturation, brightness and alpha (UI tint cannot lower saturation).</summary>
        internal static Sprite SaveGraded(string sourceName, string path, float saturation, float brightness, float alpha)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false); tex.LoadImage(File.ReadAllBytes($"{SourceDir}/{sourceName}.png"));
            var src = tex.GetPixels32(); var dst = new Color32[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                Color c = src[i]; float grey = 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
                dst[i] = new Color(Mathf.Lerp(grey, c.r, saturation) * brightness, Mathf.Lerp(grey, c.g, saturation) * brightness, Mathf.Lerp(grey, c.b, saturation) * brightness, c.a * alpha);
            }
            var o = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false); o.SetPixels32(dst); o.Apply();
            File.WriteAllBytes(path, o.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex); UnityEngine.Object.DestroyImmediate(o);
            return ImportSprite(path);
        }

        /// <summary>The empty star slot: the shape of the gold star icon, dark navy with a lighter rim.</summary>
        static Texture2D EmptyStar(int size, int rim)
        {
            var star = new Texture2D(2, 2, TextureFormat.RGBA32, false); star.LoadImage(File.ReadAllBytes("Assets/_Project/Art/Icons/icon_star.png"), false);
            var a = new float[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float sum = 0f;   // average 4x4 samples of the large source so the edge stays smooth
                    for (int j = 0; j < 4; j++) for (int i = 0; i < 4; i++) sum += star.GetPixelBilinear((x + (i + 0.5f) / 4f) / size, (y + (j + 0.5f) / 4f) / size).a;
                    a[y * size + x] = sum / 16f;
                }
            UnityEngine.Object.DestroyImmediate(star);
            Color face = UiKitPaint.Hex("#14203C"), edge = UiKitPaint.Hex("#6F83B4");
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float inner = 1f;
                    for (int j = -rim; j <= rim; j++)
                        for (int i = -rim; i <= rim; i++)
                        {
                            if (i * i + j * j > rim * rim) continue;
                            int xx = x + i, yy = y + j;
                            inner = Mathf.Min(inner, xx < 0 || yy < 0 || xx >= size || yy >= size ? 0f : a[yy * size + xx]);
                        }
                    Color c = Color.Lerp(edge, face, inner); c.a = a[y * size + x]; px[y * size + x] = c;
                }
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false); t.SetPixels32(px); t.Apply(); return t;
        }

        /// <summary>PROMPT_50: rebuilds Mode Selection and Level Selection with the new art, reports its texture memory and renders the stills.</summary>
        public static void BatchBuild50()
        {
            try { ModeSelectionBuilder.Build(); Build(); ReportMemory50(); UiStills.RenderPhase50(); }
            catch (Exception e) { Debug.LogError("[RealDrive] PROMPT_50 build failed: " + e); File.WriteAllText("Logs/p50_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
        }

        static void ReportMemory50()
        {
            var log = new System.Text.StringBuilder(); long total = 0;
            foreach (var path in new[] { ArtDir + "/btn_back.png", ArtDir + "/btn_next.png", ArtDir + "/btn_play.png", ArtDir + "/btn_play_disabled.png", ArtDir + "/panel_info.png", ArtDir + "/star_empty.png",
                                         "Assets/_Project/Art/UI/Mode/mode_taxi.png", "Assets/_Project/Art/UI/Mode/mode_freeroam.png", "Assets/_Project/Art/UI/Mode/mode_challenges.png", "Assets/_Project/Art/UI/Mode/mode_challenges_locked.png",
                                         "Assets/_Project/Art/UI/Mode/mode_border.png", "Assets/_Project/Art/UI/Mode/mode_border_locked.png" })
            {
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                long bytes = (long)((t.width + 5) / 6) * ((t.height + 5) / 6) * 16;   // ASTC 6x6: 16 bytes per block
                if (path.EndsWith("star_empty.png") || path.Contains("mode_border")) bytes = (long)t.width * t.height * 4;   // small generated sprites, counted uncompressed
                total += bytes; log.AppendLine($"{Path.GetFileName(path)}  {t.width}x{t.height}  {bytes / 1024f:0.0} KB");
            }
            log.AppendLine($"TOTAL {total / 1024f / 1024f:0.00} MB (Android)");
            File.WriteAllText("Logs/p50_build.txt", log.ToString());
        }

        static Sprite Save(string name, Texture2D tex, Vector4 border)
        {
            string path = $"{ArtDir}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single; imp.spritePixelsPerUnit = 100f; imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Bilinear; imp.alphaIsTransparency = true; imp.spriteBorder = border; imp.maxTextureSize = 512;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>Round badge: dark outline, metal rim, dark inner ring, gradient face with a soft gloss on the top half.</summary>
        static UiKitPaint.Style Badge(string rimA, string rimB, string rimC, string faceA, string faceB, string faceC)
        {
            return new UiKitPaint.Style
            {
                outline = 6, rim = 15, inner = 9,
                rimA = UiKitPaint.Hex(rimA), rimB = UiKitPaint.Hex(rimB), rimC = UiKitPaint.Hex(rimC), rimMid = 0.45f,
                innerA = UiKitPaint.Hex("#0A1328"), innerB = UiKitPaint.Hex("#050A18"),
                faceA = UiKitPaint.Hex(faceA), faceB = UiKitPaint.Hex(faceB), faceC = UiKitPaint.Hex(faceC), faceMid = 0.55f,
                gloss = 0.5f, glossEnd = 0.04f, glossFrac = 0.5f,
            };
        }

        static void Build()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            var missing = new List<string>();
            if (theme == null || !theme.Validate(missing)) throw new Exception("Run Real Drive > UI > Build UI Kit first (theme incomplete: " + string.Join(", ", missing) + ").");
            if (AssetDatabase.LoadAssetAtPath<MenuArt>("Assets/_Project/Resources/MenuArt.asset") == null) throw new Exception("Run Real Drive > UI > Build Menu Art first (pill art, icons).");
            var log = new System.Text.StringBuilder();
            Directory.CreateDirectory("Logs"); Directory.CreateDirectory(ArtDir); Directory.CreateDirectory(PrefabDir);

            var art = AssetDatabase.LoadAssetAtPath<LevelArt>(ArtPath);
            if (art == null) { art = ScriptableObject.CreateInstance<LevelArt>(); AssetDatabase.CreateAsset(art, ArtPath); }
            const int S = 256;
            var none = Vector4.zero;
            art.badgeBlue = Save("badge_blue", UiKitPaint.RoundFrame(S, S, S / 2f, Badge("#EAF7FF", "#7FC4F5", "#2C6EB5", "#52AAFF", "#1F6CE6", "#1042B0")), none);
            art.badgeGold = Save("badge_gold", UiKitPaint.RoundFrame(S, S, S / 2f, Badge("#FFF6C0", "#F7C948", "#A8700E", "#FFDD55", "#F5AE00", "#C27800")), none);
            art.badgeGrey = Save("badge_grey", UiKitPaint.RoundFrame(S, S, S / 2f, Badge("#E8ECF3", "#9CA5B8", "#555E72", "#707A8E", "#4C566A", "#323A4B")), none);
            art.selectRing = Save("select_ring", UiKitPaint.FlagRing(S, S / 2f, true, 1.1f), none);
            art.starEmpty = Save("star_empty", EmptyStar(128, 7), none);
            art.btnBack = ImportArt("btn_back", ArtDir);
            art.btnNext = ImportArt("btn_next", ArtDir);
            art.btnPlay = ImportArt("btn_play", ArtDir);
            art.btnPlayDisabled = SaveGraded("btn_play", ArtDir + "/btn_play_disabled.png", 0.5f, 1f, 0.6f);
            art.panelInfo = ImportArt("panel_info", ArtDir, new Vector4(150f, 150f, 150f, 150f));
            EditorUtility.SetDirty(art); AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            log.AppendLine("level art: badge_blue, badge_gold, badge_grey, select_ring (UiKitPaint)");
            BuildScreen(theme, log);
            UiKitBuilder.SetBuildScenes();
            File.WriteAllText("Logs/ui_level_build.txt", log.ToString());
            Debug.Log("[RealDrive] Level selection screen built.\n" + log);
        }

        /// <summary>Prefab and scene only; the painted art stays as it is.</summary>
        internal static void BuildScreen(UITheme theme, System.Text.StringBuilder log)
        {
            var host = new GameObject("PrefabHost", typeof(RectTransform)); host.AddComponent<Canvas>(); host.AddComponent<CanvasScaler>();
            var screen = LevelSelectionScreen.Build(theme, host.transform);
            string prefabPath = $"{PrefabDir}/LevelSelectionScreen.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(screen.gameObject, prefabPath);
            UnityEngine.Object.DestroyImmediate(host);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvas = UiFactory.CreateCanvas("LevelSelectionCanvas", 0);
            PrefabUtility.InstantiatePrefab(prefab, canvas.transform);
            new GameObject("UIScreenManager").AddComponent<UIScreenManager>();
            var cam = new GameObject("Camera", typeof(Camera)); cam.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor; cam.GetComponent<Camera>().backgroundColor = Color.black;
            EditorSceneManager.SaveScene(scene, $"{SceneDir}/{SceneNames.LevelSelection}.unity");
            log.AppendLine("level selection screen: prefab " + prefabPath + " and scene LevelSelection (build settings: ... ModeSelection, LevelSelection, World_Test)");
        }
    }
}

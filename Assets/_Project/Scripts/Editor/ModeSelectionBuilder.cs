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
    /// Real Drive > UI > Build Mode Selection Screen: paints the card frames (UiKitPaint, no outside art), fills Resources/ModeArt.asset, saves the ModeSelectionScreen prefab and the ModeSelection scene and sets the build
    /// settings (MainMenu, ModeSelection, World_Test). Needs the UI kit, MenuArt and IconLibrary (Build Menu Art). Flag: Logs/rd_mode.flag. Batch: -executeMethod RealDrive.EditorTools.ModeSelectionBuilder.BatchBuildPhase25.
    /// </summary>
    [InitializeOnLoad]
    public static class ModeSelectionBuilder
    {
        const string ArtDir = "Assets/_Project/Art/UI/Mode", PrefabDir = "Assets/_Project/Prefabs/UI", SceneDir = "Assets/_Project/Scenes", ThemePath = "Assets/_Project/Resources/UITheme.asset", ArtPath = "Assets/_Project/Resources/ModeArt.asset";
        static double _next;

        static ModeSelectionBuilder() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            const string flag = "Logs/rd_mode.flag";
            if (!File.Exists(flag)) return;
            File.Delete(flag);
            try { Build(); } catch (Exception e) { Debug.LogError("[RealDrive] Mode selection build failed: " + e); File.WriteAllText("Logs/ui_mode_build.txt", "FAILED: " + e); }
        }

        [MenuItem("Real Drive/UI/Build Mode Selection Screen")]
        static void Menu() => Build();

        public static void BatchBuildPhase25()
        {
            try { Build(); }
            catch (Exception e) { Debug.LogError("[RealDrive] Mode selection build failed: " + e); File.WriteAllText("Logs/ui_mode_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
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

        /// <summary>Keeps only the outer `width` pixels of a rounded frame: the centre becomes transparent.</summary>
        static Texture2D Ring(Texture2D frame, float radius, float width)
        {
            int w = frame.width, h = frame.height; var px = frame.GetPixels32(); float r = radius - width;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float qx = Mathf.Abs(x + 0.5f - w * 0.5f) - (w * 0.5f - width - r), qy = Mathf.Abs(y + 0.5f - h * 0.5f) - (h * 0.5f - width - r);
                    float d = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;   // < 0 inside the hole
                    px[y * w + x].a = (byte)(px[y * w + x].a * Mathf.Clamp01(d + 0.5f));
                }
            frame.SetPixels32(px); frame.Apply(); return frame;
        }

        static UiKitPaint.Style Style(string rimA, string rimB, string rimC, string faceA, string faceB, string faceC, float outline, float rim, float inner, float stripe)
        {
            return new UiKitPaint.Style
            {
                outline = outline, rim = rim, inner = inner,
                rimA = UiKitPaint.Hex(rimA), rimB = UiKitPaint.Hex(rimB), rimC = UiKitPaint.Hex(rimC), rimMid = 0.4f,
                innerA = UiKitPaint.Navy2, innerB = UiKitPaint.Navy2,
                faceA = UiKitPaint.Hex(faceA), faceB = UiKitPaint.Hex(faceB), faceC = UiKitPaint.Hex(faceC), faceMid = 0.5f,
                stripeAlpha = stripe, stripeOn = 14, stripeOff = 14, stripeDeg = 135,
            };
        }

        internal static void Build()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            var missing = new List<string>();
            if (theme == null || !theme.Validate(missing)) throw new Exception("Run Real Drive > UI > Build UI Kit first (theme incomplete: " + string.Join(", ", missing) + ").");
            if (AssetDatabase.LoadAssetAtPath<MenuArt>("Assets/_Project/Resources/MenuArt.asset") == null) throw new Exception("Run Real Drive > UI > Build Menu Art first (coins pill).");
            var log = new System.Text.StringBuilder();
            Directory.CreateDirectory("Logs"); Directory.CreateDirectory(ArtDir); Directory.CreateDirectory(PrefabDir);

            var art = AssetDatabase.LoadAssetAtPath<ModeArt>(ArtPath);
            if (art == null) { art = ScriptableObject.CreateInstance<ModeArt>(); AssetDatabase.CreateAsset(art, ArtPath); }
            var cardBlue = Style("#CFF3FF", "#2A9BF0", "#0B4FA8", "#17407F", "#0F2F66", "#0A2150", 2, 4, 2, 0f);
            var cardGrey = Style("#F2F4F8", "#A3AAB8", "#555D6E", "#2A3446", "#1D2636", "#151B28", 2, 4, 2, 0f);
            var insetBlue = Style("#5C86C8", "#2D5BA6", "#1B3F80", "#17488F", "#0C2B6A", "#08214F", 2, 2, 1, 0f);
            var insetGrey = Style("#7C879B", "#566178", "#3A4358", "#1E2C47", "#152038", "#0E162A", 2, 2, 1, 0f);
            var b = new Vector4(32, 32, 32, 32);
            art.card = Save("mode_card", UiKitPaint.CutFrame(128, 128, 10f, cardBlue), b);
            art.cardLocked = Save("mode_card_locked", UiKitPaint.CutFrame(128, 128, 10f, cardGrey), b);
            art.inset = Save("mode_inset", UiKitPaint.RoundFrame(128, 128, 18f, insetBlue), b);
            art.insetLocked = Save("mode_inset_locked", UiKitPaint.RoundFrame(128, 128, 18f, insetGrey), b);
            art.border = Save("mode_border", Ring(UiKitPaint.RoundFrame(128, 128, 18f, insetBlue), 18f, 5f), b);
            art.borderLocked = Save("mode_border_locked", Ring(UiKitPaint.RoundFrame(128, 128, 18f, insetGrey), 18f, 5f), b);
            art.btnBack = LevelSelectionBuilder.ImportArt("btn_back", "Assets/_Project/Art/UI/Level");
            art.taxi = LevelSelectionBuilder.ImportArt("mode_taxi", ArtDir);
            art.freeRoam = LevelSelectionBuilder.ImportArt("mode_freeroam", ArtDir);
            art.challenges = LevelSelectionBuilder.ImportArt("mode_challenges", ArtDir);
            art.challengesLocked = LevelSelectionBuilder.SaveGraded("mode_challenges", ArtDir + "/mode_challenges_locked.png", 0.6f, 0.45f, 1f);
            EditorUtility.SetDirty(art); AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            log.AppendLine("mode art: card, card_locked, inset, inset_locked (UiKitPaint)");
            BuildScreen(theme, log);
            UiKitBuilder.SetBuildScenes();
            File.WriteAllText("Logs/ui_mode_build.txt", log.ToString());
            Debug.Log("[RealDrive] Mode selection screen built.\n" + log);
        }

        /// <summary>Prefab and scene only; the painted art stays as it is.</summary>
        internal static void BuildScreen(UITheme theme, System.Text.StringBuilder log)
        {
            var host = new GameObject("PrefabHost", typeof(RectTransform)); host.AddComponent<Canvas>(); host.AddComponent<CanvasScaler>();
            var screen = ModeSelectionScreen.Build(theme, host.transform);
            string prefabPath = $"{PrefabDir}/ModeSelectionScreen.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(screen.gameObject, prefabPath);
            UnityEngine.Object.DestroyImmediate(host);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvas = UiFactory.CreateCanvas("ModeSelectionCanvas", 0);
            PrefabUtility.InstantiatePrefab(prefab, canvas.transform);
            new GameObject("UIScreenManager").AddComponent<UIScreenManager>();
            var cam = new GameObject("Camera", typeof(Camera)); cam.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor; cam.GetComponent<Camera>().backgroundColor = Color.black;
            EditorSceneManager.SaveScene(scene, $"{SceneDir}/{SceneNames.ModeSelection}.unity");
            log.AppendLine("mode selection screen: prefab " + prefabPath + " and scene ModeSelection (build settings: MainMenu, ModeSelection, World_Test)");
        }
    }
}

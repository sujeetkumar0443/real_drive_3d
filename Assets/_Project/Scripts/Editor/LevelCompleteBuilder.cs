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
    /// Real Drive > UI > Build Level Complete Screen: paints the stars, the green banner and the stat row (UiKitPaint, no outside art), fills Resources/LevelCompleteArt.asset, saves the LevelCompleteScreen prefab and the
    /// LevelComplete scene and sets the build settings (... LevelSelection, LevelComplete, World_Test). Needs the UI kit, MenuArt (icons) and the backgrounds.
    /// Batch: -executeMethod RealDrive.EditorTools.LevelCompleteBuilder.BatchBuildPhase27.
    /// </summary>
    public static class LevelCompleteBuilder
    {
        const string ArtDir = "Assets/_Project/Art/UI/Result", PrefabDir = "Assets/_Project/Prefabs/UI", SceneDir = "Assets/_Project/Scenes", ThemePath = "Assets/_Project/Resources/UITheme.asset", ArtPath = "Assets/_Project/Resources/LevelCompleteArt.asset";

        [MenuItem("Real Drive/UI/Build Level Complete Screen")]
        static void Menu() => Build();

        public static void BatchBuildPhase27()
        {
            try { Build(); }
            catch (Exception e) { Debug.LogError("[RealDrive] Level complete build failed: " + e); File.WriteAllText("Logs/ui_complete_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
        }

        /// <summary>Phase 27 in one run: rebuilds Mode Selection and Level Selection (new banner spacing is baked into their prefabs) and then the Level Complete screen.</summary>
        public static void BatchBuildAll27()
        {
            ModeSelectionBuilder.BatchBuildPhase25();
            LevelSelectionBuilder.BatchBuildPhase26();
            BatchBuildPhase27();
        }

        static Sprite Save(string name, Texture2D tex, int maxSize)
        {
            string path = $"{ArtDir}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single; imp.spritePixelsPerUnit = 100f; imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Bilinear; imp.alphaIsTransparency = true; imp.spriteBorder = Vector4.zero; imp.maxTextureSize = maxSize;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static void Build()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            var missing = new List<string>();
            if (theme == null || !theme.Validate(missing)) throw new Exception("Run Real Drive > UI > Build UI Kit first (theme incomplete: " + string.Join(", ", missing) + ").");
            if (AssetDatabase.LoadAssetAtPath<IconLibrary>("Assets/_Project/Resources/IconLibrary.asset") == null) throw new Exception("Run Real Drive > UI > Build Menu Art first (icons).");
            var log = new System.Text.StringBuilder();
            Directory.CreateDirectory("Logs"); Directory.CreateDirectory(ArtDir); Directory.CreateDirectory(PrefabDir);

            var art = AssetDatabase.LoadAssetAtPath<LevelCompleteArt>(ArtPath);
            if (art == null) { art = ScriptableObject.CreateInstance<LevelCompleteArt>(); AssetDatabase.CreateAsset(art, ArtPath); }
            art.starOn = Save("star_on", UiKitPaint.Star(256, true), 512);
            art.starOff = Save("star_off", UiKitPaint.Star(256, false), 512);
            // banner: the green slanted button look without the 3D band, at 2x (1120x200 for 560x100 reference px)
            art.banner = Save("banner_green", UiKitPaint.Slanted(1120, 200, 50f, 0f, 0, UiKitPaint.ButtonStyle(UiKitPaint.Pals["green"], 2f), UiKitPaint.Clear), 2048);
            // stat row: dark inset with a thin blue rim, rounded corners, at 2x (1320x112 for 660x56)
            var row = new UiKitPaint.Style
            {
                outline = 3, rim = 3, inner = 2,
                rimA = UiKitPaint.Hex("#6FB8F5"), rimB = UiKitPaint.Hex("#2F6FB0"), rimC = UiKitPaint.Hex("#173F6E"), rimMid = 0.4f,
                innerA = UiKitPaint.Hex("#020611"), innerB = UiKitPaint.Hex("#020611"),
                faceA = UiKitPaint.Hex("#0B1B3A"), faceB = UiKitPaint.Hex("#071328"), faceC = UiKitPaint.Hex("#040B1C"), faceMid = 0.5f,
            };
            art.row = Save("stat_row", UiKitPaint.RoundFrame(1320, 112, 14f, row), 2048);
            EditorUtility.SetDirty(art); AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            log.AppendLine("level complete art: star_on, star_off, banner_green, stat_row (UiKitPaint)");

            var host = new GameObject("PrefabHost", typeof(RectTransform)); host.AddComponent<Canvas>(); host.AddComponent<CanvasScaler>();
            var screen = LevelCompleteScreen.Build(theme, host.transform);
            string prefabPath = $"{PrefabDir}/LevelCompleteScreen.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(screen.gameObject, prefabPath);
            UnityEngine.Object.DestroyImmediate(host);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvas = UiFactory.CreateCanvas("LevelCompleteCanvas", 0);
            PrefabUtility.InstantiatePrefab(prefab, canvas.transform);
            new GameObject("UIScreenManager").AddComponent<UIScreenManager>();
            var cam = new GameObject("Camera", typeof(Camera)); cam.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor; cam.GetComponent<Camera>().backgroundColor = Color.black;
            EditorSceneManager.SaveScene(scene, $"{SceneDir}/{SceneNames.LevelComplete}.unity");
            UiKitBuilder.SetBuildScenes();
            log.AppendLine("level complete screen: prefab " + prefabPath + " and scene LevelComplete (build settings: ... LevelSelection, LevelComplete, World_Test)");
            File.WriteAllText("Logs/ui_complete_build.txt", log.ToString());
            Debug.Log("[RealDrive] Level complete screen built.\n" + log);
        }
    }
}

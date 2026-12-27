using System;
using System.Collections.Generic;
using System.IO;
using RealDrive.Core;
using RealDrive.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Real Drive > UI > Build Pause Screen: paints the Pause art (UiKitPaint) into Resources/PauseArt.asset, saves the PauseOverlay prefab (one canvas, sorting order 60, content inactive) and puts one instance into the game scene World_Test
    /// (replacing an older instance). Needs the UI kit and MenuArt (gear icon). The overlay can be rendered alone with UiStills.RenderPhase29.
    /// Batch: -executeMethod RealDrive.EditorTools.PauseBuilder.BatchBuildPhase29.
    /// </summary>
    public static class PauseBuilder
    {
        const string ArtDir = "Assets/_Project/Art/UI/Pause", PrefabDir = "Assets/_Project/Prefabs/UI", ThemePath = "Assets/_Project/Resources/UITheme.asset", ArtPath = "Assets/_Project/Resources/PauseArt.asset", WorldScene = "Assets/_Project/Scenes/World_Test.unity";

        [MenuItem("Real Drive/UI/Build Pause Screen")]
        static void Menu() => Build();

        public static void BatchBuildPhase29()
        {
            try { Build(); }
            catch (Exception e) { Debug.LogError("[RealDrive] Pause build failed: " + e); File.WriteAllText("Logs/ui_pause_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
        }

        static Sprite Save(string name, Texture2D tex, int maxSize, Vector4 border)
        {
            string path = $"{ArtDir}/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite; imp.spriteImportMode = SpriteImportMode.Single; imp.spritePixelsPerUnit = 100f; imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Bilinear; imp.alphaIsTransparency = true; imp.spriteBorder = border; imp.maxTextureSize = maxSize;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        static void Build()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            var missing = new List<string>();
            if (theme == null || !theme.Validate(missing)) throw new Exception("Run Real Drive > UI > Build UI Kit first (theme incomplete: " + string.Join(", ", missing) + ").");
            if (AssetDatabase.LoadAssetAtPath<IconLibrary>("Assets/_Project/Resources/IconLibrary.asset") == null) throw new Exception("Run Real Drive > UI > Build Menu Art first (gear icon).");
            var log = new System.Text.StringBuilder();
            Directory.CreateDirectory("Logs"); Directory.CreateDirectory(ArtDir); Directory.CreateDirectory(PrefabDir);

            var art = AssetDatabase.LoadAssetAtPath<PauseArt>(ArtPath);
            if (art == null) { art = ScriptableObject.CreateInstance<PauseArt>(); AssetDatabase.CreateAsset(art, ArtPath); }
            var btn = new Vector4(56, 50, 56, 50); var sq = new Vector4(30, 30, 30, 30);   // same 9-slice borders as the kit buttons
            art.banner = Save("banner_blue", UiKitPaint.Banner("blue"), 2048, Vector4.zero);
            art.indigo = Save("btn_indigo_normal", UiKitPaint.Button(256, 112, 30f, "indigo", 0), 512, btn);
            art.indigoPressed = Save("btn_indigo_pressed", UiKitPaint.Button(256, 112, 30f, "indigo", 1), 512, btn);
            art.indigoDisabled = Save("btn_indigo_disabled", UiKitPaint.Button(256, 112, 30f, "indigo", 2), 512, btn);
            art.toggleOn = Save("toggle_on", UiKitPaint.Button(112, 112, 16f, "blue", 0), 512, sq);
            art.toggleOnPressed = Save("toggle_on_pressed", UiKitPaint.Button(112, 112, 16f, "blue", 1), 512, sq);
            art.toggleOff = Save("toggle_off", UiKitPaint.Button(112, 112, 16f, "grey", 0), 512, sq);
            art.toggleOffPressed = Save("toggle_off_pressed", UiKitPaint.Button(112, 112, 16f, "grey", 1), 512, sq);
            art.musicNote = Save("icon_music", UiKitPaint.MusicNote(128), 256, Vector4.zero);
            art.slash = Save("icon_slash", UiKitPaint.Slash(128), 256, Vector4.zero);
            EditorUtility.SetDirty(art); AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            log.AppendLine("pause art: banner_blue, btn_indigo x3, toggle on/off (+pressed), icon_music, icon_slash (UiKitPaint)");

            var overlay = PauseOverlay.Build(theme, null, true);
            string prefabPath = $"{PrefabDir}/PauseOverlay.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(overlay.gameObject, prefabPath);
            UnityEngine.Object.DestroyImmediate(overlay.gameObject);
            log.AppendLine("pause overlay prefab: " + prefabPath);

            var scene = EditorSceneManager.OpenScene(WorldScene, OpenSceneMode.Single);
            foreach (var old in UnityEngine.Object.FindObjectsByType<PauseOverlay>(FindObjectsInactive.Include, FindObjectsSortMode.None)) UnityEngine.Object.DestroyImmediate(old.gameObject);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            inst.name = "PauseOverlay";
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            log.AppendLine("World_Test: PauseOverlay instance added (canvas sorting order " + PauseOverlay.SortingOrder + " above the HUD, content inactive)");
            File.WriteAllText("Logs/ui_pause_build.txt", log.ToString());
            Debug.Log("[RealDrive] Pause screen built.\n" + log);
        }
    }
}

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
    /// Real Drive > UI > Build Settings Screen: paints the Settings art (UiKitPaint: row inset, icon tile, selector track and segments, slider, six white glyphs) into Resources/SettingsArt.asset, saves the SettingsPanel prefab
    /// (Resources/SettingsPanel.prefab, so the Pause screen can instantiate it in the game scene) and the Settings scene, and sets the build settings (Settings after MainMenu). Needs the UI kit, Menu Art (shield / star icons) and the Pause art (banner, indigo buttons).
    /// Batch: -executeMethod RealDrive.EditorTools.SettingsBuilder.BatchBuildPhase30.
    /// </summary>
    public static class SettingsBuilder
    {
        const string ArtDir = "Assets/_Project/Art/UI/Settings", SceneDir = "Assets/_Project/Scenes", ThemePath = "Assets/_Project/Resources/UITheme.asset", ArtPath = "Assets/_Project/Resources/SettingsArt.asset", PrefabPath = "Assets/_Project/Resources/SettingsPanel.prefab";

        [MenuItem("Real Drive/UI/Build Settings Screen")]
        static void Menu() => Build();

        public static void BatchBuildPhase30()
        {
            try { Build(); }
            catch (Exception e) { Debug.LogError("[RealDrive] Settings build failed: " + e); File.WriteAllText("Logs/ui_settings_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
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

        static void Build()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            var missing = new List<string>();
            if (theme == null || !theme.Validate(missing)) throw new Exception("Run Real Drive > UI > Build UI Kit first (theme incomplete: " + string.Join(", ", missing) + ").");
            if (AssetDatabase.LoadAssetAtPath<IconLibrary>("Assets/_Project/Resources/IconLibrary.asset") == null) throw new Exception("Run Real Drive > UI > Build Menu Art first (shield / star icons).");
            var pause = AssetDatabase.LoadAssetAtPath<PauseArt>("Assets/_Project/Resources/PauseArt.asset");
            if (pause == null || !pause.Complete) throw new Exception("Run Real Drive > UI > Build Pause Screen first (banner and indigo buttons).");
            var log = new System.Text.StringBuilder();
            Directory.CreateDirectory("Logs"); Directory.CreateDirectory(ArtDir);

            var art = AssetDatabase.LoadAssetAtPath<SettingsArt>(ArtPath);
            if (art == null) { art = ScriptableObject.CreateInstance<SettingsArt>(); AssetDatabase.CreateAsset(art, ArtPath); }
            art.rowBg = Save("row_inset", UiKitPaint.RowInset(128, 80), new Vector4(30, 30, 30, 30));
            art.iconTile = Save("icon_tile", UiKitPaint.IconTile(112), Vector4.zero);
            art.selectorTrack = Save("selector_track", UiKitPaint.SelectorTrack(128, 68), new Vector4(26, 24, 26, 24));
            art.segmentOn = Save("segment_on", UiKitPaint.Segment(64, 62, true), new Vector4(20, 20, 20, 20));
            art.segmentOff = Save("segment_off", UiKitPaint.Segment(64, 62, false), new Vector4(20, 20, 20, 20));
            art.sliderTrack = Save("slider_track", UiKitPaint.SliderTrack(128, 26), new Vector4(14, 12, 14, 12));
            art.sliderFill = Save("slider_fill", UiKitPaint.SliderFill(64, 18), new Vector4(10, 8, 10, 8));
            art.sliderHandle = Save("slider_handle", UiKitPaint.SliderHandle(100, 120), Vector4.zero);
            art.iconSpeaker = Save("glyph_speaker", UiKitPaint.GlyphSpeaker(128), Vector4.zero);
            art.iconNote = Save("glyph_note", UiKitPaint.GlyphNote(128), Vector4.zero);
            art.iconVibration = Save("glyph_vibration", UiKitPaint.GlyphVibration(128), Vector4.zero);
            art.iconMonitor = Save("glyph_monitor", UiKitPaint.GlyphMonitor(128), Vector4.zero);
            art.iconGamepad = Save("glyph_gamepad", UiKitPaint.GlyphGamepad(128), Vector4.zero);
            art.iconArrows = Save("glyph_arrows", UiKitPaint.GlyphArrows(128), Vector4.zero);
            EditorUtility.SetDirty(art); AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            log.AppendLine("settings art: row_inset, icon_tile, selector_track, segment on/off, slider track/fill/handle, six glyphs (UiKitPaint)");

            var host = new GameObject("PrefabHost", typeof(RectTransform)); host.AddComponent<Canvas>(); host.AddComponent<CanvasScaler>();
            var screen = SettingsScreen.Build(theme, host.transform);
            var prefab = PrefabUtility.SaveAsPrefabAsset(screen.gameObject, PrefabPath);
            UnityEngine.Object.DestroyImmediate(host);
            log.AppendLine("settings panel prefab: " + PrefabPath);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvas = UiFactory.CreateCanvas("SettingsCanvas", 0);
            PrefabUtility.InstantiatePrefab(prefab, canvas.transform);
            new GameObject("UIScreenManager").AddComponent<UIScreenManager>();
            var cam = new GameObject("Camera", typeof(Camera)); cam.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor; cam.GetComponent<Camera>().backgroundColor = Color.black;
            EditorSceneManager.SaveScene(scene, $"{SceneDir}/{SceneNames.Settings}.unity");
            UiKitBuilder.SetBuildScenes();
            log.AppendLine("settings scene: " + SceneNames.Settings + " (build settings: ... MainMenu, Settings, ...)");
            File.WriteAllText("Logs/ui_settings_build.txt", log.ToString());
            Debug.Log("[RealDrive] Settings screen built.\n" + log);
        }
    }
}

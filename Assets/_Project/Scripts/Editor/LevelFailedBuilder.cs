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
    /// Real Drive > UI > Build Level Failed Screen: paints the red banner (UiKitPaint) into Resources/LevelCompleteArt.asset (the empty star and the stat row come from the Level Complete build), saves the LevelFailedScreen
    /// prefab and the LevelFailed scene and sets the build settings (... LevelComplete, LevelFailed, World_Test). Needs the UI kit, MenuArt (icons), the backgrounds and the Level Complete build.
    /// Batch: -executeMethod RealDrive.EditorTools.LevelFailedBuilder.BatchBuildPhase28.
    /// </summary>
    public static class LevelFailedBuilder
    {
        const string ArtDir = "Assets/_Project/Art/UI/Result", PrefabDir = "Assets/_Project/Prefabs/UI", SceneDir = "Assets/_Project/Scenes", ThemePath = "Assets/_Project/Resources/UITheme.asset", ArtPath = "Assets/_Project/Resources/LevelCompleteArt.asset";

        [MenuItem("Real Drive/UI/Build Level Failed Screen")]
        static void Menu() => Build();

        public static void BatchBuildPhase28()
        {
            try { Build(); }
            catch (Exception e) { Debug.LogError("[RealDrive] Level failed build failed: " + e); File.WriteAllText("Logs/ui_failed_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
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
            var art = AssetDatabase.LoadAssetAtPath<LevelCompleteArt>(ArtPath);
            if (art == null || art.starOff == null || art.row == null) throw new Exception("Run Real Drive > UI > Build Level Complete Screen first (empty star, stat row).");
            var log = new System.Text.StringBuilder();
            Directory.CreateDirectory("Logs"); Directory.CreateDirectory(ArtDir); Directory.CreateDirectory(PrefabDir);

            art.bannerRed = Save("banner_red", UiKitPaint.Banner("red"), 2048);   // red slanted banner at 2x (1120x200 for 560x100 reference px)
            EditorUtility.SetDirty(art); AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            log.AppendLine("level failed art: banner_red (UiKitPaint); empty star and stat row shared with Level Complete");

            var host = new GameObject("PrefabHost", typeof(RectTransform)); host.AddComponent<Canvas>(); host.AddComponent<CanvasScaler>();
            var screen = LevelFailedScreen.Build(theme, host.transform);
            string prefabPath = $"{PrefabDir}/LevelFailedScreen.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(screen.gameObject, prefabPath);
            UnityEngine.Object.DestroyImmediate(host);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvas = UiFactory.CreateCanvas("LevelFailedCanvas", 0);
            PrefabUtility.InstantiatePrefab(prefab, canvas.transform);
            new GameObject("UIScreenManager").AddComponent<UIScreenManager>();
            var cam = new GameObject("Camera", typeof(Camera)); cam.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor; cam.GetComponent<Camera>().backgroundColor = Color.black;
            EditorSceneManager.SaveScene(scene, $"{SceneDir}/{SceneNames.LevelFailed}.unity");
            UiKitBuilder.SetBuildScenes();
            log.AppendLine("level failed screen: prefab " + prefabPath + " and scene LevelFailed (build settings: ... LevelComplete, LevelFailed, World_Test)");
            File.WriteAllText("Logs/ui_failed_build.txt", log.ToString());
            Debug.Log("[RealDrive] Level failed screen built.\n" + log);
        }
    }
}

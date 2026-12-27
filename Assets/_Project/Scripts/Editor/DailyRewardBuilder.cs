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
    /// Real Drive > UI > Build Daily Reward Screen: paints the three day-card frames (UiKitPaint), fills Resources/RewardArt.asset, saves the DailyRewardScreen prefab and the DailyReward scene and sets the build settings
    /// (Gender, DailyReward, MainMenu). Needs Resources/CountryArt.asset (Build Country Screen) for the glass panel. Flag: Logs/rd_daily.flag. Batch: -executeMethod RealDrive.EditorTools.DailyRewardBuilder.BatchBuildPhase24.
    /// </summary>
    [InitializeOnLoad]
    public static class DailyRewardBuilder
    {
        const string ArtDir = "Assets/_Project/Art/UI/Reward", PrefabDir = "Assets/_Project/Prefabs/UI", SceneDir = "Assets/_Project/Scenes", ThemePath = "Assets/_Project/Resources/UITheme.asset";
        static double _next;

        static DailyRewardBuilder() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            const string flag = "Logs/rd_daily.flag";
            if (!File.Exists(flag)) return;
            File.Delete(flag);
            try { Build(); } catch (Exception e) { Debug.LogError("[RealDrive] Daily reward build failed: " + e); File.WriteAllText("Logs/ui_daily_build.txt", "FAILED: " + e); }
        }

        [MenuItem("Real Drive/UI/Build Daily Reward Screen")]
        static void Menu() => Build();

        public static void BatchBuildPhase24()
        {
            try { Build(); }
            catch (Exception e) { Debug.LogError("[RealDrive] Daily reward build failed: " + e); File.WriteAllText("Logs/ui_daily_build.txt", "FAILED: " + e); EditorApplication.Exit(1); }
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
            if (AssetDatabase.LoadAssetAtPath<CountryArt>("Assets/_Project/Resources/CountryArt.asset") == null) throw new Exception("Run Real Drive > UI > Build Country Screen first (the glass panel lives in CountryArt).");
            var log = new System.Text.StringBuilder();
            Directory.CreateDirectory("Logs"); Directory.CreateDirectory(ArtDir); Directory.CreateDirectory(PrefabDir);

            string artPath = "Assets/_Project/Resources/RewardArt.asset";
            var art = AssetDatabase.LoadAssetAtPath<RewardArt>(artPath);
            if (art == null) { art = ScriptableObject.CreateInstance<RewardArt>(); AssetDatabase.CreateAsset(art, artPath); }
            var border = new Vector4(48, 48, 48, 48);
            art.dayBlue = Save("day_blue", UiKitPaint.DayCard(256, "blue"), border);
            art.dayGold = Save("day_gold", UiKitPaint.DayCard(256, "gold"), border);
            art.dayGreen = Save("day_green", UiKitPaint.DayCard(256, "green"), border);
            EditorUtility.SetDirty(art); AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            log.AppendLine("reward art: day_blue, day_gold, day_green (UiKitPaint)");

            var host = new GameObject("PrefabHost", typeof(RectTransform)); host.AddComponent<Canvas>(); host.AddComponent<CanvasScaler>();
            var screen = DailyRewardScreen.Build(theme, host.transform);
            string prefabPath = $"{PrefabDir}/DailyRewardScreen.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(screen.gameObject, prefabPath);
            UnityEngine.Object.DestroyImmediate(host);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var canvas = UiFactory.CreateCanvas("DailyRewardCanvas", 0);
            PrefabUtility.InstantiatePrefab(prefab, canvas.transform);
            new GameObject("UIScreenManager").AddComponent<UIScreenManager>();
            var cam = new GameObject("Camera", typeof(Camera)); cam.GetComponent<Camera>().clearFlags = CameraClearFlags.SolidColor; cam.GetComponent<Camera>().backgroundColor = Color.black;
            EditorSceneManager.SaveScene(scene, $"{SceneDir}/{SceneNames.DailyReward}.unity");
            UiKitBuilder.SetBuildScenes();
            log.AppendLine("daily reward screen: prefab " + prefabPath + " and scene DailyReward (build settings: Gender, DailyReward, MainMenu)");
            File.WriteAllText("Logs/ui_daily_build.txt", log.ToString());
            Debug.Log("[RealDrive] Daily reward screen built.\n" + log);
        }
    }
}

using System;
using System.IO;
using RealDrive.Core;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_76: paints the new pictures and saves the prefabs of the first-start screens and of every screen with a pop-up or message (scenes keep their instances: no scene is opened or saved), then takes Logs/p76_*.png.
    /// Batch, with graphics: -executeMethod RealDrive.EditorTools.Prompt76Stills.Batch (.Screens leaves the painted art alone, .Pictures only takes the pictures).
    /// </summary>
    public static class Prompt76Stills
    {
        const string PrefabDir = "Assets/_Project/Prefabs/UI";

        public static void Batch() => Run(() => { SlantArtBuilder.BuildFirstStartArt(); Build(); Prompt76Shots.All(); });
        public static void Screens() => Run(() => { Build(); Prompt76Shots.All(); });
        public static void Pictures() => Run(Prompt76Shots.All);

        static void Run(Action what)
        {
            int code = 0; try { what(); File.WriteAllText("Logs/p76_build.txt", "OK"); } catch (Exception e) { Debug.LogException(e); File.WriteAllText("Logs/p76_build.txt", e.ToString()); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void Build()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");
            var host = new GameObject("PrefabHost", typeof(RectTransform)); host.AddComponent<Canvas>(); host.AddComponent<UnityEngine.UI.CanvasScaler>();
            var t = host.transform;
            Save(LoadingScreen.Build(theme, t).gameObject, "LoadingScreen");
            Save(PrivacyScreen.Build(theme, t).gameObject, "PrivacyScreen");
            Save(CountryScreen.Build(theme, t).gameObject, "CountryScreen");
            Save(ProfileScreen.Build(theme, t).gameObject, "ProfileScreen");
            Save(GenderScreen.Build(theme, t).gameObject, "GenderScreen");
            Save(KitFactory.CreatePopup(theme, t).gameObject, "PopupDialog");
            var menu = MainMenuScreen.Build(theme, t);
            menu.dailyPopupPrefab = Load<DailyRewardScreen>("DailyRewardScreen"); menu.getCoinsPrefab = Load<GetCoinsScreen>("GetCoinsScreen");
            Save(menu.gameObject, "MainMenuScreen");
            Save(ModeSelectionScreen.Build(theme, t).gameObject, "ModeSelectionScreen");
            Save(LevelSelectionScreen.Build(theme, t).gameObject, "LevelSelectionScreen");
            Save(LevelCompleteScreen.Build(theme, t).gameObject, "LevelCompleteScreen");
            Save(LevelFailedScreen.Build(theme, t).gameObject, "LevelFailedScreen");
            UnityEngine.Object.DestroyImmediate(host);
            var overlay = PauseOverlay.Build(theme, null, true); Save(overlay.gameObject, "PauseOverlay");
            AssetDatabase.SaveAssets();
        }

        static T Load<T>(string name) where T : Component => AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/{name}.prefab").GetComponent<T>();
        static void Save(GameObject go, string name) { PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/{name}.prefab"); UnityEngine.Object.DestroyImmediate(go); }
    }
}

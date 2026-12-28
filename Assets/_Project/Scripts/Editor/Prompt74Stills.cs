using System;
using System.IO;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_74: builds Daily Reward, Free Coins and Settings in the slanted style and takes the pictures Logs/p74_*.png. Batch, with graphics: -executeMethod RealDrive.EditorTools.Prompt74Stills.Batch (.Screens leaves the painted art alone, .Pictures only takes the pictures).</summary>
    public static class Prompt74Stills
    {
        public static void Batch() => Run(() => { SlantArtBuilder.BuildArt(); Build(); Shots(); });
        public static void Screens() => Run(() => { Build(); Shots(); });
        public static void Pictures() => Run(Shots);

        static void Run(Action what)
        {
            int code = 0; try { what(); File.WriteAllText("Logs/p74_build.txt", "OK"); } catch (Exception e) { Debug.LogException(e); File.WriteAllText("Logs/p74_build.txt", e.ToString()); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void Build()
        {
            DailyRewardBuilder.BatchBuildPhase24();
            SettingsBuilder.BatchBuildPhase30();
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");
            var host = new GameObject("CoinsHost", typeof(RectTransform)); host.AddComponent<Canvas>();
            PrefabUtility.SaveAsPrefabAsset(GetCoinsScreen.Build(theme, host.transform).gameObject, "Assets/_Project/Prefabs/UI/GetCoinsScreen.prefab");
            UnityEngine.Object.DestroyImmediate(host); AssetDatabase.SaveAssets();
        }

        static void Shots()
        {
            foreach (var (w, h, name) in new[] { (1920, 1080, "16x9"), (2400, 1080, "20x9") })
            {
                Shot(12, $"p74_daily_reward_{name}", w, h); Shot(6000, $"p74_free_coins_{name}", w, h); Shot(32, $"p74_settings_{name}", w, h);
                Shot(7, $"p74_main_menu_{name}", w, h); Shot(16, $"p74_reward_popup_day7_{name}", w, h); Shot(42, $"p74_credits_{name}", w, h);
            }
            Shot(14, "p74_daily_claimed_16x9", 1920, 1080); Shot(13, "p74_daily_day7_16x9", 1920, 1080); Shot(5400, "p74_daily_over_menu_16x9", 1920, 1080);
            Shot(6001, "p74_free_coins_no_ad_16x9", 1920, 1080); Shot(34, "p74_settings_changed_16x9", 1920, 1080); Shot(35, "p74_settings_pause_16x9", 1920, 1080);
            Shot(12, "p74_anim_daily_reward_0.7s", 1920, 1080, 0.7f);
        }

        static void Shot(int mode, string file, int w, int h, float time = 5.6f)
        {
            UiStills.BeforeShot = canvas => { foreach (var fx in canvas.GetComponentsInChildren<SlantFx>()) fx.Show(time); Canvas.ForceUpdateCanvases(); };
            try { UiStills.Render(mode, $"Logs/{file}.png", w, h); } finally { UiStills.BeforeShot = null; }
        }
    }
}

using System;
using System.IO;
using RealDrive.Core;
using RealDrive.Results;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_75: paints the new pictures, saves the three prefabs (scenes keep their instances: no scene is opened or saved) and takes the pictures Logs/p75_*.png.
    /// Batch, with graphics: -executeMethod RealDrive.EditorTools.Prompt75Stills.Batch (.Screens leaves the painted art alone, .Pictures only takes the pictures).
    /// </summary>
    public static class Prompt75Stills
    {
        public static void Batch() => Run(() => { SlantArtBuilder.BuildResultArt(); Build(); Shots(); });
        public static void Screens() => Run(() => { Build(); Shots(); });
        public static void Pictures() => Run(Shots);

        static void Run(Action what)
        {
            int code = 0; try { what(); File.WriteAllText("Logs/p75_build.txt", "OK"); } catch (Exception e) { Debug.LogException(e); File.WriteAllText("Logs/p75_build.txt", e.ToString()); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void Build()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");
            var overlay = PauseOverlay.Build(theme, null, true); Save(overlay.gameObject, "PauseOverlay"); UnityEngine.Object.DestroyImmediate(overlay.gameObject);
            var host = new GameObject("PrefabHost", typeof(RectTransform)); host.AddComponent<Canvas>();
            Save(LevelCompleteScreen.Build(theme, host.transform).gameObject, "LevelCompleteScreen"); Save(LevelFailedScreen.Build(theme, host.transform).gameObject, "LevelFailedScreen");
            UnityEngine.Object.DestroyImmediate(host); AssetDatabase.SaveAssets();
        }

        static void Save(GameObject go, string name) => PrefabUtility.SaveAsPrefabAsset(go, $"Assets/_Project/Prefabs/UI/{name}.prefab");

        static void Shots()
        {
            foreach (var (w, h, name) in new[] { (1920, 1080, "16x9"), (2400, 1080, "20x9") })
            {
                foreach (var (mode, screen) in new[] { (28, "pause"), (22, "complete"), (25, "failed") })
                {
                    Shot(mode, $"p75_{screen}_{name}", w, h, true);                    // the square ad is on the screen
                    Shot(mode, $"p75_{screen}_ad_not_ready_{name}", w, h, false);      // no ad yet: no frame, the reward button waits
                }
            }
            Shot(29, "p75_pause_free_roam_16x9", 1920, 1080, true); Shot(30, "p75_pause_confirm_16x9", 1920, 1080, false); Shot(31, "p75_pause_sound_off_16x9", 1920, 1080, true);
            Shot(23, "p75_complete_one_star_16x9", 1920, 1080, true); Shot(24, "p75_complete_doubled_16x9", 1920, 1080, true); Shot(26, "p75_failed_angry_16x9", 1920, 1080, true); Shot(27, "p75_failed_continue_used_16x9", 1920, 1080, true);
            Shot(22, "p75_anim_complete_1.2s", 1920, 1080, true, 1.2f); Shot(22, "p75_anim_complete_2.4s", 1920, 1080, true, 2.4f); Shot(25, "p75_anim_failed_1.0s", 1920, 1080, true, 1f); Shot(28, "p75_anim_pause_0.5s", 1920, 1080, true, 0.5f);
        }

        /// <summary>`time`: seconds after the screen appeared. `ad`: the square ad is there; without it the reward buttons also look as they do while no video is loaded.</summary>
        static void Shot(int mode, string file, int w, int h, bool ad, float time = 3.4f)
        {
            UiStills.BeforeShot = canvas =>
            {
                foreach (var complete in canvas.GetComponentsInChildren<LevelCompleteScreen>()) { if (time < 3f) { complete.Bind(complete.Result, null, null, new EditorFakeRewardedAdService(), false); complete.Advance(time); } if (!ad) complete.doubleButton.Interactable = false; }
                foreach (var failed in canvas.GetComponentsInChildren<LevelFailedScreen>()) { if (!ad) failed.continueButton.Interactable = false; if (time < 3f) { failed.Bind(failed.Result, failed.Reason, null, null, new EditorFakeRewardedAdService(), false); failed.Advance(time); } }
                foreach (var fx in canvas.GetComponentsInChildren<SlantFx>()) fx.Show(time);
                foreach (var slot in canvas.GetComponentsInChildren<AdSlot>()) slot.ShowPlate(ad);
                Canvas.ForceUpdateCanvases();
            };
            try { UiStills.Render(mode, $"Logs/{file}.png", w, h); } finally { UiStills.BeforeShot = null; }
        }
    }
}

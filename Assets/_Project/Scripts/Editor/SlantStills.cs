using System;
using System.IO;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_73: builds the slanted style with its three screens and takes the pictures Logs/p73_*.png. Batch, with graphics: -executeMethod RealDrive.EditorTools.SlantStills.Batch (.Screens leaves the painted art alone, .Pictures only takes the pictures).</summary>
    public static class SlantStills
    {
        static readonly (int w, int h, string name)[] Sizes = { (1920, 1080, "16x9"), (2400, 1080, "20x9") };

        public static void Batch() => Run(() => { SlantArtBuilder.BuildArt(); SlantArtBuilder.BuildScreens(); Shots(); });
        public static void Screens() => Run(() => { SlantArtBuilder.BuildScreens(); Shots(); });
        public static void Pictures() => Run(Shots);

        static void Run(Action what)
        {
            int code = 0; try { what(); File.WriteAllText("Logs/p73_build.txt", "OK"); } catch (Exception e) { Debug.LogException(e); File.WriteAllText("Logs/p73_build.txt", e.ToString()); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static void Shots()
        {
            foreach (var (w, h, name) in Sizes)
            {
                Shot(7, $"p73_main_menu_{name}", w, h, 5.6f); Shot(17, $"p73_select_mode_{name}", w, h, 5.6f); Shot(19, $"p73_level_selection_{name}", w, h, 5.6f);
            }
            Shot(18, "p73_select_mode_unlocked_16x9", 1920, 1080, 5.6f); Shot(21, "p73_level_selection_page2_16x9", 1920, 1080, 5.6f);
            Shot(7, "p73_anim_main_menu_0.7s", 1920, 1080, 0.7f); Shot(17, "p73_anim_select_mode_0.5s", 1920, 1080, 0.5f); Shot(19, "p73_anim_level_selection_1.0s", 1920, 1080, 1.0f);
        }

        static void Shot(int mode, string file, int w, int h, float time)
        {
            UiStills.BeforeShot = canvas => { foreach (var fx in canvas.GetComponentsInChildren<SlantFx>()) fx.Show(time); Canvas.ForceUpdateCanvases(); };
            try { UiStills.Render(mode, $"Logs/{file}.png", w, h); } finally { UiStills.BeforeShot = null; }
        }
    }
}

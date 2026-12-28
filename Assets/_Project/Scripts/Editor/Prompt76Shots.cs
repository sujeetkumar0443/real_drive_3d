using System;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.UI;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_76: the pictures Logs/p76_*.png of the first-start screens and the pop-ups, at 16:9 and 20:9.</summary>
    public static class Prompt76Shots
    {
        public static void All()
        {
            var theme = UITheme.Load();
            foreach (var (w, h, size) in new[] { (1920, 1080, "16x9"), (2400, 1080, "20x9") })
            {
                Shot($"p76_splash_{size}", w, h, c => SplashView.Build(theme, c).Evaluate(1.8f));
                Shot($"p76_loading_{size}", w, h, c => LoadingScreen.Build(theme, c).Preview(0.84f, 4f));
                Shot($"p76_privacy_{size}", w, h, c => PrivacyScreen.Build(theme, c));
                Shot($"p76_country_{size}", w, h, c => Country(theme, c, "CA"));
                Shot($"p76_new_driver_{size}", w, h, c => Driver(theme, c, "DAVID", false));
                Shot($"p76_gender_{size}", w, h, c => GenderShot(theme, c, true));
                Shot($"p76_popup_quit_{size}", w, h, c => Quit(theme, c));
                Shot($"p76_popup_restart_{size}", w, h, c => Popup(theme, c, "RESTART", PauseFlow.RestartQuestion));
                Shot($"p76_popup_message_{size}", w, h, c => PrivacyScreen.Build(theme, c).toast.Show(SettingsFlow.PageNotOpened));
            }
            Shot("p76_country_none_no_ad_16x9", 1920, 1080, c => Country(theme, c, ""), false);
            Shot("p76_gender_none_no_ad_16x9", 1920, 1080, c => GenderShot(theme, c, false), false);
            Shot("p76_new_driver_edit_16x9", 1920, 1080, c => Driver(theme, c, "DAVID", true));
            Shot("p76_popup_delete_16x9", 1920, 1080, c => Popup(theme, c, "DELETE THIS DRIVER?", "PROGRESS WILL BE LOST."));
            Shot("p76_anim_splash_0.4s_16x9", 1920, 1080, c => SplashView.Build(theme, c).Evaluate(0.4f), true, -1f);
            Shot("p76_anim_country_0.35s_16x9", 1920, 1080, c => Country(theme, c, "CA"), true, 0.35f);
        }

        static void Country(UITheme theme, Transform parent, string code)
        {
            var save = new MemorySave(); var s = CountryScreen.Build(theme, parent); s.Bind(new CountryService(save), new ProfileService(save), null); if (code.Length > 0) s.Select(code);
        }

        static void Driver(UITheme theme, Transform parent, string name, bool edit)
        {
            var d = CreateProfileDialog.Build(theme, parent);
            if (edit) { var profiles = new ProfileService(new MemorySave()); var e = profiles.Create(name, 2, out _); profiles.SetCountry(e.id, "CA"); profiles.SetGender(e.id, Gender.Male); d.OpenEdit(profiles.Get(e.id), (n, c) => { }, x => { }); }
            else { d.Open((n, c) => { }, 2); d.SetName(name); }
        }

        static void GenderShot(UITheme theme, Transform parent, bool chosen)
        {
            var save = new MemorySave(); var profiles = new ProfileService(save); profiles.Create("DAVID", 2, out _); profiles.Select(1);
            var s = GenderScreen.Build(theme, parent); GenderFlow.OpenedFromCreate = true; s.Bind(profiles, null);
            if (chosen) s.Select(Gender.Female); GenderFlow.OpenedFromCreate = false;
        }

        static void Quit(UITheme theme, Transform parent)
        {
            var save = new MemorySave(); var menu = MainMenuScreen.Build(theme, parent); menu.Bind(new ProfileService(save), save, null); menu.OnBack();
        }

        static void Popup(UITheme theme, Transform parent, string title, string text)
        {
            var bg = SlantKit.Background(theme, parent, BackgroundId.SharedRoad, BackgroundLibrary.Get(BackgroundId.SharedRoad), false); bg.Apply();
            KitFactory.CreatePopup(theme, parent).Show(title, text, null);
        }

        /// <summary>`time`: seconds after the screen appeared (negative = leave the screen's own state). `ad`: the square ad is there.</summary>
        static void Shot(string file, int w, int h, Action<Transform> build, bool ad = true, float time = 3.4f)
        {
            UIShimmer.ResetForTests();
            UiStills.BeforeShot = canvas =>
            {
                for (int i = canvas.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(canvas.GetChild(i).gameObject);
                build(canvas); Canvas.ForceUpdateCanvases();
                foreach (var fit in canvas.GetComponentsInChildren<DesignFit>()) fit.Apply();
                foreach (var bg in canvas.GetComponentsInChildren<UIBackground>()) bg.Apply();
                if (time >= 0f) foreach (var fx in canvas.GetComponentsInChildren<SlantFx>()) fx.Show(time);
                foreach (var a in canvas.GetComponentsInChildren<SlantAppear>()) a.Show(1f);
                foreach (var slot in canvas.GetComponentsInChildren<AdSlot>()) slot.ShowPlate(ad);
                Canvas.ForceUpdateCanvases();
            };
            try { UiStills.Render(7600, $"Logs/{file}.png", w, h); } finally { UiStills.BeforeShot = null; }
        }
    }
}

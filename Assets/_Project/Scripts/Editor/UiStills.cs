using System;
using System.IO;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Results;
using RealDrive.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using LevelResult = RealDrive.Results.LevelResult;
using FailReason = RealDrive.Results.FailReason;   // the mission job has its own FailReason in RealDrive.Levels

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Dev tools for the new UI. (1) Renders one still of the kit preview and one of the splash screen without play mode (flag Logs/rd_ui_still.flag, content "kit", "splash" or both) into Logs/ui_kit_preview.png / Logs/ui_splash.png.
    ///
    /// </summary>
    /// <summary>In-memory save for the editor stills.</summary>
    sealed class MemorySave : ISaveService
    {
        readonly System.Collections.Generic.Dictionary<string, string> _d = new System.Collections.Generic.Dictionary<string, string>();
        public bool Save<T>(string key, T data) where T : class { _d[key] = JsonUtility.ToJson(data); return true; }
        public bool TryLoad<T>(string key, out T data) where T : class { data = null; if (!_d.TryGetValue(key, out var j)) return false; data = JsonUtility.FromJson<T>(j); return data != null; }
        public bool Exists(string key) => _d.ContainsKey(key);
        public bool Delete(string key) => _d.Remove(key);
    }

    [InitializeOnLoad]
    public static class UiStills
    {
        static double _next;
        static UiStills() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            const string flag = "Logs/rd_ui_still.flag";
            if (!File.Exists(flag)) return;
            string what = File.ReadAllText(flag); File.Delete(flag);
            try
            {
                // "wide" in the flag also renders each still at 2400x1080 (18:9 phone) as *_wide.png
                foreach (var (w, h, suffix) in what.Contains("wide") ? new[] { (1920, 1080, ""), (2400, 1080, "_wide") } : new[] { (1920, 1080, "") })
                {
                    if (what.Contains("kit")) Render(0, $"Logs/ui_kit_preview{suffix}.png", w, h);
                    if (what.Contains("splash")) Render(1, $"Logs/ui_splash{suffix}.png", w, h);
                    if (what.Contains("loading")) Render(2, $"Logs/ui_loading{suffix}.png", w, h);
                    if (what.Contains("profile_filled")) Render(3, $"Logs/ui_profile_filled{suffix}.png", w, h);
                    if (what.Contains("gender_none")) Render(5, $"Logs/ui_gender_none{suffix}.png", w, h);
                    if (what.Contains("gender_selected")) Render(6, $"Logs/ui_gender_selected{suffix}.png", w, h);
                    if (what.Contains("mainmenu_shimmer")) Render(8, $"Logs/ui_mainmenu_shimmer{suffix}.png", w, h);
                    else if (what.Contains("mainmenu")) Render(7, $"Logs/ui_mainmenu{suffix}.png", w, h);
                    if (what.Contains("country_top")) Render(10, $"Logs/ui_country_top{suffix}.png", w, h);
                    else if (what.Contains("country_none")) Render(11, $"Logs/ui_country_none{suffix}.png", w, h);
                    else if (what.Contains("country")) Render(9, $"Logs/ui_country{suffix}.png", w, h);
                    if (what.Contains("daily")) { Render(12, $"Logs/ui_daily_day3{suffix}.png", w, h); }
                    if (what.Contains("profile_create")) Render(4, $"Logs/ui_profile_create{suffix}.png", w, h);
                }
            }
            catch (Exception e) { Debug.LogError("[RealDrive] UI still failed: " + e); File.WriteAllText("Logs/ui_still_error.txt", e.ToString()); }
        }

        /// <summary>Batch mode: -executeMethod RealDrive.EditorTools.UiStills.RenderMainMenu. Writes Logs/ui_mainmenu(.png|_wide.png) and Logs/ui_mainmenu_shimmer(.png|_wide.png).</summary>
        public static void RenderMainMenu()
        {
            Directory.CreateDirectory("Logs");
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide") })
            {
                Render(7, $"Logs/ui_mainmenu{suffix}.png", w, h);
                Render(8, $"Logs/ui_mainmenu_shimmer{suffix}.png", w, h);
            }
        }

        /// <summary>Batch mode: -executeMethod RealDrive.EditorTools.UiStills.RenderPhase23. Country screen (device region IN scrolled to INDIA, BRAZIL at the top like the picture, nothing selected) and the Gender screen with its ad slot, each at 1920x1080 and 2400x1080.</summary>
        public static void RenderPhase23()
        {
            Directory.CreateDirectory("Logs");
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide") })
            {
                Render(9, $"Logs/ui_country{suffix}.png", w, h);
                Render(10, $"Logs/ui_country_top{suffix}.png", w, h);
                Render(11, $"Logs/ui_country_none{suffix}.png", w, h);
                Render(5, $"Logs/ui_gender_none{suffix}.png", w, h);
                Render(6, $"Logs/ui_gender_selected{suffix}.png", w, h);
            }
        }

        /// <summary>Batch mode: -executeMethod RealDrive.EditorTools.UiStills.RenderPhase24. Daily Reward (day 3 today, day 7 today, today already claimed) and the Your Reward popup (day 3, day 7), each at 1920x1080 and 2400x1080.</summary>
        public static void RenderPhase24()
        {
            Directory.CreateDirectory("Logs");
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide") })
            {
                Render(12, $"Logs/ui_daily_day3{suffix}.png", w, h);
                Render(13, $"Logs/ui_daily_day7{suffix}.png", w, h);
                Render(14, $"Logs/ui_daily_claimed{suffix}.png", w, h);
                Render(15, $"Logs/ui_reward_popup{suffix}.png", w, h);
                Render(16, $"Logs/ui_reward_popup_day7{suffix}.png", w, h);
            }
        }

        /// <summary>Batch mode: -executeMethod RealDrive.EditorTools.UiStills.RenderPhase25. Mode Selection at level 4 (Challenges locked, ui_mode) and at level 10 (unlocked, ui_mode_unlocked), each at 1920x1080 and 2400x1080.</summary>
        public static void RenderPhase25()
        {
            Directory.CreateDirectory("Logs");
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide") })
            {
                Render(17, $"Logs/ui_mode{suffix}.png", w, h);
                Render(18, $"Logs/ui_mode_unlocked{suffix}.png", w, h);
            }
        }

        /// <summary>Batch mode: -executeMethod RealDrive.EditorTools.UiStills.RenderPhase26. Level Selection: level 9 current with mixed stars (ui_level_mixed), a new profile (ui_level_new), page 2 with level 14 current (ui_level_page2), each at 1920x1080 and 2400x1080.</summary>
        public static void RenderPhase26()
        {
            Directory.CreateDirectory("Logs");
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide") })
            {
                Render(19, $"Logs/ui_level_mixed{suffix}.png", w, h);
                Render(20, $"Logs/ui_level_new{suffix}.png", w, h);
                Render(21, $"Logs/ui_level_page2{suffix}.png", w, h);
            }
        }
        /// <summary>PROMPT_50 stills into Logs/p50_*.png at 1920x1080 (16:9) and 2400x1080 (20:9): Level Selection new / mixed / locked level tapped / PLAY disabled, Mode Selection locked / unlocked.</summary>
        public static void RenderPhase50()
        {
            Directory.CreateDirectory("Logs");
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide") })
            {
                Render(20, $"Logs/p50_level_new{suffix}.png", w, h);
                Render(50, $"Logs/p50_level_mixed{suffix}.png", w, h);
                Render(51, $"Logs/p50_level_locked_tap{suffix}.png", w, h);
                Render(52, $"Logs/p50_level_play_disabled{suffix}.png", w, h);
                Render(17, $"Logs/p50_mode_locked{suffix}.png", w, h);
                Render(18, $"Logs/p50_mode_unlocked{suffix}.png", w, h);
            }
        }

        /// <summary>Batch mode: -executeMethod RealDrive.EditorTools.UiStills.RenderPhase27. Level Complete with 3 stars (ui_complete_3), with 1 star (ui_complete_1) and after DOUBLE REWARD (ui_complete_doubled), plus Mode Selection (ui_mode) and Level Selection (ui_level_mixed, ui_level_new, ui_level_page2) with the new banner spacing, each at 1920x1080 and 2400x1080.</summary>
        public static void RenderPhase27()
        {
            Directory.CreateDirectory("Logs");
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide") })
            {
                Render(22, $"Logs/ui_complete_3{suffix}.png", w, h);
                Render(23, $"Logs/ui_complete_1{suffix}.png", w, h);
                Render(24, $"Logs/ui_complete_doubled{suffix}.png", w, h);
                Render(17, $"Logs/ui_mode{suffix}.png", w, h);
                Render(19, $"Logs/ui_level_mixed{suffix}.png", w, h);
                Render(20, $"Logs/ui_level_new{suffix}.png", w, h);
                Render(21, $"Logs/ui_level_page2{suffix}.png", w, h);
            }
        }

        /// <summary>Batch mode: -executeMethod RealDrive.EditorTools.UiStills.RenderPhase28. Level Failed: TimeUp (ui_failed_timeup), MoodZero (ui_failed_mood) and after the continue was used (ui_failed_used, button hidden), each at 1920x1080 and 2400x1080.</summary>
        public static void RenderPhase28()
        {
            Directory.CreateDirectory("Logs");
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide") })
            {
                Render(25, $"Logs/ui_failed_timeup{suffix}.png", w, h);
                Render(26, $"Logs/ui_failed_mood{suffix}.png", w, h);
                Render(27, $"Logs/ui_failed_used{suffix}.png", w, h);
            }
        }

        /// <summary>Batch mode: -executeMethod RealDrive.EditorTools.UiStills.RenderPhase29. Pause over a captured game frame (Logs/map_sunset_street.png): level 9 (ui_pause), Free Roam (ui_pause_free), the RESTART confirm (ui_pause_confirm) and sound + music off (ui_pause_off), each at 1920x1080 and 2400x1080.</summary>
        public static void RenderPhase29()
        {
            Directory.CreateDirectory("Logs");
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide") })
            {
                Render(28, $"Logs/ui_pause{suffix}.png", w, h);
                Render(29, $"Logs/ui_pause_free{suffix}.png", w, h);
                Render(30, $"Logs/ui_pause_confirm{suffix}.png", w, h);
                Render(31, $"Logs/ui_pause_off{suffix}.png", w, h);
            }
        }

        /// <summary>Phase 32: the gameplay HUD over a captured game frame, in a mission state (hud_mission) and in Free Roam (hud_freeroam), each at 1920x1080 and 2400x1080, into Documentation/Stills.</summary>
        public static void RenderPhase32()
        {
            Directory.CreateDirectory("Documentation/Stills");
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide") })
            {
                Render(36, $"Documentation/Stills/hud_mission{suffix}.png", w, h);
                Render(37, $"Documentation/Stills/hud_freeroam{suffix}.png", w, h);
            }
        }

        /// <summary>PROMPT_42: the gameplay HUD at a fake 0 / 90 / 180 / 300 mph into Logs/speedo42_*.png.</summary>
        public static void RenderSpeedo42()
        {
            Directory.CreateDirectory("Logs");
            foreach (int mph in new[] { 0, 90, 180, 300 }) Render(1000 + mph, $"Logs/speedo42_{mph}.png", 1920, 1080);
        }

        /// <summary>PROMPT_43: settings (menu / over the game), mood bar at 100 / 60 / 25 / 0, speedometer at 0 / 90 / 180 / 300 and the reward screen before / after OK, into Logs/*43*.png.</summary>
        public static void RenderStills43()
        {
            Directory.CreateDirectory("Logs");
            Render(32, "Logs/settings43_main.png", 1920, 1080);
            Render(35, "Logs/settings43_game.png", 1920, 1080);
            foreach (int mood in new[] { 100, 60, 25, 0 }) Render(2000 + mood, $"Logs/mood43_{mood}.png", 1920, 1080);
            foreach (int mph in new[] { 0, 90, 180, 300 }) Render(1000 + mph, $"Logs/speedo43_{mph}.png", 1920, 1080);
            Render(40, "Logs/reward43_before_ok.png", 1920, 1080);
            Render(41, "Logs/reward43_ok.png", 1920, 1080);
        }

        /// <summary>PROMPT_45: the Credits panel over Settings, into Logs/credits45*.png.</summary>
        public static void RenderCredits45()
        {
            Directory.CreateDirectory("Logs");
            Render(42, "Logs/credits45.png", 1920, 1080);
            Render(42, "Logs/credits45_2400.png", 2400, 1080);
            Render(32, "Logs/settings45.png", 1920, 1080);
            Render(43, "Logs/credits45_scrolled.png", 1920, 1080);
        }

        /// <summary>PROMPT_46: the Credits panel at the top and scrolled to the end.</summary>
        public static void RenderCredits46()
        {
            Directory.CreateDirectory("Logs");
            Render(42, "Logs/credits46_top.png", 1920, 1080);
            Render(43, "Logs/credits46_bottom.png", 1920, 1080);
        }

        /// <summary>PROMPT_44: the Settings screen (two control buttons) and Level Selection page 2 with levels 13-20.</summary>
        public static void RenderStills44()
        {
            Directory.CreateDirectory("Logs");
            Render(32, "Logs/settings44.png", 1920, 1080);
            Render(21, "Logs/levels44_select.png", 1920, 1080);
        }

        /// <summary>The saved Daily Reward prefab (as the scene loads it) after CLAIM; mode 41 also presses OK.</summary>
        static DailyRewardScreen BuildReward43(Transform parent, bool pressOk)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/DailyRewardScreen.prefab");
            var screen = UnityEngine.Object.Instantiate(prefab, parent, false).GetComponent<DailyRewardScreen>();
            var save = new MemorySave();
            DailyFlow.OpenedFromMenu = true;   // OK stays on this screen
            screen.Bind(new DailyRewardService(save, 1, null, new ProgressStore(save, ProfileService.ProgressKey(1)).AddCoins), null);
            screen.Claim(); screen.popup.Finish();
            if (pressOk) screen.popup.okButton.Click();
            DailyFlow.ResetToDefault();
            return screen;
        }

        static GameplayHud BuildHud(UITheme theme, Transform parent, int mode, int W, int H)
        {
            AddGameFrame(parent, W, H);
            var hud = GameplayHudFactory.Build(theme, parent, false);
            hud.SetCoins(1250); hud.SetSpeed(58f / HudMath.MphPerMetrePerSecond, 3); hud.SetEngine(0.5f); hud.SnapSpeed();
            if (mode == 36 || mode >= 2000)
            {
                hud.SetMissionMode(true); hud.SetObjective("Pick up the passenger"); hud.SetTimer(80f); hud.SetMood(82f, true);
                var car = new GameObject("StillCar"); hud.SetCar(car.transform);
                hud.SetTarget(true, new Vector3(0f, 0f, 450f), 450f, true, new Vector3(0f, 0f, 30f));
            }
            else hud.SetMissionMode(false);
            if (mode >= 2000) hud.SetMood(mode - 2000, true);
            else if (mode >= 1000) { hud.SetSpeed((mode - 1000) / HudMath.MphPerMetrePerSecond, 3); hud.SetEngine(0.7f); hud.SnapSpeed(); }
            return hud;
        }

        const string PauseBackdrop = "Logs/map_sunset_street.png";   // a real captured frame of World_Test (MapPlayCheck)

        /// <summary>Phase 30: Settings in menu mode (defaults / the demo's values / MUSIC off + High + Wheel) and in the overlay mode over a captured game frame.</summary>
        public static void RenderPhase30()
        {
            Directory.CreateDirectory("Logs");
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide") })
            {
                Render(32, $"Logs/ui_settings{suffix}.png", w, h);
                Render(33, $"Logs/ui_settings_demo{suffix}.png", w, h);
                Render(34, $"Logs/ui_settings_changed{suffix}.png", w, h);
                Render(35, $"Logs/ui_settings_overlay{suffix}.png", w, h);
            }
        }

        static SettingsScreen BuildSettings(UITheme theme, Transform parent, int mode, int W, int H)
        {
            if (mode == 35) AddGameFrame(parent, W, H);
            var save = new MemorySave(); var settings = new GameSettingsService(save, false);
            if (mode == 33) { settings.SetVibrationOn(false); settings.SetSteeringSensitivity01(0.62f); }   // the demo picture: vibration off, slider 62
            if (mode == 34) { settings.SetMusicOn(false); settings.SetQuality(QualityPreset.High); settings.SetControlScheme(ControlScheme.Wheel); }
            var s = SettingsScreen.Build(theme, parent);
            s.Bind(settings, null, mode == 35 ? SettingsMode.Overlay : SettingsMode.Menu);
if (mode == 42 || mode == 43) s.credits.Open();
            if (mode == 43) { Canvas.ForceUpdateCanvases(); s.credits.scroll.verticalNormalizedPosition = 0f; s.credits.scroll.verticalScrollbar.SetValueWithoutNotify(0f); }
            return s;
        }

        /// <summary>PROMPT_54 stills into Logs/p54_*.png at 16:9 and 20:9: the pop-up opened by itself on a new profile, the menu after a claim (countdown), after closing without a claim (READY!), and the menu alone.</summary>
        public static void RenderPhase54()
        {
            Directory.CreateDirectory("Logs");
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide") })
            {
                Render(5400, $"Logs/p54_auto_open{suffix}.png", w, h); Render(5401, $"Logs/p54_after_claim{suffix}.png", w, h); Render(5402, $"Logs/p54_ready{suffix}.png", w, h); Render(5403, $"Logs/p54_popup_claimed{suffix}.png", w, h); Render(7, $"Logs/p54_mainmenu_nospin{suffix}.png", w, h);
            }
        }

        /// <summary>PROMPT_60 stills into Logs/p60_*.png, from the saved prefab: the approved state (12,450 coins, day 3), after WATCH without an ad, the reward after CLAIM, everything used up; and the Main Menu.</summary>
        public static void RenderPhase60()
        {
            Directory.CreateDirectory("Logs");
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide"), (1440, 1080, "_4x3") })
            {
                Render(6000, $"Logs/p60_getcoins{suffix}.png", w, h); Render(6001, $"Logs/p60_no_ad{suffix}.png", w, h); Render(6002, $"Logs/p60_claim{suffix}.png", w, h); Render(6003, $"Logs/p60_used_up{suffix}.png", w, h); Render(5401, $"Logs/p60_mainmenu{suffix}.png", w, h);
            }
        }

        /// <summary>PROMPT_62 Part B stills into Logs/p62_complete_*.png: Level Complete of level 1 the first time, the same run again, a better run after a weak one, and the replay after DOUBLE REWARD.</summary>
        public static void RenderPhase62()
        {
            Directory.CreateDirectory("Logs");
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide"), (1440, 1080, "_4x3") })
            {
                Render(6210, $"Logs/p62_complete_first{suffix}.png", w, h); Render(6211, $"Logs/p62_complete_replay{suffix}.png", w, h); Render(6212, $"Logs/p62_complete_better{suffix}.png", w, h); Render(6213, $"Logs/p62_complete_doubled{suffix}.png", w, h);
            }
        }

        static LevelCompleteScreen BuildReplay62(UITheme theme, Transform parent, int mode)
        {
            var store = new ProgressStore(new MemorySave()); var def = LevelCatalog.Load().Find(LevelInfoCatalog.IdFor(1)); var ads = new EditorFakeRewardedAdService();
            void Play(int stars, float mood, float time) => LevelResultSession.Set(new LevelResult { levelNumber = 1, passengersDelivered = 1, passengersTotal = 1, moodPercent = mood, timeSeconds = time, stars = stars, coinsEarned = StarRules.Coins(def, stars, mood) });
            if (mode != 6210) { if (mode == 6212) Play(1, 40f, 85f); else Play(3, 100f, 50f); LevelResultFlow.Commit(store); }
            Play(3, 100f, 48f); UIShimmer.ResetForTests();
            var s = LevelCompleteScreen.Build(theme, parent); s.Bind(LevelResultSession.Result, store, null, ads, true); s.FinishAnimations();
            if (mode == 6213) { s.RequestDouble(); ads.Tick(1.1f); s.FinishAnimations(); }
            LevelResultSession.Clear(); return s;
        }

        static GetCoinsScreen BuildCoins60(Transform parent, int mode)
        {
            var today = new DateTime(2026, 12, 26, 18, 47, 27); var now = today.AddDays(-2); DailyRewardService.Clock = () => now;
            var save = new MemorySave(); var profiles = new ProfileService(save); profiles.Create("ALEX", 2, out _); profiles.Select(1); save.Save(ProfileService.ProgressKey(1), new ProgressData { coins = 12450 });
            new DailyRewardService(save, 1).Claim(); now = today.AddDays(-1); new DailyRewardService(save, 1).Claim(); now = today;   // two days claimed: today is day 3
            if (mode == 6003) { var ads = new CoinAdRewards(save, 1); for (int i = 0; i < CoinAdRewards.AdsPerDay; i++) ads.Grant(); }
            var s = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/GetCoinsScreen.prefab"), parent, false).GetComponent<GetCoinsScreen>(); s.Bind(profiles, save, null, null);
            if (mode == 6001) s.watchButton.Click(); if (mode >= 6002) { s.claimButton.Click(); s.popup.Finish(); } if (mode == 6003) s.popup.Close(); return s;
        }

        static MainMenuScreen BuildMenu54(Transform parent, int mode, out DailyRewardScreen popup)
        {
            DailyRewardService.Clock = () => new DateTime(2026, 12, 26, 18, 47, 27); var save = new MemorySave(); var profiles = new ProfileService(save); profiles.Create("ALEX", 2, out _); profiles.Select(1); profiles.SetLook(1, Gender.Male, 2);
            var menu = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/MainMenuScreen.prefab"), parent, false).GetComponent<MainMenuScreen>();
            menu.Bind(profiles, save, null); menu.OnShown(); menu.StepDaily(0.5f); popup = menu.DailyPopup; if (mode == 5400) return menu;
            if (mode != 5402) { popup.Claim(); popup.popup.Finish(); popup.popup.Close(); } else popup.GoBack();
            menu.StepDaily(0.5f); if (mode == 5403) menu.dailyButton.Click(); popup = menu.DailyPopup; return menu;
        }

        /// <summary>PROMPT_53 stills into Logs/p53_*.png at 16:9 and 20:9: Settings with each control scheme chosen; the HUD with ARROWS, TILT, WHEEL at rest and WHEEL turned 60 degrees.</summary>
        public static void RenderPhase53()
        {
            Directory.CreateDirectory("Logs");
            foreach (var (w, h, suffix) in new[] { (1920, 1080, ""), (2400, 1080, "_wide") })
            {
                Render(5310, $"Logs/p53_settings_arrows{suffix}.png", w, h);
                Render(5311, $"Logs/p53_settings_tilt{suffix}.png", w, h);
                Render(5312, $"Logs/p53_settings_wheel{suffix}.png", w, h);
                Render(5300, $"Logs/p53_hud_arrows{suffix}.png", w, h);
                Render(5301, $"Logs/p53_hud_tilt{suffix}.png", w, h);
                Render(5302, $"Logs/p53_hud_wheel{suffix}.png", w, h);
                Render(5303, $"Logs/p53_hud_wheel_turned{suffix}.png", w, h);
            }
        }

        static GameplayHud BuildControls53(UITheme theme, Transform parent, int mode, int W, int H)
        {
            var hud = BuildHud(theme, parent, 36, W, H);
            hud.SetControlScheme(mode == 5300 ? ControlScheme.Buttons : mode == 5301 ? ControlScheme.Tilt : ControlScheme.Wheel);
            if (mode == 5301) hud.SetTiltIndicator(0.45f);
            if (mode == 5303)
            {
                hud.wheelPad.PointerDown(1, new Vector2(0f, 110f));
                hud.wheelPad.PointerMove(1, new Vector2(Mathf.Sin(60f * Mathf.Deg2Rad), Mathf.Cos(60f * Mathf.Deg2Rad)) * 110f);
                hud.wheelPad.Step(1f);   // full highlight
            }
            return hud;
        }

        static void AddGameFrame(Transform parent, int W, int H)
        {
            if (!File.Exists(PauseBackdrop)) return;
            var frame = new Texture2D(2, 2, TextureFormat.RGB24, false); frame.LoadImage(File.ReadAllBytes(PauseBackdrop));
            var raw = UiFactory.CreateRect("GameFrame", parent); UiFactory.Stretch(raw); var ri = raw.gameObject.AddComponent<RawImage>(); ri.texture = frame; ri.raycastTarget = false;
            float screen = (float)W / H, src = (float)frame.width / frame.height;   // fill the screen, crop the rest (like a camera view of the same height)
            ri.uvRect = src > screen ? new Rect((1f - screen / src) * 0.5f, 0f, screen / src, 1f) : new Rect(0f, (1f - src / screen) * 0.5f, 1f, src / screen);
        }

        static PauseOverlay BuildPause(UITheme theme, Transform parent, int mode, int W, int H)
        {
            AddGameFrame(parent, W, H);
            var save = new MemorySave(); var settings = new GameSettingsService(save, false);
            if (mode == 31) { settings.SetSoundOn(false); settings.SetMusicOn(false); }
            PauseFlow.Reset(); PauseFlow.Configure(settings, null, null);
            LevelSession.CurrentLevel = mode == 29 ? 0 : 9;
            var o = PauseOverlay.Build(theme, parent, false);
            PauseFlow.Open();
            if (mode == 30) o.AskRestart();
            return o;
        }

        static LevelResult CompleteResult(bool oneStar)
        {
            var r = oneStar
                ? new LevelResult { levelNumber = 10, passengersDelivered = 3, passengersTotal = 3, timeSeconds = 250f, moodPercent = 40f }
                : new LevelResult { levelNumber = 10, passengersDelivered = 3, passengersTotal = 3, timeSeconds = 161f, moodPercent = 92f };   // 2:41, 92%: the numbers of the demo picture
            r.stars = StarRating.For(r); r.coinsEarned = r.stars * LevelResultFlow.SampleCoinsPerStar;
            return r;
        }
        static DailyRewardScreen BuildDaily(UITheme theme, Transform parent, int day, bool claimToday)
        {
            var save = new MemorySave(); var profiles = new ProfileService(save); NameError err; profiles.Create("ALEX", 2, out err); profiles.Select(1);
            var progress = new ProgressStore(save, ProfileService.ProgressKey(1));
            var start = new DateTime(2026, 12, 21); var clock = start;
            var svc = new DailyRewardService(save, 1, () => clock, progress.AddCoins);
            for (int d = 1; d < day; d++) { clock = start.AddDays(d - day); svc.Claim(); }   // consecutive claims ending yesterday
            clock = start;
            DailyFlow.OpenedFromMenu = true;
            var screen = DailyRewardScreen.Build(theme, parent);
            progress.AddCoins(12450); screen.Bind(svc, null, () => progress.Coins);
            if (claimToday) { screen.Claim(); screen.popup.Finish(); }
            return screen;
        }

        /// <summary>PROMPT_65: a last change to the built screen (the canvas) before the picture is taken.</summary>
        internal static Action<Transform> BeforeShot;
        /// <summary>The screens as in an APK without ad IDs.</summary>
        public static bool NoAds;

        internal static void Render(int mode, string outPath, int W, int H)
        {
            var theme = UITheme.Load();
            if (theme == null) throw new Exception("UITheme missing: run Real Drive > UI > Build UI Kit first");
            var scene = EditorSceneManager.NewPreviewScene();
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32);
            try
            {
                var camGo = new GameObject("StillCam", typeof(Camera)); SceneManager.MoveGameObjectToScene(camGo, scene);
                var cam = camGo.GetComponent<Camera>(); cam.scene = scene; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
                cam.orthographic = true; cam.targetTexture = rt; cam.cullingMask = ~0; camGo.transform.position = new Vector3(0, 0, -10);

                var cv = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler)); SceneManager.MoveGameObjectToScene(cv, scene);
                var canvas = cv.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 5f;
                var scaler = cv.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;

                GameplayHud hudShown = null; CountryScreen countryShown = null; DailyRewardScreen dailyShown = null; ModeSelectionScreen modeShown = null; LevelSelectionScreen levelShown = null; LevelCompleteScreen completeShown = null; LevelFailedScreen failedShown = null; PauseOverlay pauseShown = null; SettingsScreen settingsShown = null;
                if (mode == PrivacyBuilder.Still || mode == PrivacyBuilder.Still + 1) { UIShimmer.ResetForTests(); var privacy = PrivacyScreen.Build(theme, cv.transform); if (mode > PrivacyBuilder.Still) privacy.toast.Show(SettingsFlow.PageNotOpened); }
                else if (mode >= 6200 && mode <= 6207) { SkipDemo62.Build(theme, cv.transform, mode); Canvas.ForceUpdateCanvases(); foreach (var bg in cv.GetComponentsInChildren<UIBackground>()) bg.Apply(); SkipDemo62.Measure(); }
                else if (mode >= 6210 && mode <= 6213) { completeShown = BuildReplay62(theme, cv.transform, mode); Canvas.ForceUpdateCanvases(); foreach (var bg in completeShown.GetComponentsInChildren<UIBackground>()) bg.Apply(); }
                else if (mode >= 6000 && mode <= 6003) { var coins60 = BuildCoins60(cv.transform, mode); Canvas.ForceUpdateCanvases(); coins60.fit.Apply(); coins60.Background.Apply(); }
                else if (mode >= 5400 && mode <= 5403) { var menu54 = BuildMenu54(cv.transform, mode, out dailyShown); Canvas.ForceUpdateCanvases(); foreach (var bg in menu54.GetComponentsInChildren<UIBackground>()) bg.Apply(); }
                else if (mode >= 9 && mode <= 11)
                {
                    var save = new MemorySave(); var country = new CountryService(save); var profiles = new ProfileService(save);
                    countryShown = CountryScreen.Build(theme, cv.transform); if (mode == 9) country.Set("IN");   // saved: selected and scrolled into view
                    countryShown.Bind(country, profiles, null);
                    if (mode == 10) countryShown.Select("BR");
                }
                else if (mode == 17 || mode == 18)
                {
                    int done = mode == 17 ? 3 : 9;   // level 4 (3 levels done) / level 10 (9 levels done)
                    var save = new MemorySave(); var data = new ProgressData { coins = 12450 };
                    for (int i = 1; i <= done; i++) data.levels.Add(new LevelRecord { id = "L" + i, stars = 3 });
                    save.Save(ProfileService.ProgressKey(1), data);
                    var profiles = new ProfileService(save); profiles.Select(1);
                    UIShimmer.ResetForTests();
                    modeShown = ModeSelectionScreen.Build(theme, cv.transform); modeShown.Bind(profiles, save, null);
                    foreach (var c in modeShown.cards) if (c.shimmer != null) c.shimmer.Register();
                }
                else if ((mode >= 19 && mode <= 21) || (mode >= 50 && mode <= 52))
                {
                    var save = new MemorySave(); save.Save(ProfileService.ProgressKey(1), new ProgressData { coins = 12450 });
                    var profiles = new ProfileService(save); NameError perr; profiles.Create("ALEX", 2, out perr); profiles.Select(1);
                    var store = new ProgressStore(save, ProfileService.ProgressKey(1)); var lp = new LevelProgressService(store);
                    int[] mixed = { 3, 3, 3, 2, 3, 3, 2, 3, 3, 2, 3, 2, 3 };   // levels 1.. (mode 19 uses the first 8, mode 21 the first 13)
                    int upTo = mode == 19 ? 8 : mode == 21 ? 13 : 0;
                    for (int i = 0; i < upTo; i++) lp.SetResult(i + 1, mixed[i]);
                    if (mode >= 50) { int[] oneToThree = { 3, 2, 1, 3, 1, 2 }; for (int i = 0; i < oneToThree.Length; i++) lp.SetResult(i + 1, oneToThree[i]); }
                    UIShimmer.ResetForTests();
                    levelShown = LevelSelectionScreen.Build(theme, cv.transform); levelShown.Bind(profiles, save, null);
                    if (levelShown.playButton.shimmer != null) levelShown.playButton.shimmer.Register();
                    if (mode == 50) levelShown.Select(3);   // a 1-star level in the BEST row
                    if (mode == 51) levelShown.BadgeFor(10).button.Click();   // a locked level cannot be selected: toast, selection unchanged
                    if (mode == 52) levelShown.playButton.Interactable = false;   // forced: the screen itself never selects a locked level
                }
                else if (mode >= 22 && mode <= 24)
                {
                    var save = new MemorySave(); save.Save(ProfileService.ProgressKey(1), new ProgressData { coins = 12450 });
                    var profiles = new ProfileService(save); NameError perr; profiles.Create("ALEX", 2, out perr); profiles.Select(1);
                    var store = new ProgressStore(save, ProfileService.ProgressKey(1));
                    var result = CompleteResult(mode == 23);
                    LevelResultSession.Clear(); LevelResultSession.Set(result);
                    UIShimmer.ResetForTests();
                    var ads = new EditorFakeRewardedAdService();
                    completeShown = LevelCompleteScreen.Build(theme, cv.transform); completeShown.Bind(result, store, null, NoAds ? (IRewardedAdService)new NoRewardedAdService() : ads, true);
                    completeShown.FinishAnimations();
                    if (mode == 24) { completeShown.RequestDouble(); ads.Tick(1.1f); completeShown.FinishAnimations(); }
                    LevelResultSession.Clear();
                }
                else if (mode >= 5300 && mode <= 5303)
                {
                    hudShown = BuildControls53(theme, cv.transform, mode, W, H);
                }
                else if (mode >= 5310 && mode <= 5312)
                {
                    var settings = new GameSettingsService(new MemorySave(), false); settings.SetControlScheme((ControlScheme)(mode - 5310));
                    settingsShown = SettingsScreen.Build(theme, cv.transform); settingsShown.Bind(settings, null, SettingsMode.Menu);
                }
                else if (mode == 36 || mode == 37 || mode >= 1000)
                {
                    hudShown = BuildHud(theme, cv.transform, mode, W, H);
                }
                else if (mode == 40 || mode == 41)
                {
                    dailyShown = BuildReward43(cv.transform, mode == 41);
                }
                else if ((mode >= 32 && mode <= 35) || mode == 42 || mode == 43)
                {
                    settingsShown = BuildSettings(theme, cv.transform, mode, W, H);
                }
                else if (mode >= 28 && mode <= 31)
                {
                    pauseShown = BuildPause(theme, cv.transform, mode, W, H);
                }
                else if (mode >= 25 && mode <= 27)
                {
                    var save = new MemorySave(); save.Save(ProfileService.ProgressKey(1), new ProgressData { coins = 12450 });
                    var profiles = new ProfileService(save); NameError perr; profiles.Create("ALEX", 2, out perr); profiles.Select(1);
                    var store = new ProgressStore(save, ProfileService.ProgressKey(1));
                    var result = LevelResultFlow.SampleFailedResult(10); result.coinsEarned = 80;
                    var reason = mode == 26 ? FailReason.MoodZero : FailReason.TimeUp;
                    LevelResultSession.Clear(); LevelResultSession.SetFailed(result, reason);
                    UIShimmer.ResetForTests();
                    var ads = new EditorFakeRewardedAdService();
                    if (mode == 27) LevelResultSession.UseContinue();
                    failedShown = LevelFailedScreen.Build(theme, cv.transform); failedShown.Bind(result, reason, store, null, NoAds ? (IRewardedAdService)new NoRewardedAdService() : ads, true);
                    failedShown.FinishAnimations();
                    LevelResultSession.Clear();
                }
                else if (mode >= 12 && mode <= 16)
                {
                    dailyShown = BuildDaily(theme, cv.transform, mode == 13 || mode == 16 ? 7 : 3, mode >= 14);
                    if (mode == 14) dailyShown.popup.Close();   // already claimed: popup dismissed, card claimed, CLAIM greyed
                }
                else if (mode == 5 || mode == 6)
                {
                    var save = new MemorySave(); var profiles = new ProfileService(save); NameError err;
                    profiles.Create("ALEX", 2, out err); profiles.Select(1);
                    var gs = GenderScreen.Build(theme, cv.transform);
                    GenderFlow.OpenedFromCreate = true; gs.Bind(profiles, null);
                    if (mode == 6) { gs.Select(Gender.Female); gs.CardFor(Gender.Female).ShowLook(2); }   // female, look 3 of 10
                    GenderFlow.OpenedFromCreate = false;   // after Select, which shows or hides BACK
                }
                else if (mode == 7 || mode == 8)
                {
                    var save = new MemorySave();
                    save.Save(ProfileService.ProgressKey(1), new ProgressData { coins = 12450, levels = { new LevelRecord { id = "L1", stars = 3 }, new LevelRecord { id = "L2", stars = 2 }, new LevelRecord { id = "L3", stars = 1 } } });
                    var profiles = new ProfileService(save); profiles.Select(1); profiles.SetGender(1, Gender.Female); profiles.SetLook(1, Gender.Female, 2);
                    UIShimmer.ResetForTests();
                    var mm = MainMenuScreen.Build(theme, cv.transform); mm.Bind(profiles, save, null);
                    foreach (var b in mm.ShimmerButtons) b.shimmer.Register();   // OnEnable does not run in edit mode
                    if (mode == 8) foreach (var b in mm.ShimmerButtons) b.shimmer.Tick(0.5f * MainMenuScreen.ShimmerSweep);   // PLAY mid-sweep (the others are staggered and resting)
                }
                else if (mode == 3 || mode == 4)
                {
                    var save = new MemorySave();
                    save.Save(ProfileService.ProgressKey(1), new ProgressData { coins = 12450, levels = { new LevelRecord { id = "L1", stars = 3 }, new LevelRecord { id = "L2", stars = 2 }, new LevelRecord { id = "L3", stars = 1 } } });
                    var profiles = new ProfileService(save);   // legacy progress -> profile 1 (also exercises the migration)
                    var ps = ProfileScreen.Build(theme, cv.transform);
                    ProfileFlow.OpenedFromMenu = true;
                    ps.Bind(profiles, save, null);
                    ProfileFlow.OpenedFromMenu = false;
                    if (mode == 4) { ps.createDialog.Open((n, c) => { }, 2); ps.createDialog.SetName("ALEX 7"); }
                }
                else if (mode == 2)
                {
                    var ls = LoadingScreen.Build(theme, cv.transform); ls.Preview(0.45f * 0.9f, 4.0f);   // 45% of the real progress, 4 s in
                }
                else if (mode == 1)
                {
                    var view = SplashView.Build(theme, cv.transform); view.Evaluate(1.5f);
                }
                else KitPreview.Build(theme, cv.transform);

                Canvas.ForceUpdateCanvases(); if (hudShown != null) hudShown.fit.Apply(); if (countryShown != null) countryShown.fit.Apply(); if (dailyShown != null) { dailyShown.fit.Apply(); foreach (var b in dailyShown.GetComponentsInChildren<UIBackground>()) b.Apply(); } if (modeShown != null) modeShown.fit.Apply(); if (levelShown != null) levelShown.fit.Apply(); if (completeShown != null) completeShown.fit.Apply(); if (failedShown != null) failedShown.fit.Apply(); if (pauseShown != null) pauseShown.fit.Apply(); if (settingsShown != null) settingsShown.fit.Apply(); foreach (var f in cv.GetComponentsInChildren<DesignFit>()) f.Apply(); BeforeShot?.Invoke(cv.transform); cam.Render(); Canvas.ForceUpdateCanvases(); cam.Render();
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(outPath, tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
                Debug.Log("[RealDrive] UI still saved: " + outPath);
            }
            finally { DailyRewardService.Clock = () => DateTime.Now; PauseFlow.Reset(); LevelSession.CurrentLevel = 0; Time.timeScale = 1f; RenderTexture.ReleaseTemporary(rt); EditorSceneManager.ClosePreviewScene(scene); }
        }
    }
}

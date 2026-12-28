#if UNITY_EDITOR && !RD_RELEASE
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Results;
using RealDrive.Traffic;
using RealDrive.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RealDrive.Gameplay
{
    public partial class MapDevRig
    {
        /// <summary>PROMPT_65: any level as the player started it, driven to the end.</summary>
        public IEnumerator PlayLevel65(PlayerCarSpawner spawner, int level, Action<string> put) => Level55(spawner, TrafficManager.Instance, level, put, true);
    }

    /// <summary>PROMPT_65 (RD_FLOW65=1): the whole game once with the test ads: first start, Get Coins, levels 1 to 4 with Pause, Free Roam. Report with the table of every full-screen ad: Logs/p65_flow.txt.</summary>
    public sealed partial class FlowRig59
    {
        /// <summary>"1" = everything; "hud" = only as far as Pause in level 2, with repeated measurements (report Logs/p65_hud.txt).</summary>
        static string Mode65 => Environment.GetEnvironmentVariable("RD_FLOW65") ?? "";
        static bool Ads65 => Mode65 != "";
        static bool Hud65Only => Mode65 == "hud";
        readonly List<string> _table = new List<string>(); int _loads; string _step = "";

        static MockAdProvider Mock => MockAdProvider.Current;

        /// <summary>PROMPT_71: the runs without the ad table: a full-screen test ad is closed after a second, like a player does with its X.</summary>
        IEnumerator CloseAds71() { while (true) { yield return new WaitForSecondsRealtime(1f); if (Mock != null && Mock.FullOpen) { Put("test ad closed"); Mock.PressClose(); } } }

        /// <summary>After a button: closes a full-screen ad when one opened, checks what stood still behind it, and that the wanted scene was loaded exactly once.</summary>
        IEnumerator Go65(string step, AdDecision? expected, Action press, string scene, float seconds = 60f)
        {
            _step = step; int rows = _table.Count, before = _loads; float scale = Time.timeScale; press(); yield return null; bool opened = Mock.FullOpen;
            if (expected.HasValue) { string row = _table.Count > rows ? _table[_table.Count - 1] : "no decision"; Check(_table.Count == rows + 1 && row.Contains("| " + expected.Value + " |"), $"{step}: expected {expected}, got {row}"); Check(opened == (expected == AdDecision.Show), $"{step}: ad open = {opened}"); }
            else Check(_table.Count == rows && !opened, step + ": no full-screen ad is even asked for");
            if (opened)
            {
                Check(Time.timeScale == 0f && AudioListener.pause && AudioListener.volume == 0f && Ads.InputBlocked, step + ": time and sound stand still, buttons are locked"); press(); yield return Still("ad_" + step.Replace(' ', '_')); Check(_loads == before, step + ": nothing loads behind the ad"); yield return new WaitForSecondsRealtime(0.5f); Mock.PressClose(); yield return null; yield return null;
            }
            yield return Scene(scene, seconds); Check(_loads == before + 1, $"{step}: loaded {_loads - before} time(s)");
            if (scene != SceneNames.GameWorld) Check(Time.timeScale == 1f && !AudioListener.pause, step + ": time and sound are back");
        }

        IEnumerator View65(AdFormat f, bool on, string what) { yield return new WaitForSecondsRealtime(0.4f); Check(Mock.ViewVisible(f) == on, $"{what}: {(f == AdFormat.Mrec ? "square ad" : "banner")} {(on ? "visible" : "hidden")}"); }

        IEnumerator Car65(Action<PlayerCarSpawner> found)
        {
            PlayerCarSpawner spawner = null; yield return WaitFor("the car", () => (spawner = Find<PlayerCarSpawner>()) != null && spawner.Car != null, 60f); if (_failed) yield break; yield return new WaitForSeconds(2f); found(spawner); yield return View65(AdFormat.Mrec, false, "driving"); yield return View65(AdFormat.Banner, false, "driving");
        }

        IEnumerator Level65(int level)
        {
            PlayerCarSpawner spawner = null; yield return Car65(s => spawner = s); if (_failed) yield break; Check(LevelSession.CurrentLevel == level, "level " + LevelSession.CurrentLevel);
            if (level == 1) yield return Hud65(); if (level == 2) { yield return Pause65(); if (Hud65Only) yield break; }
            var rig = Find<MapDevRig>(); if (!Check(rig != null, "MapDevRig in the world")) yield break; rig.StartCoroutine(rig.PlayLevel65(spawner, level, Put));
            yield return WaitFor("the result of level " + level, () => { string s = SceneManager.GetActiveScene().name; return s == SceneNames.LevelComplete || s == SceneNames.LevelFailed; }, 900f);
            Time.captureDeltaTime = 0f; if (GameServices.Instance.TryGet(out IInputService input)) input.ClearTouchOverride(); if (_failed) yield break; yield return new WaitForSecondsRealtime(4f); yield return View65(AdFormat.Mrec, true, SceneManager.GetActiveScene().name); if (level == 1) yield return Still("level_result");
        }

        /// <summary>The same frozen moment with and without the ad service.</summary>
        IEnumerator Hud65() { Time.timeScale = 0f; yield return Pairs65("driving"); Time.timeScale = 1f; }

        /// <summary>With and without the ad service in turn, because the first pictures of a frozen scene still settle.</summary>
        IEnumerator Pairs65(string what) { var ads = Ads.Service; for (int i = 0; i < (Hud65Only ? 4 : 1); i++) { Ads.Service = ads; yield return null; yield return null; yield return Still(what + "_with_ad_service"); Ads.Service = null; ads.ReleaseView(AdFormat.Mrec, PauseFlow.Overlay != null ? PauseFlow.Overlay.adSlot : null); yield return null; yield return null; yield return Still(what + "_without_ad_service"); } Ads.Service = ads; }

        IEnumerator Pause65()
        {
            int rows = _table.Count; PauseFlow.Open(); yield return View65(AdFormat.Mrec, true, "Pause"); yield return Still("pause"); if (Hud65Only) { yield return Pairs65("pause"); yield break; } PauseFlow.Overlay.AskRestart(); yield return View65(AdFormat.Mrec, false, "RESTART?"); PauseFlow.Overlay.CloseConfirm(); yield return View65(AdFormat.Mrec, true, "Pause after NO");
            PauseFlow.Overlay.settingsButton.Click(); yield return View65(AdFormat.Mrec, false, "Settings above Pause"); PauseFlow.Back(); yield return View65(AdFormat.Mrec, true, "Pause after Settings"); PauseFlow.Overlay.resumeButton.Click(); yield return View65(AdFormat.Mrec, false, "RESUME"); Check(_table.Count == rows && !Mock.FullOpen && Time.timeScale == 1f, "pause and RESUME ask for no full-screen ad");
        }

        IEnumerator Coins65(MainMenuScreen menu)
        {
            menu.coinsButton.Click(); yield return new WaitForSecondsRealtime(1f); var s = menu.Coins; if (!Check(menu.CoinsOpen && s.watchButton.Interactable, "Get Coins: WATCH is active")) yield break; int before = menu.CoinsOpen ? Coins() : 0;
            _step = "WATCH closed early"; s.watchButton.Click(); yield return null; Check(Mock.FullOpen && Time.timeScale == 0f, "the video is open"); yield return new WaitForSecondsRealtime(1f); Mock.PressClose(); yield return new WaitForSecondsRealtime(AdsService.RewardGrace + 1f); Check(Coins() == before && !s.AdPending, "closed early: no coins"); yield return Still("get_coins_after_early_close");
            yield return WaitFor("the next video", () => s.watchButton.Interactable, 5f); _step = "WATCH to the end"; s.watchButton.Click(); yield return new WaitForSecondsRealtime(1f); yield return Still("rewarded_video"); yield return WaitFor("the end of the video", () => Mock.VideoDone, 5f); Check(Coins() == before, "nothing before it is closed"); Mock.PressClose(); yield return new WaitForSecondsRealtime(1f); Check(Coins() == before + 250, "watched: +250, once"); s.popup.okButton.Click(); yield return new WaitForSecondsRealtime(0.5f); s.backButton.Click(); yield return new WaitForSecondsRealtime(1f);
        }

        static int Coins() { GameServices.Instance.TryGet(out ProfileService p); GameServices.Instance.TryGet(out ISaveService save); return new ProgressStore(save, ProfileService.ProgressKey(p.CurrentId)).Coins; }

        IEnumerator Flow65()
        {
            var mobile = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset"); if (mobile != null) QualitySettings.renderPipeline = mobile;
            SceneManager.sceneLoaded += (s, m) => { if (s.name == SceneNames.Loading) _loads++; }; if (!Check(Ads.Service is AdsService && Mock != null, "the test ads run")) yield break; var service = (AdsService)Ads.Service;
            service.Decided += (p, d) => { var st = service.Policy.Saved; double since = st.lastFullScreen > 0 ? service.Clock() - st.lastFullScreen : -1; string row = $"| {_step} | {p} | {d} | {(since < 0 ? "none yet" : since.ToString("0") + " s")} | {st.finishedGames} | {Ads.FreeRoamSeconds:0} |"; _table.Add(row); Put("  AD " + row); };
            yield return Scene(SceneNames.Splash, 60f); if (_failed) yield break; yield return Scene(SceneNames.Loading, 20f); if (_failed) yield break; Check(!Mock.FullOpen && !Mock.ViewVisible(AdFormat.Mrec), "no ad on Splash and Loading"); yield return Privacy69(true); if (_failed) yield break;
            yield return Scene(SceneNames.Country, 30f); if (_failed) yield break; yield return new WaitForSecondsRealtime(1.5f); var c = Find<CountryScreen>(); float shape = Screen.width / (float)Screen.height; foreach (float dp in new[] { 360f, 600f }) { bool fits = c.adSlot.Compute(dp, out var at, out var size); Put($"window {Screen.width}x{Screen.height}, {dp} dp: fits {fits}, centre {at}, size {size}, blocked {c.adSlot.Blocked}, on {Ads.IsOn(AdPlacement.MrecCountry)}"); }
            if (shape < 1.5f) { yield return View65(AdFormat.Mrec, false, "Country in a 4:3 window of 360 dp (too narrow)"); AdMath.DpHeightOverride = 600f; Put("the editor window is 4:3: the rest is played as a tablet of 600 dp"); } yield return View65(AdFormat.Mrec, true, "Country"); c.Select("DE"); yield return Still("country"); c.OnBack(); yield return View65(AdFormat.Mrec, false, "QUIT GAME?"); c.quitPopup.no.Click(); yield return View65(AdFormat.Mrec, true, "Country after NO");
            yield return Go65("Country ACCEPT", AdDecision.Show, () => c.acceptButton.Click(), SceneNames.Profile); if (_failed) yield break; yield return View65(AdFormat.Mrec, false, "Profile"); var profile = Find<ProfileScreen>(); profile.cards[0].createButton.Click(); yield return null; profile.createDialog.SetName("ALEX"); profile.createDialog.confirm.Click();
            yield return Scene(SceneNames.Gender, 30f); if (_failed) yield break; yield return View65(AdFormat.Mrec, true, "Gender"); var g = Find<GenderScreen>(); g.Select(Gender.Male); yield return Still("gender"); yield return Go65("Gender CONTINUE", AdDecision.TooSoon, () => g.continueButton.Click(), SceneNames.MainMenu); if (_failed) yield break;
            var menu = Find<MainMenuScreen>(); yield return WaitFor("the Daily Reward", () => menu.DailyPopup != null, 5f); if (_failed) yield break; yield return View65(AdFormat.Mrec, false, "Main Menu and Daily Reward"); yield return View65(AdFormat.Banner, false, "Main Menu"); menu.DailyPopup.backButton.Click(); yield return new WaitForSecondsRealtime(0.6f);
            yield return Coins65(menu); if (_failed) yield break; menu.playButton.Click(); yield return Scene(SceneNames.ModeSelection, 30f); if (_failed) yield break; yield return View65(AdFormat.Banner, true, "Mode Selection"); yield return Still("mode_selection");
            yield return Go65("TAXI MISSIONS PLAY", AdDecision.TooSoon, () => Find<ModeSelectionScreen>()?.Choose(GameMode.TaxiMissions), SceneNames.LevelSelection); if (_failed) yield break; yield return View65(AdFormat.Banner, true, "Level Selection"); yield return Still("level_selection");
            yield return Go65("Level Selection PLAY", null, () => Find<LevelSelectionScreen>()?.playButton.Click(), SceneNames.GameWorld, 120f); if (_failed) yield break;
            for (int level = 1; level <= 4; level++)
            {
                yield return Level65(level); if (_failed || Hud65Only && level == 2) yield break; bool won = SceneManager.GetActiveScene().name == SceneNames.LevelComplete; if (!Check(won, "level " + level + " complete")) yield break; double last = service.Policy.Saved.lastFullScreen;
                if (level == 4) { float wait = (float)(120.5 - (service.Clock() - last)); if (wait > 0f) { Put($"waits {wait:0} s until 120 s have passed since the last full-screen ad"); yield return new WaitForSecondsRealtime(wait); } }
                yield return level < 4 ? Go65("Level " + level + " NEXT", AdDecision.NotDue, () => Find<LevelCompleteScreen>()?.nextButton.Click(), SceneNames.GameWorld, 120f) : Go65("Level 4 HOME", AdDecision.Show, () => Find<LevelCompleteScreen>()?.homeButton.Click(), SceneNames.MainMenu); if (_failed) yield break;
            }
            yield return new WaitForSecondsRealtime(1.5f); menu = Find<MainMenuScreen>(); if (menu.DailyPopup != null) { menu.DailyPopup.backButton.Click(); yield return new WaitForSecondsRealtime(0.6f); } menu.playButton.Click(); yield return Scene(SceneNames.ModeSelection, 30f); if (_failed) yield break;
            yield return Go65("FREE ROAM PLAY", null, () => Find<ModeSelectionScreen>()?.Choose(GameMode.FreeRoam), SceneNames.GameWorld, 120f); if (_failed) yield break; PlayerCarSpawner car = null; yield return Car65(s => car = s); if (_failed) yield break;
            var pad = Find<GameplayHud>().acceleratorPad; pad.PointerDown(77); yield return new WaitForSeconds(5f); pad.PointerUp(77); Put($"Free Roam: {Ads.FreeRoamSeconds:0.0} s counted as driven"); Check(Ads.FreeRoamSeconds > 2f, "the drive is counted");
            PauseFlow.Open(); yield return View65(AdFormat.Mrec, true, "Pause in Free Roam"); PauseFlow.Overlay.AskHome(); yield return Go65("Free Roam HOME after seconds", AdDecision.ShortDrive, () => PauseFlow.Overlay?.confirm.yes.Click(), SceneNames.MainMenu); if (_failed) yield break;
            // the rule needs three driven minutes and 120 s since the last ad: the counter is set, the waiting is real
            yield return new WaitForSecondsRealtime(1.5f); menu = Find<MainMenuScreen>(); if (menu.DailyPopup != null) { menu.DailyPopup.backButton.Click(); yield return new WaitForSecondsRealtime(0.6f); } menu.playButton.Click(); yield return Scene(SceneNames.ModeSelection, 30f); if (_failed) yield break; yield return Go65("FREE ROAM PLAY again", null, () => Find<ModeSelectionScreen>()?.Choose(GameMode.FreeRoam), SceneNames.GameWorld, 120f); if (_failed) yield break; yield return Car65(s => car = s); if (_failed) yield break;
            Ads.FreeRoamSeconds = 181f; Put("the counter of driven seconds is set to 181 (not really driven)"); float rest = (float)(120.5 - (service.Clock() - service.Policy.Saved.lastFullScreen)); if (rest > 0f) yield return new WaitForSecondsRealtime(rest); PauseFlow.Open(); yield return null; PauseFlow.Overlay.AskHome(); yield return Go65("Free Roam HOME after 3 min", AdDecision.Show, () => PauseFlow.Overlay?.confirm.yes.Click(), SceneNames.MainMenu); if (_failed) yield break;
            Put("TABLE\n| Step | Placement | Decision | Since the last full-screen ad | Finished games | Free Roam seconds |\n|---|---|---|---|---|---|\n" + string.Join("\n", _table));
        }
    }
}
#endif

using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Traffic;
using RealDrive.UI;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RealDrive.Gameplay
{
    public partial class MapDevRig
    {
        /// <summary>PROMPT_59: level 1 as the player started it from Level Selection, driven to the end; the real result screen follows.</summary>
        public IEnumerator PlayLevel59(PlayerCarSpawner spawner, Action<string> put) => Level55(spawner, TrafficManager.Instance, 1, put, true);
    }

#if UNITY_EDITOR
    /// <summary>
    /// DEVELOPER QA TOOL (editor only, RD_FLOW59=1, started by RealDrive.EditorTools.FlowCheck59.Run). Goes through the whole game like a new player, with the buttons of the real screens: Splash, Loading, Country, Profile, Gender,
    /// Main Menu (the Daily Reward opens by itself, claim), Mode Selection, Level 1 with the automatic driver, Level Complete, Main Menu, Free Roam. Needs an empty save folder. Report: Logs/p59_flow.txt, a still of every screen Logs/p59_flow_*.png.
    /// </summary>
    public sealed partial class FlowRig59 : MonoBehaviour
    {
        /// <summary>PROMPT_60 (RD_FLOW60=1): the start of the same flow, then the Get Coins screen instead of the drive. Report Logs/p60_flow.txt.</summary>
        static bool Coins60 => Environment.GetEnvironmentVariable("RD_FLOW60") == "1";
        /// <summary>PROMPT_62 (RD_FLOW62): "choose" everything and play on; "skip" = SKIP on the three screens; "empty" = only ACCEPT, CONFIRM, CONTINUE with nothing chosen; "again" = a new start with the save of the run before (no question again), then EDIT. Report Logs/p62_flow_{mode}.txt.</summary>
        static string Mode62 => Environment.GetEnvironmentVariable("RD_FLOW62") ?? "";
        static string Prefix => Hud65Only ? "Logs/p65_hud" : Ads65 ? "Logs/p65_flow" : Mode62 != "" ? "Logs/p62_flow_" + Mode62 : Coins60 ? "Logs/p60_flow" : "Logs/p59_flow";
        static string Report => Prefix + ".txt";
        readonly StringBuilder _log = new StringBuilder(); int _errors, _warnings, _still; bool _failed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { if (Environment.GetEnvironmentVariable("RD_FLOW59") != "1" && !Coins60 && Mode62 == "" && !Ads65) return; var go = new GameObject("FlowRig59"); DontDestroyOnLoad(go); go.AddComponent<FlowRig59>(); }

        void Put(string s) { _log.AppendLine($"{Time.realtimeSinceStartup,6:0} s  {s}"); File.WriteAllText(Report, _log.ToString()); Debug.Log("[Flow59] " + s); }
        void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Log) return; bool own = stack.Contains("Assets/_Project") || msg.StartsWith("["); if (type == LogType.Warning) _warnings++; else _errors++;
            if (_errors + _warnings <= 40) { _log.AppendLine($"        {type}{(own ? " (own code)" : "")}: {msg.Split('\n')[0]} | {stack.Split('\n').FirstOrDefault(l => l.Contains("Assets/_Project")) ?? stack.Split('\n')[0]}"); File.WriteAllText(Report, _log.ToString()); }
        }

        IEnumerator WaitFor(string what, Func<bool> done, float seconds) { float until = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < until) yield return null; if (!done()) { _failed = true; Put("FAILED: waited " + seconds + " s for " + what); } }
        IEnumerator Scene(string name, float seconds) { yield return WaitFor("scene " + name, () => SceneManager.GetActiveScene().name == name, seconds); if (!_failed) { for (int i = 0; i < 10; i++) yield return null; Put("scene " + name); } }

        /// <summary>The screen as the player sees it: every root canvas is drawn by the camera into a picture; draw calls, SetPass and triangles of that one picture.</summary>
        IEnumerator Still(string name)
        {
            var cam = Camera.main != null ? Camera.main : FindObjectsByType<Camera>(FindObjectsSortMode.None).FirstOrDefault(c => c.targetTexture == null); if (cam == null) { Put("  no camera for a still of " + name); yield break; }
            var canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay).ToArray(); var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32); var was = cam.targetTexture; bool on = cam.enabled;
            var dc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 8); var sp = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", 8); var tr = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 8);
            cam.targetTexture = rt; foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.5f; }
            for (int i = 0; i < 4; i++) yield return null; Canvas.ForceUpdateCanvases(); foreach (var f in FindObjectsByType<DesignFit>(FindObjectsSortMode.None)) f.Apply(); cam.enabled = false; yield return null; yield return null; cam.Render(); yield return null;
            int Max(ProfilerRecorder r) { int m = 0; for (int i = Mathf.Max(0, r.Count - 3); i < r.Count; i++) m = Mathf.Max(m, (int)r.GetSample(i).Value); return m; }
            var old = RenderTexture.active; RenderTexture.active = rt; var shot = new Texture2D(1920, 1080, TextureFormat.RGB24, false); shot.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); RenderTexture.active = old; File.WriteAllBytes($"{Prefix}_{++_still:00}_{name}.png", shot.EncodeToPNG()); Destroy(shot);
            Put($"  {name}: draw calls {Max(dc)}, SetPass {Max(sp)}, triangles {Max(tr)}"); dc.Dispose(); sp.Dispose(); tr.Dispose();
            foreach (var c in canvases) if (c != null) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; } cam.targetTexture = was; cam.enabled = on; rt.Release(); Destroy(rt); yield return null;
        }

        static T Find<T>() where T : UnityEngine.Object => FindAnyObjectByType<T>();

        IEnumerator Start() { Application.logMessageReceived += OnLog; if (!Ads65) StartCoroutine(CloseAds71()); yield return Ads65 ? Flow65() : Flow(); Put($"{(_failed ? "FLOW FAILED" : "FLOW COMPLETE")}: errors {_errors}, warnings {_warnings}"); Application.logMessageReceived -= OnLog; UnityEditor.EditorApplication.Exit(_failed ? 1 : 0); }

        bool Check(bool ok, string what) { Put((ok ? "ok: " : "FAILED: ") + what); if (!ok) _failed = true; return ok; }

        /// <summary>PROMPT_60: the Daily Reward pop-up is closed unclaimed; GET COINS, WATCH (no ad: a message, no coins), CLAIM, BACK; then "+" and PLAY to Level Selection.</summary>
        IEnumerator CoinsFlow(MainMenuScreen menu)
        {
            menu.DailyPopup.backButton.Click(); yield return new WaitForSecondsRealtime(0.5f); yield return Still("main_menu"); var screens = Find<UIScreenManager>(); float fade = screens.Duration;
            screens.Duration = 100f; menu.coinsButton.Click(); yield return new WaitForSecondsRealtime(0.5f); yield return Still("during_the_fade"); screens.Duration = fade; yield return new WaitForSecondsRealtime(0.6f);
            if (!Check(menu.CoinsOpen && !menu.gameObject.activeSelf, "GET COINS opens the screen, the menu is hidden")) yield break; var s = menu.Coins; yield return Still("get_coins");
            s.watchButton.Click(); yield return null; Check(s.toast.IsShowing && s.toast.text.text == GetCoinsScreen.NoAd && s.coinsText.text == "0" && s.adLeft.text == GetCoinsScreen.LeftText(5), $"WATCH: \"{s.toast.text.text}\", coins {s.coinsText.text}, {s.adLeft.text}"); yield return Still("watch_no_ad");
            s.claimButton.Click(); yield return new WaitForSecondsRealtime(1.2f); Check(s.PopupOpen && s.popup.Amount == 100, "CLAIM: your reward +" + s.popup.Amount); yield return Still("claim"); s.popup.okButton.Click(); yield return new WaitForSecondsRealtime(0.4f);
            Check(s.coinsText.text == "100" && !s.claimButton.Interactable, $"after OK: coins {s.coinsText.text}, {s.dailyNote.text}"); yield return Still("claimed"); s.backButton.Click(); yield return new WaitForSecondsRealtime(1.5f);
            Check(!menu.CoinsOpen && menu.gameObject.activeSelf && menu.coinsText.text == "100" && menu.DailyPopup == null, $"BACK: menu, coins {menu.coinsText.text}, card \"{menu.nextRewardText.text}\""); yield return Still("menu_after");
            menu.plusButton.Click(); yield return new WaitForSecondsRealtime(0.6f); if (!Check(menu.CoinsOpen, "+ opens the screen")) yield break; menu.Coins.playButton.Click(); yield return Scene(SceneNames.LevelSelection, 30f); if (!_failed) Check(Find<LevelSelectionScreen>() != null, "PLAY opens Level Selection");
        }

        static string Describe(ProfileEntry p, CountryService c) => p == null ? "no driver" : $"name {p.name}, country {p.countryCode} (phone save {c.CountryCode}), gender {p.gender}, character {p.characterIndex + 1}, colour {p.colorIndex}";

        /// <summary>What the first start left behind: in the running game and, read again, in the save files.</summary>
        bool Values62(bool chosen)
        {
            GameServices.Instance.TryGet(out ProfileService live); GameServices.Instance.TryGet(out CountryService country); var disk = new ProfileService(new SaveService()); var diskCountry = new CountryService(new SaveService()); var p = disk.Current; Put("saved: " + Describe(p, diskCountry));
            if (!Check(p != null && Describe(p, diskCountry) == Describe(live.Current, country), "the save files hold the same values as the game")) return false;
            bool ok = chosen ? p.name == "ALEX" && p.countryCode == "DE" && p.gender == Gender.Male : p.name.Length <= ProfileService.MaxNameLength && char.IsDigit(p.name[p.name.Length - 1]) && p.countryCode == CountryData.DefaultCode && p.gender != Gender.Unset && p.characterIndex == 0;
            return Check(ok, chosen ? "the chosen values" : "random name, UNITED STATES, random gender with its first character") && Check(ProfileFlow.EntryScene(disk, diskCountry) == SceneNames.MainMenu, "the next start goes straight to the Main Menu");
        }

        /// <summary>The privacy popup of a fresh install, with its real ACCEPT button.</summary>
        IEnumerator Privacy69(bool expected) { yield return PrivacyPopupPresser.Accept(40f, () => Still("privacy")); if (!PrivacyPopupPresser.Done) { _failed = true; Put("FAILED: the start did not get past Loading and the privacy popup"); yield break; } Check(PrivacyPopupPresser.Seen == expected, expected ? "the privacy popup came first and ACCEPT went on" : "no privacy popup again"); }

        /// <summary>A new start with the save of the run before: straight to the menu with the same values, then name, country and gender are changed with EDIT.</summary>
        IEnumerator Again62()
        {
            yield return WaitFor("a screen after Loading", () => SceneManager.GetActiveScene().name != SceneNames.Loading, 30f); if (_failed || !Check(SceneManager.GetActiveScene().name == SceneNames.MainMenu, "the first scene after Loading is " + SceneManager.GetActiveScene().name)) yield break;
            for (int i = 0; i < 10; i++) yield return null; GameServices.Instance.TryGet(out ProfileService profiles); GameServices.Instance.TryGet(out CountryService country); Put("loaded: " + Describe(profiles.Current, country)); var menu = Find<MainMenuScreen>(); if (menu.DailyPopup != null) { menu.DailyPopup.backButton.Click(); yield return new WaitForSecondsRealtime(0.5f); } yield return Still("menu");
            int id = profiles.CurrentId, coins = new ProgressStore(new SaveService(), ProfileService.ProgressKey(id)).Coins; menu.backButton.Click(); yield return Scene(SceneNames.Profile, 30f); if (_failed) yield break; var s = Find<ProfileScreen>(); yield return Still("cards"); s.cards[id - 1].editButton.Click(); yield return null; yield return Still("edit");
            if (!Check(s.createDialog.IsOpen && s.createDialog.RawName == profiles.Get(id).name, "EDIT shows the current name")) yield break; s.createDialog.SetName("NOVA 5"); s.createDialog.countryButton.Click();
            yield return Scene(SceneNames.Country, 30f); if (_failed) yield break; var c = Find<CountryScreen>(); c.Select("JP"); yield return Still("edit_country"); c.acceptButton.Click(); yield return Scene(SceneNames.Profile, 30f); if (_failed) yield break; s = Find<ProfileScreen>();
            if (!Check(s.createDialog.IsOpen && s.createDialog.RawName == "NOVA 5" && s.createDialog.countryButton.label.text.Contains("JAPAN"), "back in EDIT with the new country")) yield break; s.createDialog.genderButton.Click();
            yield return Scene(SceneNames.Gender, 30f); if (_failed) yield break; var g = Find<GenderScreen>(); g.Select(Gender.Female); g.CardFor(Gender.Female).Browse(+1); yield return Still("edit_gender"); g.continueButton.Click(); yield return Scene(SceneNames.Profile, 30f); if (_failed) yield break; s = Find<ProfileScreen>(); yield return Still("edit_done"); s.createDialog.confirm.Click(); yield return null;
            var p = new ProfileService(new SaveService()).Get(id); Put("saved: " + Describe(p, new CountryService(new SaveService()))); Check(p.name == "NOVA 5" && p.countryCode == "JP" && p.gender == Gender.Female && p.characterIndex == 1, "EDIT saved name, country, gender"); Check(new ProgressStore(new SaveService(), ProfileService.ProgressKey(id)).Coins == coins, "coins unchanged: " + coins);
            s.backButton.Click(); yield return Scene(SceneNames.MainMenu, 30f); if (!_failed) { menu = Find<MainMenuScreen>(); if (menu.DailyPopup != null) { menu.DailyPopup.backButton.Click(); yield return new WaitForSecondsRealtime(0.5f); } yield return Still("menu_after"); }
        }

        IEnumerator Flow()
        {
            var mobile = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset"); if (mobile != null) QualitySettings.renderPipeline = mobile;
            yield return Scene(SceneNames.Splash, 60f); if (_failed) yield break; yield return new WaitForSecondsRealtime(0.8f); yield return Still("splash");
            yield return Scene(SceneNames.Loading, 20f); if (_failed) yield break; yield return Still("loading"); yield return Privacy69(Mode62 != "again"); if (_failed) yield break; if (Mode62 == "again") { yield return Again62(); yield break; }
            yield return Scene(SceneNames.Country, 30f); if (_failed) yield break; var country = Find<CountryScreen>(); bool pick = Mode62 != "skip" && Mode62 != "empty", skip = Mode62 == "skip"; if (!Check(country.SelectedCode == null && country.AcceptEnabled, "country: nothing is preselected, ACCEPT is active")) yield break; if (pick) country.Select("DE"); yield return Still("country"); (skip ? country.skipButton : country.acceptButton).Click();
            yield return Scene(SceneNames.Profile, 30f); if (_failed) yield break; var profile = Find<ProfileScreen>(); profile.cards[0].createButton.Click(); if (!Check(profile.createDialog.IsOpen && profile.createDialog.confirm.Interactable, "name: CONFIRM is active while the field is empty")) yield break; if (pick) profile.createDialog.SetName("ALEX"); yield return Still("profile"); (skip ? profile.createDialog.skip : profile.createDialog.confirm).Click();
            yield return Scene(SceneNames.Gender, 30f); if (_failed) yield break; var gender = Find<GenderScreen>(); if (!Check(gender.Selected == Gender.Unset && gender.continueButton.Interactable, "gender: nothing is chosen, CONTINUE is active")) yield break; if (pick) gender.Select(Gender.Male); yield return Still("gender"); (skip ? gender.skipButton : gender.continueButton).Click();

            yield return Scene(SceneNames.MainMenu, 30f); if (_failed) yield break; var menu = Find<MainMenuScreen>(); if (Mode62 != "" && !Values62(pick)) yield break; yield return WaitFor("the Daily Reward to open by itself", () => menu.DailyPopup != null, 5f); if (_failed) yield break; Put("Daily Reward opened by itself"); yield return Still("daily_reward"); if (Coins60) { yield return CoinsFlow(menu); yield break; } if (!pick) yield break;
            menu.DailyPopup.claimButton.Click(); yield return new WaitForSecondsRealtime(1.2f); Put($"claimed: {menu.DailyPopup.popup.amountText.text}"); yield return Still("daily_claimed"); menu.DailyPopup.popup.okButton.Click(); yield return new WaitForSecondsRealtime(0.5f);
            if (menu.DailyPopup != null || !menu.nextRewardText.gameObject.activeInHierarchy) { _failed = true; Put("FAILED: the pop-up did not close or the countdown is missing"); yield break; }
            Put($"menu: coins {menu.coinsText.text}, card '{menu.nextRewardText.text}'"); yield return Still("main_menu"); menu.playButton.Click();

            yield return Scene(SceneNames.ModeSelection, 30f); if (_failed) yield break; yield return Still("mode_selection"); Find<ModeSelectionScreen>().Choose(GameMode.TaxiMissions);
            yield return Scene(SceneNames.LevelSelection, 30f); if (_failed) yield break; var levels = Find<LevelSelectionScreen>(); levels.Select(1); yield return Still("level_selection"); levels.playButton.Click();
            yield return Scene(SceneNames.GameWorld, 120f); if (_failed) yield break; PlayerCarSpawner spawner = null; yield return WaitFor("the car", () => (spawner = Find<PlayerCarSpawner>()) != null && spawner.Car != null, 40f); if (_failed) yield break;
            yield return new WaitForSeconds(5f); yield return Still("level1_start"); var rig = Find<MapDevRig>(); if (rig == null) { _failed = true; Put("FAILED: no MapDevRig in the world"); yield break; }
            rig.StartCoroutine(rig.PlayLevel59(spawner, Put)); yield return WaitFor("Level Complete", () => { string s = SceneManager.GetActiveScene().name; return s == SceneNames.LevelComplete || s == SceneNames.LevelFailed; }, 900f);
            Time.captureDeltaTime = 0f; if (GameServices.Instance.TryGet(out IInputService input)) input.ClearTouchOverride(); if (_failed) yield break;
            yield return Scene(SceneNames.LevelComplete, 1f); if (_failed) yield break; var done = Find<LevelCompleteScreen>(); yield return new WaitForSecondsRealtime(4f); yield return Still("level_complete"); done.homeButton.Click();

            yield return Scene(SceneNames.MainMenu, 60f); if (_failed) yield break; menu = Find<MainMenuScreen>(); yield return new WaitForSecondsRealtime(1.5f); if (menu.DailyPopup != null) { _failed = true; Put("FAILED: the Daily Reward opened again after the claim"); yield break; }
            Put($"menu: coins {menu.coinsText.text}, {menu.levelText.text}"); yield return Still("main_menu_again"); menu.playButton.Click();
            yield return Scene(SceneNames.ModeSelection, 30f); if (_failed) yield break; Find<ModeSelectionScreen>().Choose(GameMode.FreeRoam);
            yield return Scene(SceneNames.GameWorld, 120f); if (_failed) yield break; spawner = null; yield return WaitFor("the car", () => (spawner = Find<PlayerCarSpawner>()) != null && spawner.Car != null, 40f); if (_failed) yield break; yield return new WaitForSeconds(8f);
            var from = spawner.Car.transform.position; var gas = Find<GameplayHud>().acceleratorPad; gas.PointerDown(77); yield return new WaitForSeconds(3f); gas.PointerUp(77); if (Vector3.Distance(from, spawner.Car.transform.position) < 3f) { _failed = true; Put("FAILED: the accelerator button did not move the car"); } Put($"Free Roam: drove {Vector3.Distance(from, spawner.Car.transform.position):0} m, mission items hidden: {!Find<GameplayHud>().MissionMode}, traffic {TrafficManager.Instance.ActiveCount}"); yield return Still("free_roam");
        }
    }
#endif
}

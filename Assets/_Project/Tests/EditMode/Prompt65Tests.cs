using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.EditorTools;
using RealDrive.Levels;
using RealDrive.Results;
using RealDrive.UI;
using UnityEngine;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_65: consent, full-screen ad rules, rewarded videos, square ads and banners. A fake provider stands for the SDK; nothing here needs a phone or the internet.</summary>
    public class Prompt65Tests
    {
        sealed class FakeProvider : IAdProvider
        {
            public IAdEvents Events; public readonly bool[] Ready = new bool[4]; public readonly List<AdFormat> Loads = new List<AdFormat>(), Shows = new List<AdFormat>(); public bool Starts = true, Throws; public int Inits, ViewShows, ViewHides;
            public readonly bool[] View = new bool[2];
            public bool IsTest => true; public bool CanOpenTestSuite => false; public void OpenTestSuite() { } public void Tick(float dt) { } public void Dispose() { }
            public void Initialize(IAdEvents e) { Events = e; Inits++; }
            public void Load(AdFormat f) => Loads.Add(f);
            public bool IsReady(AdFormat f) => Ready[(int)f];
            public bool Show(AdFormat f) { if (Throws) throw new InvalidOperationException("SDK"); Shows.Add(f); Ready[(int)f] = false; return Starts; }
            public void ShowView(AdFormat f, Vector2 c, Vector2 s) { View[(int)f] = true; ViewShows++; }
            public void HideView(AdFormat f) { View[(int)f] = false; ViewHides++; }
        }

        sealed class FakeConsent : IConsentProvider
        {
            public Action<bool> Answer; public Action Form, Privacy; public int Requests, Forms;
            public bool CanRequestAds { get; set; } public bool FormRequired { get; set; } public bool PrivacyOptionsRequired { get; set; }
            public void Request(Action<bool> done) { Requests++; Answer = done; }
            public void ShowFormIfRequired(Action done) { Forms++; Form = done; }
            public void ShowPrivacyOptions(Action done) => Privacy = done;
            public void Tick() { }
        }

        sealed class FakeLoader : ISceneLoader
        {
            public int Count; public bool IsLoading => false; public string CurrentSceneName => ""; public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Count++; return true; }
        }

        readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>(); string _dir; double _now; AdsConfig _config; FakeProvider _sdk; AdsService _ads; SaveService _save;

        [SetUp] public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "rd_65_" + Guid.NewGuid().ToString("N")); _save = new SaveService(_dir); _now = 100000; Time.timeScale = 1f; _config = ScriptableObject.CreateInstance<AdsConfig>(); _made.Add(_config);
            Clean(); _sdk = new FakeProvider(); _ads = Make(_sdk, null); _ads.Begin(); Start(_ads, _sdk);
        }

        [TearDown] public void TearDown()
        {
            _ads?.Dispose(); Clean(); foreach (var o in _made) if (o != null) UnityEngine.Object.DestroyImmediate(o); _made.Clear(); Time.timeScale = 1f; AudioListener.pause = false; AudioListener.volume = 1f;
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        static void Clean()
        {
            PauseFlow.Reset(); Ads.Service = null; Ads.PanelOpen = false; Ads.FreeRoamSeconds = 0f; AdMath.DpHeightOverride = 0f; RewardedAds.Real = null; LevelResultSession.Clear(); UIShimmer.ResetForTests(); ProfileFlow.ResetToDefault(); GenderFlow.OpenedFromCreate = false;
            LoadingFlow.Target = SceneNames.MainMenu; LevelSession.CurrentLevel = 0; GameModeService.Set(GameMode.TaxiMissions);
        }

        AdsService Make(IAdProvider p, IConsentProvider c) { var a = new AdsService(_config, p, c, _save) { Clock = () => _now, MenuOpen = () => true }; Ads.Service = a; return a; }
        static void Start(AdsService a, FakeProvider p) { p.Events.Post(AdEvent.Initialized, AdFormat.Mrec); a.Tick(0.02f); for (int i = 0; i < 4; i++) Loaded(p, (AdFormat)i); a.Tick(0.02f); }
        static void Loaded(FakeProvider p, AdFormat f) { p.Ready[(int)f] = true; p.Events.Post(AdEvent.Loaded, f); }
        void Post(AdEvent e, AdFormat f) { _sdk.Events.Post(e, f); _ads.Tick(0.02f); }
        void Wait(AdsService a, float seconds) { for (float t = 0f; t < seconds; t += 0.25f) a.Tick(0.25f); }
        InterstitialPolicy Policy() => new InterstitialPolicy(_config, null);
        const float Long = 1000f;

        // ================================================================== rules
        [TestCase(AdPlacement.CountryDone)] [TestCase(AdPlacement.GenderDone)] [TestCase(AdPlacement.ModeTaxi)] [TestCase(AdPlacement.FreeRoamExit)] [TestCase(AdPlacement.PauseHome)] [TestCase(AdPlacement.LevelResult)]
        public void Rules_EveryPlacement_Shows_HasASwitch_AndNeedsAReadyAd(AdPlacement p)
        {
            var r = Policy(); for (int i = 0; i < 4; i++) r.GameFinished();
            Assert.AreEqual(AdDecision.Show, r.Decide(p, _now, true, true, Long, false)); Assert.AreEqual(AdDecision.NotReady, r.Decide(p, _now, false, true, Long, false)); Assert.AreEqual(AdDecision.Busy, r.Decide(p, _now, true, true, Long, true));
            var field = typeof(AdsConfig).GetField(char.ToLowerInvariant(p.ToString()[0]) + p.ToString().Substring(1)); field.SetValue(_config, false); Assert.AreEqual(AdDecision.Off, r.Decide(p, _now, true, true, Long, false));
        }

        [Test] public void Rules_CountryAndGender_OnlyOnTheFirstStart_FreeRoamOnlyAfterThreeMinutes()
        {
            var r = Policy(); foreach (var p in new[] { AdPlacement.CountryDone, AdPlacement.GenderDone }) Assert.AreEqual(AdDecision.NotFirstStart, r.Decide(p, _now, true, false, 0f, false));
            Assert.AreEqual(AdDecision.ShortDrive, r.Decide(AdPlacement.FreeRoamExit, _now, true, true, 179.9f, false)); Assert.AreEqual(AdDecision.Show, r.Decide(AdPlacement.FreeRoamExit, _now, true, true, 180f, false));
        }

        [Test] public void Rules_120Seconds_ForAllPlacementsTogether_AndAClockSetBack()
        {
            foreach (var p in new[] { AdPlacement.CountryDone, AdPlacement.GenderDone, AdPlacement.ModeTaxi, AdPlacement.FreeRoamExit, AdPlacement.PauseHome, AdPlacement.LevelResult })
            {
                var r = Policy(); for (int i = 0; i < 4; i++) r.GameFinished(); r.FullScreenSeen(_now);
                Assert.AreEqual(AdDecision.TooSoon, r.Decide(p, _now + 119.9, true, true, Long, false), p.ToString()); Assert.AreEqual(AdDecision.Show, r.Decide(p, _now + 120, true, true, Long, false), p.ToString());
            }
            var back = Policy(); back.FullScreenSeen(_now); double earlier = _now - 50000; Assert.AreEqual(AdDecision.TooSoon, back.Decide(AdPlacement.ModeTaxi, earlier, true, true, 0f, false)); Assert.AreEqual(AdDecision.Show, back.Decide(AdPlacement.ModeTaxi, earlier + 120, true, true, 0f, false), "not blocked for hours");
        }

        [Test] public void Rules_LevelResult_Games1To8()
        {
            var r = Policy(); var shown = new List<int>(); for (int game = 1; game <= 8; game++) { _now += 200; r.GameFinished(); if (r.Decide(AdPlacement.LevelResult, _now, true, true, 0f, false) != AdDecision.Show) continue; shown.Add(game); r.FullScreenSeen(_now); r.ResultAdShown(); }
            CollectionAssert.AreEqual(new[] { 4, 6, 8 }, shown);
        }

        [Test] public void Rules_LevelResult_StaysDue_UntilItWasShown_AndSurvivesARestart()
        {
            var r = Policy(); for (int i = 0; i < 4; i++) r.GameFinished(); Assert.AreEqual(AdDecision.NotReady, r.Decide(AdPlacement.LevelResult, _now, false, true, 0f, false)); r.GameFinished(); Assert.AreEqual(AdDecision.Show, r.Decide(AdPlacement.LevelResult, _now, true, true, 0f, false), "game 5: still due from game 4");
            for (int i = 0; i < 4; i++) _ads.GameFinished(); _ads.Dispose(); var again = new FakeProvider(); _ads = Make(again, null); Assert.AreEqual(4, _ads.Policy.Saved.finishedGames); Assert.IsTrue(_ads.Policy.Saved.resultDue);
        }

        [Test] public void Rules_OnlySixPlacements_AndTheOwnersNumbers()
        {
            var full = Enum.GetValues(typeof(AdPlacement)).Cast<AdPlacement>().Where(InterstitialPolicy.IsInterstitial).ToArray(); CollectionAssert.AreEqual(new[] { AdPlacement.CountryDone, AdPlacement.GenderDone, AdPlacement.ModeTaxi, AdPlacement.FreeRoamExit, AdPlacement.PauseHome, AdPlacement.LevelResult }, full);
            foreach (AdPlacement p in Enum.GetValues(typeof(AdPlacement))) if (!full.Contains(p)) Assert.AreEqual(AdDecision.NotAllowed, Policy().Decide(p, _now, true, true, Long, false));
            var c = AdsConfig.Load(); Assert.IsNotNull(c, "Resources/AdsConfig.asset"); Assert.AreEqual(120f, c.secondsBetweenFullScreenAds); Assert.AreEqual(2, c.gamesWithoutAd); Assert.AreEqual(2, c.everyNthGame); Assert.AreEqual(3f, c.freeRoamMinutes);
            foreach (AdPlacement p in Enum.GetValues(typeof(AdPlacement))) Assert.IsTrue(c.IsOn(p), p + " is on");
        }

        // ================================================================== one ad for one press
        [Test] public void Through_LocksAtOnce_LoadsOnceAfterClosing_AndLoadsTheNextAd()
        {
            int gone = 0; Assert.IsTrue(_ads.Through(AdPlacement.ModeTaxi, () => { gone++; return true; })); Assert.AreEqual(0, gone); Assert.IsTrue(Ads.InputBlocked); Assert.IsFalse(_ads.Through(AdPlacement.ModeTaxi, () => { gone++; return true; }), "a second press"); Assert.AreEqual(1, _sdk.Shows.Count);
            Post(AdEvent.Displayed, AdFormat.Interstitial); Assert.AreEqual(0, gone); int loads = _sdk.Loads.Count(f => f == AdFormat.Interstitial); Post(AdEvent.Closed, AdFormat.Interstitial); Assert.AreEqual(1, gone); Assert.AreEqual(loads + 1, _sdk.Loads.Count(f => f == AdFormat.Interstitial));
            Post(AdEvent.Closed, AdFormat.Interstitial); Wait(_ads, 100f); Assert.AreEqual(1, gone, "exactly once"); Assert.IsFalse(Ads.InputBlocked);
        }

        [Test] public void Through_NotReady_GoesOnAtOnce_AndNoAdOpensLater()
        {
            _sdk.Ready[(int)AdFormat.Interstitial] = false; int gone = 0; Assert.IsTrue(_ads.Through(AdPlacement.ModeTaxi, () => { gone++; return true; })); Assert.AreEqual(1, gone);
            Loaded(_sdk, AdFormat.Interstitial); Wait(_ads, 30f); Assert.AreEqual(0, _sdk.Shows.Count); Assert.AreEqual(1, gone);
        }

        [Test] public void Through_AdFails_OrTheSdkThrows_OrRefuses_GoesOnOnce_AndTheAdStaysDue()
        {
            for (int i = 0; i < 4; i++) _ads.GameFinished(); int gone = 0; Func<bool> go = () => { gone++; return true; };
            Assert.IsTrue(_ads.Through(AdPlacement.LevelResult, go)); Post(AdEvent.DisplayFailed, AdFormat.Interstitial); Assert.AreEqual(1, gone); Assert.IsTrue(_ads.Policy.Saved.resultDue, "was never seen: stays due"); Assert.AreEqual(0, _ads.Policy.Saved.lastFullScreen);
            Loaded(_sdk, AdFormat.Interstitial); _ads.Tick(0.5f); _sdk.Starts = false; Assert.IsTrue(_ads.Through(AdPlacement.LevelResult, go)); Assert.AreEqual(2, gone); Assert.AreEqual(1f, Time.timeScale);
            _sdk.Starts = true; Loaded(_sdk, AdFormat.Interstitial); _ads.Tick(0.5f); _sdk.Throws = true; Assert.IsTrue(_ads.Through(AdPlacement.LevelResult, go)); Assert.AreEqual(3, gone); Assert.AreEqual(1f, Time.timeScale);
        }

        [Test] public void Through_CallbacksMissing_SafetyTime_GoesOnExactlyOnce()
        {
            int gone = 0; _ads.Through(AdPlacement.ModeTaxi, () => { gone++; return true; }); Wait(_ads, AdsService.DisplayTimeout - 0.5f); Assert.AreEqual(0, gone); Wait(_ads, 1f); Assert.AreEqual(1, gone, "never displayed"); Assert.AreEqual(1f, Time.timeScale);
            _now += 500; Loaded(_sdk, AdFormat.Interstitial); _ads.Tick(0.5f); _ads.Through(AdPlacement.ModeTaxi, () => { gone++; return true; }); Post(AdEvent.Displayed, AdFormat.Interstitial); Wait(_ads, AdsService.LongestAd - 1f); Assert.AreEqual(1, gone); Wait(_ads, 2f); Assert.AreEqual(2, gone, "never closed");
            Post(AdEvent.Closed, AdFormat.Interstitial); Wait(_ads, 10f); Assert.AreEqual(2, gone); Assert.IsFalse(_ads.InputBlocked);
        }

        [Test] public void FullScreen_StopsTimeAndSound_AndRestoresExactlyWhatWasThere()
        {
            foreach (var (scale, pause, volume) in new[] { (1f, false, 1f), (0f, true, 0.37f), (0.5f, false, 0f) })
            {
                Time.timeScale = scale; AudioListener.pause = pause; AudioListener.volume = volume; _now += 500; Loaded(_sdk, AdFormat.Interstitial); _ads.Tick(0.5f); float seen = -1f;
                _ads.Through(AdPlacement.ModeTaxi, () => { seen = Time.timeScale; return true; }); Assert.AreEqual(0f, Time.timeScale); Assert.IsTrue(AudioListener.pause); Assert.AreEqual(0f, AudioListener.volume);
                Post(AdEvent.Displayed, AdFormat.Interstitial); Post(AdEvent.Closed, AdFormat.Interstitial); Assert.AreEqual(scale, seen, "restored before the next screen loads"); Assert.AreEqual(scale, Time.timeScale); Assert.AreEqual(pause, AudioListener.pause); Assert.AreEqual(volume, AudioListener.volume, 1e-6f); _ads.Tick(0.5f);
            }
        }

        [Test] public void FailedLoads_AreRetriedAfter_10_20_40_60_60()
        {
            _sdk.Loads.Clear(); _sdk.Ready[2] = false; Post(AdEvent.LoadFailed, AdFormat.Interstitial);
            foreach (float s in new[] { 10f, 20f, 40f, 60f, 60f }) { _sdk.Loads.Clear(); Wait(_ads, s - 1f); Assert.AreEqual(0, _sdk.Loads.Count, "before " + s); Wait(_ads, 1.5f); Assert.AreEqual(1, _sdk.Loads.Count, "after " + s); Post(AdEvent.LoadFailed, AdFormat.Interstitial); }
        }

        // ================================================================== rewarded
        [Test] public void Rewarded_OnceInBothCallbackOrders_AndCountsForThe120Seconds()
        {
            foreach (bool rewardFirst in new[] { true, false })
            {
                _now += 500; Loaded(_sdk, AdFormat.Rewarded); _ads.Tick(0.5f); int paid = 0, failed = 0; Assert.IsTrue(_ads.ShowRewarded(AdPlacement.RewardGetCoins, () => paid++, () => failed++)); Assert.IsFalse(_ads.ShowRewarded(AdPlacement.RewardGetCoins, () => paid++, () => failed++)); Post(AdEvent.Displayed, AdFormat.Rewarded);
                Post(rewardFirst ? AdEvent.Rewarded : AdEvent.Closed, AdFormat.Rewarded); Assert.AreEqual(0, paid, "not while it is open / not without the reward"); Post(rewardFirst ? AdEvent.Closed : AdEvent.Rewarded, AdFormat.Rewarded); Assert.AreEqual(1, paid);
                Post(AdEvent.Rewarded, AdFormat.Rewarded); Post(AdEvent.Closed, AdFormat.Rewarded); Wait(_ads, 10f); Assert.AreEqual(1, paid); Assert.AreEqual(0, failed); Assert.AreEqual(1f, Time.timeScale);
                int gone = 0; _now += 119; Assert.IsTrue(_ads.Through(AdPlacement.ModeTaxi, () => { gone++; return true; })); Assert.AreEqual(1, gone, "119 s after a video: no full-screen ad");
            }
        }

        [Test] public void Rewarded_ClosedEarly_GivesNothing_AndTheNextTryWorks()
        {
            int paid = 0, failed = 0; _ads.ShowRewarded(AdPlacement.RewardDouble, () => paid++, () => failed++); Post(AdEvent.Displayed, AdFormat.Rewarded); Post(AdEvent.Closed, AdFormat.Rewarded); Assert.AreEqual(1f, Time.timeScale); Wait(_ads, 4f); Assert.AreEqual(0, paid); Assert.AreEqual(1, failed);
            Assert.IsFalse(_ads.RewardedReady); Loaded(_sdk, AdFormat.Rewarded); _ads.Tick(0.5f); Assert.IsTrue(_ads.RewardedReady); Assert.IsTrue(_ads.ShowRewarded(AdPlacement.RewardDouble, () => paid++, () => failed++)); Post(AdEvent.Displayed, AdFormat.Rewarded); Post(AdEvent.Rewarded, AdFormat.Rewarded); Post(AdEvent.Closed, AdFormat.Rewarded); Assert.AreEqual(1, paid); Assert.AreEqual(1, failed);
        }

        ProfileService Driver() { var p = new ProfileService(_save); p.Create("ALEX", 1, out _); p.Select(1); p.SetLook(1, Gender.Male, 1); return p; }

        [Test] public void GetCoins_LoadingFailedReady_NoRibbon_PaysOnlyForTheReward()
        {
            var s = GetCoinsScreen.Build(UITheme.Load(), Host(16f / 9f)); s.Bind(Driver(), _save, new FakeLoader(), null); Assert.IsTrue(s.watchButton.Interactable);
            _sdk.Ready[3] = false; s.Refresh(); Assert.AreEqual("LOADING AD...", s.adLeft.text); Assert.IsFalse(s.watchButton.Interactable); Post(AdEvent.LoadFailed, AdFormat.Rewarded); s.Refresh(); Assert.AreEqual("NO AD RIGHT NOW, TRY LATER", s.adLeft.text); Assert.IsFalse(s.watchButton.Interactable);
            Loaded(_sdk, AdFormat.Rewarded); _ads.Tick(0.1f); s.Refresh(); Assert.IsTrue(s.watchButton.Interactable); int Coins() => new ProgressStore(_save, ProfileService.ProgressKey(1)).Coins;
            s.watchButton.Click(); Assert.IsTrue(s.AdPending); Post(AdEvent.Displayed, AdFormat.Rewarded); Post(AdEvent.Closed, AdFormat.Rewarded); Wait(_ads, 4f); Assert.IsFalse(s.AdPending); Assert.AreEqual(0, Coins(), "closed early");
            Loaded(_sdk, AdFormat.Rewarded); _ads.Tick(0.5f); s.Refresh(); s.watchButton.Click(); Post(AdEvent.Displayed, AdFormat.Rewarded); Post(AdEvent.Rewarded, AdFormat.Rewarded); Post(AdEvent.Closed, AdFormat.Rewarded); Assert.AreEqual(250, Coins()); Assert.AreEqual(4, new CoinAdRewards(_save, 1).Left);
            Assert.IsFalse(GetCoinsScreen.WatchVisible(false), "an APK without ads"); Assert.IsTrue(GetCoinsScreen.WatchVisible(true));
        }

        [Test] public void DoubleReward_AndContinue_AreActiveOnlyWhileAVideoIsReady()
        {
            var c = Complete(16f / 9f, new FakeLoader()); var f = Failed(16f / 9f, new FakeLoader()); Assert.IsTrue(c.doubleButton.Interactable); Assert.IsTrue(f.continueButton.Interactable);
            _sdk.Ready[3] = false; Post(AdEvent.LoadFailed, AdFormat.Rewarded); Assert.IsFalse(c.doubleButton.Interactable); Assert.IsFalse(f.continueButton.Interactable); Loaded(_sdk, AdFormat.Rewarded); _ads.Tick(0.1f); Assert.IsTrue(c.doubleButton.Interactable); Assert.IsTrue(f.continueButton.Interactable);
        }

        // ================================================================== the real screens
        Transform Host(float aspect)
        {
            float scale = Mathf.Sqrt(1080f * aspect / 1920f); var go = new GameObject("Host", typeof(RectTransform), typeof(Canvas)); _made.Add(go); go.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace; ((RectTransform)go.transform).sizeDelta = new Vector2(1080f * aspect / scale, 1080f / scale); return go.transform;
        }

        CountryScreen Country(float aspect, ISceneLoader l) { var s = CountryScreen.Build(UITheme.Load(), Host(aspect)); s.Bind(new CountryService(_save), new ProfileService(_save), l); return s; }
        GenderScreen GenderS(float aspect, ISceneLoader l) { var p = Driver(); var s = GenderScreen.Build(UITheme.Load(), Host(aspect)); GenderFlow.OpenedFromCreate = true; s.Bind(p, l); return s; }
        PauseOverlay Pause(float aspect, ISceneLoader l, int level) { PauseFlow.Reset(); PauseFlow.Configure(new GameSettingsService(_save, false), l, null); LevelSession.CurrentLevel = level; var o = PauseOverlay.Build(UITheme.Load(), Host(aspect), false); PauseFlow.Open(); return o; }
        LevelCompleteScreen Complete(float aspect, ISceneLoader l) { Driver(); var r = LevelResultFlow.SampleResult(3); LevelResultSession.Clear(); LevelResultSession.Set(r); var s = LevelCompleteScreen.Build(UITheme.Load(), Host(aspect)); s.Bind(r, new ProgressStore(_save, ProfileService.ProgressKey(1)), l, RewardedAds.Real, true); s.FinishAnimations(); return s; }
        LevelFailedScreen Failed(float aspect, ISceneLoader l) { Driver(); var r = LevelResultFlow.SampleFailedResult(3); LevelResultSession.Clear(); LevelResultSession.SetFailed(r, RealDrive.Results.FailReason.TimeUp); var s = LevelFailedScreen.Build(UITheme.Load(), Host(aspect)); s.Bind(r, RealDrive.Results.FailReason.TimeUp, new ProgressStore(_save, ProfileService.ProgressKey(1)), l, RewardedAds.Real, true); s.FinishAnimations(); return s; }
        ModeSelectionScreen Mode(float aspect, ISceneLoader l) { var p = Driver(); var s = ModeSelectionScreen.Build(UITheme.Load(), Host(aspect)); s.Bind(p, _save, l); return s; }
        LevelSelectionScreen LevelsS(float aspect, ISceneLoader l) { var p = Driver(); var s = LevelSelectionScreen.Build(UITheme.Load(), Host(aspect)); s.Bind(p, _save, l); return s; }

        static Rect World(RectTransform t) { var c = new Vector3[4]; t.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }

        [Test] public void Sizes_And90UnitsToEveryButton_OnEveryScreen_360_393_411_600dp_16x9_20x9_4x3()
        {
            foreach (float aspect in new[] { 16f / 9f, 20f / 9f, 4f / 3f })
            {
                var l = new FakeLoader(); var screens = new (string name, MonoBehaviour s, AdSlot slot)[7]; var a = Country(aspect, l); screens[0] = ("Country", a, a.adSlot); var b = GenderS(aspect, l); screens[1] = ("Gender", b, b.adSlot); var c = Complete(aspect, l); screens[2] = ("Complete", c, c.adSlot);
                var d = Failed(aspect, l); screens[3] = ("Failed", d, d.adSlot); var e = Mode(aspect, l); screens[4] = ("Mode", e, e.bottomBanner); var f = LevelsS(aspect, l); screens[5] = ("Levels", f, f.bottomBanner); var g = Pause(aspect, l, 3); screens[6] = ("Pause", g, g.adSlot);
                foreach (var (name, s, slot) in screens)
                {
                    var fit = s.GetComponentInChildren<DesignFit>(true); foreach (var x in s.GetComponentsInChildren<DesignFit>(true)) x.Apply(); Assert.AreEqual(1, s.GetComponentsInChildren<AdSlot>(true).Length, name + ": one ad");
                    var screen = World((RectTransform)s.GetComponentInParent<Canvas>().rootCanvas.transform); var plate = World(slot.Rect);
                    foreach (float dp in new[] { 360f, 393f, 411f, 600f })
                    {
                        string at = $"{name} {aspect:0.00} {dp} dp"; bool fits = slot.Compute(dp, out var centre, out var size); Assert.AreEqual(aspect > 1.5f || dp == 600f, fits, at + ": shown (4:3 only from tablet size on)"); if (!fits) continue;
                        var want = slot.Format == AdFormat.Banner ? new Vector2(320f, 50f) : new Vector2(300f, 250f); Assert.AreEqual(want.x, size.x * dp * aspect, 0.01f, at); Assert.AreEqual(want.y, size.y * dp, 0.01f, at);
                        var ad = new Rect(screen.xMin + (centre.x - size.x * 0.5f) * screen.width, screen.yMin + (centre.y - size.y * 0.5f) * screen.height, size.x * screen.width, size.y * screen.height);
                        Assert.IsTrue(ad.xMin >= screen.xMin && ad.xMax <= screen.xMax && ad.yMin >= screen.yMin && ad.yMax <= screen.yMax, at + " on the screen"); Assert.AreEqual(plate.center.x, ad.center.x, 0.5f, at); Assert.AreEqual(plate.center.y, ad.center.y, 0.5f, at);
                        foreach (var button in s.GetComponentsInChildren<UIButton>()) Assert.GreaterOrEqual(AdGap.Nearest(ad, new[] { (RectTransform)button.transform }, fit.Scale), AdSlot.MinButtonGap - 0.5f, at + " to " + button.name);
                        foreach (var text in s.GetComponentsInChildren<TMPro.TextMeshProUGUI>()) if (text.text.Length > 0 && !text.transform.IsChildOf(slot.transform)) Assert.IsFalse(ad.Overlaps(World(text.rectTransform)), at + " covers the text " + text.name + " \"" + text.text + "\"");
                    }
                }
                PauseFlow.Reset(); Time.timeScale = 1f;
            }
        }

        [Test] public void SquareAd_IsHidden_BehindPopups_Settings_SoundPanel_AndFullScreenAds()
        {
            var c = Country(16f / 9f, new FakeLoader()); c.adSlot.Step(); Assert.IsTrue(_sdk.View[0]); Assert.IsTrue(c.adSlot.PlateVisible); c.OnBack(); Assert.IsTrue(c.QuitPopupVisible); c.adSlot.Step(); Assert.IsFalse(_sdk.View[0], "QUIT GAME?"); Assert.IsFalse(c.adSlot.PlateVisible, "no empty frame"); c.quitPopup.no.Click(); c.adSlot.Step(); Assert.IsTrue(_sdk.View[0]);
            Ads.PanelOpen = true; c.adSlot.Step(); Assert.IsFalse(_sdk.View[0], "Sound Test"); Ads.PanelOpen = false; c.adSlot.Step(); Assert.IsTrue(_sdk.View[0]); _ads.Through(AdPlacement.ModeTaxi, () => false); c.adSlot.Step(); Assert.IsFalse(_sdk.View[0], "full-screen ad"); Post(AdEvent.DisplayFailed, AdFormat.Interstitial); c.adSlot.Step(); Assert.IsTrue(_sdk.View[0], "the screen did not change: back again");
            _ads.ReleaseView(AdFormat.Mrec, c.adSlot); Assert.IsTrue(_ads.InputBlocked, "taps right after an ad do nothing"); Wait(_ads, 0.5f); Assert.IsFalse(_ads.InputBlocked); var o = Pause(16f / 9f, new FakeLoader(), 3); o.adSlot.Step(); Assert.IsTrue(_sdk.View[0]); o.AskRestart(); o.adSlot.Step(); Assert.IsFalse(_sdk.View[0], "RESTART?"); o.CloseConfirm(); o.adSlot.Step(); Assert.IsTrue(_sdk.View[0]); o.AskHome(); o.adSlot.Step(); Assert.IsFalse(_sdk.View[0], "LEAVE?"); o.CloseConfirm();
            o.adSlot.Step(); _ads.ReleaseView(AdFormat.Mrec, o.adSlot); Assert.IsFalse(_sdk.View[0], "Settings above Pause switches the content off: OnDisable gives the ad back"); o.Suspend(); Assert.IsFalse(o.adSlot.gameObject.activeInHierarchy);
        }

        [Test] public void Views_OneObjectForAllScreens_AndAnOldScreenCannotHideTheNewOne()
        {
            var a = Country(16f / 9f, new FakeLoader()).adSlot; var b = GenderS(16f / 9f, new FakeLoader()).adSlot; int loads = _sdk.Loads.Count; a.Step(); b.Step(); _ads.ReleaseView(AdFormat.Mrec, a); Assert.IsTrue(_sdk.View[0]); Assert.AreEqual(loads, _sdk.Loads.Count, "nothing is loaded again"); _ads.ReleaseView(AdFormat.Mrec, b); Assert.IsFalse(_sdk.View[0]);
            var fresh = new FakeProvider(); _ads.Dispose(); _ads = Make(fresh, null); _ads.Begin(); a.Step(); Assert.IsFalse(a.PlateVisible, "nothing loaded: only the background");
            AdMath.DpHeightOverride = 200f; Start(_ads, fresh); a.Step(); Assert.IsFalse(fresh.View[0], "too big for the plate: hidden, never over a button");
        }

        [Test] public void Flow_Country_FirstStartShowsAnAd_EditDoesNot()
        {
            var l = new FakeLoader(); var c = Country(16f / 9f, l); c.acceptButton.Click(); Assert.AreEqual(1, _sdk.Shows.Count); Assert.AreEqual(0, l.Count); c.acceptButton.Click(); c.skipButton.Click(); Assert.AreEqual(1, _sdk.Shows.Count, "locked"); Post(AdEvent.Displayed, AdFormat.Interstitial); Post(AdEvent.Closed, AdFormat.Interstitial); Assert.AreEqual(1, l.Count);
            _now += 500; _ads.Tick(0.5f); Loaded(_sdk, AdFormat.Interstitial); _ads.Tick(0.1f); int gone = 0; Assert.IsTrue(_ads.Through(AdPlacement.CountryDone, () => { gone++; return true; }, false)); Assert.AreEqual(1, gone); Assert.AreEqual(1, _sdk.Shows.Count, "EDIT");
        }

        [Test] public void Flow_Gender_ContinueShows_SkipDoesNot()
        {
            var l = new FakeLoader(); var g = GenderS(16f / 9f, l); g.skipButton.Click(); Assert.AreEqual(0, _sdk.Shows.Count); Assert.AreEqual(1, l.Count); var again = GenderS(16f / 9f, l); again.Select(Gender.Male); again.continueButton.Click(); Assert.AreEqual(1, _sdk.Shows.Count); Assert.AreEqual(1, l.Count); Post(AdEvent.Displayed, AdFormat.Interstitial); Post(AdEvent.Closed, AdFormat.Interstitial); Assert.AreEqual(2, l.Count);
        }

        [Test] public void Forbidden_Pause_Resume_Restart_FreeRoamPlay_LevelPlay_NeverShow()
        {
            for (int i = 0; i < 4; i++) _ads.GameFinished(); Ads.FreeRoamSeconds = Long; var l = new FakeLoader();
            var o = Pause(16f / 9f, l, 3); o.resumeButton.Click(); Assert.IsFalse(PauseFlow.IsOpen); PauseFlow.Open(); PauseFlow.Back(); PauseFlow.Open(); o.AskRestart(); o.confirm.yes.Click(); Assert.AreEqual(1, l.Count, "RESTART loads at once");
            Mode(16f / 9f, l).Choose(GameMode.FreeRoam); Assert.AreEqual(2, l.Count, "FREE ROAM loads at once"); LevelsS(16f / 9f, l).playButton.Click(); Assert.AreEqual(3, l.Count, "PLAY loads at once"); Assert.AreEqual(0, _sdk.Shows.Count);
            var allowed = new[] { "CountryScreen.cs", "GenderScreen.cs", "ModeSelectionScreen.cs", "PauseFlow.cs", "LevelCompleteScreen.cs", "LevelFailedScreen.cs" };
            foreach (var f in Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories)) if (File.ReadAllText(f).Contains("Ads.Through(")) CollectionAssert.Contains(allowed, Path.GetFileName(f));
        }

        [Test] public void Flow_ModeTaxi_PauseHome_FreeRoamExit()
        {
            var l = new FakeLoader(); Mode(16f / 9f, l).Choose(GameMode.TaxiMissions); Assert.AreEqual(1, _sdk.Shows.Count); Post(AdEvent.Displayed, AdFormat.Interstitial); Post(AdEvent.Closed, AdFormat.Interstitial); Assert.AreEqual(1, l.Count);
            _now += 500; _ads.Tick(0.5f); Loaded(_sdk, AdFormat.Interstitial); _ads.Tick(0.1f); var o = Pause(16f / 9f, l, 3); o.AskHome(); o.confirm.yes.Click(); Assert.AreEqual(2, _sdk.Shows.Count); Assert.IsTrue(PauseFlow.IsOpen, "the game stays paused behind the ad"); PauseFlow.Back(); Assert.IsTrue(PauseFlow.IsOpen, "Android Back does nothing behind the ad");
            Post(AdEvent.Displayed, AdFormat.Interstitial); Post(AdEvent.Closed, AdFormat.Interstitial); Assert.AreEqual(2, l.Count); Assert.IsFalse(PauseFlow.IsOpen); Assert.AreEqual(1f, Time.timeScale); Assert.IsFalse(AudioListener.pause);
            _now += 500; _ads.Tick(0.5f); Loaded(_sdk, AdFormat.Interstitial); _ads.Tick(0.1f); Ads.FreeRoamSeconds = 60f; o = Pause(16f / 9f, l, 0); o.AskHome(); o.confirm.yes.Click(); Assert.AreEqual(2, _sdk.Shows.Count, "1 minute"); Assert.AreEqual(3, l.Count);
            Ads.FreeRoamSeconds = 181f; o = Pause(16f / 9f, l, 0); o.AskHome(); o.confirm.yes.Click(); Assert.AreEqual(3, _sdk.Shows.Count);
        }

        [Test] public void Flow_Results_CountOnceEach_CompleteAndFailed_FourthShows()
        {
            var l = new FakeLoader(); Complete(16f / 9f, l).nextButton.Click(); Failed(16f / 9f, l).retryButton.Click(); Complete(16f / 9f, l).homeButton.Click(); Assert.AreEqual(3, _ads.Policy.Saved.finishedGames); Assert.AreEqual(0, _sdk.Shows.Count); Assert.AreEqual(3, l.Count);
            var f = Failed(16f / 9f, l); f.homeButton.Click(); f.homeButton.Click(); Assert.AreEqual(4, _ads.Policy.Saved.finishedGames); Assert.AreEqual(1, _sdk.Shows.Count); Assert.AreEqual(3, l.Count); Post(AdEvent.Displayed, AdFormat.Interstitial); Post(AdEvent.Closed, AdFormat.Interstitial); Assert.AreEqual(4, l.Count); Assert.IsFalse(_ads.Policy.Saved.resultDue);
        }

        // ================================================================== consent
        [Test] public void Consent_FirstConsentThenSdk_AskedAtEveryStart_FormOnlyWhenRequired()
        {
            _ads.Dispose(); var p = new FakeProvider(); var c = new FakeConsent(); _ads = Make(p, c); _ads.Begin(); Assert.AreEqual(1, c.Requests); Assert.AreEqual(0, p.Inits, "no SDK before the answer"); c.FormRequired = true; bool menu = false; _ads.MenuOpen = () => menu; c.Answer(true); _ads.Tick(0.1f); Assert.AreEqual(0, c.Forms, "not over Splash, Loading or while driving");
            menu = true; _ads.Tick(0.1f); Assert.AreEqual(1, c.Forms); Assert.IsTrue(_ads.InputBlocked); Assert.AreEqual(0, p.Inits); c.CanRequestAds = true; c.FormRequired = false; c.Form(); Assert.AreEqual(1, p.Inits); Wait(_ads, 1f); Assert.AreEqual(1, c.Forms); Assert.IsFalse(_ads.InputBlocked);
            _ads.Dispose(); p = new FakeProvider(); c = new FakeConsent { CanRequestAds = true }; _ads = Make(p, c); _ads.Begin(); Assert.AreEqual(1, c.Requests, "asked again at the next start"); Assert.AreEqual(1, p.Inits, "allowed before: no waiting"); c.Answer(true); Assert.AreEqual(1, p.Inits); Wait(_ads, 1f); Assert.AreEqual(0, c.Forms, "not required: no form");
        }

        [Test] public void Consent_Fails_GameGoesOn_NoAds_AskedAgain_PrivacyEntryOnlyWhenNeeded()
        {
            _ads.Dispose(); var p = new FakeProvider(); var c = new FakeConsent(); _ads = Make(p, c); _ads.Begin(); c.Answer(false); int gone = 0; Assert.IsTrue(_ads.Through(AdPlacement.ModeTaxi, () => { gone++; return true; })); Assert.AreEqual(1, gone); Assert.AreEqual(0, p.Inits); Wait(_ads, 11f); Assert.AreEqual(2, c.Requests);
            var s = SettingsScreen.Build(UITheme.Load(), Host(16f / 9f)); s.Bind(new GameSettingsService(_save, false), new FakeLoader(), SettingsMode.Menu); Assert.IsFalse(s.adPrivacyButton.gameObject.activeSelf); c.CanRequestAds = c.PrivacyOptionsRequired = true; c.Answer(true); Assert.IsTrue(s.adPrivacyButton.gameObject.activeSelf); s.adPrivacyButton.Click(); Assert.IsNotNull(c.Privacy); Assert.IsTrue(_ads.InputBlocked); c.Privacy(); Wait(_ads, 1f); Assert.IsFalse(_ads.InputBlocked);
        }

        // ================================================================== IDs, builds
        void FillIds() { _config.appKey = "a1"; _config.mrecUnitId = "m"; _config.bannerUnitId = "b"; _config.interstitialUnitId = "i"; _config.rewardedUnitId = "r"; _config.adMobAppId = "ca-app-pub-1~2"; }

        [Test] public void AnApk_HasLevelPlayWithAllIds_ElseNothing_DrawnAdsOnlyInTheEditor()
        {
            Assert.AreEqual(6, _config.MissingIds().Count); Assert.AreEqual(AdsConfig.Source.None, AdsConfig.SourceFor(_config, false, true)); Assert.AreEqual(AdsConfig.Source.None, AdsConfig.SourceFor(null, false, true)); Assert.AreEqual(AdsConfig.Source.Test, AdsConfig.SourceFor(_config, true, false));
            FillIds(); Assert.AreEqual(AdsConfig.Source.LevelPlay, AdsConfig.SourceFor(_config, false, true)); Assert.AreEqual(AdsConfig.Source.None, AdsConfig.SourceFor(_config, false, false)); Assert.AreEqual(AdsConfig.Source.Test, AdsConfig.SourceFor(_config, true, true));
            var fields = new Action<string>[] { v => _config.appKey = v, v => _config.mrecUnitId = v, v => _config.bannerUnitId = v, v => _config.interstitialUnitId = v, v => _config.rewardedUnitId = v, v => _config.adMobAppId = v };
            foreach (var set in fields) { FillIds(); set(" "); Assert.AreEqual(1, _config.MissingIds().Count); Assert.AreEqual(AdsConfig.Source.None, AdsConfig.SourceFor(_config, false, true), "one empty ID is enough"); }
            Assert.AreEqual(AdsConfig.SampleAdMobAppId, AdsConfig.ManifestAppId("", false)); Assert.IsNull(AdsConfig.ManifestAppId(" ", true)); Assert.AreEqual("ca-app-pub-1~2", AdsConfig.ManifestAppId(" ca-app-pub-1~2 ", true));
            var lines = File.ReadAllLines("Assets/_Project/Scripts/UI/Ads/TestAds.cs").Where(v => v.Trim().Length > 0).ToArray(); Assert.AreEqual("#if UNITY_EDITOR", lines.First().Trim('\uFEFF')); Assert.AreEqual("#endif", lines.Last()); Assert.AreEqual(1, lines.Count(v => v.StartsWith("#endif")));
        }

        [Test] public void WrongIds_AreFound_AndGiveNoAds()
        {
            CollectionAssert.IsEmpty(_config.WrongIds(), "empty is missing, not wrong"); FillIds(); CollectionAssert.IsEmpty(_config.WrongIds());
            _config.adMobAppId = "ca-app-pub-1/2"; Assert.AreEqual(1, _config.WrongIds().Count, "an ad unit ID in the place of the App ID"); Assert.AreEqual(AdsConfig.Source.None, AdsConfig.SourceFor(_config, false, true));
            FillIds(); _config.rewardedUnitId = "ca-app-pub-1/2"; Assert.AreEqual(1, _config.WrongIds().Count, "an AdMob ID in the place of a LevelPlay ID"); FillIds(); _config.bannerUnitId = " m "; Assert.AreEqual(1, _config.WrongIds().Count, "one ad unit used twice");
        }

        [Test] public void WithoutAds_NoPlate_NoRewardedButtons_ScreensGoOn()
        {
            _ads.Dispose(); _ads = null; Ads.Service = null; var l = new FakeLoader(); RewardedAds.Real = null;
            foreach (var slot in new[] { Country(16f / 9f, l).adSlot, Complete(16f / 9f, l).adSlot, Failed(16f / 9f, l).adSlot }) { slot.Step(); Assert.IsFalse(slot.PlateVisible); }
            Assert.IsInstanceOf<NoRewardedAdService>(RewardedAds.Create(false)); int gone = 0; Assert.IsTrue(Ads.Through(AdPlacement.ModeTaxi, () => { gone++; return true; })); Assert.AreEqual(1, gone);
        }

        [Test] public void ReleaseGuard_BlocksEmptyWrongAndSampleIds()
        {
            Assert.AreEqual(6, ReleaseGuard.AdBlockers(_config).Count); Assert.AreEqual(1, ReleaseGuard.AdBlockers(null).Count); FillIds(); Assert.AreEqual(0, ReleaseGuard.AdBlockers(_config).Count);
            _config.adMobAppId = AdsConfig.SampleAdMobAppId; Assert.AreEqual(1, ReleaseGuard.AdBlockers(_config).Count); FillIds(); _config.adMobAppId = "ca-app-pub-1/2"; Assert.AreEqual(1, ReleaseGuard.AdBlockers(_config).Count);
        }

        [Test] public void Manifest_GetsExactlyOneAppId()
        {
            string m = "<?xml version=\"1.0\" encoding=\"utf-8\"?><manifest xmlns:android=\"http://schemas.android.com/apk/res/android\"><application android:label=\"x\"><meta-data android:name=\"" + AdsBuild.AppIdKey + "\" android:value=\"old\" /></application></manifest>";
            string once = AdsBuild.WithAppId(m, "ca-app-pub-1~2"), twice = AdsBuild.WithAppId(once, "ca-app-pub-1~2"); Assert.AreEqual(once, twice); Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(once, AdsBuild.AppIdKey).Count); StringAssert.Contains("android:value=\"ca-app-pub-1~2\"", once); StringAssert.DoesNotContain("old", once);
        }

        [Test] public void OnlyAdMob_NoUnityAds_InTheProject()
        {
            string gradle = File.ReadAllText("Assets/Plugins/Android/mainTemplate.gradle"); StringAssert.Contains("admob-adapter", gradle); foreach (var bad in new[] { "unityads", "unity-ads", "applovin", "facebook", "vungle", "mintegral", "pangle", "liftoff" }) StringAssert.DoesNotContain(bad, gradle.ToLowerInvariant());
            Assert.IsFalse(File.ReadAllText("Packages/packages-lock.json").Contains("com.unity.ads\"")); Assert.AreEqual(2, Directory.GetFiles("Assets/LevelPlay/Editor", "*Dependencies.xml").Length, "LevelPlay and the AdMob adapter");
        }

        [Test] public void AdNetworkGuard_AllowsOnlyAdMob()
        {
            CollectionAssert.IsEmpty(AdNetworkGuard.ForbiddenInProject()); CollectionAssert.AreEqual(new[] { AdNetworkGuard.UnityAdsFile }, AdNetworkGuard.Forbidden(new[] { "a/" + AdNetworkGuard.AdMobFile, "a/IronSourceSDKDependencies.xml", "a/" + AdNetworkGuard.UnityAdsFile }));
        }

        [Test] public void NoMemoryPerFrame()
        {
            var slot = Country(16f / 9f, new FakeLoader()).adSlot; for (int i = 0; i < 5; i++) { _ads.Tick(0.016f); slot.Step(); }
            Assert.That(() => { for (int i = 0; i < 50; i++) { _ads.Tick(0.016f); slot.Step(); } }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
        }

        [Test] public void Mock_LoadsAfterAMoment_VideoPaysAfterThreeSeconds_EarlyCloseDoesNot()
        {
            _ads.Dispose(); var mock = new MockAdProvider(); _ads = Make(mock, null); _ads.Begin(); _ads.Tick(0.1f); Assert.IsFalse(_ads.RewardedReady); Wait(_ads, 1.5f); Assert.IsTrue(_ads.RewardedReady); int paid = 0, failed = 0;
            _ads.ShowRewarded(AdPlacement.RewardGetCoins, () => paid++, () => failed++); Wait(_ads, 2f); mock.PressClose(); Wait(_ads, AdsService.RewardGrace + 0.5f); Assert.AreEqual(0, paid); Assert.AreEqual(1, failed); Wait(_ads, 1.5f); Assert.IsTrue(_ads.RewardedReady, "the next one loaded after closing");
            _ads.ShowRewarded(AdPlacement.RewardGetCoins, () => paid++, () => failed++); Wait(_ads, 3.5f); Assert.IsTrue(mock.VideoDone); Assert.AreEqual(0, paid); mock.PressClose(); _ads.Tick(0.1f); Assert.AreEqual(1, paid); Assert.IsFalse(mock.FullOpen);
            var slot = Country(16f / 9f, new FakeLoader()).adSlot; slot.Step(); Assert.IsTrue(mock.ViewVisible(AdFormat.Mrec)); _ads.ReleaseView(AdFormat.Mrec, slot); Assert.IsFalse(mock.ViewVisible(AdFormat.Mrec));
        }
    }
}

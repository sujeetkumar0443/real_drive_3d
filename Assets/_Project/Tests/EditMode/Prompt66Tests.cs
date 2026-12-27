using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.EditorTools;
using RealDrive.Levels;
using RealDrive.Results;
using RealDrive.UI;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_66: the owner's IDs, the screens while LevelPlay has no ad, the RD_ADS lines and the status text.</summary>
    public class Prompt66Tests
    {
        /// <summary>An SDK that answers nothing by itself.</summary>
        sealed class SilentProvider : IAdProvider
        {
            public IAdEvents Events; public bool RewardedReady;
            public bool IsTest => false; public bool CanOpenTestSuite => false; public void OpenTestSuite() { } public void Tick(float dt) { } public void Dispose() { }
            public void Initialize(IAdEvents e) => Events = e;
            public void Load(AdFormat f) { }
            public bool IsReady(AdFormat f) => f == AdFormat.Rewarded && RewardedReady;
            public bool Show(AdFormat f) => false;
            public void ShowView(AdFormat f, Vector2 c, Vector2 s) { }
            public void HideView(AdFormat f) { }
        }

        sealed class NoConsent : IConsentProvider
        {
            public Action<bool> Answer; public bool CanRequestAds => false; public bool FormRequired => false; public bool PrivacyOptionsRequired => false;
            public void Request(Action<bool> done) => Answer = done; public void ShowFormIfRequired(Action done) { } public void ShowPrivacyOptions(Action done) { } public void Tick() { }
        }

        sealed class Loader : ISceneLoader
        {
            public bool IsLoading => false; public string CurrentSceneName => ""; public event Action<string> SceneLoaded { add { } remove { } } public bool Load(string sceneName) => true;
        }

        readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>(); string _dir; SaveService _save; AdsConfig _config; SilentProvider _sdk; AdsService _ads;

        [SetUp] public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "rd_66_" + Guid.NewGuid().ToString("N")); _save = new SaveService(_dir); Clean(); _config = ScriptableObject.CreateInstance<AdsConfig>(); _made.Add(_config);
            Make(null);
        }

        [TearDown] public void TearDown()
        {
            _ads?.Dispose(); Clean(); foreach (var o in _made) if (o != null) UnityEngine.Object.DestroyImmediate(o); _made.Clear();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        static void Clean() { Ads.Service = null; Ads.PanelOpen = false; RewardedAds.Real = null; LevelResultSession.Clear(); UIShimmer.ResetForTests(); Time.timeScale = 1f; }
        void Make(IConsentProvider c) { _ads?.Dispose(); _sdk = new SilentProvider(); _ads = new AdsService(_config, _sdk, c, _save) { MenuOpen = () => true }; Ads.Service = _ads; _ads.Begin(); }
        void Post(AdEvent e, AdFormat f, string info = null) { _sdk.Events.Post(e, f, info); _ads.Tick(0.02f); }
        void Wait(float seconds) { for (float t = 0f; t < seconds; t += 0.25f) _ads.Tick(0.25f); }
        Transform Host() { var go = new GameObject("Host", typeof(RectTransform), typeof(Canvas)); _made.Add(go); ((RectTransform)go.transform).sizeDelta = new Vector2(1920f, 1080f); return go.transform; }
        ProfileService Driver() { var p = new ProfileService(_save); p.Create("ALEX", 1, out _); p.Select(1); p.SetLook(1, Gender.Male, 1); return p; }

        // ================================================================== IDs, builds
        [Test] public void TheSixIds_AreTheOwners_AndHaveTheRightForm()
        {
            var c = AdsConfig.Load(); Assert.AreEqual("2b0776f15", c.appKey); Assert.AreEqual("x9vkj3a72djy6vxy", c.mrecUnitId); Assert.AreEqual("4o2zw4nuuvkpywxg", c.bannerUnitId); Assert.AreEqual("fyojf8xg0yf3xusl", c.interstitialUnitId); Assert.AreEqual("aboy0k2xlvtpb5z1", c.rewardedUnitId); Assert.AreEqual("ca-app-pub-5363563142674691~5819628140", c.adMobAppId);
            CollectionAssert.IsEmpty(c.MissingIds()); CollectionAssert.IsEmpty(c.WrongIds()); CollectionAssert.IsEmpty(ReleaseGuard.AdBlockers(c)); StringAssert.IsMatch("^[0-9a-f]+$", c.appKey);
            foreach (AdFormat f in Enum.GetValues(typeof(AdFormat))) StringAssert.IsMatch("^[0-9a-z]{16}$", c.UnitId(f), f.ToString());
        }

        [Test] public void AnApk_UsesLevelPlay_NeverTheDrawnAds()
        {
            Assert.AreEqual(AdsConfig.Source.LevelPlay, AdsConfig.SourceFor(AdsConfig.Load(), false, true)); Assert.AreEqual(AdsConfig.Source.Test, AdsConfig.SourceFor(AdsConfig.Load(), true, true));
            string factory = File.ReadAllText("Assets/_Project/Scripts/Gameplay/AdsFactory.cs"); int mock = factory.IndexOf("new MockAdProvider", StringComparison.Ordinal); Assert.Greater(mock, 0); Assert.AreEqual("#if UNITY_EDITOR", LastDirective(factory, mock));
        }

        /// <summary>Only reads the code of PROMPT_65: a test APK registers the phone before LevelPlay starts and asks again before every load; a release build has neither.</summary>
        [Test] public void TestDeviceRule_InTestBuilds_NotInRelease()
        {
            string code = File.ReadAllText("Assets/_Project/Scripts/Ads/LevelPlayProvider.cs");
            foreach (var word in new[] { "\"startAsTestDevice\"", "\"keepTestDevice\"" })
            {
                int at = code.IndexOf(word, StringComparison.Ordinal); Assert.Greater(at, 0, word); Assert.AreEqual(at, code.LastIndexOf(word, StringComparison.Ordinal), word + " once"); Assert.AreEqual("#else", LastDirective(code, at), word);
                Assert.Greater(at, code.IndexOf("#if RD_RELEASE || !UNITY_ANDROID || UNITY_EDITOR", StringComparison.Ordinal), word);
            }
            StringAssert.Contains("if (!TestAdsOnly) {", code);
        }

        static string LastDirective(string code, int before) => Regex.Matches(code.Substring(0, before), @"^\s*(#(?:if|else|elif|endif)[^\r\n]*)", RegexOptions.Multiline).Cast<Match>().Last().Groups[1].Value.Trim();

        // ================================================================== no ad
        [Test] public void GetCoins_WithoutAnAd_SaysSo_AlsoWhenTheSdkNeverAnswers_OrConsentIsMissing()
        {
            foreach (string way in new[] { "load failed", "start failed", "silent", "no consent" })
            {
                NoConsent consent = way == "no consent" ? new NoConsent() : null; Make(consent); RewardedAds.Real = null; var s = GetCoinsScreen.Build(UITheme.Load(), Host()); s.Bind(Driver(), _save, new Loader(), null); s.Refresh(); Assert.AreEqual(GetCoinsScreen.Loading, s.adLeft.text, way);
                if (way == "load failed") { Post(AdEvent.Initialized, AdFormat.Mrec); Post(AdEvent.LoadFailed, AdFormat.Rewarded, "no fill"); } else if (way == "start failed") Post(AdEvent.InitFailed, AdFormat.Mrec, "no internet"); else { consent?.Answer(true); Wait(AdsService.SlowVideo + 1f); }
                s.Refresh(); Assert.AreEqual("NO AD RIGHT NOW, TRY LATER", s.adLeft.text, way); Assert.IsFalse(s.watchButton.Interactable, way); Assert.IsTrue(s.playButton.Interactable, way);
            }
        }

        [Test] public void AfterALateAd_TheVideoIsOffered()
        {
            Post(AdEvent.Initialized, AdFormat.Mrec); Wait(AdsService.SlowVideo + 1f); Assert.IsTrue(_ads.RewardedFailed); _sdk.RewardedReady = true; Post(AdEvent.Loaded, AdFormat.Rewarded); _ads.Tick(0.02f); Assert.IsTrue(_ads.RewardedReady); Assert.IsFalse(_ads.RewardedFailed);
        }

        [Test] public void DoubleReward_AndContinue_LookSwitchedOff_WithoutAnAd()
        {
            _sdk.RewardedReady = true; Post(AdEvent.Initialized, AdFormat.Mrec); Post(AdEvent.Loaded, AdFormat.Rewarded); Driver(); var store = new ProgressStore(_save, ProfileService.ProgressKey(1));
            var r = LevelResultFlow.SampleResult(3); LevelResultSession.Set(r); var c = LevelCompleteScreen.Build(UITheme.Load(), Host()); c.Bind(r, store, new Loader(), RewardedAds.Real, true);
            var fr = LevelResultFlow.SampleFailedResult(3); LevelResultSession.Clear(); LevelResultSession.SetFailed(fr, RealDrive.Results.FailReason.TimeUp); var f = LevelFailedScreen.Build(UITheme.Load(), Host()); f.Bind(fr, RealDrive.Results.FailReason.TimeUp, store, new Loader(), RewardedAds.Real, true);
            foreach (var b in new[] { c.doubleButton, f.continueButton })
            {
                Assert.IsTrue(b.Interactable, b.name); var on = b.GetComponent<Image>().sprite; float bright = b.label.alpha; _sdk.RewardedReady = false; Post(AdEvent.LoadFailed, AdFormat.Rewarded, "no fill");
                Assert.IsFalse(b.Interactable, b.name); Assert.AreNotSame(on, b.GetComponent<Image>().sprite, b.name + ": grey face"); Assert.Less(b.label.alpha, bright, b.name + ": dim text"); _sdk.RewardedReady = true; Post(AdEvent.Loaded, AdFormat.Rewarded);
            }
        }

        // ================================================================== log and status
        [Test] public void Log_OneLinePerEvent_AndTheStatusText()
        {
            StringAssert.Contains("LevelPlay started: no", _ads.StatusText()); LogAssert.Expect(LogType.Log, "RD_ADS LevelPlay start: failed: no internet"); Post(AdEvent.InitFailed, AdFormat.Mrec, "no\n internet".Replace("\n ", "\n")); StringAssert.Contains("LevelPlay started: no, no internet", _ads.StatusText());
            LogAssert.Expect(LogType.Log, "RD_ADS LevelPlay start: ok"); Post(AdEvent.Initialized, AdFormat.Mrec); StringAssert.Contains("LevelPlay started: yes", _ads.StatusText()); StringAssert.Contains("Mrec: loading", _ads.StatusText());
            LogAssert.Expect(LogType.Log, "RD_ADS load Mrec: ok"); Post(AdEvent.Loaded, AdFormat.Mrec); LogAssert.Expect(LogType.Log, "RD_ADS load Banner: failed: 509 no fill"); Post(AdEvent.LoadFailed, AdFormat.Banner, "509\nno fill");
            var lines = _ads.StatusText().Split('\n'); Assert.AreEqual(5, lines.Length); Assert.AreEqual("Mrec: loaded", lines[1]); Assert.AreEqual("Banner: last error: 509 no fill", lines[2]); Assert.AreEqual("Interstitial: loading", lines[3]); Assert.AreEqual("Rewarded: loading", lines[4]);
            var consent = new NoConsent(); Make(consent); LogAssert.Expect(LogType.Log, "RD_ADS consent: question failed, ads NOT allowed"); consent.Answer(false); StringAssert.Contains("consent: question failed, ads NOT allowed", _ads.StatusText());
        }
    }
}

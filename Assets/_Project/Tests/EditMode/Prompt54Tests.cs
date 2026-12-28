using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.UI;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_54: the Daily Reward opens by itself over the Main Menu, the countdown on the card, a clock that is moved, and the menu without Spin.</summary>
    public class Prompt54Tests
    {
        readonly List<GameObject> _made = new List<GameObject>();
        string _dir; DateTime _now; SaveService _save; ProfileService _profiles;

        sealed class FakeLoader : ISceneLoader
        {
            public bool Busy; public string Loaded; public bool IsLoading => Busy; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; return true; }
        }

        [SetUp] public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "rd_54_" + Guid.NewGuid().ToString("N")); _now = new DateTime(2026, 12, 26, 18, 0, 0); DailyRewardService.Clock = () => _now; UIShimmer.ResetForTests();
            _save = new SaveService(_dir); _profiles = new ProfileService(_save); _profiles.Create("ALEX", 1, out _); _profiles.Select(1); _profiles.SetLook(1, Gender.Male, 1);
        }
        [TearDown]
        public void TearDown()
        {
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            DailyRewardService.Clock = () => DateTime.Now; DailyFlow.ResetToDefault(); UIShimmer.ResetForTests(); LoadingFlow.Target = SceneNames.MainMenu;
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        static GameObject Prefab => AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/MainMenuScreen.prefab");

        /// <summary>The saved menu prefab, the one the game shows.</summary>
        MainMenuScreen Menu(FakeLoader loader = null, bool appear = true)
        {
            var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host); ((RectTransform)host.transform).sizeDelta = new Vector2(1920f, 1080f);
            var m = UnityEngine.Object.Instantiate(Prefab, host.transform, false).GetComponent<MainMenuScreen>(); m.Bind(_profiles, _save, loader ?? new FakeLoader()); if (appear) m.OnShown(); return m;
        }
        int Coins => new ProgressStore(_save, ProfileService.ProgressKey(1)).Coins;
        static void ClaimAndOk(MainMenuScreen m) { Assert.IsTrue(m.DailyPopup.Claim()); m.DailyPopup.popup.Finish(); m.DailyPopup.popup.okButton.Click(); }

        [Test] public void NewProfile_OpensByItself_AfterTheShortDelay_OnlyOnce()
        {
            var m = Menu(); m.StepDaily(0.2f); Assert.IsNull(m.DailyPopup, "the menu is seen first"); m.StepDaily(0.1f); Assert.IsNull(m.DailyPopup); m.StepDaily(0.15f); Assert.IsNotNull(m.DailyPopup);
            Assert.AreEqual(m.transform.childCount - 1, m.DailyPopup.transform.GetSiblingIndex(), "over everything"); Assert.IsTrue(m.DailyPopup.claimButton.Interactable);
            var first = m.DailyPopup; m.StepDaily(1f); Assert.AreSame(first, m.DailyPopup);
        }

        [Test] public void Claim_PaysOnce_ClosesThePopup_AndTheCardCountsDown()
        {
            var m = Menu(); m.StepDaily(0.5f); ClaimAndOk(m);
            Assert.IsNull(m.DailyPopup, "OK closes the pop-up"); Assert.AreEqual(100, Coins); Assert.AreEqual("100", m.coinsText.text); Assert.IsFalse(m.readyBadge.activeSelf); Assert.IsFalse(m.dailyBadge.transform.parent.gameObject.activeSelf);
            Assert.IsTrue(m.nextRewardText.gameObject.activeSelf); Assert.AreEqual("NEXT REWARD IN 06:00:00", m.nextRewardText.text);
            _now = _now.AddSeconds(61); m.StepDaily(0.5f); Assert.AreEqual("NEXT REWARD IN 05:58:59", m.nextRewardText.text, "live"); Assert.IsNull(m.DailyPopup, "not claimable: nothing opens"); Assert.AreEqual(2, new DailyRewardService(_save, 1).StreakDay);
        }

        [Test] public void WhenTheCountdownEnds_OnTheMenu_ItOpensAtThatMoment()
        {
            var m = Menu(); m.StepDaily(0.5f); ClaimAndOk(m);
            _now = new DateTime(2026, 12, 26, 23, 59, 59); m.StepDaily(0.5f); Assert.IsNull(m.DailyPopup); Assert.AreEqual("NEXT REWARD IN 00:00:01", m.nextRewardText.text);
            _now = new DateTime(2026, 12, 27, 0, 0, 0); m.StepDaily(0.1f); Assert.IsNotNull(m.DailyPopup); Assert.IsTrue(m.readyBadge.activeSelf); Assert.IsFalse(m.nextRewardText.gameObject.activeSelf); ClaimAndOk(m); Assert.AreEqual(300, Coins, "day 1 + day 2");
        }

        [Test] public void ClosedWithoutClaiming_StaysClosed_ShowsReady_UntilTheMenuAppearsAgain()
        {
            var m = Menu(); m.StepDaily(0.5f); m.DailyPopup.backButton.Click(); Assert.IsNull(m.DailyPopup); Assert.IsTrue(m.readyBadge.activeSelf);
            for (int i = 0; i < 50; i++) m.StepDaily(1f); Assert.IsNull(m.DailyPopup, "no loop");
            m.OnHidden(); m.StepDaily(1f); Assert.IsNull(m.DailyPopup); m.OnShown(); m.StepDaily(0.5f); Assert.IsNotNull(m.DailyPopup, "the menu appeared again");
            Assert.IsTrue(m.OnBack(), "Android back"); Assert.IsNull(m.DailyPopup); Assert.IsFalse(m.QuitPopupOpen);
        }

        [Test] public void NothingOpens_WhileAnotherPopupIsOpen_ASceneLoads_OrTheMenuIsNotShowing()
        {
            var hidden = Menu(null, false); hidden.StepDaily(5f); Assert.IsNull(hidden.DailyPopup, "in a drive or on another screen the menu is not showing");
            var loader = new FakeLoader { Busy = true }; var m = Menu(loader); m.StepDaily(1f); Assert.IsNull(m.DailyPopup, "a scene is loading"); loader.Busy = false;
            m.OnBack(); Assert.IsTrue(m.QuitPopupOpen); m.StepDaily(1f); Assert.IsNull(m.DailyPopup, "QUIT GAME? is open"); m.OnBack(); m.StepDaily(1f); Assert.IsNotNull(m.DailyPopup);
        }

        [Test] public void TheCard_OpensThePopupByHand_AlsoAfterAClaim_WithTheSameCountdown()
        {
            var m = Menu(); m.dailyButton.Click(); Assert.IsNotNull(m.DailyPopup); m.DailyPopup.GoBack(); m.StepDaily(1f); Assert.IsNull(m.DailyPopup, "opened by hand counts for this period");
            m.dailyButton.Click(); ClaimAndOk(m); m.dailyButton.Click(); Assert.IsFalse(m.DailyPopup.claimButton.Interactable); Assert.AreEqual(m.nextRewardText.text, m.DailyPopup.subtitleText.text); Assert.IsFalse(m.DailyPopup.Claim()); Assert.AreEqual(100, Coins);
        }

        [Test] public void Popup_AndMenuTogether_NeverPassTheShimmerLimit()
        {
            var m = Menu(); foreach (var b in m.ShimmerButtons) b.shimmer.Register(); Assert.AreEqual(3, UIShimmer.ActiveCount);
            m.StepDaily(0.5f); Assert.AreEqual(0, UIShimmer.ActiveCount, "the menu gives its places to the pop-up"); foreach (var s in m.DailyPopup.GetComponentsInChildren<UIShimmer>()) { s.Register(); Assert.IsFalse(s.Refused, s.name); s.Unregister(); }
            m.DailyPopup.GoBack(); Assert.AreEqual(3, UIShimmer.ActiveCount); foreach (var b in m.ShimmerButtons) Assert.IsTrue(b.shimmer.IsRegistered);
        }

        [Test] public void Prompter_FiresOncePerPeriod()
        {
            var p = new DailyRewardPrompter(); Assert.IsFalse(p.Step(9f, true, 1, false), "menu not showing"); p.MenuAppeared(); Assert.IsFalse(p.Step(0.39f, true, 1, false)); Assert.IsTrue(p.Step(0.02f, true, 1, false)); Assert.IsFalse(p.Step(9f, true, 1, false)); Assert.IsFalse(p.Step(9f, false, 2, false)); Assert.IsFalse(p.Step(9f, true, 2, true)); Assert.IsTrue(p.Step(0f, true, 2, false), "the next reward");
        }

        [Test] public void ClockMovedBack_NeverAllowsAnEarlyClaim_AndTheCountdownComesFromTheSavedDate()
        {
            var svc = new DailyRewardService(_save, 1); Assert.IsNull(svc.NextClaimTime); Assert.Greater(svc.Claim(), 0); var next = new DateTime(2026, 12, 27); Assert.AreEqual(next, svc.NextClaimTime);
            foreach (double minutes in new[] { -4.0, -6.0, -60.0, -60 * 24 * 3.0, -60 * 24 * 400.0 })
            {
                _now = new DateTime(2026, 12, 26, 18, 0, 0).AddMinutes(minutes); var again = new DailyRewardService(_save, 1);   // a restarted game
                Assert.IsFalse(again.Peek().claimable, "moved by " + minutes); Assert.AreEqual(0, again.Claim()); Assert.AreEqual(next, again.NextClaimTime, "still the saved time"); Assert.AreEqual(next - _now, again.TimeToNext);
            }
            _now = next.AddSeconds(-1); Assert.IsFalse(new DailyRewardService(_save, 1).Peek().claimable); _now = next; Assert.IsTrue(new DailyRewardService(_save, 1).Peek().claimable); Assert.AreEqual(TimeSpan.Zero, new DailyRewardService(_save, 1).TimeToNext);
        }

        [Test] public void CountdownText_Format()
        {
            Assert.AreEqual("NEXT REWARD IN 23:59:59", DailyRewardService.CountdownText(new TimeSpan(23, 59, 59))); Assert.AreEqual("NEXT REWARD IN 00:00:01", DailyRewardService.CountdownText(TimeSpan.FromMilliseconds(20))); Assert.AreEqual("NEXT REWARD IN 00:00:00", DailyRewardService.CountdownText(TimeSpan.FromSeconds(-5))); Assert.AreEqual("NEXT REWARD IN 49:05:00", DailyRewardService.CountdownText(new TimeSpan(2, 1, 5, 0)));
        }

        [Test] public void SavedMenu_HasThePopup_AndNothingOfSpin_AndGarageIsTheFirstRow()
        {
            var m = Prefab.GetComponent<MainMenuScreen>(); Assert.IsNotNull(m.dailyPopupPrefab); Assert.IsNotNull(m.nextRewardText);
            Assert.IsFalse(Prefab.GetComponentsInChildren<Transform>(true).Any(t => t.name.ToUpperInvariant().Contains("SPIN"))); Assert.IsFalse(Prefab.GetComponentsInChildren<TextMeshProUGUI>(true).Any(t => t.text.ToUpperInvariant().Contains("SPIN")));
            Assert.IsFalse(Enum.GetNames(typeof(IconId)).Any(n => n.Contains("Spin"))); Assert.IsFalse(File.Exists("Assets/_Project/Art/Icons/icon_spin_wheel.png")); Assert.IsFalse(File.Exists("Assets/_Project/Art/UI/Menu/menu_spin_strip.png"));
            var g = (RectTransform)m.garageButton.transform; var d = (RectTransform)m.dailyButton.transform; Assert.AreEqual(g.anchorMin, d.anchorMin); Assert.AreEqual(130f, g.anchoredPosition.y - d.anchoredPosition.y, 0.01f, "GARAGE right above DAILY REWARD (PROMPT_73)");
        }

        [Test] public void Popup_HasNoAds()   // PROMPT_65 removed both slots of Daily Reward
        {
            var m = Menu(); m.StepDaily(0.5f); Assert.AreEqual(0, m.DailyPopup.GetComponentsInChildren<AdSlot>(true).Length); Assert.AreEqual(0, m.GetComponentsInChildren<AdSlot>(true).Length);
        }
    }
}
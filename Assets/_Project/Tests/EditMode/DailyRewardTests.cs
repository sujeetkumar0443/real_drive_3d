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
using UnityEngine.UI;

namespace RealDrive.Tests
{
    public class DailyRewardTests
    {
        string _dir;
        DateTime _now;
        readonly List<GameObject> _made = new List<GameObject>();

        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; return true; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_daily_" + Guid.NewGuid().ToString("N")); _now = new DateTime(2026, 12, 21, 10, 0, 0); DailyFlow.ResetToDefault(); UIShimmer.ResetForTests(); LoadingFlow.Target = SceneNames.MainMenu; }
        [TearDown]
        public void TearDown()
        {
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
            DailyFlow.ResetToDefault(); UIShimmer.ResetForTests(); LoadingFlow.Target = SceneNames.MainMenu;
        }

        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");
        DailyRewardService Svc(ISaveService save, Action<int> coins = null) => new DailyRewardService(save, 1, () => _now, coins);
        void Advance(double days) { _now = _now.AddDays(days); }

        Transform Host(float w = 1920f, float h = 1080f)
        {
            var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host);
            var rt = (RectTransform)host.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(w, h);
            return host.transform;
        }

        DailyRewardScreen MakeScreen(DailyRewardService svc, ISceneLoader loader, float w = 1920f, float h = 1080f)
        {
            var s = DailyRewardScreen.Build(Theme(), Host(w, h)); s.Bind(svc, loader); s.fit.Apply(); return s;
        }

        /// <summary>A service that is on `day` today (consecutive claims ending yesterday).</summary>
        DailyRewardService OnDay(ISaveService save, int day, Action<int> coins = null)
        {
            var svc = Svc(save, coins); var today = _now;
            for (int d = 1; d < day; d++) { _now = today.AddDays(d - day); Assert.Greater(svc.Claim(), 0); }
            _now = today; return svc;
        }

        static Rect WorldRect(RectTransform rt)
        {
            var c = new Vector3[4]; rt.GetWorldCorners(c);
            return Rect.MinMaxRect(Mathf.Min(c[0].x, c[2].x), Mathf.Min(c[0].y, c[2].y), Mathf.Max(c[0].x, c[2].x), Mathf.Max(c[0].y, c[2].y));
        }

        // ---------------------------------------------------------------- service rules
        [Test] public void RewardTable_HasTheSevenValues()
        {
            CollectionAssert.AreEqual(new[] { 100, 200, 300, 500, 750, 1000, 1500 }, DailyRewardService.Rewards);
            Assert.AreEqual(1500, DailyRewardService.RewardFor(7)); Assert.AreEqual(100, DailyRewardService.RewardFor(0), "clamped"); Assert.AreEqual(1500, DailyRewardService.RewardFor(9));
        }

        [Test] public void NewProfile_Day1_IsClaimable_AndPeekChangesNothing()
        {
            var svc = Svc(new SaveService(_dir)); var a = svc.Peek(); var b = svc.Peek();
            Assert.AreEqual(1, a.day); Assert.AreEqual(100, a.reward); Assert.IsTrue(a.claimable); Assert.IsFalse(a.claimedToday); Assert.AreEqual(a.day, b.day); Assert.IsFalse(svc.FreeCarUnlocked);
        }

        [Test] public void Claim_PaysCoins_ThenNotClaimableToday_EvenAfterRestart()
        {
            var save = new SaveService(_dir); int coins = 0; var svc = Svc(save, c => coins += c);
            Assert.AreEqual(100, svc.Claim()); Assert.AreEqual(100, coins);
            var st = svc.Peek(); Assert.IsFalse(st.claimable); Assert.IsTrue(st.claimedToday); Assert.AreEqual(1, st.day, "today's card is still Day 1");
            Assert.AreEqual(0, svc.Claim(), "second claim pays nothing"); Assert.AreEqual(100, coins);
            Advance(0.5); Assert.IsFalse(Svc(save).Peek().claimable, "same calendar day after a restart");
        }

        [Test] public void NextDay_Claim_Advances()
        {
            var svc = Svc(new SaveService(_dir)); svc.Claim(); Advance(1);
            var st = svc.Peek(); Assert.IsTrue(st.claimable); Assert.AreEqual(2, st.day); Assert.AreEqual(200, svc.Claim());
            Advance(1); Assert.AreEqual(300, svc.Claim());
        }

        [Test] public void OneMissedDay_KeepsTheStreak_TwoOrMoreResetToDay1()
        {
            var save = new SaveService(_dir); var svc = OnDay(save, 3);
            Assert.AreEqual(3, svc.Peek().day); svc.Claim(); Advance(2);
            Assert.AreEqual(4, svc.Peek().day, "one missed day is forgiven");
            svc.Claim(); Advance(3);   // two whole days missed
            var st = svc.Peek(); Assert.IsTrue(st.claimable); Assert.AreEqual(1, st.day); Assert.AreEqual(100, svc.Claim());
            Advance(10); Assert.AreEqual(1, svc.Peek().day, "a long break also restarts");
        }

        [Test] public void Day7_PaysCarAndCoins_ThenWrapsToDay1()
        {
            var save = new SaveService(_dir); int coins = 0; var svc = OnDay(save, 7, c => coins += c);
            var st = svc.Peek(); Assert.AreEqual(7, st.day); Assert.AreEqual(1500, st.reward); Assert.IsTrue(st.FreeCar); Assert.IsFalse(svc.FreeCarUnlocked);
            Assert.AreEqual(1500, svc.Claim()); Assert.IsTrue(svc.FreeCarUnlocked); Assert.IsTrue(Svc(save).FreeCarUnlocked, "saved");
            Advance(1); st = svc.Peek(); Assert.AreEqual(1, st.day, "wrapped"); Assert.AreEqual(100, st.reward); Assert.IsFalse(st.FreeCar);
            Assert.IsTrue(Svc(save).FreeCarUnlocked, "the car stays unlocked");
        }

        [Test] public void ClockTurnedBack_IsNotClaimable()
        {
            var svc = Svc(new SaveService(_dir)); svc.Claim(); Advance(1); svc.Claim();
            Advance(-5); Assert.IsFalse(svc.Peek().claimable); Assert.AreEqual(0, svc.Claim());
            Advance(5); Assert.IsFalse(svc.Peek().claimable, "same day as the last claim");
            Advance(1); Assert.IsTrue(svc.Peek().claimable);
        }

        [Test] public void Streaks_ArePerProfile_AndResetClearsThem()
        {
            var save = new SaveService(_dir); var a = new DailyRewardService(save, 1, () => _now); var b = new DailyRewardService(save, 2, () => _now);
            a.Claim(); Assert.IsFalse(a.Peek().claimable); Assert.IsTrue(b.Peek().claimable);
            a.Reset(); Assert.IsTrue(new DailyRewardService(save, 1, () => _now).Peek().claimable, "F7 clears the streak"); Assert.AreEqual(1, a.Peek().day);
        }

        [Test] public void Coins_ReachTheProfileProgress()
        {
            var save = new SaveService(_dir); var store = new ProgressStore(save, ProfileService.ProgressKey(1));
            var svc = Svc(save, store.AddCoins); svc.Claim(); Assert.AreEqual(100, store.Coins); Assert.AreEqual(100, new ProgressStore(save, ProfileService.ProgressKey(1)).Coins, "saved");
        }

        // ---------------------------------------------------------------- flow
        [Test] public void Flow_FreshInstall_GoesCountry_Profile_Gender_MainMenu()
        {
            var save = new SaveService(_dir); var profiles = new ProfileService(save); var country = new CountryService(save);
            Assert.AreEqual(SceneNames.Country, ProfileFlow.EntryScene(profiles, country));
            country.Set("DE"); Assert.AreEqual(SceneNames.Profile, ProfileFlow.EntryScene(profiles, country));
            NameError err; profiles.Create("A", 0, out err); profiles.Select(1);
            Assert.AreEqual(SceneNames.Gender, ProfileFlow.EntryScene(profiles, country), "claimable reward must not interrupt the flow");
            profiles.SetGender(1, Gender.Male);
            Assert.AreEqual(SceneNames.MainMenu, ProfileFlow.EntryScene(profiles, country));
        }

        [Test] public void Flow_ReturningPlayerWithClaimableReward_GoesStraightToMainMenu()
        {
            var save = new SaveService(_dir); var profiles = new ProfileService(save); var country = new CountryService(save);
            country.Set("DE"); NameError err; profiles.Create("A", 0, out err); profiles.Select(1); profiles.SetGender(1, Gender.Male);
            Assert.IsTrue(DailyRewardService.IsClaimable(profiles, save), "a reward is claimable");
            Assert.AreEqual(SceneNames.MainMenu, ProfileFlow.EntryScene(profiles, country));
            Assert.AreEqual(SceneNames.MainMenu, ProfileFlow.SceneAfterPlay(profiles.Current), "profile PLAY");
            var loader = new FakeLoader(); var host = Host();
            var g = GenderScreen.Build(Theme(), host); g.Bind(profiles, loader); g.Select(Gender.Female); Assert.IsTrue(g.Continue());
            Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target, "Gender done");
        }

        [Test] public void Flow_BuildSettingsOrder_GenderDailyRewardMainMenu()
        {
            var names = EditorBuildSettings.scenes.Select(s => Path.GetFileNameWithoutExtension(s.path)).ToList();
            int g = names.IndexOf(SceneNames.Gender), d = names.IndexOf(SceneNames.DailyReward), m = names.IndexOf(SceneNames.MainMenu);
            Assert.GreaterOrEqual(g, 0); Assert.AreEqual(g + 1, d); Assert.AreEqual(d + 1, m);
        }

        [Test] public void MainMenu_DailyCard_AlwaysOpensTheScreen_AndReadyBadgeFollowsClaimable()
        {
            var save = new SaveService(_dir); var profiles = new ProfileService(save); NameError err; profiles.Create("A", 0, out err); profiles.Select(1);
            var loader = new FakeLoader(); var host = Host(); var m = MainMenuScreen.Build(Theme(), host); m.Bind(profiles, save, loader);
            Assert.IsTrue(m.readyBadge.activeSelf, "claimable on a new profile");
            m.dailyButton.Click(); Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.DailyReward, LoadingFlow.Target); Assert.IsTrue(DailyFlow.OpenedFromMenu);
            new DailyRewardService(save, 1, () => DateTime.Now).Claim(); m.Refresh();
            Assert.IsFalse(m.readyBadge.activeSelf, "READY! only while claimable");
            loader.Loaded = null; LoadingFlow.Target = SceneNames.MainMenu; m.dailyButton.Click(); Assert.AreEqual(SceneNames.DailyReward, LoadingFlow.Target, "still allowed when already claimed");
        }

        // ---------------------------------------------------------------- screen
        [Test] public void Cards_ShowTheRightState_ForEveryStreakDay()
        {
            for (int day = 1; day <= 7; day++)
            {
                _now = new DateTime(2026, 12, 21); var save = new SaveService(Path.Combine(_dir, "d" + day));
                var s = MakeScreen(OnDay(save, day), null);
                for (int d = 1; d <= 7; d++)
                {
                    var want = d < day ? DayState.Claimed : d == day ? DayState.Today : DayState.Upcoming;
                    Assert.AreEqual(want, s.cards[d - 1].state, "day " + d + " when today is day " + day);
                    Assert.AreEqual(want == DayState.Claimed, s.cards[d - 1].tick.gameObject.activeSelf); Assert.AreEqual(want == DayState.Today, s.cards[d - 1].todayTag.activeSelf);
                    Assert.AreEqual(want == DayState.Today, s.cards[d - 1].glow.gameObject.activeSelf);
                }
                Assert.IsTrue(s.claimButton.Interactable); Assert.AreEqual("CLAIM", s.claimButton.label.text);
            }
        }

        [Test] public void Cards_HaveTheRewardsAndIcons()
        {
            var s = MakeScreen(Svc(new SaveService(_dir)), null);
            string[] amounts = { "+100", "+200", "+300", "+500", "+750", "+1000" };
            for (int i = 0; i < 6; i++) { Assert.AreEqual(amounts[i], s.cards[i].amount.text); Assert.AreEqual("DAY 0" + (i + 1), s.cards[i].header.text); }
            Assert.AreSame(IconLibrary.Get(IconId.Coin), s.cards[0].icon.sprite); Assert.AreSame(IconLibrary.Get(IconId.Coin), s.cards[2].icon.sprite);
            Assert.AreSame(IconLibrary.Get(IconId.CoinBag), s.cards[3].icon.sprite); Assert.AreSame(IconLibrary.Get(IconId.CoinBag), s.cards[5].icon.sprite);
            var d7 = s.cards[6]; Assert.IsTrue(d7.IsWide); Assert.AreEqual(533f, ((RectTransform)d7.transform).sizeDelta.x); Assert.AreEqual("+1500", d7.amount2.text); Assert.AreEqual("+ FREE CAR!", d7.freeCarText.text);
            Assert.AreSame(IconLibrary.Get(IconId.CarGarage), d7.icon.sprite); Assert.AreSame(IconLibrary.Get(IconId.CoinBag), d7.icon2.sprite); Assert.IsTrue(d7.offerTag.activeSelf);
            Assert.AreEqual(1180f, s.panel.sizeDelta.x); Assert.AreEqual(860f, s.panel.sizeDelta.y);
            Assert.AreEqual(new Vector2(40f + 3 * 283f, -178f), ((RectTransform)s.cards[3].transform).anchoredPosition); Assert.AreEqual(((RectTransform)s.cards[2].transform).anchoredPosition.x, ((RectTransform)s.cards[6].transform).anchoredPosition.x, "Day 7 spans columns 3 and 4");
        }

        [Test] public void Claim_ShowsPopup_PaysAtOnce_OkMarksClaimed_AndContinuesToMainMenu()
        {
            var save = new SaveService(_dir); var store = new ProgressStore(save, ProfileService.ProgressKey(1)); var loader = new FakeLoader();
            var s = MakeScreen(OnDay(save, 3, store.AddCoins), loader);
            Assert.IsTrue(s.Claim()); Assert.IsTrue(s.PopupOpen); Assert.AreEqual(300, s.popup.Amount); Assert.AreEqual(100 + 200 + 300, new ProgressStore(save, ProfileService.ProgressKey(1)).Coins, "days 1+2 (setup) and day 3 are in the profile at once");
            Assert.IsFalse(s.claimButton.Interactable, "no double claim"); Assert.IsFalse(s.Claim());
            Assert.IsFalse(s.popup.freeCarText.gameObject.activeSelf); Assert.IsFalse(s.popup.car.gameObject.activeSelf);
            s.popup.Finish(); Assert.AreEqual("+300", s.popup.amountText.text);
            Assert.AreEqual(DayState.Today, s.cards[2].state, "not yet: OK first");
            LoadingFlow.Target = SceneNames.Gender; s.popup.okButton.Click();
            Assert.IsFalse(s.PopupOpen); Assert.AreEqual(DayState.Claimed, s.cards[2].state); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target, "flow: OK continues to the Main Menu");
        }

        [Test] public void Ok_FromTheMenu_StaysOnTheScreen()
        {
            var save = new SaveService(_dir); var loader = new FakeLoader(); DailyFlow.OpenedFromMenu = true;
            var s = MakeScreen(Svc(save), loader); s.Claim(); s.popup.Close();
            Assert.IsNull(loader.Loaded); Assert.AreEqual(DayState.Claimed, s.cards[0].state);
        }

        [Test] public void Day7Popup_ShowsTheCar_AndFreeCarText()
        {
            var save = new SaveService(_dir); var s = MakeScreen(OnDay(save, 7), new FakeLoader());
            Assert.IsTrue(s.Claim()); Assert.AreEqual(1500, s.popup.Amount); Assert.IsTrue(s.popup.car.gameObject.activeSelf); Assert.IsTrue(s.popup.freeCarText.gameObject.activeSelf); Assert.AreEqual("FREE CAR UNLOCKED!", s.popup.freeCarText.text);
            Assert.AreEqual("YOUR REWARD", s.popup.titleText.text);
            Assert.IsTrue(new DailyRewardService(save, 1, () => _now).FreeCarUnlocked);
        }

        [Test] public void CountUp_ReachesTheAmount_AndStops()
        {
            var s = MakeScreen(Svc(new SaveService(_dir)), null); s.Claim();
            Assert.IsTrue(s.popup.Counting); s.popup.Finish(); Assert.IsFalse(s.popup.Counting); Assert.IsFalse(s.popup.enabled, "no Update while idle");
        }

        [Test] public void Claim_IsDisabled_WhenAlreadyClaimed_AndSaysComeBackTomorrow()
        {
            var save = new SaveService(_dir); var svc = Svc(save); svc.Claim();
            var s = MakeScreen(svc, null);
            Assert.IsFalse(s.claimButton.Interactable); Assert.AreEqual("COME BACK TOMORROW", s.claimButton.label.text); Assert.IsFalse(s.Claim());
            Assert.AreEqual(DayState.Claimed, s.cards[0].state, "today's card is claimed"); Assert.AreEqual(DayState.Upcoming, s.cards[1].state);
        }

        [Test] public void Back_GoesToMainMenu_AndAndroidBackIsTheSame()
        {
            var loader = new FakeLoader(); var s = MakeScreen(Svc(new SaveService(_dir)), loader);
            s.backButton.Click(); Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
            loader.Loaded = null; LoadingFlow.Target = SceneNames.Gender; Assert.IsTrue(s.OnBack()); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
            s.Claim(); LoadingFlow.Target = SceneNames.Gender; DailyFlow.OpenedFromMenu = true; Assert.IsTrue(s.OnBack()); Assert.IsFalse(s.PopupOpen, "back with the popup open = OK");
        }

        [Test] public void Shimmer_AtMostTwo_OnlyTodayCardAndClaim_AndHonoursTheSwitch()
        {
            var s = MakeScreen(OnDay(new SaveService(_dir), 3), null);
            var all = s.GetComponentsInChildren<UIShimmer>(true);
            Assert.AreEqual(Theme().shimmerEnabled ? 2 : 0, all.Length); Assert.LessOrEqual(all.Length, 2);
            if (all.Length == 2) { Assert.IsTrue(all.Contains(s.cards[2].shimmer)); Assert.IsTrue(all.Contains(s.claimButton.shimmer)); Assert.IsFalse(s.cards[2].shimmer.Suppressed); }
            s.Claim(); s.popup.Close();
            if (s.cards[2].shimmer != null) Assert.IsTrue(s.cards[2].shimmer.Suppressed, "no sweep on a claimed card");
            Assert.IsNull(s.popup.okButton.shimmer);
        }

        [Test] public void Bind_WorksOnAScreenLoadedFromTheSavedPrefab_WhereBuildNeverSetTheTheme()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/DailyRewardScreen.prefab");
            Assert.IsNotNull(prefab, "DailyRewardScreen.prefab missing");
            var go = UnityEngine.Object.Instantiate(prefab, Host()); _made.Add(go);   // like a scene load: the private, non-serialized _theme is null
            var s = go.GetComponent<DailyRewardScreen>(); Assert.IsNotNull(s);
            var save = new SaveService(_dir);
            Assert.DoesNotThrow(() => s.Bind(OnDay(save, 3), new FakeLoader()));
            Assert.IsNotNull(s.cards[2].shimmer, "the TODAY card got its shimmer (theme was resolved)");
            Assert.DoesNotThrow(() => s.cards[0].AddShimmer(null), "AddShimmer(null) returns safely");
        }

        [Test] public void Ok_WorksOnTheSavedPrefab_AndPaysOnlyOnce()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/DailyRewardScreen.prefab");
            var go = UnityEngine.Object.Instantiate(prefab, Host()); _made.Add(go);
            var s = go.GetComponent<DailyRewardScreen>();
            var save = new SaveService(_dir); var store = new ProgressStore(save, ProfileService.ProgressKey(1)); DailyFlow.OpenedFromMenu = true;
            s.Bind(OnDay(save, 3, store.AddCoins), new FakeLoader());
            Assert.IsTrue(s.Claim()); int coins = new ProgressStore(save, ProfileService.ProgressKey(1)).Coins;
            s.popup.okButton.Click();
            Assert.IsFalse(s.PopupOpen, "OK closes the reward"); Assert.AreEqual(DayState.Claimed, s.cards[2].state);
            s.popup.okButton.Click(); Assert.IsFalse(s.Claim());
            Assert.AreEqual(coins, new ProgressStore(save, ProfileService.ProgressKey(1)).Coins, "no double credit");
        }

        [Test] public void Layout_NoAd_AndPanelInPlace_At1920And2400()
        {
            foreach (var (w, h) in new[] { (1920f, 1080f), (2146f, 966f) })
            {
                var s = MakeScreen(Svc(new SaveService(_dir + w)), null, w, h);
                Assert.AreEqual(0, s.GetComponentsInChildren<AdSlot>(true).Length, "PROMPT_65: no ad on Daily Reward");
                var panel = WorldRect(s.panel); var back = WorldRect((RectTransform)s.backButton.transform);
                Assert.IsFalse(back.Overlaps(panel), "back/panel");
                var screen = new Rect(-w / 2f, -h / 2f, w, h);
                foreach (var r in new[] { panel, back }) Assert.IsTrue(screen.Contains(r.min) && screen.Contains(r.max), "inside the screen " + w);
                if (w == 1920f) { Assert.AreEqual(700f - 960f, panel.xMin, 0.01f, "panel x700"); Assert.AreEqual(540f - 140f, panel.yMax, 0.01f, "panel y140"); }
                else Assert.Less(s.fit.Scale, 1f);
                foreach (var c in s.cards) { var r = WorldRect((RectTransform)c.transform); Assert.IsTrue(panel.Contains(r.min) && panel.Contains(r.max), "card " + c.day + " inside the panel at " + w); }
            }
        }
    }
}

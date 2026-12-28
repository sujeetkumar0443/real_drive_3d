using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Results;
using RealDrive.UI;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_60: the Get Coins screen. The saved prefabs are used, the ones the game shows.</summary>
    public class Prompt60Tests
    {
        readonly List<GameObject> _made = new List<GameObject>();
        string _dir; DateTime _now; SaveService _save; ProfileService _profiles; UIScreenManager _screens;

        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; return true; }
        }

        /// <summary>Stands for the ad network that comes later.</summary>
        sealed class TestAds : IRewardedAdService
        {
            public Action Rewarded, Failed; public bool Starts = true; public int Shown;
            public bool IsAvailable => true; public bool IsShowing => Rewarded != null;
            public bool Show(Action onRewarded, Action onFailed) { Shown++; if (!Starts) return false; Rewarded = onRewarded; Failed = onFailed; return true; }
            public void Tick(float dt) { }
        }

        [SetUp] public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "rd_60_" + Guid.NewGuid().ToString("N")); _now = new DateTime(2026, 12, 26, 18, 0, 0); DailyRewardService.Clock = () => _now; UIShimmer.ResetForTests(); RewardedAds.Real = null;
            _save = new SaveService(_dir); _profiles = new ProfileService(_save); _profiles.Create("ALEX", 1, out _); _profiles.Select(1); _profiles.SetLook(1, Gender.Male, 1);
        }
        [TearDown]
        public void TearDown()
        {
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            DailyRewardService.Clock = () => DateTime.Now; RewardedAds.Real = null; UIShimmer.ResetForTests(); LoadingFlow.Target = SceneNames.MainMenu; LevelSession.CurrentLevel = 0;
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        static T Prefab<T>(string name) where T : Component => AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/" + name + ".prefab").GetComponent<T>();
        Transform Host(float w = 1920f, float h = 1080f) { var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host); ((RectTransform)host.transform).sizeDelta = new Vector2(w, h); return host.transform; }
        int Coins => new ProgressStore(_save, ProfileService.ProgressKey(1)).Coins;
        int AdsLeft => new CoinAdRewards(_save, 1).Left;

        GetCoinsScreen Screen(FakeLoader loader = null, float w = 1920f, float h = 1080f)
        { var s = UnityEngine.Object.Instantiate(Prefab<GetCoinsScreen>("GetCoinsScreen"), Host(w, h), false); s.Bind(_profiles, _save, loader ?? new FakeLoader(), null); s.fit.Apply(); return s; }

        /// <summary>The menu in a screen stack without fades, as in the MainMenu scene.</summary>
        MainMenuScreen Menu()
        {
            var go = new GameObject("Screens"); _made.Add(go); _screens = go.AddComponent<UIScreenManager>(); _screens.Duration = 0f;
            var m = UnityEngine.Object.Instantiate(Prefab<MainMenuScreen>("MainMenuScreen"), Host(), false); m.Bind(_profiles, _save, new FakeLoader()); _screens.Push(m, true); return m;
        }

        [Test] public void Menu_SaysWatchAndEarn_AndHasTheScreen()
        {
            var m = Prefab<MainMenuScreen>("MainMenuScreen"); Assert.IsNotNull(m.getCoinsPrefab); var texts = m.GetComponentsInChildren<TextMeshProUGUI>(true).Select(t => t.text).ToArray();
            CollectionAssert.Contains(texts, "GET COINS"); CollectionAssert.Contains(texts, "WATCH AND EARN"); Assert.IsFalse(texts.Any(t => t.Contains("1000")));
            RectTransform title = (RectTransform)m.coinsButton.transform.Find("Title"), icon = (RectTransform)m.coinsButton.transform.Find("Icon"), card = (RectTransform)m.coinsButton.transform; Assert.LessOrEqual(icon.anchoredPosition.x + icon.sizeDelta.x + 10f, title.anchoredPosition.x, "GET COINS keeps clear of the icon"); Assert.LessOrEqual(title.anchoredPosition.x + title.sizeDelta.x, card.sizeDelta.x);
        }

        [Test] public void GetCoins_AndPlus_BothOpenIt_BackAndAndroidBack_ReturnToTheMenu()
        {
            var m = Menu();
            foreach (var b in new[] { m.coinsButton, m.plusButton })
            {
                b.Click(); Assert.IsTrue(m.CoinsOpen, b.name); Assert.AreSame(m.Coins, _screens.Top); Assert.IsTrue(m.Coins.gameObject.activeSelf); Assert.IsFalse(m.gameObject.activeSelf, "the menu is not drawn under it"); Assert.IsFalse(m.toast.IsShowing);
                b.Click(); Assert.AreEqual(2, _screens.Count, "a second tap opens nothing more");
                m.Coins.backButton.Click(); Assert.IsFalse(m.CoinsOpen); Assert.AreSame(m, _screens.Top); Assert.IsTrue(m.gameObject.activeSelf); Assert.IsFalse(m.Coins.gameObject.activeSelf);
            }
            m.plusButton.Click(); Assert.IsTrue(_screens.Back(true)); Assert.AreSame(m, _screens.Top, "Android back"); Assert.IsFalse(m.QuitPopupOpen); Assert.AreEqual(1, _screens.Count);
        }

        [Test] public void Watch_WithoutAnAdNetwork_NoButton_SaysSo_PaysNothing_UsesNoAd()
        {
            Assert.IsInstanceOf<NoRewardedAdService>(RewardedAds.Real, "also in the editor: never the fake ad that pays"); var s = Screen(); Assert.IsFalse(s.watchButton.gameObject.activeSelf, "PROMPT_65: no ads, no button"); Assert.AreEqual("AD NOT AVAILABLE YET", s.adLeft.text);
            for (int i = 0; i < 7; i++) { s.toast.Hide(); Assert.IsFalse(s.Watch()); Assert.IsTrue(s.toast.IsShowing); Assert.AreEqual("AD NOT AVAILABLE YET", s.toast.text.text); Assert.IsFalse(s.note.activeSelf, "the hint line makes room"); }
            Assert.AreEqual(0, Coins); Assert.AreEqual("0", s.coinsText.text); Assert.AreEqual(5, AdsLeft); Assert.IsFalse(s.AdPending); Assert.IsFalse(s.PopupOpen);
            Assert.IsFalse(_save.TryLoad(CoinAdRewards.KeyPrefix + 1, out CoinAdData _), "nothing saved");
        }

        [Test] public void Watch_WithARealAd_Pays250_FiveTimesADay_AndAgainTheNextDay()
        {
            var ads = new TestAds(); RewardedAds.Real = ads; var s = Screen(); Assert.IsTrue(s.watchButton.gameObject.activeSelf);
            for (int i = 1; i <= 5; i++)
            {
                s.watchButton.Click(); Assert.IsTrue(s.AdPending); Assert.IsFalse(s.watchButton.Interactable); Assert.AreEqual(250 * (i - 1), Coins, "not before the ad was watched"); Assert.AreEqual(6 - i, AdsLeft);
                ads.Rewarded(); ads.Rewarded(); Assert.AreEqual(250 * i, Coins, "once, also when the network reports twice"); Assert.AreEqual(5 - i, AdsLeft); Assert.IsTrue(s.PopupOpen); Assert.AreEqual(250, s.popup.Amount); s.popup.okButton.Click(); Assert.AreEqual((250 * i).ToString("N0"), s.coinsText.text);
            }
            Assert.AreEqual("0 OF 5 LEFT TODAY", s.adLeft.text); Assert.IsFalse(s.watchButton.Interactable); s.watchButton.Click(); Assert.IsFalse(s.Watch()); Assert.AreEqual(5, ads.Shown); Assert.AreEqual(1250, Coins);
            _now = _now.AddDays(1); s.Refresh(); Assert.AreEqual("5 OF 5 LEFT TODAY", s.adLeft.text); Assert.IsTrue(s.watchButton.Interactable);
        }

        [Test] public void Watch_AFailedOrRefusedAd_PaysNothing_AndCanBeTriedAgain()
        {
            var ads = new TestAds(); RewardedAds.Real = ads; var s = Screen(); s.watchButton.Click(); ads.Failed(); Assert.IsFalse(s.AdPending); Assert.IsTrue(s.toast.IsShowing); Assert.IsTrue(s.watchButton.Interactable);
            ads.Starts = false; Assert.IsFalse(s.Watch()); Assert.IsFalse(s.AdPending); Assert.IsTrue(s.watchButton.Interactable); Assert.AreEqual(0, Coins); Assert.AreEqual(5, AdsLeft);
        }

        [Test] public void AdCounter_SurvivesARestart_IsPerDriver_AndAClockTurnedBackGivesNothing()
        {
            for (int i = 0; i < 5; i++) Assert.AreEqual(250, new CoinAdRewards(_save, 1).Grant(), "each time a restarted game"); Assert.AreEqual(0, new CoinAdRewards(_save, 1).Grant()); Assert.AreEqual(5, new CoinAdRewards(_save, 2).Left);
            foreach (int days in new[] { -1, -30, -400 }) { _now = new DateTime(2026, 12, 26).AddDays(days); Assert.AreEqual(0, AdsLeft, days + " days"); Assert.AreEqual(0, new CoinAdRewards(_save, 1).Grant()); }
            _now = new DateTime(2026, 12, 26, 23, 59, 59); Assert.AreEqual(0, AdsLeft); _now = new DateTime(2026, 12, 27); Assert.AreEqual(5, AdsLeft);
            _now = new DateTime(2026, 12, 26); _profiles.Delete(1); Assert.AreEqual(5, AdsLeft, "a new driver in the same slot starts fresh");
        }

        [Test] public void Claim_IsTheExistingDailyReward_AndTheMenuKnowsIt()
        {
            var m = Menu(); m.coinsButton.Click(); var s = m.Coins; Assert.AreEqual("+100", s.dailyAmount.text); Assert.AreEqual("DAY 1 OF 7", s.dailyDay.text); Assert.AreEqual("COME BACK EVERY DAY", s.dailyNote.text);
            s.claimButton.Click(); Assert.AreEqual(100, Coins); Assert.IsTrue(s.PopupOpen); Assert.AreEqual(100, s.popup.Amount); Assert.AreEqual(2, new DailyRewardService(_save, 1).StreakDay); Assert.IsFalse(s.Claim(), "only once");
            Assert.IsTrue(_screens.Back(true)); Assert.IsFalse(s.PopupOpen, "Android back = OK"); Assert.IsTrue(m.CoinsOpen); Assert.AreEqual("100", s.coinsText.text); Assert.IsFalse(s.claimButton.Interactable); Assert.AreEqual("CLAIMED", s.claimButton.label.text); Assert.AreEqual("NEXT REWARD IN 06:00:00", s.dailyNote.text);
            s.backButton.Click(); Assert.AreEqual("100", m.coinsText.text); Assert.IsFalse(m.readyBadge.activeSelf); m.StepDaily(1f); Assert.IsNull(m.DailyPopup); Assert.AreEqual("NEXT REWARD IN 06:00:00", m.nextRewardText.text);
        }

        [Test] public void DailyRewardPopup_DoesNotOpen_OverGetCoins_NorRightAfterIt()
        {
            var m = Menu(); m.coinsButton.Click(); m.StepDaily(2f); Assert.IsNull(m.DailyPopup); m.Coins.GoBack(); m.StepDaily(2f); Assert.IsNull(m.DailyPopup, "the player just saw CLAIM"); Assert.IsTrue(m.readyBadge.activeSelf);
            m.OnHidden(); m.OnShown(); m.StepDaily(1f); Assert.IsNotNull(m.DailyPopup, "the next visit asks as before");
        }

        [Test] public void AdAndDaily_OnOneVisit_KeepEachOthersCoins()
        {
            new ProgressStore(_save, ProfileService.ProgressKey(1)).AddCoins(12450); var ads = new TestAds(); RewardedAds.Real = ads; var s = Screen(); Assert.AreEqual(12450.ToString("N0"), s.coinsText.text);
            s.watchButton.Click(); ads.Rewarded(); s.popup.Close(); s.claimButton.Click(); s.popup.Close(); s.watchButton.Click(); ads.Rewarded(); Assert.AreEqual(12450 + 250 + 100 + 250, Coins);
        }

        [Test] public void DaySeven_UnlocksTheFreeCar_LikeTheDailyReward()
        {
            for (int d = 0; d < 6; d++) { new DailyRewardService(_save, 1).Claim(); _now = _now.AddDays(1); }
            var s = Screen(); Assert.AreEqual("+" + 1500.ToString("N0"), s.dailyAmount.text); Assert.AreEqual("DAY 7 OF 7", s.dailyDay.text); s.claimButton.Click(); Assert.IsTrue(s.popup.freeCarText.gameObject.activeSelf); Assert.IsTrue(new DailyRewardService(_save, 1).FreeCarUnlocked);
        }

        [Test] public void Play_OpensLevelSelection_InTaxiMode()
        {
            var l = new FakeLoader(); var s = Screen(l); s.playButton.Click(); Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.LevelSelection, LoadingFlow.Target); Assert.AreEqual(GameMode.TaxiMissions, GameModeService.Current);
        }

        [Test] public void Texts_AreTheApprovedOnes_AndTheLevelAmountIsReal()
        {
            Assert.AreEqual(250, CoinAdRewards.CoinsPerAd); Assert.AreEqual(5, CoinAdRewards.AdsPerDay); var s = Screen(); var texts = s.GetComponentsInChildren<TextMeshProUGUI>(true).Select(t => t.text).ToArray();
            foreach (var want in new[] { "FREE COINS", "WATCH AD", "+250", "WATCH A SHORT VIDEO", "AD NOT AVAILABLE YET", "WATCH", "DAILY REWARD", "COME BACK EVERY DAY", "CLAIM", "PLAY A TAXI LEVEL", "MORE STARS, MORE COINS", "HAPPY PASSENGERS PAY A BONUS", "PLAY", "USE COINS IN THE GARAGE TO BUY NEW CARS" }) CollectionAssert.Contains(texts, want);
            Assert.AreEqual(930, GetCoinsScreen.BestLevelCoins()); Assert.AreEqual("UP TO +930", s.levelAmount.text); Assert.IsFalse(texts.Any(t => t.Contains("$") || t.ToUpperInvariant().Contains("SPIN")));
        }

        [TestCase(1920f, 1080f)] [TestCase(2147f, 966f)] [TestCase(1662f, 1247f)]
        public void Layout_NothingOverlaps_OnEveryScreenShape(float w, float h)
        {
            var s = Screen(null, w, h); Canvas.ForceUpdateCanvases(); s.fit.Apply();
            Rect World(Transform c) { var v = new Vector3[4]; ((RectTransform)c).GetWorldCorners(v); return Rect.MinMaxRect(v[0].x, v[0].y, v[2].x, v[2].y); }
            var cards = new[] { s.watchButton, s.claimButton, s.playButton }.Select(b => World(b.transform.parent)).ToArray(); var host = World(s.transform.parent); var bar = World(s.backButton.transform); var note = World(s.fit.targets[0].Find("Note"));
            for (int i = 0; i < 3; i++) { Assert.GreaterOrEqual(cards[i].xMin, host.xMin); Assert.LessOrEqual(cards[i].xMax, host.xMax); Assert.LessOrEqual(cards[i].yMax, bar.yMin, "under BACK and the balance"); Assert.GreaterOrEqual(cards[i].yMin, note.yMax); if (i > 0) Assert.Greater(cards[i].xMin, cards[i - 1].xMax); }
            Assert.GreaterOrEqual(note.yMin, host.yMin); Assert.LessOrEqual(World(s.toast.transform).yMax, cards[0].yMin, "the message covers no button");
            Rect title = World(s.titleText.transform), back = World(s.backButton.transform), pill = World(s.coinsText.transform.parent); Assert.Less(back.xMax, title.xMin); Assert.Less(title.xMax, pill.xMin);
        }

        [Test] public void Prefab_IsCheap_NoShimmer_TwoTextMaterials()
        {
            var p = Prefab<GetCoinsScreen>("GetCoinsScreen"); Assert.AreEqual(0, p.GetComponentsInChildren<UIShimmer>(true).Length); Assert.AreEqual(0, p.GetComponentsInChildren<UnityEngine.UI.LayoutGroup>(true).Length);
            var s = Screen(); Assert.AreEqual(2, s.GetComponentsInChildren<TextMeshProUGUI>(false).Select(t => t.fontSharedMaterial).Distinct().Count(), "the body text and the metal title");   // hidden texts load their material only when they appear
            s.watchButton.Click(); s.claimButton.Click(); Assert.AreEqual(2, s.GetComponentsInChildren<TextMeshProUGUI>(false).Select(t => t.fontSharedMaterial).Distinct().Count(), "also with the reward window");
        }
    }
}
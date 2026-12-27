using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.UI;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    public class MainMenuTests
    {
        string _dir; GameObject _host;
        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public int Calls; public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; Calls++; return true; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_mm_" + Guid.NewGuid().ToString("N")); ProfileFlow.ResetToDefault(); MainMenuFlow.ResetToDefault(); UIShimmer.ResetForTests(); AppLinks.ResetForTests(); }
        [TearDown]
        public void TearDown()
        {
            if (_host != null) UnityEngine.Object.DestroyImmediate(_host);
            MainMenuFlow.ResetToDefault(); UIShimmer.ResetForTests(); AppLinks.ResetForTests();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }

        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");

        MainMenuScreen Make(FakeLoader loader, string name = "ALEX", Gender g = Gender.Male, int look = 2)
        {
            var save = new SaveService(_dir); var profiles = new ProfileService(save);
            var e = profiles.Create(name, 2, out _); profiles.Select(e.id); profiles.SetLook(e.id, g, look);
            _host = new GameObject("H", typeof(RectTransform));
            var s = MainMenuScreen.Build(Theme(), _host.transform);
            s.Bind(profiles, save, loader);
            return s;
        }

        [Test] public void AllButtons_Exist_WithTheRightTexts()
        {
            var s = Make(new FakeLoader());
            foreach (var b in new[] { s.playButton, s.backButton, s.plusButton, s.dailyButton, s.coinsButton, s.garageButton, s.settingsButton, s.privacyButton, s.rateButton }) Assert.IsNotNull(b);
            string All() => string.Join("|", s.GetComponentsInChildren<TextMeshProUGUI>(true).Select(t => t.text));
            foreach (var want in new[] { "START", "DAILY\nREWARD", "READY!", "GET COINS", "FREE COINS", "SELECT YOUR CAR", "GARAGE", "SETTINGS", "PRIVACY", "RATE US", "MAIN MENU" })
                StringAssert.Contains(want, All());
            Assert.AreEqual("START", s.playButton.label.text);
            Assert.AreEqual("SETTINGS", s.settingsButton.label.text); Assert.AreEqual("PRIVACY", s.privacyButton.label.text); Assert.AreEqual("RATE US", s.rateButton.label.text);
        }

        [Test] public void ThereIsNoMoreGamesButton()
        {
            var s = Make(new FakeLoader());
            Assert.IsFalse(s.GetComponentsInChildren<TextMeshProUGUI>(true).Any(t => t.text.ToUpperInvariant().Contains("MORE GAMES")));
            Assert.IsFalse(s.GetComponentsInChildren<Transform>(true).Any(t => t.name.ToUpperInvariant().Contains("MOREGAMES")));
        }

        [Test] public void ThereIsNoStoreButton_AndTheLeftColumnIsCentred()
        {
            var s = Make(new FakeLoader());
            Assert.IsFalse(s.GetComponentsInChildren<TextMeshProUGUI>(true).Any(t => t.text.ToUpperInvariant().Contains("STORE")));
            Assert.IsFalse(s.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Store"));
            var daily = (RectTransform)s.dailyButton.transform; var coins = (RectTransform)s.coinsButton.transform;
            Assert.AreEqual(30f, daily.anchoredPosition.y - daily.sizeDelta.y - coins.anchoredPosition.y, 0.01f, "same spacing as before");
            Assert.AreEqual(-436f, 0.5f * (daily.anchoredPosition.y + coins.anchoredPosition.y - coins.sizeDelta.y), 0.01f, "centred where the three-card column was");
        }

        [Test] public void Start_OpensModeSelectionThroughLoading_AndHookCanRedirect()
        {
            var l = new FakeLoader(); var s = Make(l);
            s.playButton.Click();
            Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.ModeSelection, LoadingFlow.Target);
            MainMenuFlow.PlayTarget = SceneNames.WorldTest; s.playButton.Click(); Assert.AreEqual(SceneNames.WorldTest, LoadingFlow.Target);
        }

        [Test] public void Back_GoesToTheProfileScene_WithoutDeleting()
        {
            var l = new FakeLoader(); var s = Make(l);
            s.backButton.Click();
            Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.Profile, LoadingFlow.Target); Assert.IsTrue(ProfileFlow.OpenedFromMenu);
            var p = new ProfileService(new SaveService(_dir)); Assert.AreEqual(1, p.Count, "profile still there");
        }

        [Test] public void ComingSoonButtons_ShowAToast_AndDoNotChangeScene()
        {
            var l = new FakeLoader(); var s = Make(l);
            CollectionAssert.AreEqual(new[] { s.rateButton }, s.ComingSoonButtons, "only RATE US: GET COINS and + open the Get Coins screen (PROMPT_60), PRIVACY opens the policy page (PROMPT_68)");
            foreach (var b in s.ComingSoonButtons)
            {
                s.toast.Hide(); Assert.IsFalse(s.toast.IsShowing);
                b.Click();
                Assert.IsTrue(s.toast.IsShowing, b.name); StringAssert.Contains("COMING SOON", s.toast.text.text);
            }
            Assert.AreEqual(0, l.Calls, "no scene change");
        }

        [Test] public void Privacy_OpensThePolicyPage_AndNoToast()
        {
            var opened = new System.Collections.Generic.List<string>(); AppLinks.BrowserOverride = u => { opened.Add(u); return true; };
            var l = new FakeLoader(); var s = Make(l);
            s.privacyButton.Click();
            CollectionAssert.AreEqual(new[] { "https://sites.google.com/view/real-drive-3d/home" }, opened); Assert.IsFalse(s.toast.IsShowing); Assert.AreEqual(0, l.Calls, "no scene change");
        }

        [Test] public void Privacy_ShowsAToast_WhenThePageCannotBeOpened([Values(true, false)] bool throws)
        {
            AppLinks.BrowserOverride = u => throws ? throw new InvalidOperationException("no browser") : false;
            if (throws) UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, "[AppLinks] The page could not be opened: no browser");
            var s = Make(new FakeLoader()); s.privacyButton.Click();
            Assert.IsTrue(s.toast.IsShowing); Assert.AreEqual("PAGE COULD NOT BE OPENED", s.toast.text.text); Assert.IsNull(AppLinks.LastOpened);
        }

        [Test] public void Settings_OpensTheSettingsScene_ThroughLoading_AndNoToast()
        {
            var l = new FakeLoader(); var s = Make(l);
            s.settingsButton.Click();
            Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.Settings, LoadingFlow.Target); Assert.IsFalse(s.toast.IsShowing);
        }

        [Test] public void ExactlyThreeShimmers_OnStartDailyAndGarage_AndStaggered()
        {
            var s = Make(new FakeLoader());
            var all = s.GetComponentsInChildren<UIShimmer>(true); Assert.AreEqual(3, all.Length);
            Assert.IsNotNull(s.playButton.shimmer); Assert.IsNotNull(s.garageButton.shimmer); Assert.IsNotNull(s.dailyButton.shimmer);
            foreach (var b in new[] { s.coinsButton, s.settingsButton, s.privacyButton, s.rateButton, s.backButton, s.plusButton }) Assert.IsNull(b.shimmer, b.name);
            foreach (var b in s.ShimmerButtons) b.shimmer.Register();
            Assert.AreEqual(3, UIShimmer.ActiveCount); Assert.LessOrEqual(UIShimmer.ActiveCount, UIShimmer.MaxActive);
            float a = s.playButton.shimmer.Offset, d = s.dailyButton.shimmer.Offset, g = s.garageButton.shimmer.Offset;
            Assert.AreEqual(MainMenuScreen.ShimmerStagger, d - a, 1e-4f); Assert.AreEqual(MainMenuScreen.ShimmerStagger, g - d, 1e-4f);
            Assert.AreEqual(3f, s.playButton.shimmer.cycleSeconds, "one pass about every 3 s");
            Assert.Greater(s.playButton.shimmer.streakAlpha, s.garageButton.shimmer.streakAlpha, "START is slightly brighter");
            Assert.AreNotEqual(0f, s.playButton.shimmer.tiltDegrees, "diagonal");
            Assert.GreaterOrEqual(s.playButton.shimmer.streak.rectTransform.sizeDelta.x, 200f, "wide, soft sweep");
        }

        [Test] public void Shimmer_HonoursTheSwitch_AndStopsWhenHidden()
        {
            var s = Make(new FakeLoader()); var sh = s.playButton.shimmer; sh.Register();
            float mid = 0.5f * MainMenuScreen.ShimmerSweep;
            sh.Tick(mid); Assert.IsTrue(sh.StreakVisible);
            UIShimmer.Enabled = false; sh.Tick(mid); Assert.IsFalse(sh.StreakVisible); UIShimmer.Enabled = true;
            sh.Tick(mid); Assert.IsTrue(sh.StreakVisible);
            s.OnHidden(); Assert.IsFalse(sh.StreakVisible); sh.Tick(mid); Assert.IsFalse(sh.StreakVisible, "hidden screen: no sweep");
            s.OnShown(); sh.Tick(mid); Assert.IsTrue(sh.StreakVisible);
        }

        [Test] public void AndroidBack_OpensTheQuitPopup_YesQuits_NoCloses()
        {
            var s = Make(new FakeLoader()); int quits = 0; MainMenuFlow.Quit = () => quits++;
            Assert.IsFalse(s.QuitPopupOpen);
            Assert.IsTrue(s.OnBack()); Assert.IsTrue(s.QuitPopupOpen); Assert.AreEqual("QUIT GAME?", s.quitPopup.titleText.text);
            s.quitPopup.no.Click(); Assert.IsFalse(s.QuitPopupOpen); Assert.AreEqual(0, quits);
            s.OnBack(); Assert.IsTrue(s.OnBack(), "back again closes the popup"); Assert.IsFalse(s.QuitPopupOpen);
            s.OnBack(); s.quitPopup.yes.Click(); Assert.AreEqual(1, quits);
        }

        [Test] public void Chip_ShowsTheSavedName_Level_Gender_AndCoins()
        {
            var save = new SaveService(_dir); var profiles = new ProfileService(save);
            var e = profiles.Create("MAYA", 1, out _); profiles.Select(e.id);
            profiles.SetLook(e.id, Gender.Female, 4);
            _host = new GameObject("H", typeof(RectTransform));
            var s = MainMenuScreen.Build(Theme(), _host.transform); s.Bind(profiles, save, new FakeLoader());
            Assert.AreEqual("MAYA", s.nameText.text); Assert.AreEqual("LEVEL 1 | GEN: FEMALE", s.levelText.text); Assert.AreEqual("0", s.coinsText.text);
            var lib = CharacterLibrary.Load(); Assert.AreSame(lib.Get(Gender.Female, 4).portrait, s.avatarPortrait.sprite);
            Assert.AreEqual(TextAlignmentOptions.Center, s.levelText.alignment, "chip text centred, vertically too");
            var chip = (RectTransform)s.levelText.transform.parent; Assert.GreaterOrEqual(chip.sizeDelta.y - s.levelText.rectTransform.sizeDelta.y, 4f, "room above and below");
            Assert.AreEqual("LEVEL 3 | GEN: MALE", MainMenuScreen.ChipText(3, Gender.Male));
        }

        [Test] public void DailyReward_HasRedDot_AndReadyBadge_WhileClaimable()
        {
            var s = Make(new FakeLoader());
            Assert.IsTrue(s.dailyBadge.transform.parent.gameObject.activeSelf); Assert.IsTrue(s.readyBadge.activeSelf);
            var card = (RectTransform)s.dailyButton.transform; var ready = (RectTransform)s.readyBadge.transform;
            Assert.LessOrEqual(ready.anchoredPosition.x + ready.sizeDelta.x, card.sizeDelta.x, "READY inside the card");
            var title = (RectTransform)card.Find("Title");
            float badgeTop = card.sizeDelta.y - ready.anchoredPosition.y - ready.sizeDelta.y, titleBottom = -title.anchoredPosition.y + title.sizeDelta.y;
            Assert.GreaterOrEqual(badgeTop, titleBottom, "READY sits below the two title lines, no overlap");
        }

        [Test] public void IconLibrary_HasASpriteInEverySlot()
        {
            var lib = AssetDatabase.LoadAssetAtPath<IconLibrary>("Assets/_Project/Resources/IconLibrary.asset"); Assert.IsNotNull(lib, "run Real Drive > UI > Build Menu Art");
            foreach (IconId id in Enum.GetValues(typeof(IconId))) { if (IconIds.IsGameplay(id)) continue; Assert.IsNotNull(lib.Sprite(id), id.ToString()); }   // the gameplay HUD icons are checked in GameplayHudTests
            Assert.AreSame(lib.coin, IconLibrary.Get(IconId.Coin));
        }

        [Test] public void CardIcons_AreReplaceableSlots_FilledFromTheLibrary()
        {
            var s = Make(new FakeLoader());
            var slots = s.GetComponentsInChildren<MenuIconSlot>(true);
            Assert.GreaterOrEqual(slots.Length, 6);   // bag, video coins, car, gear, shield, star
            foreach (var sl in slots) { Assert.IsNotNull(sl.sprite, sl.transform.parent.name); Assert.AreSame(sl.sprite, sl.image.sprite); }
            var coinIcon = s.coinsText.transform.parent.Find("Coin").GetComponent<UnityEngine.UI.Image>();
            Assert.AreSame(IconLibrary.Get(IconId.Coin), coinIcon.sprite, "coins pill uses the coin icon");
        }

        [Test] public void Prefab_UsesMenuHeroShifted_KeepsTheMiddleFree()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/MainMenuScreen.prefab");
            Assert.IsNotNull(prefab, "build it: Real Drive > UI > Build Main Menu Screen");
            var ui = prefab.GetComponentInChildren<UIBackground>(true); Assert.AreEqual(BackgroundId.MenuHero, ui.id);
            Assert.AreSame(BackgroundLibrary.Get(BackgroundId.MenuHero), ui.ResolveSprite());
            Assert.AreEqual(MainMenuScreen.BackgroundShift, ui.horizontalShift, 1e-4f);
            Assert.AreEqual(3, prefab.GetComponentsInChildren<UIShimmer>(true).Length);
            var col = (RectTransform)prefab.transform.Find("SafeArea/Column");
            var card = (RectTransform)col.Find("DailyReward"); Assert.AreEqual(0.24f * 1920f, card.sizeDelta.x, 0.02f * 1920f, "left column about 24% wide"); Assert.LessOrEqual(card.anchoredPosition.x + card.sizeDelta.x, 0.27f * 1920f, "and the middle stays free");
            var garage = (RectTransform)prefab.transform.Find("SafeArea/Garage"); Assert.AreEqual(0.25f * 1920f, garage.sizeDelta.x, 0.02f * 1920f, "right cards about 25% wide"); Assert.GreaterOrEqual(1920f + garage.anchoredPosition.x - garage.sizeDelta.x, 0.72f * 1920f, "and the middle stays free");
            Assert.IsTrue(AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/_Project/Scenes/MainMenu.unity") != null);
        }

        [Test] public void Background_ShiftMovesThePicture_AndZeroRestoresIt()
        {
            _host = new GameObject("H", typeof(RectTransform)); ((RectTransform)_host.transform).sizeDelta = new Vector2(1920, 1080);
            var ui = UIBackground.Build(_host.transform, BackgroundId.MenuHero, Theme().backgroundGradient, "Background", 0.18f);
            ui.Apply();
            Assert.AreEqual(0.18f * 1920f, ui.PictureRect.anchoredPosition.x, 0.5f); Assert.IsTrue(ui.Fill.enabled);
            ui.horizontalShift = 0f; ui.Apply();
            Assert.AreEqual(0f, ui.PictureRect.anchoredPosition.x, 0.01f); Assert.IsFalse(ui.Fill.enabled);
        }
    }
}




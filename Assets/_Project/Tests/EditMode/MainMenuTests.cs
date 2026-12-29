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
            foreach (var want in new[] { "START", "TAXI MISSIONS", "DAILY REWARD", "YOUR GIFT IS READY", "GET COINS", "WATCH AND EARN", "CHOOSE YOUR CAR", "GARAGE", "SETTINGS", "PRIVACY", "RATE US", "OPEN CITY", "TAXI" })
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
            var garage = (RectTransform)s.garageButton.transform; var daily = (RectTransform)s.dailyButton.transform; var coins = (RectTransform)s.coinsButton.transform;
            Assert.AreEqual(130f, garage.anchoredPosition.y - daily.anchoredPosition.y, 0.01f, "three rows, the same distance"); Assert.AreEqual(130f, daily.anchoredPosition.y - coins.anchoredPosition.y, 0.01f);
            Assert.AreEqual(garage.sizeDelta, daily.sizeDelta); Assert.AreEqual(garage.anchoredPosition.x, coins.anchoredPosition.x, 0.01f);
        }

        [Test] public void Start_OpensModeSelectionThroughLoading_AndHookCanRedirect()
        {
            var l = new FakeLoader(); var s = Make(l);
            s.playButton.Click();
            Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.Garage, LoadingFlow.Target); Assert.IsTrue(MainMenuFlow.GarageFromStart);
            MainMenuFlow.PlayTarget = SceneNames.WorldTest; s.playButton.Click(); Assert.AreEqual(SceneNames.WorldTest, LoadingFlow.Target);
        }

        [Test] public void Back_GoesToTheProfileScene_WithoutDeleting()
        {
            var l = new FakeLoader(); var s = Make(l);
            s.backButton.Click();
            Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.Profile, LoadingFlow.Target); Assert.IsTrue(ProfileFlow.OpenedFromMenu);
            var p = new ProfileService(new SaveService(_dir)); Assert.AreEqual(1, p.Count, "profile still there");
        }

        [Test] public void RateUs_OpensTheStoreOnce_OrShowsAToast_AndDoesNotChangeScene()
        {
            var l = new FakeLoader(); var s = Make(l); var opened = new System.Collections.Generic.List<string>();
            s.rateButton.Click(); Assert.IsTrue(s.toast.IsShowing, "the Editor opens nothing"); Assert.AreEqual("PLAY STORE COULD NOT BE OPENED", s.toast.text.text); Assert.IsNull(AppLinks.LastOpened);
            s.toast.Hide(); AppLinks.BrowserOverride = u => { opened.Add(u); return true; }; s.rateButton.Click();
            CollectionAssert.AreEqual(new[] { AppLinks.RateMarketUrl(Application.identifier) }, opened, "one tap = one opening"); Assert.IsFalse(s.toast.IsShowing);
            s.rateButton.Click(); Assert.AreEqual(1, opened.Count, "a double tap opens it once"); Assert.IsFalse(s.toast.IsShowing);
            foreach (var t in s.GetComponentsInChildren<TMPro.TMP_Text>(true)) if (t.transform.IsChildOf(s.toast.transform) == false) StringAssert.DoesNotContain("COMING SOON", t.text);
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
            s.gearButton.Click();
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
            Assert.AreEqual(2f, s.playButton.shimmer.cycleSeconds, "START: one pass every 2 s (layout_01)"); Assert.AreEqual(4f, s.garageButton.shimmer.cycleSeconds, "rows: one pass every 4 s");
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
            Assert.AreEqual(TextAlignmentOptions.Left, s.levelText.alignment, "chip text left, vertically centred"); Assert.IsFalse(s.avatarIcon.enabled, "the portrait replaces the drawn head");
            var chip = (RectTransform)s.levelText.transform.parent; Assert.GreaterOrEqual(chip.sizeDelta.y - s.levelText.rectTransform.sizeDelta.y, 4f, "room above and below");
            Assert.AreEqual("LEVEL 3 | GEN: MALE", MainMenuScreen.ChipText(3, Gender.Male));
        }

        [Test] public void DailyReward_HasRedDot_AndReadyBadge_WhileClaimable()
        {
            var s = Make(new FakeLoader());
            Assert.IsTrue(s.dailyBadge.transform.parent.gameObject.activeSelf); Assert.IsTrue(s.readyBadge.activeSelf);
            var card = (RectTransform)s.dailyButton.transform; var ready = (RectTransform)s.readyBadge.transform;
            Assert.LessOrEqual(ready.anchoredPosition.x + ready.sizeDelta.x, card.sizeDelta.x, "the ready line is inside the card"); Assert.LessOrEqual(-ready.anchoredPosition.y + ready.sizeDelta.y, card.sizeDelta.y);
            var title = (RectTransform)card.Find("Title");
            float badgeTop = -ready.anchoredPosition.y, titleBottom = -title.anchoredPosition.y + title.sizeDelta.y;
            Assert.GreaterOrEqual(badgeTop, titleBottom, "the ready line sits below the title, no overlap");
        }

        [Test] public void IconLibrary_HasASpriteInEverySlot()
        {
            var lib = AssetDatabase.LoadAssetAtPath<IconLibrary>("Assets/_Project/Resources/IconLibrary.asset"); Assert.IsNotNull(lib, "run Real Drive > UI > Build Menu Art");
            foreach (IconId id in Enum.GetValues(typeof(IconId))) { if (IconIds.IsGameplay(id)) continue; Assert.IsNotNull(lib.Sprite(id), id.ToString()); }   // the gameplay HUD icons are checked in GameplayHudTests
            Assert.AreSame(lib.coin, IconLibrary.Get(IconId.Coin));
        }

        [Test] public void CardIcons_AreReplaceableSlots_FilledFromTheLibrary()
        {
            var s = Make(new FakeLoader()); var art = SlantArt.Load(); Sprite Icon(Component of) => of.transform.Find("Icon").GetComponent<UnityEngine.UI.Image>().sprite;   // PROMPT_73: the icons are fields of SlantArt
            Assert.IsNotNull(art.iconGarageWhite); Assert.AreSame(art.iconGarageWhite, Icon(s.garageButton)); Assert.IsNotNull(art.iconGiftWhite); Assert.AreSame(art.iconGiftWhite, Icon(s.dailyButton)); Assert.IsNotNull(art.iconVideoWhite); Assert.AreSame(art.iconVideoWhite, Icon(s.coinsButton));
            Assert.IsNotNull(art.iconGear); Assert.AreSame(art.iconGear, Icon(s.gearButton)); Assert.IsNotNull(art.iconPlus); Assert.AreSame(art.iconPlus, Icon(s.plusButton));
            Assert.IsNotNull(art.iconCoin); Assert.AreSame(art.iconCoin, Icon(s.coinsText.transform.parent), "coins chip uses the coin icon");
        }

        [Test] public void Prefab_UsesMenuHeroShifted_KeepsTheMiddleFree()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/MainMenuScreen.prefab");
            Assert.IsNotNull(prefab, "build it: Real Drive > UI > Build Main Menu Screen");
            var ui = prefab.GetComponentInChildren<UIBackground>(true); Assert.AreEqual(BackgroundId.MenuHero, ui.id);
            Assert.AreSame(SlantArt.Load().menuBackground, ui.ResolveSprite(), "the new picture (PROMPT_73)"); Assert.IsNotNull(BackgroundLibrary.Get(BackgroundId.MenuHero), "the other screens keep the old one");
            Assert.AreEqual(0f, ui.horizontalShift, "the car is already on the right side of the picture");
            Assert.AreEqual(3, prefab.GetComponentsInChildren<UIShimmer>(true).Length);
            foreach (var name in new[] { "Garage", "DailyReward", "GetCoins" }) { var card = (RectTransform)prefab.transform.Find("SafeArea/" + name); Assert.LessOrEqual(card.anchoredPosition.x + card.sizeDelta.x * 0.5f, 0.3f * 1920f, name + ": the car stays free"); }
            var start = (RectTransform)prefab.transform.Find("SafeArea/StartBlock"); Assert.AreEqual(new Vector2(1f, 0f), start.anchorMin); Assert.AreEqual(new Vector2(550f, 160f), start.sizeDelta);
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




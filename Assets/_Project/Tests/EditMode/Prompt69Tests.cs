using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Results;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_69: the privacy popup of the first start, and the gate that keeps ads, consent and later analytics waiting for ACCEPT.</summary>
    public class Prompt69Tests
    {
        sealed class FakeProvider : IAdProvider
        {
            public IAdEvents Events; public int Inits, Loads, Ticks;
            public bool IsTest => true; public bool CanOpenTestSuite => false; public void OpenTestSuite() { } public void Tick(float dt) => Ticks++; public void Dispose() { }
            public void Initialize(IAdEvents e) { Events = e; Inits++; }
            public void Load(AdFormat f) => Loads++;
            public bool IsReady(AdFormat f) => false; public bool Show(AdFormat f) => false; public void ShowView(AdFormat f, Vector2 c, Vector2 s) { } public void HideView(AdFormat f) { }
        }

        sealed class FakeConsent : IConsentProvider
        {
            public Action<bool> Answer; public int Requests, Forms;
            public bool CanRequestAds { get; set; } public bool FormRequired { get; set; } public bool PrivacyOptionsRequired => false;
            public void Request(Action<bool> done) { Requests++; Answer = done; }
            public void ShowFormIfRequired(Action done) => Forms++;
            public void ShowPrivacyOptions(Action done) { }
            public void Tick() { }
        }

        sealed class FakeLoader : ISceneLoader
        {
            public readonly List<string> Loads = new List<string>(); public bool Busy; public bool IsLoading => false; public string CurrentSceneName => ""; public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { if (Busy) return false; Loads.Add(sceneName); return true; }
        }

        sealed class FullDisk : ISaveService
        {
            public bool Save<T>(string key, T data) where T : class => false;
            public bool TryLoad<T>(string key, out T data) where T : class { data = null; return false; }
            public bool Exists(string key) => false; public bool Delete(string key) => false;
        }

        string _dir; readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>(); AdsService _ads; int _quits;

        [SetUp] public void SetUp() { Clean(); _dir = Path.Combine(Path.GetTempPath(), "rd_69_" + Guid.NewGuid().ToString("N")); _quits = 0; MainMenuFlow.Quit = () => _quits++; }
        [TearDown] public void TearDown()
        {
            _ads?.Dispose(); _ads = null; foreach (var o in _made) if (o != null) UnityEngine.Object.DestroyImmediate(o); _made.Clear(); Clean();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
        }
        static void Clean() { PrivacyScreen.Online = () => true; MainMenuFlow.ResetToDefault(); SplashFlow.ResetToDefault(); LoadingFlow.Target = SceneNames.MainMenu; ProfileFlow.ResetToDefault(); GenderFlow.OpenedFromCreate = false; AppLinks.ResetForTests(); Ads.Service = null; UIShimmer.ResetForTests(); }

        SaveService Disk() => new SaveService(_dir);
        PrivacyScreen Screen(PrivacyGate gate, ISceneLoader loader, Func<string> next, float w = 1920f, float h = 1080f)
        {
            var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host); ((RectTransform)host.transform).sizeDelta = new Vector2(w, h);
            var s = PrivacyScreen.Build(UITheme.Load(), host.transform); s.fit.Apply(); s.Bind(gate, loader, next); return s;
        }

        /// <summary>One start of the game with this save folder: the services as the factory builds them, as far as the start flow needs them.</summary>
        GameServices Boot(out PrivacyGate gate, out ProfileService profiles, out CountryService country)
        {
            foreach (var o in _made) if (o is GameObject g && g != null && g.name == "Services") UnityEngine.Object.DestroyImmediate(g);
            var go = new GameObject("Services"); _made.Add(go); var services = go.AddComponent<GameServices>(); SetInstance(services);
            var save = Disk(); gate = new PrivacyGate(save); profiles = new ProfileService(save); country = new CountryService(save); services.Register(gate); services.Register(profiles); services.Register(country); return services;
        }
        static void SetInstance(GameServices s) { if (GameServices.Instance != s) typeof(GameServices).GetProperty("Instance").GetSetMethod(true).Invoke(null, new object[] { s }); }

        [TearDown] public void NoServices() { SetInstance(null); PrivacyScreen.Online = PrivacyScreen.DefaultOnline; }

        static string AfterLoading() { Assert.AreEqual(SceneNames.Loading, SplashFlow.Resolve(), "the splash always goes to Loading"); return LoadingFlow.Target; }

        // ================================================================== the gate
        [Test] public void Gate_FirstStart_Accept_SecondStart()
        {
            var gate = new PrivacyGate(Disk()); Assert.IsFalse(gate.Accepted); gate.Accept(); Assert.IsTrue(gate.Accepted);
            var again = new PrivacyGate(Disk()); Assert.IsTrue(again.Accepted, "saved at once"); Assert.AreEqual(1, again.AcceptedVersion); Assert.AreEqual(1, PrivacyGate.PolicyVersion);
        }

        [Test] public void Gate_ANewPolicyVersion_AsksAgain_AnOlderOneDoesNot()
        {
            new PrivacyGate(Disk(), 1).Accept(); var two = new PrivacyGate(Disk(), 2); Assert.IsFalse(two.Accepted, "new text"); two.Accept(); Assert.IsTrue(new PrivacyGate(Disk(), 2).Accepted); Assert.IsTrue(new PrivacyGate(Disk(), 1).Accepted);
        }

        [Test] public void Gate_ActionsRunOnce_AfterAccept_InOrder_AndOneThatFailsStopsNothing()
        {
            var gate = new PrivacyGate(Disk()); var ran = new List<int>(); gate.WhenAccepted(() => { ran.Add(1); throw new InvalidOperationException("SDK"); }); gate.WhenAccepted(() => ran.Add(2)); gate.WhenAccepted(null); Assert.IsEmpty(ran);
            LogAssert.Expect(LogType.Exception, new Regex("SDK")); gate.Accept(); gate.Accept(); CollectionAssert.AreEqual(new[] { 1, 2 }, ran); gate.WhenAccepted(() => ran.Add(3)); CollectionAssert.AreEqual(new[] { 1, 2, 3 }, ran, "already accepted: at once");
        }

        [Test] public void Gate_APhoneThatCannotSave_StillGoesOn()
        {
            var gate = new PrivacyGate(new FullDisk()); LogAssert.Expect(LogType.Warning, new Regex("could not be saved")); gate.Accept(); Assert.IsTrue(gate.Accepted); Assert.IsFalse(new PrivacyGate(new FullDisk()).Accepted, "asked again at the next start");
        }

        [Test] public void Gate_ADamagedSave_FallsBackToItsBackup()
        {
            new PrivacyGate(Disk()).Accept(); new PrivacyGate(Disk(), 2).Accept();   // two saves: the second leaves a .bak
            File.WriteAllText(Path.Combine(_dir, PrivacyGate.SaveKey + ".json"), "{ broken"); LogAssert.ignoreFailingMessages = true;
            Assert.IsTrue(new PrivacyGate(Disk()).Accepted);
        }

        // ================================================================== the way through the start
        [Test] public void Flow_FirstStart_Popup_ThenCountry_SecondStart_NoPopup()
        {
            Boot(out var gate, out _, out _); Assert.AreEqual(SceneNames.Privacy, AfterLoading());
            var loader = new FakeLoader(); Screen(gate, loader, SplashFlow.FirstScene).acceptButton.Click(); CollectionAssert.AreEqual(new[] { SceneNames.Country }, loader.Loads);
            Boot(out _, out _, out _); Assert.AreEqual(SceneNames.Country, AfterLoading(), "never again");
        }

        [Test] public void Flow_CloseAndStartAgain_NothingSaved_PopupReturns()
        {
            Boot(out var gate, out _, out _); var loader = new FakeLoader(); var s = Screen(gate, loader, SplashFlow.FirstScene); s.closeButton.Click();
            Assert.AreEqual(1, _quits); Assert.IsEmpty(loader.Loads); Assert.IsFalse(gate.Accepted); Assert.IsFalse(Disk().Exists(PrivacyGate.SaveKey));
            Boot(out _, out _, out _); Assert.AreEqual(SceneNames.Privacy, AfterLoading());
        }

        [Test] public void Flow_AndroidBack_IsClose()
        {
            var gate = new PrivacyGate(Disk()); var s = Screen(gate, new FakeLoader(), () => "X"); var m = new GameObject("Manager"); _made.Add(m); var mgr = m.AddComponent<UIScreenManager>(); mgr.Push(s, true);
            Assert.IsTrue(mgr.Back()); Assert.AreEqual(1, _quits); Assert.IsFalse(gate.Accepted); Assert.IsFalse(Disk().Exists(PrivacyGate.SaveKey));
        }

        [Test] public void Flow_OldSave_SeesThePopupOnce_ThenItsNormalScreen_AndKeepsItsProgress()
        {
            var save = Disk(); var country = new CountryService(save); country.Set("DE"); var old = new ProfileService(save) { Country = country }; old.Create("ALEX", 2, out _); old.Select(1); old.SetGender(1, Gender.Male); save.Save(ProfileService.ProgressKey(1), new ProgressData { coins = 12450 });
            Boot(out var gate, out _, out _); Assert.AreEqual(SceneNames.Privacy, AfterLoading()); var loader = new FakeLoader(); Screen(gate, loader, SplashFlow.FirstScene).acceptButton.Click(); CollectionAssert.AreEqual(new[] { SceneNames.MainMenu }, loader.Loads);
            Boot(out _, out var profiles, out var c); Assert.AreEqual(SceneNames.MainMenu, AfterLoading()); Assert.AreEqual("ALEX", profiles.Current.name); Assert.AreEqual("DE", c.CountryCode); Assert.IsTrue(Disk().TryLoad(ProfileService.ProgressKey(1), out ProgressData p)); Assert.AreEqual(12450, p.coins);
        }

        [Test] public void Flow_DeletingEveryDriver_DoesNotResetTheAnswer()
        {
            Boot(out var gate, out var profiles, out var country); gate.Accept(); country.Set("DE"); profiles.Create("A", 0, out _); profiles.Select(1); Assert.IsTrue(profiles.Delete(1));
            Boot(out _, out _, out _); Assert.AreEqual(SceneNames.Profile, AfterLoading());
        }

        [Test] public void Flow_FastDoubleTaps_CountOnce_AndCloseIsLockedAfterAccept()
        {
            int starts = 0; var gate = new PrivacyGate(Disk()); gate.WhenAccepted(() => starts++); var loader = new FakeLoader(); var s = Screen(gate, loader, () => "X"); var tap = new PointerEventData(null);
            s.acceptButton.OnPointerClick(tap); s.acceptButton.OnPointerClick(tap); s.acceptButton.Click(); s.closeButton.OnPointerClick(tap); s.OnBack(); s.linkButton.onClick.Invoke();
            Assert.AreEqual(1, starts); Assert.AreEqual(1, loader.Loads.Count); Assert.AreEqual(0, _quits); Assert.IsNull(AppLinks.LastOpened); Assert.IsTrue(s.Leaving);
        }

        [Test] public void Flow_ABusyLoader_LetsThePlayerPressAgain()
        {
            var loader = new FakeLoader { Busy = true }; var s = Screen(new PrivacyGate(Disk()), loader, () => "X"); s.acceptButton.Click(); Assert.IsFalse(s.Leaving); Assert.IsTrue(s.acceptButton.Interactable); loader.Busy = false; s.acceptButton.Click(); Assert.AreEqual(1, loader.Loads.Count);
        }

        // ================================================================== nothing starts before ACCEPT
        AdsService Service(FakeProvider sdk, FakeConsent consent, Func<bool> menu) { var c = ScriptableObject.CreateInstance<AdsConfig>(); _made.Add(c); _ads = new AdsService(c, sdk, consent, null) { MenuOpen = menu }; Ads.Service = _ads; return _ads; }

        [Test] public void Ads_NoGoogleRequest_NoLevelPlay_NoLoad_BeforeAccept_ThenExactlyOneStart()
        {
            var sdk = new FakeProvider(); var consent = new FakeConsent { CanRequestAds = true, FormRequired = true }; bool menu = true; var ads = Service(sdk, consent, () => menu); var gate = new PrivacyGate(Disk()); gate.WhenAccepted(ads.Begin);
            for (int i = 0; i < 400; i++) ads.Tick(0.25f);   // 100 s on the popup, even with an answer to Google from an earlier start
            Assert.AreEqual(0, consent.Requests); Assert.AreEqual(0, consent.Forms); Assert.AreEqual(0, sdk.Inits); Assert.AreEqual(0, sdk.Loads); Assert.AreEqual(0, sdk.Ticks); Assert.IsFalse(ads.RewardedFailed, "the time on the popup does not count as a video that never came");
            menu = false; var s = Screen(gate, new FakeLoader(), () => "X"); s.acceptButton.Click(); s.acceptButton.Click(); gate.Accept(); ads.Begin();
            Assert.AreEqual(1, consent.Requests); Assert.AreEqual(1, sdk.Inits); ads.Tick(0.02f); Assert.AreEqual(0, consent.Forms, "the Google form waits for a quiet menu"); consent.Answer(true); sdk.Events.Post(AdEvent.Initialized, AdFormat.Mrec); ads.Tick(0.02f); Assert.AreEqual(4, sdk.Loads); Assert.AreEqual(1, sdk.Inits);
            menu = true; ads.Tick(0.02f); Assert.AreEqual(1, consent.Forms);
        }

        [Test] public void Ads_AcceptIsNoConsent_LevelPlayStillWaitsForGoogle_ButTheWayToCountryDoesNot()
        {
            var sdk = new FakeProvider(); var consent = new FakeConsent(); var ads = Service(sdk, consent, () => false); var gate = new PrivacyGate(Disk()); gate.WhenAccepted(ads.Begin); var loader = new FakeLoader(); Screen(gate, loader, () => SceneNames.Country).acceptButton.Click();
            Assert.AreEqual(1, loader.Loads.Count, "no answer from Google yet, but Country loads"); for (int i = 0; i < 40; i++) ads.Tick(0.25f); Assert.AreEqual(1, consent.Requests); Assert.AreEqual(0, sdk.Inits, "ACCEPT is not consent for ads"); consent.CanRequestAds = true; consent.Answer(true); Assert.AreEqual(1, sdk.Inits);
        }

        [Test] public void Ads_TheRealFactory_StartsNothingBeforeAccept()
        {
            var go = new GameObject("Services"); _made.Add(go); var services = go.AddComponent<GameServices>(); SetInstance(services); var gate = new PrivacyGate(Disk());
            _ads = Gameplay.AdsFactory.Create(services, Disk(), gate); Assert.IsNotNull(_ads, "the Editor has test ads"); for (int i = 0; i < 20; i++) _ads.Tick(0.4f); Assert.IsFalse(_ads.Started); gate.Accept(); for (int i = 0; i < 20; i++) _ads.Tick(0.4f); Assert.IsTrue(_ads.Started);
        }

        // ================================================================== the link
        [Test] public void Link_OpensThePolicy_AndThePopupStays_WithoutABrowserAToast()
        {
            string page = null; bool works = true; AppLinks.BrowserOverride = u => { page = u; return works; }; var gate = new PrivacyGate(Disk()); var s = Screen(gate, new FakeLoader(), () => "X");
            s.linkButton.onClick.Invoke(); Assert.AreEqual(AppLinks.PrivacyPolicyUrl, page); Assert.IsFalse(s.toast.IsShowing); Assert.IsFalse(s.Leaving); Assert.IsFalse(gate.Accepted); Assert.IsTrue(s.acceptButton.Interactable);
            LogAssert.ignoreFailingMessages = true; works = false; s.linkButton.onClick.Invoke(); Assert.IsTrue(s.toast.IsShowing); Assert.AreEqual(SettingsFlow.PageNotOpened, s.toast.text.text);
        }

        [Test] public void Link_WithoutInternet_ShowsAToast_AndOpensNothing()
        {
            int opened = 0; AppLinks.BrowserOverride = u => { opened++; return true; }; PrivacyScreen.Online = () => false; var s = Screen(new PrivacyGate(Disk()), new FakeLoader(), () => "X"); s.linkButton.onClick.Invoke();
            Assert.AreEqual(0, opened); Assert.IsTrue(s.toast.IsShowing); Assert.AreEqual(PrivacyScreen.NoInternet, s.toast.text.text); Assert.IsTrue(s.acceptButton.Interactable);
        }

        // ================================================================== picture and layout
        [Test] public void Texts_AsApproved()
        {
            var s = Screen(null, null, null); Assert.AreEqual("PRIVACY POLICY", s.titleText.text); Assert.AreEqual("WELCOME TO OPEN CITY TAXI!", s.welcomeText.text); Assert.AreEqual("READ PRIVACY POLICY", s.linkText.text); Assert.AreEqual("CLOSE", s.closeButton.label.text); Assert.AreEqual("ACCEPT", s.acceptButton.label.text);
            Assert.AreEqual("PLEASE READ OUR PRIVACY POLICY BEFORE YOU START. THE ADS AND ANALYTICS SERVICES IN THIS GAME MAY COLLECT DEVICE DATA, SUCH AS YOUR ADVERTISING ID.", s.bodyText.text.Replace('\n', ' ')); Assert.IsNotNull(s.shield.sprite);
        }

        /// <summary>Canvas units of the screens (scaler: 1920x1080, match 0.5), minus notch and rounded corners.</summary>
        [TestCase(1920f, 1080f, 1f)] [TestCase(2147f, 966f, 1f)] [TestCase(1663f, 1247f, 1f)] [TestCase(1960f, 900f, 1f)]
        public void Layout_EverythingInsideTheSafeArea_LinkHighEnough_NothingOverlaps(float w, float h, float scale)
        {
            var s = Screen(null, null, null, w, h); var area = World((RectTransform)s.fit.transform); Assert.AreEqual(scale, s.fit.Scale, 0.001f);
            foreach (var g in s.popup.GetComponentsInChildren<RectTransform>().Where(r => r != s.popup && r.name != "Shimmer")) { var r = World(g); Assert.IsTrue(r.xMin >= area.xMin - 0.1f && r.xMax <= area.xMax + 0.1f && r.yMin >= area.yMin - 0.1f && r.yMax <= area.yMax + 0.1f, g.name); }
            Rect link = World((RectTransform)s.linkButton.transform), close = World((RectTransform)s.closeButton.transform), accept = World((RectTransform)s.acceptButton.transform); Assert.GreaterOrEqual(link.height, 90f); Assert.IsFalse(link.Overlaps(close)); Assert.IsFalse(link.Overlaps(accept)); Assert.IsFalse(close.Overlaps(accept));
        }
        static Rect World(RectTransform r) { var c = new Vector3[4]; r.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }

        [Test] public void Scene_IsInTheBuild_WithThePrefabAndTheManager()
        {
            var names = EditorBuildSettings.scenes.Where(x => x.enabled).Select(x => Path.GetFileNameWithoutExtension(x.path)).ToList(); Assert.Contains(SceneNames.Privacy, names); Assert.AreEqual(SceneNames.Bootstrap, names[0], "the game still starts at Bootstrap");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/PrivacyScreen.prefab"); var s = prefab.GetComponent<PrivacyScreen>(); Assert.IsNotNull(s.acceptButton); Assert.IsNotNull(s.closeButton); Assert.IsNotNull(s.linkButton); Assert.IsNotNull(s.toast); Assert.IsNotNull(s.shield.sprite);
            string scene = File.ReadAllText("Assets/_Project/Scenes/Privacy.unity"); StringAssert.Contains(AssetDatabase.AssetPathToGUID("Assets/_Project/Prefabs/UI/PrivacyScreen.prefab"), scene);
        }
    }
}
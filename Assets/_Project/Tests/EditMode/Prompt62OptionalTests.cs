using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_62 Part C: country, name and gender are optional (SKIP, or the main button with nothing chosen), nobody gets stuck, the phone's region is never read, and all three can be changed later with EDIT.</summary>
    public class Prompt62OptionalTests
    {
        readonly List<GameObject> _made = new List<GameObject>();
        string _dir; SaveService _save; ProfileService _profiles; CountryService _country; FakeLoader _loader;

        sealed class FakeLoader : ISceneLoader
        {
            public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) => true;
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_62c_" + Guid.NewGuid().ToString("N")); Reset(); Start(); }
        [TearDown] public void TearDown() { foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear(); if (Directory.Exists(_dir)) Directory.Delete(_dir, true); Reset(); }
        static void Reset() { ProfileFlow.ResetToDefault(); GenderFlow.OpenedFromCreate = false; LoadingFlow.Target = SceneNames.MainMenu; UIShimmer.ResetForTests(); }

        /// <summary>A new start of the app: everything is read from the save files again.</summary>
        void Start()
        {
            _save = new SaveService(_dir); _country = new CountryService(_save); _profiles = new ProfileService(_save) { Country = _country }; _loader = new FakeLoader();
            ProfileFlow.AfterCreate = e => { _profiles.Select(e.id); GenderFlow.OpenedFromCreate = true; LoadingFlow.Go(_loader, SceneNames.Gender); };   // GoToGender without GameServices
        }
        string Entry() => ProfileFlow.EntryScene(_profiles, _country);

        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");
        Transform Host(float w = 1920f, float h = 1080f) { var g = new GameObject("Host", typeof(RectTransform), typeof(Canvas)); _made.Add(g); ((RectTransform)g.transform).sizeDelta = new Vector2(w, h); return g.transform; }
        CountryScreen Country(float w = 1920f, float h = 1080f) { var s = CountryScreen.Build(Theme(), Host(w, h)); s.Bind(_country, _profiles, _loader); s.fit.Apply(); return s; }
        ProfileScreen Profile(float w = 1920f, float h = 1080f) { var s = ProfileScreen.Build(Theme(), Host(w, h)); s.Bind(_profiles, _save, _loader); return s; }
        GenderScreen GenderS(float w = 1920f, float h = 1080f) { var s = GenderScreen.Build(Theme(), Host(w, h)); s.Bind(_profiles, _loader); s.fit.Apply(); return s; }

        /// <summary>One screen: "choose" something, press "skip", or press the "main" button with nothing chosen.</summary>
        void DoCountry(string how) { var s = Country(); Assert.IsNull(s.SelectedCode, "nothing is preselected"); if (how == "choose") s.Select("BR"); (how == "skip" ? s.skipButton : s.acceptButton).Click(); Assert.AreEqual(SceneNames.Profile, LoadingFlow.Target); }
        void DoName(string how) { var s = Profile(); s.cards[0].createButton.Click(); if (how == "choose") s.createDialog.SetName("Mia 9"); (how == "skip" ? s.createDialog.skip : s.createDialog.confirm).Click(); Assert.IsFalse(s.createDialog.IsOpen); Assert.AreEqual(SceneNames.Gender, LoadingFlow.Target); }
        void DoGender(string how) { var s = GenderS(); if (how == "choose") { s.Select(Gender.Female); s.CardFor(Gender.Female).Browse(+3); } (how == "skip" ? s.skipButton : s.continueButton).Click(); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target); }

        static void IsRandomName(string n)
        {
            Assert.AreEqual(NameError.None, ProfileService.ValidateName(n, out string clean), n); Assert.AreEqual(n, clean); int digits = n.Length - n.TrimEnd("0123456789".ToCharArray()).Length;
            Assert.That(digits, Is.InRange(3, 4), n); string words = n.Substring(0, n.Length - digits); Assert.IsTrue(DriverDefaults.FirstWords.Any(a => DriverDefaults.SecondWords.Any(b => a + b == words)), n);
        }

        [Test] public void EveryMixOfChooseSkipAndMainButton_ReachesTheMenu_AndStaysAfterARestart()
        {
            var ways = new[] { "choose", "skip", "main" };
            foreach (var c in ways) foreach (var n in ways) foreach (var g in ways)   // all three, and each one alone
            {
                string what = c + "/" + n + "/" + g; if (Directory.Exists(_dir)) Directory.Delete(_dir, true); Start();
                Assert.AreEqual(SceneNames.Country, Entry(), what); DoCountry(c); Start(); Assert.AreEqual(SceneNames.Profile, Entry(), what + ": the country is saved at once");
                DoName(n); string name = _profiles.Current.name; Start(); Assert.AreEqual(SceneNames.Gender, Entry(), what + ": the name is saved at once"); Assert.AreEqual(name, _profiles.Current.name);
                DoGender(g); var look = _profiles.CurrentLook;

                Start(); var p = _profiles.Current; Assert.AreEqual(SceneNames.MainMenu, Entry(), what + ": the screens do not come back");
                Assert.AreEqual(c == "choose" ? "BR" : "US", _country.CountryCode, what); Assert.AreEqual(_country.CountryCode, p.countryCode, what);
                Assert.AreEqual(name, p.name); if (n == "choose") Assert.AreEqual("Mia 9", p.name, what); else IsRandomName(p.name);
                Assert.AreEqual(look.gender, p.gender); Assert.AreEqual(look.index, p.characterIndex); Assert.AreNotEqual(Gender.Unset, p.gender, what);
                if (g == "choose") { Assert.AreEqual(Gender.Female, p.gender); Assert.AreEqual(3, p.characterIndex); } else Assert.AreEqual(0, p.characterIndex, what + ": first character");
            }
        }

        [TestCase("")] [TestCase("   ")]
        public void EmptyName_OrOnlySpaces_GivesARandomName_WithoutAnErrorMessage(string typed)
        {
            var s = Profile(); s.OpenCreate(); s.createDialog.SetName(typed); Assert.IsTrue(s.createDialog.confirm.Interactable); Assert.AreEqual("", s.createDialog.errorText.text);
            s.createDialog.confirm.Click(); IsRandomName(_profiles.Get(1).name);
        }

        [Test] public void Skip_IgnoresWhatIsMarkedOrTyped()
        {
            var c = Country(); c.Select("BR"); c.skipButton.Click(); Assert.AreEqual("US", _country.CountryCode);
            var s = Profile(); s.OpenCreate(); s.createDialog.SetName("Mia"); s.createDialog.SelectColor(3); s.createDialog.skip.Click(); IsRandomName(_profiles.Get(1).name); Assert.AreEqual(3, _profiles.Get(1).colorIndex, "the colour was not skipped");
            _profiles.Select(1); var g = GenderS(); g.Select(Gender.Male); g.CardFor(Gender.Male).Browse(+4); g.skipButton.Click(); Assert.AreEqual(0, _profiles.Current.characterIndex);
        }

        [TestCase("a!", "a")] [TestCase("ABCDEFGHIJKLMNO", "ABCDEFGHIJKL")] [TestCase("  Mia  ", "Mia")] [TestCase("???", "")] [TestCase(null, "")] [TestCase("ABCDEFGHIJK LM", "ABCDEFGHIJK")]
        public void CleanName_IsAlwaysValidOrEmpty(string raw, string expected) => Assert.AreEqual(expected, ProfileService.CleanName(raw));

        [Test] public void RandomNames_LengthCharactersWordsAndVariety()
        {
            var r = new System.Random(62); var seen = new HashSet<string>(); int four = 0;
            for (int i = 0; i < 5000; i++) { string n = DriverDefaults.RandomName(null, r); IsRandomName(n); Assert.LessOrEqual(n.Length, ProfileService.MaxNameLength); if (char.IsDigit(n[n.Length - 4])) four++; seen.Add(n); }
            Assert.Greater(seen.Count, 4000); Assert.Greater(four, 500, "3 and 4 digits both occur"); Assert.Less(four, 4500);
            foreach (var a in DriverDefaults.FirstWords) Assert.IsTrue(seen.Any(n => n.StartsWith(a)), a); foreach (var b in DriverDefaults.SecondWords) Assert.IsTrue(seen.Any(n => n.TrimEnd("0123456789".ToCharArray()).EndsWith(b)), b);
        }

        [Test] public void RandomName_IsNeverTheNameOfAnotherDriver()
        {
            string first = DriverDefaults.RandomName(null, new System.Random(7)); _profiles.Create(first.ToLowerInvariant(), 0, out _);
            string next = DriverDefaults.RandomName(_profiles, new System.Random(7)); Assert.AreNotEqual(first, next, "the same random numbers would give the used name"); IsRandomName(next);
            for (int i = 0; i < 2; i++) { var s = Profile(); s.OpenCreate(); s.createDialog.skip.Click(); } Assert.AreEqual(3, _profiles.Profiles.Select(p => p.name.ToUpperInvariant()).Distinct().Count());
        }

        [Test] public void RandomGender_GivesBoth() { var r = new System.Random(1); var all = Enumerable.Range(0, 50).Select(_ => DriverDefaults.RandomGender(r)).Distinct().ToArray(); CollectionAssert.AreEquivalent(new[] { Gender.Male, Gender.Female }, all); }

        [TestCase("de-DE")] [TestCase("ja-JP")] [TestCase("en-IN")] [TestCase("tr-TR")] [TestCase("")]
        public void DefaultCountry_IsUnitedStates_WhateverRegionThePhoneHas(string culture)
        {
            var was = System.Threading.Thread.CurrentThread.CurrentCulture; System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo(culture);
            try { var s = Country(); Assert.IsNull(s.SelectedCode); s.acceptButton.Click(); Assert.AreEqual("US", _country.CountryCode); }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = was; }
        }

        [Test] public void NoRunTimeCode_ReadsThePhonesRegionLanguageOrLocation()
        {
            var words = new[] { "RegionInfo", "CurrentCulture", "CurrentUICulture", "InstalledUICulture", "systemLanguage", "Input.location", "LocationService", "TimeZoneInfo", "getCountry", "CountryIso", "java.util.Locale", "DeviceRegion", "PreselectFor" };
            var files = Directory.GetFiles("Assets/_Project/Scripts", "*.cs", SearchOption.AllDirectories).Where(f => !f.Replace('\\', '/').Contains("/Editor/")).ToArray(); Assert.Greater(files.Length, 50);
            foreach (var f in files) { string text = File.ReadAllText(f); foreach (var w in words) Assert.IsFalse(text.Contains(w), f + " uses " + w); }
        }

        [Test] public void Skip_KeepsAwayFromAdsAndButtons_At16x9_20x9_4x3()
        {
            _profiles.Create("A", 0, out _); _profiles.Select(1); GenderFlow.OpenedFromCreate = true;
            foreach (var (w, h) in new[] { (1920f, 1080f), (2146f, 966f), (1663f, 1247f) })   // the canvas at 1920x1080, 2400x1080, 1440x1080
            {
                var c = Country(w, h); Check(c.skipButton, new[] { c.acceptButton }, c, c.fit.Scale, w, h);
                var p = Profile(w, h); p.OpenCreate(); Check(p.createDialog.skip, new[] { p.createDialog.confirm, p.createDialog.cancel }, p, 1f, w, h);
                var g = GenderS(w, h); Check(g.skipButton, new[] { g.continueButton, g.backButton, g.cards[0].prevButton, g.cards[1].prevButton, g.cards[1].nextButton }, g, g.fit.Scale, w, h); Assert.IsFalse(World(g.skipButton).Overlaps(Rect(g.cards[1].transform)), "the card");
            }
        }
        static Rect Rect(Transform t) { var c = new Vector3[4]; ((RectTransform)t).GetWorldCorners(c); return UnityEngine.Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }
        static Rect World(UIButton b) => Rect(b.transform);
        static void Check(UIButton skip, UIButton[] others, UIScreen screen, float scale, float w, float h)
        {
            var r = World(skip); string at = screen.name + " " + w + "x" + h; Assert.IsTrue(new Rect(-w / 2f, -h / 2f, w, h).Contains(r.min) && new Rect(-w / 2f, -h / 2f, w, h).Contains(r.max), at + " inside");
            Assert.IsNull(skip.shimmer, "the main button stays the strongest"); foreach (var o in others) { Assert.IsFalse(r.Overlaps(World(o)), at + " " + o.name); if (o.Variant == ButtonVariant.Green) Assert.Less(r.width * r.height, World(o).width * World(o).height, at + ": the main button is larger"); }
            foreach (var ad in screen.GetComponentsInChildren<AdSlot>(true)) Assert.GreaterOrEqual(AdGap.Nearest(Rect(ad.transform), new[] { (RectTransform)skip.transform }, scale), 90f, at + " ad " + ad.type);
        }

        // ---------------------------------------------------------------- changing it later
        ProfileScreen TwoDrivers()
        {
            _country.Set("US"); _profiles.Create("Alex", 2, out _); _profiles.Create("Bo", 1, out _); _profiles.SetLook(1, Gender.Male, 4); _profiles.SetLook(2, Gender.Male, 5); _profiles.Select(1);
            new ProgressStore(_save, ProfileService.ProgressKey(2)).AddCoins(777); ProfileFlow.OpenedFromMenu = true; return Profile();
        }

        [Test] public void Edit_ChangesNameAndColour_AndNothingElse_EmptyKeepsTheOldName()
        {
            var s = TwoDrivers(); s.cards[1].editButton.Click(); var d = s.createDialog; Assert.IsTrue(d.IsOpen && d.IsEdit); Assert.AreEqual("Bo", d.RawName); Assert.AreEqual(1, d.SelectedColor); Assert.IsFalse(d.skip.gameObject.activeSelf);
            StringAssert.Contains("UNITED STATES", d.countryButton.label.text); d.SetName("Nova"); d.SelectColor(5); d.confirm.Click(); Assert.AreEqual("Nova", s.cards[1].nameText.text);
            s.OpenEdit(2); d.SetName("  "); d.confirm.Click(); s.OpenEdit(2); d.SetName("Zed"); d.cancel.Click();
            Start(); var p = _profiles.Get(2); Assert.AreEqual("Nova", p.name); Assert.AreEqual(5, p.colorIndex); Assert.AreEqual("US", p.countryCode); Assert.AreEqual(5, p.characterIndex); Assert.AreEqual(777, new ProgressStore(_save, ProfileService.ProgressKey(2)).Coins);
            Assert.AreEqual("Alex", _profiles.Get(1).name); Assert.AreEqual(1, _profiles.CurrentId, "editing does not change who drives");
        }

        [Test] public void Edit_ThenNewDriver_TheDialogIsTheApprovedOneAgain()
        {
            var s = TwoDrivers(); var d = s.createDialog; var at = ((RectTransform)d.confirm.transform).anchoredPosition; var size = d.panel.sizeDelta;
            s.OpenEdit(1); var row = Rect(d.countryButton.transform); foreach (var r in d.upper) if (r.gameObject.activeSelf) Assert.IsFalse(row.Overlaps(Rect(r)), r.name); Assert.IsFalse(row.Overlaps(World(d.confirm))); Assert.IsFalse(row.Overlaps(World(d.genderButton))); d.cancel.Click();
            s.OpenCreate(); Assert.IsFalse(d.IsEdit); Assert.AreEqual(at, ((RectTransform)d.confirm.transform).anchoredPosition); Assert.AreEqual(size, d.panel.sizeDelta); Assert.AreEqual("", d.RawName); Assert.AreEqual("CONFIRM", d.confirm.label.text); Assert.IsTrue(d.skip.gameObject.activeSelf); Assert.IsFalse(d.countryButton.gameObject.activeSelf || d.genderButton.gameObject.activeSelf);
        }

        [Test] public void Edit_ChangesCountryAndGenderOfThatDriver_AndComesBack()
        {
            var s = TwoDrivers(); s.OpenEdit(2); s.createDialog.SetName("Nova"); s.createDialog.countryButton.Click(); Assert.AreEqual(SceneNames.Country, LoadingFlow.Target); Assert.AreEqual("Nova", _profiles.Get(2).name, "the typed name is not lost");
            var c = Country(); Assert.AreEqual("US", c.SelectedCode); Assert.AreEqual("CANCEL", c.skipButton.label.text); c.Select("JP"); c.acceptButton.Click(); Assert.AreEqual(SceneNames.Profile, LoadingFlow.Target); Assert.AreEqual("JP", _profiles.Get(2).countryCode); Assert.AreEqual("US", _profiles.Get(1).countryCode);
            s = Profile(); Assert.IsTrue(s.createDialog.IsEdit && s.createDialog.IsOpen); StringAssert.Contains("JAPAN", s.createDialog.countryButton.label.text); Assert.AreEqual(0, ProfileFlow.EditId); Assert.IsTrue(s.BackVisible);
            s.createDialog.genderButton.Click(); Assert.AreEqual(SceneNames.Gender, LoadingFlow.Target); var g = GenderS(); Assert.AreEqual(Gender.Male, g.Selected); Assert.AreEqual(5, g.CardFor(Gender.Male).lookIndex, "the look of the edited driver"); Assert.IsTrue(g.BackVisible); Assert.IsFalse(g.skipButton.gameObject.activeSelf);
            g.Select(Gender.Female); g.continueButton.Click(); Assert.AreEqual(SceneNames.Profile, LoadingFlow.Target); Assert.AreEqual(Gender.Female, _profiles.Get(2).gender); Assert.AreEqual(Gender.Male, _profiles.Get(1).gender); Assert.AreEqual(1, _profiles.CurrentId);
        }

        [Test] public void Edit_CancelAndBack_ChangeNothing()
        {
            var s = TwoDrivers();
            foreach (bool android in new[] { false, true })
            {
                s.OpenEdit(2); s.createDialog.countryButton.Click(); var c = Country(); c.Select("JP"); if (android) Assert.IsTrue(c.OnBack()); else c.skipButton.Click(); Assert.IsFalse(c.QuitPopupVisible); Assert.AreEqual(SceneNames.Profile, LoadingFlow.Target); Assert.AreEqual("US", _profiles.Get(2).countryCode); Assert.AreEqual("US", _country.CountryCode);
                s = Profile(); s.createDialog.genderButton.Click(); var g = GenderS(); g.Select(Gender.Female); if (android) g.OnBack(); else g.backButton.Click(); Assert.AreEqual(SceneNames.Profile, LoadingFlow.Target); Assert.AreEqual(Gender.Male, _profiles.Get(2).gender); s = Profile(); s.createDialog.cancel.Click();
            }
        }

        [Test] public void OldProfile_SeesNoQuestion_AndLosesNothing()
        {
            Directory.CreateDirectory(_dir); File.WriteAllText(Path.Combine(_dir, "profiles.json"), "{\"currentId\":2,\"profiles\":[{\"id\":1,\"name\":\"Old One\",\"colorIndex\":3,\"_gender\":1,\"_characterIndex\":7,\"_countryCode\":\"FR\"},{\"id\":2,\"name\":\"Old Two\",\"colorIndex\":4,\"_gender\":2,\"_characterIndex\":2,\"_countryCode\":\"IN\"}]}");
            File.WriteAllText(Path.Combine(_dir, "country.json"), "{\"code\":\"IN\"}"); new SaveService(_dir).Save(ProfileService.ProgressKey(2), new ProgressData { coins = 4321 });
            Start(); Assert.AreEqual(SceneNames.MainMenu, Entry()); var p = _profiles.Current; Assert.AreEqual("Old Two", p.name); Assert.AreEqual(4, p.colorIndex); Assert.AreEqual(Gender.Female, p.gender); Assert.AreEqual(2, p.characterIndex); Assert.AreEqual("IN", p.countryCode); Assert.AreEqual("IN", _country.CountryCode);
            Assert.AreEqual("Old One", _profiles.Get(1).name); Assert.AreEqual("FR", _profiles.Get(1).countryCode); Assert.AreEqual(4321, new ProgressStore(_save, ProfileService.ProgressKey(2)).Coins);
        }

        [Test] public void Prefabs_HaveTheNewButtons()
        {
            T Load<T>(string n) where T : Component => AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/" + n + ".prefab").GetComponent<T>();
            var c = Load<CountryScreen>("CountryScreen"); Assert.IsNotNull(c.skipButton); Assert.IsNotNull(Load<GenderScreen>("GenderScreen").skipButton); var p = Load<ProfileScreen>("ProfileScreen"); foreach (var card in p.cards) Assert.IsNotNull(card.editButton);
            var d = p.createDialog; Assert.IsNotNull(d.skip); Assert.IsNotNull(d.countryButton); Assert.IsNotNull(d.genderButton); Assert.IsNotNull(d.panel); Assert.Greater(d.upper.Length, 10);
        }
    }
}
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.Tests
{
    public class CountryTests
    {
        string _dir;
        readonly List<GameObject> _made = new List<GameObject>();

        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; return true; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_country_" + Guid.NewGuid().ToString("N")); ProfileFlow.ResetToDefault(); GenderFlow.OpenedFromCreate = false; RealDrive.Core.Ads.Service = null; }
        [TearDown]
        public void TearDown()
        {
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
            ProfileFlow.ResetToDefault(); GenderFlow.OpenedFromCreate = false; SplashFlow.ResetToDefault(); LoadingFlow.Target = SceneNames.MainMenu; RealDrive.Core.Ads.Service = null;
        }

        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");

        Transform Host(float w = 1920f, float h = 1080f)
        {
            var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host);
            var rt = (RectTransform)host.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(w, h);
            return host.transform;
        }

        CountryScreen MakeScreen(CountryService c, ProfileService p, ISceneLoader loader, string chosen, float w = 1920f, float h = 1080f)
        {
            var s = CountryScreen.Build(Theme(), Host(w, h)); s.Bind(c, p, loader); s.fit.Apply(); if (chosen.Length > 0) s.Select(chosen); return s;
        }

        static Rect WorldRect(RectTransform rt)
        {
            var c = new Vector3[4]; rt.GetWorldCorners(c);
            return Rect.MinMaxRect(Mathf.Min(c[0].x, c[2].x), Mathf.Min(c[0].y, c[2].y), Mathf.Max(c[0].x, c[2].x), Mathf.Max(c[0].y, c[2].y));
        }

        // ---------------------------------------------------------------- data
        [Test] public void List_Has50UniqueCodes_AllWithAFlagSprite()
        {
            Assert.AreEqual(50, CountryData.All.Count); Assert.AreEqual(CountryData.Count, CountryData.All.Count);
            var seen = new HashSet<string>(); var lib = FlagLibrary.Load();
            Assert.IsNotNull(lib, "Resources/FlagLibrary.asset (run Real Drive > UI > Build Country Screen)");
            foreach (var c in CountryData.All)
            {
                Assert.IsTrue(seen.Add(c.code), "duplicate " + c.code);
                Assert.AreEqual(2, c.code.Length); Assert.AreEqual(c.code.ToUpperInvariant(), c.code);
                Assert.IsNotNull(FlagLibrary.Get(c.code), "no flag sprite for " + c.code);
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/_Project/Art/Flags/flag_{c.code}.png"), "no flag png for " + c.code);
            }
            Assert.IsNull(FlagLibrary.Get("XX")); Assert.IsNull(FlagLibrary.Get(""));
        }

        [Test] public void List_IsSortedByName_AndNamesAreUpperCase()
        {
            for (int i = 1; i < CountryData.All.Count; i++) Assert.Less(string.CompareOrdinal(CountryData.All[i - 1].name, CountryData.All[i].name), 0, CountryData.All[i - 1].name + " < " + CountryData.All[i].name);
            foreach (var c in CountryData.All) Assert.AreEqual(c.name.ToUpperInvariant(), c.name);
            Assert.AreEqual("ARGENTINA", CountryData.All[0].name); Assert.AreEqual("VIETNAM", CountryData.All[49].name);
            Assert.AreEqual("UNITED KINGDOM", CountryData.NameOf("gb")); Assert.AreEqual("UAE", CountryData.NameOf("AE")); Assert.AreEqual("", CountryData.NameOf("XX"));
        }

        [Test] public void DefaultCountry_IsInTheList_AndUnitedStates()
        {
            Assert.IsTrue(CountryData.Contains(CountryData.DefaultCode)); Assert.AreEqual("UNITED STATES", CountryData.NameOf(CountryData.DefaultCode));
        }

        // ---------------------------------------------------------------- service
        [Test] public void CountryService_SaveLoadClear()
        {
            var save = new SaveService(_dir); var c = new CountryService(save);
            Assert.IsFalse(c.HasCountry); Assert.AreEqual("", c.CountryCode);
            Assert.IsFalse(c.Set("XX"), "not in the list"); Assert.IsFalse(c.HasCountry);
            Assert.IsTrue(c.Set("pk")); Assert.IsTrue(c.HasCountry); Assert.AreEqual("PK", c.CountryCode);
            var again = new CountryService(new SaveService(_dir)); Assert.IsTrue(again.HasCountry); Assert.AreEqual("PK", again.CountryCode, "survives a restart");
            again.Clear(); Assert.IsFalse(again.HasCountry); Assert.AreEqual("", again.CountryCode);
            Assert.IsFalse(new CountryService(new SaveService(_dir)).HasCountry, "cleared on disk too");
        }

        [Test] public void CountryService_IgnoresAStoredCodeThatIsNotInTheList()
        {
            var save = new SaveService(_dir); save.Save(CountryService.SaveKey, new CountrySave { code = "ZZ" });
            Assert.IsFalse(new CountryService(save).HasCountry);
        }

        [Test] public void NewProfiles_CopyTheCountryCode()
        {
            var save = new SaveService(_dir); var country = new CountryService(save); var p = new ProfileService(save) { Country = country }; NameError err;
            var a = p.Create("A", 0, out err); Assert.AreEqual("", a.countryCode, "no country yet");
            country.Set("BR"); var b = p.Create("B", 1, out err); Assert.AreEqual("BR", b.countryCode);
            Assert.AreEqual("BR", new ProfileService(save).Get(b.id).countryCode, "saved with the profile");
            Assert.IsTrue(p.SetCountry(1, "fr")); Assert.AreEqual("FR", p.Get(1).countryCode); Assert.IsFalse(p.SetCountry(1, "XX")); Assert.IsFalse(p.SetCountry(3, "FR"));
        }

        // ---------------------------------------------------------------- flow
        [Test] public void Flow_NoCountry_GoesToCountry_SavedCountry_GoesToProfile()
        {
            var save = new SaveService(_dir); var profiles = new ProfileService(save); var country = new CountryService(save);
            Assert.AreEqual(SceneNames.Country, ProfileFlow.EntryScene(profiles, country));
            country.Set("DE");
            Assert.AreEqual(SceneNames.Profile, ProfileFlow.EntryScene(profiles, country), "no driver yet");
            NameError err; profiles.Create("A", 0, out err); profiles.Select(1);
            Assert.AreEqual(SceneNames.Gender, ProfileFlow.EntryScene(profiles, country), "existing flow after the country step is unchanged");
            country.Clear(); Assert.AreEqual(SceneNames.Country, ProfileFlow.EntryScene(profiles, country));
            Assert.AreEqual(SceneNames.Profile, ProfileFlow.EntryScene(new ProfileService(new SaveService(_dir + "_x")), null), "no country service = old behaviour");
        }

        [Test] public void Flow_BuildSettingsOrder_LoadingCountryProfile()
        {
            var names = new List<string>(); foreach (var s in EditorBuildSettings.scenes) names.Add(Path.GetFileNameWithoutExtension(s.path));
            int l = names.IndexOf(SceneNames.Loading), c = names.IndexOf(SceneNames.Country), p = names.IndexOf(SceneNames.Profile);
            Assert.GreaterOrEqual(l, 0); Assert.AreEqual(l + 1, c, "Country directly after Loading"); Assert.AreEqual(c + 1, p, "Profile directly after Country");
        }

        // ---------------------------------------------------------------- screen
        [Test] public void Screen_Structure_ScrollGridWithFourColumnsAnd50Tiles()
        {
            var s = MakeScreen(new CountryService(null), new ProfileService(null), null, "");
            Assert.AreEqual(50, s.tiles.Length); Assert.IsNotNull(s.scroll); Assert.IsNotNull(s.viewport.GetComponent<RectMask2D>()); Assert.IsNotNull(s.scrollbar); Assert.AreSame(s.scrollbar, s.scroll.verticalScrollbar);
            Assert.IsFalse(s.scroll.horizontal); Assert.IsTrue(s.scroll.vertical);
            var x = new HashSet<float>(); for (int i = 0; i < 50; i++) { var p = ((RectTransform)s.tiles[i].transform).anchoredPosition; if (i < 4) x.Add(p.x); Assert.AreEqual(CountryScreen.CellPosition(i), p); }
            Assert.AreEqual(4, x.Count, "4 columns"); Assert.AreEqual(194f, CountryScreen.ColumnPitch, "tile 150 + gap 44");
            Assert.AreEqual(new Vector2(870, 860), s.panel.sizeDelta);
            Assert.AreEqual(CountryData.All[0].code, s.tiles[0].code); Assert.AreEqual(CountryData.All[49].code, s.tiles[49].code, "tiles follow the sorted list");
            Assert.IsNull(s.GetComponentInChildren<LayoutGroup>(), "no layout rebuilds");
        }

        [Test] public void Accept_IsAlwaysActive_NothingIsPreselected_ASavedCountryIs()
        {
            var none = MakeScreen(new CountryService(null), new ProfileService(null), null, "");   // PROMPT_62: never grey (it was grey until a tile was chosen)
            Assert.IsNull(none.SelectedCode); Assert.IsTrue(none.AcceptEnabled); foreach (var t in none.tiles) Assert.IsFalse(t.Selected);
            var c = new CountryService(null); c.Set("IN"); var pre = MakeScreen(c, new ProfileService(null), null, "");
            Assert.AreEqual("IN", pre.SelectedCode); Assert.IsTrue(pre.AcceptEnabled); Assert.IsTrue(pre.TileFor("IN").Selected);
            Assert.IsTrue(pre.selectedText.text.Contains("INDIA"));
        }

        [Test] public void Preselected_TileIsScrolledIntoView()
        {
            var vn = new CountryService(null); vn.Set("VN"); var ar = new CountryService(null); ar.Set("AR"); var s = MakeScreen(vn, new ProfileService(null), null, "");   // the last row
            float y = s.content.anchoredPosition.y, cell = CountryScreen.GridTop + (49 / 4) * CountryScreen.RowPitch;
            Assert.Greater(y, 0f); Assert.GreaterOrEqual(cell, y); Assert.LessOrEqual(cell + CountryTileView.CellHeight, y + CountryScreen.ViewportSize.y + 1f, "the whole cell is inside the viewport");
            Assert.AreEqual(0f, MakeScreen(ar, new ProfileService(null), null, "").content.anchoredPosition.y, "first row: no scroll");
        }

        [Test] public void Tap_SelectsOnlyOne_WithTickScaleAndGlow()
        {
            var s = MakeScreen(new CountryService(null), new ProfileService(null), null, "");
            s.tiles[3].button.onClick.Invoke(); Assert.AreEqual(s.tiles[3].code, s.SelectedCode); Assert.IsTrue(s.AcceptEnabled);
            s.tiles[7].button.onClick.Invoke();
            int on = 0; foreach (var t in s.tiles) if (t.Selected) on++;
            Assert.AreEqual(1, on); Assert.IsFalse(s.tiles[3].Selected);
            var sel = s.tiles[7]; Assert.AreEqual(1.08f, sel.tile.localScale.x, 1e-4f); Assert.IsTrue(sel.badge.gameObject.activeSelf); Assert.IsTrue(sel.glow.gameObject.activeSelf);
            Assert.IsFalse(s.tiles[3].badge.gameObject.activeSelf); Assert.AreEqual(1f, s.tiles[3].tile.localScale.x);
            Assert.IsFalse(s.Select("XX"), "unknown code ignored"); Assert.AreEqual(sel.code, s.SelectedCode);
        }

        [Test] public void Accept_SavesTheCountry_AndGoesToProfile()
        {
            var save = new SaveService(_dir); var country = new CountryService(save); var profiles = new ProfileService(save); var loader = new FakeLoader();
            var s = MakeScreen(country, profiles, loader, "");
            s.Select("JP"); Assert.IsTrue(s.Accept());
            Assert.AreEqual("JP", country.CountryCode); Assert.AreEqual("JP", new CountryService(new SaveService(_dir)).CountryCode);
            Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.Profile, LoadingFlow.Target);
        }

        [Test] public void Accept_ButtonClick_DoesTheSame()
        {
            var save = new SaveService(_dir); var country = new CountryService(save); var loader = new FakeLoader();
            var s = MakeScreen(country, new ProfileService(save), loader, "IN");
            s.acceptButton.Click(); Assert.AreEqual("IN", country.CountryCode); Assert.AreEqual(SceneNames.Profile, LoadingFlow.Target);
        }

        [Test] public void Back_OpensQuitPopup_NoClosesIt_YesQuits()
        {
            var s = MakeScreen(new CountryService(null), new ProfileService(null), null, ""); int quit = 0; s.QuitAction = () => quit++;
            Assert.IsFalse(s.QuitPopupVisible);
            Assert.IsTrue(s.OnBack()); Assert.IsTrue(s.QuitPopupVisible, "Android back opens QUIT GAME?"); Assert.AreEqual(0, quit);
            Assert.AreEqual("QUIT GAME?", s.quitPopup.titleText.text.ToUpperInvariant());
            s.quitPopup.no.Click(); Assert.IsFalse(s.QuitPopupVisible); Assert.AreEqual(0, quit);
            s.OnBack(); Assert.IsTrue(s.QuitPopupVisible); s.OnBack(); Assert.IsFalse(s.QuitPopupVisible, "back again = NO");
            s.OnBack(); s.quitPopup.yes.Click(); Assert.AreEqual(1, quit); Assert.IsFalse(s.QuitPopupVisible);
        }

        [Test] public void Shimmer_OnlyOnAccept_AndNoOtherButton()
        {
            var s = MakeScreen(new CountryService(null), new ProfileService(null), null, "");
            int n = 0; foreach (var sh in s.GetComponentsInChildren<UIShimmer>(true)) { n++; Assert.AreSame(s.acceptButton.shimmer, sh); }
            Assert.AreEqual(Theme().shimmerEnabled ? 1 : 0, n);
        }

        [Test] public void Layout_AdSlotsAndPanelDoNotOverlap_At1920And2400()
        {
            foreach (var (w, h) in new[] { (1920f, 1080f), (2146f, 966f) })   // 2146 x 966 = 2400x1080 through the canvas scaler (match 0.5)
            {
                var s = MakeScreen(new CountryService(null), new ProfileService(null), null, "", w, h);
                var left = WorldRect(s.adSlot.Rect); var panel = WorldRect(s.panel); Assert.AreEqual(1, s.GetComponentsInChildren<AdSlot>(true).Length, "PROMPT_65: one square ad");
                Assert.IsFalse(left.Overlaps(panel), "ad vs panel at " + w + "x" + h);
                var screenRect = new Rect(-w / 2f, -h / 2f, w, h);
                foreach (var r in new[] { left, panel }) Assert.IsTrue(screenRect.Contains(r.min) && screenRect.Contains(r.max), "inside the screen at " + w + "x" + h);
                if (w == 1920f) { Assert.AreEqual(1f, s.fit.Scale); Assert.AreEqual(900f, left.width, 0.01f); Assert.AreEqual(750f, left.height, 0.01f); Assert.AreEqual(1010f - 960f, panel.xMin, 0.01f, "panel x1010"); Assert.AreEqual(540f - 140f, panel.yMax, 0.01f, "panel y140"); }
                else Assert.Less(s.fit.Scale, 1f);
            }
        }

        // ---------------------------------------------------------------- ad slot
        [Test] public void AdSlot_ReservesItsSize_InEveryMode()
        {
            var host = Host();
            foreach (var type in new[] { AdSlotType.BottomBanner, AdSlotType.MediumRectangle })
            {
                var slot = AdSlot.Build(Theme(), host, type, type == AdSlotType.BottomBanner ? RealDrive.Core.AdPlacement.BannerMode : RealDrive.Core.AdPlacement.MrecCountry);
                var size = type == AdSlotType.BottomBanner ? new Vector2(970, 152) : new Vector2(900, 750);
                Assert.AreEqual(size, slot.Rect.sizeDelta); Assert.AreEqual(size, slot.reservedSize);
                slot.Step(); Assert.IsFalse(slot.PlateVisible, "no ad service: invisible"); Assert.AreEqual(size, slot.Rect.sizeDelta, "...but the space stays");
                slot.ShowPlate(true); Assert.IsTrue(slot.PlateVisible); Assert.AreEqual(size, slot.Rect.sizeDelta);
                foreach (var g in slot.GetComponentsInChildren<Graphic>(true)) Assert.IsFalse(g.raycastTarget, "the plate never blocks touches");
            }
        }

        // ---------------------------------------------------------------- gender screen ad slot (section 7)
        [Test] public void Gender_HasASquareAd_NotOverlappingTheMainElements_At1920And2400()
        {
            foreach (var (w, h) in new[] { (1920f, 1080f), (2146f, 966f) })
            {
                var s = GenderScreen.Build(Theme(), Host(w, h)); s.fit.Apply();
                Assert.IsNotNull(s.adSlot, "square slot"); Assert.AreEqual(AdSlotType.MediumRectangle, s.adSlot.type); Assert.AreEqual(new Vector2(900, 750), s.adSlot.Rect.sizeDelta);
                var ad = WorldRect(s.adSlot.Rect);
                var others = new List<(string, RectTransform)> { ("continue", (RectTransform)s.continueButton.transform), ("back", (RectTransform)s.backButton.transform), ("title", s.titleBanner) };
                foreach (var c in s.cards) { others.Add((c.gender + " card", (RectTransform)c.transform)); others.Add((c.gender + " prev", (RectTransform)c.prevButton.transform)); others.Add((c.gender + " next", (RectTransform)c.nextButton.transform)); }
                foreach (var (name, rt) in others) Assert.IsFalse(ad.Overlaps(WorldRect(rt)), name + " overlaps the ad slot at " + w + "x" + h);
                var screenRect = new Rect(-w / 2f, -h / 2f, w, h);
                foreach (var (name, rt) in others) { var r = WorldRect(rt); Assert.IsTrue(screenRect.Contains(r.min) && screenRect.Contains(r.max), name + " leaves the screen at " + w + "x" + h); }
                int slots = 0; foreach (var a in s.GetComponentsInChildren<AdSlot>(true)) { slots++; Assert.AreEqual(AdSlotType.MediumRectangle, a.type); }
                Assert.AreEqual(1, slots);
            }
        }
    }
}

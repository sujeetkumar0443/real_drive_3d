using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RealDrive.Tests
{
    public class SettingsTests
    {
        readonly List<GameObject> _made = new List<GameObject>();
        string _dir; float _listenerVolume;

        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public int Calls;
            public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; Calls++; return true; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_set_" + Guid.NewGuid().ToString("N")); _listenerVolume = AudioListener.volume; Reset(); }
        [TearDown]
        public void TearDown()
        {
            Reset();
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
            AudioListener.volume = _listenerVolume;
        }
        static void Reset() { PauseFlow.Reset(); GamePauseState.Paused = false; Time.timeScale = 1f; AudioListener.pause = false; UIShimmer.ResetForTests(); LoadingFlow.Target = SceneNames.MainMenu; LevelSession.CurrentLevel = 0; AppLinks.ResetForTests(); Haptics.ResetForTests(); }

        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");
        GameSettingsService NewSettings() => new GameSettingsService(new SaveService(_dir), false);

        Transform Host(float w, float h)
        {
            var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host);
            var rt = (RectTransform)host.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(w, h);
            return host.transform;
        }

        SettingsScreen Make(FakeLoader loader, GameSettingsService settings = null, float w = 1920f, float h = 1080f, SettingsMode mode = SettingsMode.Menu)
        {
            var s = SettingsScreen.Build(Theme(), Host(w, h));
            s.Bind(settings ?? NewSettings(), loader, mode); s.fit.Apply();
            return s;
        }

        static Rect WorldRect(RectTransform rt) { var c = new Vector3[4]; rt.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }
        static Vector2 Pos(Component c) { var r = (RectTransform)c.transform; return new Vector2(r.anchoredPosition.x, -r.anchoredPosition.y); }   // top-left origin, y down
        static Vector2 Size(Component c) => ((RectTransform)c.transform).sizeDelta;
        static string AllText(Component c) => string.Join("|", c.GetComponentsInChildren<TextMeshProUGUI>(true).Select(t => t.text));

        // ------------------------------------------------------------------ data
        [Test] public void Defaults_OfEverySetting()
        {
            var s = NewSettings();
            Assert.IsTrue(s.SoundOn); Assert.IsTrue(s.MusicOn); Assert.IsTrue(s.VibrationOn);
            Assert.AreEqual(QualityPreset.Medium, s.Quality); Assert.AreEqual(ControlScheme.Buttons, s.ControlScheme);
            Assert.AreEqual(0.6f, s.SteeringSensitivity01, 1e-4f); Assert.AreEqual(1f, s.SteeringSensitivity, 1e-4f, "0.6 on the slider is the old neutral sensitivity");
        }

        [Test] public void EverySetter_SavesAndReloads()
        {
            var a = NewSettings();
            a.SetSoundOn(false); a.SetMusicOn(false); a.SetVibrationOn(false); a.SetQuality(QualityPreset.High); a.SetControlScheme(ControlScheme.Tilt); a.SetSteeringSensitivity01(0.85f);
            var b = NewSettings();
            Assert.IsFalse(b.SoundOn); Assert.IsFalse(b.MusicOn); Assert.IsFalse(b.VibrationOn);
            Assert.AreEqual(QualityPreset.High, b.Quality); Assert.AreEqual(ControlScheme.Tilt, b.ControlScheme); Assert.AreEqual(0.85f, b.SteeringSensitivity01, 1e-4f);
            b.SetVibrationOn(true); b.SetControlScheme(ControlScheme.Wheel);
            var c = NewSettings(); Assert.IsTrue(c.VibrationOn); Assert.AreEqual(ControlScheme.Wheel, c.ControlScheme);
        }

        [Test] public void SensitivityMap_IsTheExistingRange_AndInvertible()
        {
            Assert.AreEqual(GameSettingsService.MinSensitivity, SteeringSensitivityMap.FromSlider(0f), 1e-5f);
            Assert.AreEqual(1f, SteeringSensitivityMap.FromSlider(0.6f), 1e-5f);
            Assert.AreEqual(GameSettingsService.MaxSensitivity, SteeringSensitivityMap.FromSlider(1f), 1e-5f);
            Assert.AreEqual(GameSettingsService.MinSensitivity, SteeringSensitivityMap.FromSlider(-3f), 1e-5f); Assert.AreEqual(GameSettingsService.MaxSensitivity, SteeringSensitivityMap.FromSlider(9f), 1e-5f);
            for (float v = 0f; v <= 1.0001f; v += 0.05f) Assert.AreEqual(v, SteeringSensitivityMap.ToSlider(SteeringSensitivityMap.FromSlider(v)), 1e-4f);
            var s = NewSettings(); s.SetSteeringSensitivity01(5f); Assert.AreEqual(1f, s.SteeringSensitivity01, 1e-5f); s.SetSteeringSensitivity01(-1f); Assert.AreEqual(0f, s.SteeringSensitivity01, 1e-5f);
        }

        [Test] public void QualityMapping_AppliesTheExpectedValues()
        {
            var lo = QualityApplier.Describe(QualityPreset.Low); var me = QualityApplier.Describe(QualityPreset.Medium); var hi = QualityApplier.Describe(QualityPreset.High);
            Assert.AreEqual((0.7f, 25f, 1, 512), (lo.renderScale, lo.shadowDistance, lo.msaa, lo.shadowResolution));
            Assert.AreEqual((0.85f, 35f, 1, 1024), (me.renderScale, me.shadowDistance, me.msaa, me.shadowResolution));
            Assert.AreEqual((1.0f, 50f, 2, 2048), (hi.renderScale, hi.shadowDistance, hi.msaa, hi.shadowResolution));
            Assert.Less(lo.renderScale, me.renderScale); Assert.Less(me.renderScale, hi.renderScale);
        }

        [Test] public void ControlSchemes_AllThreeAreImplemented()
        {
            Assert.IsTrue(ControlSchemes.IsImplemented(ControlScheme.Buttons)); Assert.IsTrue(ControlSchemes.IsImplemented(ControlScheme.Tilt)); Assert.IsTrue(ControlSchemes.IsImplemented(ControlScheme.Wheel));
            Assert.IsFalse(ControlSchemes.IsImplemented((ControlScheme)3));
        }

        [Test] public void Haptics_RespectsTheSetting()
        {
            var s = NewSettings(); Haptics.Settings = s;
            Assert.IsTrue(Haptics.Vibrate(50)); Assert.AreEqual(1, Haptics.RequestCount);
            s.SetVibrationOn(false); Assert.IsFalse(Haptics.Vibrate(50)); Assert.AreEqual(1, Haptics.RequestCount, "off: nothing requested");
            s.SetVibrationOn(true); Assert.IsFalse(Haptics.Vibrate(0)); Assert.AreEqual(1, Haptics.RequestCount);
        }

        [Test] public void AppLinks_PrivacyIsTheOwnersPage_AndRateLinkFromTheIdentifier()
        {
            Assert.AreEqual("https://sites.google.com/view/real-drive-3d/home", AppLinks.PrivacyPolicyUrl); Assert.AreEqual(AppLinks.PrivacyPolicyUrl, AppLinks.PrivacyUrl);
            Assert.AreEqual(Uri.UriSchemeHttps, new Uri(AppLinks.PrivacyPolicyUrl).Scheme);
            Assert.AreEqual("market://details?id=com.x.y", AppLinks.RateMarketUrl("com.x.y")); Assert.AreEqual("https://play.google.com/store/apps/details?id=com.x.y", AppLinks.RateWebUrl("com.x.y"));
            Assert.IsFalse(AppLinks.Open("")); Assert.IsFalse(AppLinks.Open(null));
        }

        // ------------------------------------------------------------------ screen: texts, controls
        [Test] public void Screen_ShowsEveryLabelIconAndVersion()
        {
            var s = Make(new FakeLoader());
            foreach (var want in new[] { "SETTINGS", "SOUND EFFECTS", "MUSIC", "VIBRATION", "GRAPHICS", "CONTROLS", "SENSITIVITY", "LOW", "MEDIUM", "HIGH", "ARROWS", "TILT", "WHEEL", "PRIVACY POLICY", "RATE US", "VERSION " + Application.version })
                StringAssert.Contains(want, AllText(s));
            Assert.AreSame(IconLibrary.Get(IconId.Shield), s.privacyButton.icon.sprite); Assert.AreSame(IconLibrary.Get(IconId.Star), s.rateButton.icon.sprite);
            Assert.AreEqual("60", s.valueText.text);
            Assert.IsFalse(AllText(s).ToUpperInvariant().Contains("APPLY"), "no Apply button: settings save at once");
        }

        [Test] public void Toggles_FlipAndPersist_WithTheRightLook()
        {
            var settings = NewSettings(); var s = Make(new FakeLoader(), settings); var t = Theme();
            Assert.AreEqual("ON", s.soundToggle.label.text); Assert.AreSame(t.Icon(UiIcon.Check), s.soundToggle.icon.sprite); Assert.AreSame(t.Button(ButtonVariant.Green).normal, s.soundToggle.GetComponent<Image>().sprite);
            s.soundToggle.Click();
            Assert.IsFalse(settings.SoundOn); Assert.IsFalse(NewSettings().SoundOn, "saved at once");
            Assert.AreEqual("OFF", s.soundToggle.label.text); Assert.AreSame(t.Icon(UiIcon.Close), s.soundToggle.icon.sprite); Assert.AreSame(t.Button(ButtonVariant.Red).normal, s.soundToggle.GetComponent<Image>().sprite);
            Assert.AreEqual(Color.white, s.soundToggle.label.color, "OFF text is white");
            Assert.AreNotEqual(Color.white, (Color)s.musicToggle.label.color, "ON text is dark");
            s.soundToggle.Click(); Assert.IsTrue(settings.SoundOn); Assert.IsTrue(NewSettings().SoundOn);
            s.musicToggle.Click(); Assert.IsFalse(settings.MusicOn); Assert.IsTrue(settings.SoundOn, "toggles are independent");
            Haptics.Settings = settings; int before = Haptics.RequestCount;
            s.vibrationToggle.Click(); Assert.IsFalse(settings.VibrationOn); Assert.AreEqual(before, Haptics.RequestCount, "turning it off does not buzz");
            s.vibrationToggle.Click(); Assert.IsTrue(settings.VibrationOn); Assert.AreEqual(before + 1, Haptics.RequestCount, "turning it on confirms with one buzz");
        }

        [Test] public void Toggles_AreSlantedKitButtons_NotPillSwitches()
        {
            var s = Make(new FakeLoader());
            foreach (var b in new[] { s.soundToggle, s.musicToggle, s.vibrationToggle }) { Assert.AreEqual(new Vector2(200f, 66f), Size(b)); Assert.IsNotNull(b.GetComponent<UIButton>()); Assert.IsNull(b.GetComponent<Toggle>()); Assert.IsNull(b.shimmer); }
        }

        [Test] public void Selectors_SelectExactlyOneOption_AndSaveIt()
        {
            var settings = NewSettings(); var s = Make(new FakeLoader(), settings);
            for (int i = 0; i < 3; i++)
            {
                s.graphics.Pick(i);
                Assert.AreEqual(i, s.graphics.Index); Assert.AreEqual((QualityPreset)i, settings.Quality); Assert.AreEqual((QualityPreset)i, NewSettings().Quality);
                Assert.AreEqual(1, s.graphics.glows.Count(g => g.gameObject.activeSelf), "one glow");
                Assert.IsTrue(s.graphics.glows[i].gameObject.activeSelf);
                var on = s.graphics.segments[i].sprite;
                var others = Enumerable.Range(0, 3).Where(k => k != i).Select(k => s.graphics.segments[k].sprite).ToArray();
                Assert.AreNotSame(on, others[0], "only one gold segment"); Assert.AreSame(others[0], others[1]);
                float lumOn = Lum(s.graphics.labels[i].color);
                for (int k = 0; k < 3; k++) if (k != i) Assert.Less(lumOn, Lum(s.graphics.labels[k].color), "selected text is dark, the others light");
            }
            Assert.AreEqual(3, s.controls.Count); Assert.AreEqual(0, s.controls.Index);
        }
        static float Lum(Color c) => c.r + c.g + c.b;

        [Test] public void Selector_SameOptionAgain_DoesNothing()
        {
            var settings = NewSettings(); var s = Make(new FakeLoader(), settings); int n = 0; s.graphics.Changed += _ => n++;
            s.graphics.Pick(1); Assert.AreEqual(0, n, "Medium is already selected"); s.graphics.Pick(2); Assert.AreEqual(1, n); s.graphics.Pick(99); s.graphics.Pick(-1); Assert.AreEqual(1, n);
        }

        [Test] public void Controls_Tilt_IsSaved()
        {
            var settings = NewSettings(); var s = Make(new FakeLoader(), settings);
            s.controls.Pick(1); Assert.AreEqual(ControlScheme.Tilt, settings.ControlScheme); Assert.AreEqual(ControlScheme.Tilt, NewSettings().ControlScheme); Assert.AreEqual(1, s.controls.Index); Assert.IsFalse(s.toast.IsShowing);
        }

        [Test] public void Controls_AllThree_AreShownSavedAndReloaded()
        {
            var settings = NewSettings(); var s = Make(new FakeLoader(), settings);
            for (int i = 0; i < 3; i++) { Assert.IsTrue(s.controls.IsOptionVisible(i)); Assert.IsTrue(s.controls.hitAreas[i].gameObject.activeSelf); Assert.AreEqual(SettingsScreen.ControlLabels[i], s.controls.labels[i].text); }
            foreach (var scheme in new[] { ControlScheme.Wheel, ControlScheme.Tilt, ControlScheme.Buttons })
            {
                s.controls.Pick((int)scheme);
                Assert.AreEqual(scheme, settings.ControlScheme); Assert.AreEqual(scheme, NewSettings().ControlScheme, "saved"); Assert.AreEqual(SettingsScreen.ControlHints[(int)scheme], s.controlHint.text); Assert.IsFalse(s.toast.IsShowing);
                Assert.AreEqual((int)scheme, Make(new FakeLoader(), NewSettings()).controls.Index, "shown again when reopened");
            }
        }

        [Test] public void SavedValues_AreShownWhenTheScreenOpens()
        {
            var settings = NewSettings(); settings.SetMusicOn(false); settings.SetQuality(QualityPreset.High); settings.SetControlScheme(ControlScheme.Tilt); settings.SetSteeringSensitivity01(0.25f); settings.SetVibrationOn(false);
            var s = Make(new FakeLoader(), settings);
            Assert.AreEqual("OFF", s.musicToggle.label.text); Assert.AreEqual("ON", s.soundToggle.label.text); Assert.AreEqual("OFF", s.vibrationToggle.label.text);
            Assert.AreEqual(2, s.graphics.Index); Assert.AreEqual(1, s.controls.Index); Assert.AreEqual(0.25f, s.slider.Value, 1e-4f); Assert.AreEqual("25", s.valueText.text);
        }

        // ------------------------------------------------------------------ slider
        Vector2 PointOnTrack(SettingsSlider sl, float fraction)
        {
            var c = new Vector3[4]; sl.track.GetWorldCorners(c);
            return new Vector2(Mathf.Lerp(c[0].x, c[2].x, fraction), (c[0].y + c[2].y) / 2f);
        }
        static PointerEventData Ptr(Vector2 p) => new PointerEventData(null) { position = p };

        [Test] public void Slider_UpdatesTheValueLive_AndSavesOnRelease()
        {
            var settings = NewSettings(); var s = Make(new FakeLoader(), settings); float before = settings.SteeringSensitivity;
            s.slider.OnPointerDown(Ptr(PointOnTrack(s.slider, 0.25f)));
            Assert.AreEqual(0.25f, s.slider.Value, 0.01f); Assert.AreEqual("25", s.valueText.text, "text follows the finger");
            Assert.AreEqual(before, settings.SteeringSensitivity, "not saved while dragging"); Assert.IsTrue(s.slider.Dragging);
            s.slider.OnDrag(Ptr(PointOnTrack(s.slider, 0.9f))); Assert.AreEqual("90", s.valueText.text); Assert.AreEqual(before, settings.SteeringSensitivity);
            s.slider.OnPointerUp(Ptr(PointOnTrack(s.slider, 0.9f)));
            Assert.IsFalse(s.slider.Dragging); Assert.AreEqual(0.9f, settings.SteeringSensitivity01, 0.01f); Assert.AreEqual(0.9f, NewSettings().SteeringSensitivity01, 0.01f);
        }

        [Test] public void Slider_TapOnTheTrack_Works_AndTheValueClamps()
        {
            var settings = NewSettings(); var s = Make(new FakeLoader(), settings);
            s.slider.OnPointerDown(Ptr(PointOnTrack(s.slider, 1.6f))); s.slider.OnPointerUp(null);   // far past the right end
            Assert.AreEqual(1f, s.slider.Value, 1e-5f); Assert.AreEqual(1f, settings.SteeringSensitivity01, 1e-5f); Assert.AreEqual("100", s.valueText.text);
            s.slider.OnPointerDown(Ptr(PointOnTrack(s.slider, -0.7f))); s.slider.OnPointerUp(null);
            Assert.AreEqual(0f, s.slider.Value, 1e-5f); Assert.AreEqual(0f, settings.SteeringSensitivity01, 1e-5f); Assert.AreEqual("0", s.valueText.text);
            Assert.AreEqual(0f, SettingsSlider.ValueAt(-50f, 0f, 100f)); Assert.AreEqual(1f, SettingsSlider.ValueAt(500f, 0f, 100f)); Assert.AreEqual(0f, SettingsSlider.ValueAt(5f, 0f, 0f));
            s.slider.SetValue(7f); Assert.AreEqual(1f, s.slider.Value); s.slider.SetValue(float.NaN); Assert.AreEqual(0f, s.slider.Value);
        }

        [Test] public void Slider_HandleAndFillFollowTheValue()
        {
            var s = Make(new FakeLoader()); s.slider.Simulate(0.4f);
            Assert.AreEqual(0.4f, s.slider.handle.anchorMin.x, 1e-5f); Assert.AreEqual(0.4f, s.slider.fill.anchorMax.x, 1e-5f);
            Assert.AreEqual(new Vector2(50f, 60f), s.slider.handle.sizeDelta);
        }

        // ------------------------------------------------------------------ navigation
        [Test] public void MenuBack_ReturnsToTheMainMenu_ThroughLoading()
        {
            var l = new FakeLoader(); var s = Make(l);
            s.backButton.Click(); Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
            l.Calls = 0; LoadingFlow.Target = SceneNames.WorldTest;
            Assert.IsTrue(s.OnBack(), "Android Back is consumed"); Assert.AreEqual(1, l.Calls); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
        }

        [Test] public void MainMenu_Settings_OpensTheSettingsScene()
        {
            var l = new FakeLoader();
            Assert.IsTrue(MainMenuFlow.OnSettings(l)); Assert.AreEqual(SceneNames.Loading, l.Loaded); Assert.AreEqual(SceneNames.Settings, LoadingFlow.Target); Assert.AreEqual("Settings", SceneNames.Settings);
        }

        // ------------------------------------------------------------------ pause overlay
        PauseOverlay MakePause(GameSettingsService settings, float w = 1920f, float h = 1080f)
        {
            LevelSession.CurrentLevel = 9;
            PauseFlow.Configure(settings, new FakeLoader(), null);
            var o = PauseOverlay.Build(Theme(), Host(w, h), false); o.fit.Apply();
            return o;
        }

        [Test] public void Pause_Settings_OpensThePanelAbovePause_InOverlayMode()
        {
            var settings = NewSettings(); var o = MakePause(settings); PauseFlow.Open();
            Assert.IsTrue(o.IsOpen); Assert.AreEqual(0f, Time.timeScale);
            o.settingsButton.Click();
            Assert.IsTrue(SettingsFlow.OverlayOpen); var s = SettingsFlow.Overlay; Assert.IsNotNull(s);
            Assert.AreEqual(SettingsMode.Overlay, s.Mode); Assert.IsTrue(s.IsBound);
            Assert.AreEqual(SettingsFlow.OverlaySortingOrder, s.GetComponentInParent<Canvas>().sortingOrder); Assert.Greater(SettingsFlow.OverlaySortingOrder, PauseOverlay.SortingOrder);
            Assert.AreEqual(0, s.GetComponentsInChildren<AdSlot>(true).Length, "no ads in Settings");
            Assert.IsFalse(s.Background.Picture.gameObject.activeSelf, "no new background picture"); Assert.IsFalse(s.Background.Vignette.gameObject.activeSelf);
            Assert.AreEqual(SettingsScreen.OverlayDim, s.Background.Overlay.color.a, 1e-4f); Assert.AreEqual(0f, s.Background.Overlay.color.r);
            Assert.IsTrue(o.Suspended); Assert.IsFalse(o.IsOpen, "the pause content is hidden behind the panel"); Assert.IsFalse(o.adSlot.gameObject.activeInHierarchy, "nor the pause ad behind it");
            Assert.IsTrue(PauseFlow.IsOpen); Assert.AreEqual(0f, Time.timeScale, "still paused"); Assert.IsTrue(GamePauseState.Paused);
            Assert.IsTrue(SettingsFlow.OpenOverlay()); Assert.AreSame(s, SettingsFlow.Overlay, "no second copy");
        }

        [Test] public void Pause_Settings_Back_ClosesThePanel_AndShowsPauseAgain()
        {
            var settings = NewSettings(); var o = MakePause(settings); PauseFlow.Open(); o.settingsButton.Click();
            var s = SettingsFlow.Overlay; s.soundToggle.Click(); Assert.IsFalse(settings.SoundOn);
            s.saveButton.Click();
            Assert.IsFalse(SettingsFlow.OverlayOpen); Assert.IsFalse(o.Suspended); Assert.IsTrue(o.IsOpen); Assert.IsTrue(PauseFlow.IsOpen); Assert.AreEqual(0f, Time.timeScale);
            Assert.IsTrue(o.soundSlash.gameObject.activeSelf, "the pause SOUND toggle shows the change made in Settings");
            Assert.IsTrue(o.adSlot.gameObject.activeInHierarchy, "the pause ad is back");
        }

        [Test] public void Pause_AndroidBack_WhileSettingsOpen_OnlyClosesSettings()
        {
            var o = MakePause(NewSettings()); PauseFlow.Open(); o.settingsButton.Click();
            Assert.IsTrue(PauseFlow.Back()); Assert.IsFalse(SettingsFlow.OverlayOpen); Assert.IsTrue(PauseFlow.IsOpen, "pause is still open"); Assert.IsTrue(o.IsOpen);
            Assert.IsTrue(PauseFlow.Back()); Assert.IsFalse(PauseFlow.IsOpen, "the next Back resumes");
            Assert.AreEqual(1f, Time.timeScale);
        }

        [Test] public void Pause_Settings_PanelWorksWhilePaused_AndClosingPauseRemovesIt()
        {
            var settings = NewSettings(); var o = MakePause(settings); PauseFlow.Open(); o.settingsButton.Click();
            var s = SettingsFlow.Overlay; s.graphics.Pick(2); s.slider.Simulate(0.3f); s.musicToggle.Click();
            Assert.AreEqual(QualityPreset.High, settings.Quality); Assert.AreEqual(0.3f, settings.SteeringSensitivity01, 1e-4f); Assert.IsFalse(settings.MusicOn);
            Assert.AreEqual(0f, Time.timeScale, "the panel does not change the time scale");
            PauseFlow.Close(); Assert.IsFalse(SettingsFlow.OverlayOpen, "nothing is left above a resumed game");
            Assert.AreEqual(1f, Time.timeScale);
        }

        [Test] public void Pause_Settings_DoesNothing_WhenPauseIsNotOpen()
        {
            MakePause(NewSettings()); Assert.IsFalse(SettingsFlow.OpenOverlay()); Assert.IsFalse(SettingsFlow.OverlayOpen);
        }

        [Test] public void Pause_SettingsHook_CanStillBeReplaced()
        {
            var o = MakePause(NewSettings()); PauseFlow.Open(); int calls = 0; PauseFlow.OnSettings = () => calls++;
            o.settingsButton.Click(); Assert.AreEqual(1, calls); Assert.IsFalse(SettingsFlow.OverlayOpen);
        }

        // ------------------------------------------------------------------ save / close
        static void ChangeEverything(SettingsScreen s)
        {
            s.soundToggle.Click(); s.musicToggle.Click(); s.vibrationToggle.Click(); s.graphics.Pick(2); s.controls.Pick(1); s.slider.Simulate(0.3f);
        }

        static void AssertChanged(GameSettingsService v)
        {
            Assert.IsFalse(v.SoundOn); Assert.IsFalse(v.MusicOn); Assert.IsFalse(v.VibrationOn); Assert.AreEqual(QualityPreset.High, v.Quality); Assert.AreEqual(ControlScheme.Tilt, v.ControlScheme); Assert.AreEqual(0.3f, v.SteeringSensitivity01, 1e-4f);
        }

        static void AssertDefaults(GameSettingsService v)
        {
            Assert.IsTrue(v.SoundOn); Assert.IsTrue(v.MusicOn); Assert.IsTrue(v.VibrationOn); Assert.AreEqual(QualityPreset.Medium, v.Quality); Assert.AreEqual(ControlScheme.Buttons, v.ControlScheme); Assert.AreEqual(0.6f, v.SteeringSensitivity01, 1e-4f);
        }

        [Test] public void Save_PersistsTheChanges_AndLeaves()
        {
            var settings = NewSettings(); var l = new FakeLoader(); var s = Make(l, settings);
            ChangeEverything(s); s.saveButton.Click();
            AssertChanged(settings); AssertChanged(NewSettings()); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target); Assert.AreEqual(SceneNames.Loading, l.Loaded);
        }

        [Test] public void Close_RestoresTheValuesFromWhenItOpened([Values(true, false)] bool useX)
        {
            var settings = NewSettings(); var l = new FakeLoader(); var s = Make(l, settings);
            ChangeEverything(s); AssertChanged(settings);
            (useX ? s.closeButton : s.backButton).Click();
            AssertDefaults(settings); AssertDefaults(NewSettings()); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
        }

        [Test] public void Overlay_SaveKeeps_CloseDiscards_AndPauseStays()
        {
            var settings = NewSettings(); var o = MakePause(settings); PauseFlow.Open(); o.settingsButton.Click();
            ChangeEverything(SettingsFlow.Overlay); SettingsFlow.Overlay.closeButton.Click();
            Assert.IsFalse(SettingsFlow.OverlayOpen); Assert.IsTrue(o.IsOpen); AssertDefaults(settings);
            o.settingsButton.Click(); ChangeEverything(SettingsFlow.Overlay); SettingsFlow.Overlay.saveButton.Click();
            Assert.IsFalse(SettingsFlow.OverlayOpen); Assert.IsTrue(o.IsOpen); Assert.IsTrue(PauseFlow.IsOpen); AssertChanged(NewSettings());
        }

        // ------------------------------------------------------------------ links
        [Test] public void PrivacyAndRate_ShowAToast_WhenTheUrlIsEmptyOrInTheEditor()
        {
            var s = Make(new FakeLoader());
            s.privacyButton.Click(); Assert.IsTrue(s.toast.IsShowing); Assert.AreEqual("PAGE COULD NOT BE OPENED", s.toast.text.text, "the address is set, but the Editor opens nothing");
            s.toast.Hide(); s.rateButton.Click(); Assert.IsTrue(s.toast.IsShowing); Assert.AreEqual("LINK NOT SET YET", s.toast.text.text);
            Assert.IsNull(AppLinks.LastOpened, "nothing was opened");
            AppLinks.PrivacyOverride = ""; s.toast.Hide(); s.privacyButton.Click(); Assert.IsTrue(s.toast.IsShowing, "an empty URL always toasts"); Assert.AreEqual("LINK NOT SET YET", s.toast.text.text);
        }

        [Test] public void PrivacyPolicy_OpensThePage_FromTheMenuAndFromPause()
        {
            var opened = new List<string>(); AppLinks.BrowserOverride = u => { opened.Add(u); return true; };
            var s = Make(new FakeLoader()); s.privacyButton.Click(); Assert.IsFalse(s.toast.IsShowing);
            var o = MakePause(NewSettings()); PauseFlow.Open(); o.settingsButton.Click();
            SettingsFlow.Overlay.privacyButton.Click(); Assert.IsFalse(SettingsFlow.Overlay.toast.IsShowing);
            CollectionAssert.AreEqual(new[] { "https://sites.google.com/view/real-drive-3d/home", "https://sites.google.com/view/real-drive-3d/home" }, opened);
            Assert.IsTrue(PauseFlow.IsOpen, "the game stays paused"); Assert.IsTrue(SettingsFlow.OverlayOpen);
        }

        // ------------------------------------------------------------------ layout
        [Test] public void Layout_MatchesTheReferenceNumbers()
        {
            var s = Make(new FakeLoader());
            Assert.AreEqual(new Vector2(460f, 230f), Pos(s.panel)); Assert.AreEqual(new Vector2(1000f, 800f), Size(s.panel));
            Assert.AreEqual(new Vector2(760f, 196f), Pos(s.banner)); Assert.AreEqual(new Vector2(400f, 100f), Size(s.banner));
            Assert.AreEqual(new Vector2(40f, 30f), Pos(s.backButton)); Assert.AreEqual(new Vector2(110f, 86f), Size(s.backButton));
            for (int i = 0; i < 6; i++) { Assert.AreEqual(new Vector2(510f, 314f + 92f * i), Pos(s.rows[i]), "row " + i); Assert.AreEqual(new Vector2(900f, 80f), Size(s.rows[i])); }
            Assert.AreEqual(314f, 230f + 84f, "first row = panel + 84");
            Assert.IsFalse(s.adPrivacyButton.gameObject.activeSelf, "AD PRIVACY only when Google's consent library asks for it");
            Assert.AreEqual(250f, Size(s.privacyButton).x); Assert.AreEqual(250f, Size(s.rateButton).x); Assert.AreEqual(84f, Size(s.privacyButton).y);
            Assert.AreEqual(510f, Pos(s.privacyButton).x); Assert.AreEqual(1160f, Pos(s.rateButton).x);
            Assert.AreEqual(960f, Pos(s.saveButton).x + Size(s.saveButton).x / 2f, "SAVE is at the bottom centre");
            Assert.AreEqual(90f, Pos(s.saveButton).x - (Pos(s.privacyButton).x + Size(s.privacyButton).x)); Assert.AreEqual(90f, Pos(s.rateButton).x - (Pos(s.saveButton).x + Size(s.saveButton).x));
            Assert.AreEqual(Pos(s.privacyButton).y, Pos(s.rateButton).y);
        }

        [Test] public void Layout_SelectorAndSliderSizes()
        {
            var s = Make(new FakeLoader());
            foreach (var sel in new[] { s.graphics, s.controls })
            {
                Assert.AreEqual(3, sel.Count);
                foreach (var seg in sel.segments) Assert.AreEqual(new Vector2(150f, 62f), seg.rectTransform.sizeDelta);
                foreach (var h in sel.hitAreas) { Assert.AreEqual(150f, h.sizeDelta.x); Assert.GreaterOrEqual(h.sizeDelta.y, 90f, "hit area >= 90 px"); }
                Assert.AreEqual(1, sel.GetComponentsInChildren<SegmentedOption>(true).Count(o => o.index == 0));
            }
            Assert.GreaterOrEqual(s.slider.Area.sizeDelta.y, 90f); Assert.AreEqual(new Vector2(50f, 60f), s.slider.handle.sizeDelta);
            Assert.IsTrue(s.slider.Area.GetComponent<Image>().raycastTarget, "the padded strip takes the touch");
        }

        [Test] public void Layout_BottomButtonsAndVersion_FitInsidePanel_With20pxSpace()
        {
            var s = Make(new FakeLoader());
            var panel = WorldRect(s.panel); var btn = WorldRect((RectTransform)s.privacyButton.transform); var ver = WorldRect(s.versionText.rectTransform);
            Assert.GreaterOrEqual(btn.yMin - ver.yMax, 20f - 1e-3f, "VERSION is >= 20 px below the buttons");
            Assert.GreaterOrEqual(ver.yMin, panel.yMin, "inside the panel"); Assert.LessOrEqual(ver.yMax, panel.yMax);
            Assert.GreaterOrEqual(Pos(s.versionText).y - (Pos(s.privacyButton).y + 84f), 20f, "reference pixels");
        }

        [Test] public void EveryTouchTarget_IsAtLeast90pxHigh()
        {
            var s = Make(new FakeLoader());
            foreach (var b in new[] { s.soundToggle, s.musicToggle, s.vibrationToggle, s.backButton, s.saveButton, s.closeButton })
            {
                float best = b.GetComponentsInChildren<Image>(true).Where(i => i.raycastTarget).Max(i => i.rectTransform.rect.height); Assert.GreaterOrEqual(best, 90f, b.name);
            }
            Assert.GreaterOrEqual(Size(s.privacyButton).y, 84f);   // the big link buttons are 84 high (spec)
            foreach (var h in s.graphics.hitAreas.Concat(s.controls.hitAreas)) Assert.GreaterOrEqual(h.sizeDelta.y, 90f);
        }

        [TestCase(1920f, 1080f)] [TestCase(2146f, 966f)] [TestCase(2400f, 1080f)]
        public void NoAdSlots_AndButtonsDoNotOverlap(float w, float h)
        {
            var s = Make(new FakeLoader(), null, w, h);
            var buttons = new List<RectTransform>(); s.CollectButtons(buttons); Assert.GreaterOrEqual(buttons.Count, 9);
            Assert.AreEqual(0, s.GetComponentsInChildren<AdSlot>(true).Length);
            s.adPrivacyButton.gameObject.SetActive(true); var privacy = WorldRect((RectTransform)s.adPrivacyButton.transform);
            foreach (var b in buttons) if (b != s.adPrivacyButton.transform) Assert.IsFalse(privacy.Overlaps(WorldRect(b)), b.name + " at " + w + "x" + h);
        }

        [TestCase(1920f, 1080f)] [TestCase(2146f, 966f)]
        public void Everything_StaysOnScreen(float w, float h)
        {
            var s = Make(new FakeLoader(), null, w, h);
            var screen = Rect.MinMaxRect(-w / 2f - 0.5f, -h / 2f - 0.5f, w / 2f + 0.5f, h / 2f + 0.5f);
            foreach (var rt in new[] { s.panel, (RectTransform)s.backButton.transform, s.versionText.rectTransform })
            { var r = WorldRect(rt); Assert.IsTrue(screen.Contains(r.min) && screen.Contains(r.max), rt.name + " " + r); }
        }

        [Test] public void Overlay_HasNoAdSlots_AndStillFits()
        {
            var s = Make(new FakeLoader(), null, 2146f, 966f, SettingsMode.Overlay);
            Assert.AreEqual(0, s.GetComponentsInChildren<AdSlot>(true).Length);
            Assert.AreEqual(966f / 1080f, s.fit.Scale, 1e-3f);
        }

        // ------------------------------------------------------------------ construction rules
        [Test] public void NoShimmer_OnThisScreen()
        {
            var s = Make(new FakeLoader()); Assert.AreEqual(0, s.ShimmerCount);
            foreach (var b in s.GetComponentsInChildren<UIButton>(true)) Assert.IsNull(b.shimmer, b.name);
        }

        // ------------------------------------------------------------------ PROMPT_45: credits
        [Test] public void Credits_ShowCmuLineVersionAndStudioPlaceholder_AndOkAndXClose()
        {
            var loader = new FakeLoader(); var s = Make(loader);
            Assert.IsFalse(s.credits.IsOpen);
            s.creditsButton.Click(); Assert.IsTrue(s.credits.IsOpen);
            StringAssert.Contains(GameCredits.CmuLine, s.credits.body.text);
            StringAssert.Contains("version " + Application.version, s.credits.body.text);
            StringAssert.Contains("[Studio name goes here]", s.credits.body.text);
            foreach (var want in new[] { "Quaternius", "Daniel Zhabotinsky", "Russo One", "Noto Color Emoji", "Made with Unity", "Placeholder audio" }) StringAssert.Contains(want, s.credits.body.text);
            s.credits.okButton.Click(); Assert.IsFalse(s.credits.IsOpen, "OK closes");
            s.creditsButton.Click(); s.credits.closeButton.Click(); Assert.IsFalse(s.credits.IsOpen, "X closes");
            Assert.AreEqual(0, loader.Calls, "Settings stays open");
        }

        [Test] public void Credits_ScrollAreaStopsAboveOk_HasAScrollbar_AndReachesTheEnd()
        {
            var s = Make(new FakeLoader()); s.creditsButton.Click(); Canvas.ForceUpdateCanvases();
            var c = s.credits;
            Assert.IsNotNull(c.scroll.verticalScrollbar); Assert.IsNotNull(c.viewport.GetComponent<RectMask2D>());
            Assert.GreaterOrEqual(WorldRect(c.viewport).yMin - WorldRect((RectTransform)c.okButton.transform).yMax, 20f * s.fit.Scale, "gap above OK");
            float content = c.scroll.content.rect.height, view = c.viewport.rect.height;
            Assert.GreaterOrEqual(content, c.body.preferredHeight - 0.5f, "the content holds all the text");
            Assert.GreaterOrEqual(content, view - 0.5f, "fits or scrolls");
            Assert.AreEqual(0f, c.scroll.content.anchoredPosition.y, 0.5f, "starts at the top");
            c.scroll.verticalNormalizedPosition = 0f;
            Assert.AreEqual(content - view, c.scroll.content.anchoredPosition.y, 1f, "scrolled to the end");
        }

        [Test] public void Credits_AndroidBack_ClosesCreditsBeforeSettings()
        {
            var loader = new FakeLoader(); var s = Make(loader);
            s.creditsButton.Click();
            Assert.IsTrue(s.OnBack()); Assert.IsFalse(s.credits.IsOpen); Assert.AreEqual(0, loader.Calls);
            Assert.IsTrue(s.OnBack()); Assert.AreEqual(1, loader.Calls);
        }

        [Test] public void NothingRunsPerFrame_AndThereAreNoLayoutGroups()
        {
            var s = Make(new FakeLoader());
            foreach (var t in new[] { typeof(SettingsScreen), typeof(SettingsSlider), typeof(SegmentedSelector), typeof(SegmentedOption) })
                Assert.IsNull(t.GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public), t.Name + " has no Update");
            Assert.AreEqual(0, s.GetComponentsInChildren<LayoutGroup>(true).Length); Assert.AreEqual(0, s.GetComponentsInChildren<Canvas>(true).Length, "one canvas: the host's");
            Assert.AreEqual(BackgroundId.SharedRoad, s.Background.id); Assert.AreEqual(0.38f, s.Background.Overlay.color.a, 1e-4f); Assert.IsTrue(s.Background.Vignette.gameObject.activeSelf);
            foreach (var t in s.GetComponentsInChildren<TextMeshProUGUI>(true)) Assert.IsFalse(t.raycastTarget, t.name);
        }

        [Test] public void Prefab_Scene_BuildSettings_AndArt_Exist()
        {
            var prefab = Resources.Load<GameObject>(SettingsFlow.PrefabResource); Assert.IsNotNull(prefab); Assert.IsNotNull(prefab.GetComponent<SettingsScreen>());
            Assert.IsNotNull(prefab.GetComponentInChildren<SettingsSlider>(true)); Assert.AreEqual(2, prefab.GetComponentsInChildren<SegmentedSelector>(true).Length);
            Assert.IsTrue(File.Exists("Assets/_Project/Scenes/Settings.unity"));
            var scenes = EditorBuildSettings.scenes.Select(x => Path.GetFileNameWithoutExtension(x.path)).ToList();
            Assert.GreaterOrEqual(scenes.IndexOf("MainMenu"), 0); Assert.AreEqual(scenes.IndexOf("MainMenu") + 1, scenes.IndexOf("Settings"), "Settings comes right after MainMenu");
            var art = SettingsArt.Load(); Assert.IsNotNull(art); Assert.IsTrue(art.Complete);
            Assert.IsNotNull(Theme().Button(ButtonVariant.Red).normal, "red variant exists");
        }

        [Test] public void DebugMenuF11_StillThere_AndUsesTheSameSensitivityMap()
        {
            Assert.AreEqual(1 << 29, (int)DriveCommands.ToggleDevMenu);
            var s = NewSettings(); s.SetSteeringSensitivity(1.6f); Assert.AreEqual(SteeringSensitivityMap.ToSlider(1.6f), s.SteeringSensitivity01, 1e-5f);
        }
    }
}

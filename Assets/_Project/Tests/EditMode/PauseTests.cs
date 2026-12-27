using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RealDrive.Audio;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.Tests
{
    public class PauseTests
    {
        readonly List<GameObject> _made = new List<GameObject>();
        string _dir; float _listenerVolume;

        sealed class FakeLoader : ISceneLoader
        {
            public string Loaded; public int Calls; public float ScaleAtLoad = -1f;
            public bool IsLoading => false; public string CurrentSceneName => "";
            public event Action<string> SceneLoaded { add { } remove { } }
            public bool Load(string sceneName) { Loaded = sceneName; Calls++; ScaleAtLoad = Time.timeScale; return true; }
        }

        [SetUp] public void SetUp() { _dir = Path.Combine(Path.GetTempPath(), "rd_pause_" + Guid.NewGuid().ToString("N")); _listenerVolume = AudioListener.volume; Reset(); }
        [TearDown]
        public void TearDown()
        {
            foreach (var g in _made) if (g != null) UnityEngine.Object.DestroyImmediate(g); _made.Clear();
            try { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); } catch { }
            Reset(); AudioListener.volume = _listenerVolume;
        }
        static void Reset() { PauseFlow.Reset(); GamePauseState.Paused = false; Time.timeScale = 1f; AudioListener.pause = false; UIShimmer.ResetForTests(); LoadingFlow.Target = SceneNames.MainMenu; LevelSession.CurrentLevel = 0; LevelSession.Selected = null; LevelSession.BonusSeconds = 0; GameModeService.ResetToDefault(); }

        static UITheme Theme() => AssetDatabase.LoadAssetAtPath<UITheme>("Assets/_Project/Resources/UITheme.asset");

        Transform Host(float w, float h)
        {
            var host = new GameObject("Host", typeof(RectTransform)); _made.Add(host);
            var rt = (RectTransform)host.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(w, h);
            return host.transform;
        }

        GameSettingsService NewSettings() => new GameSettingsService(new SaveService(_dir), false);

        PauseOverlay Make(FakeLoader loader, int level = 9, float w = 1920f, float h = 1080f, GameSettingsService settings = null)
        {
            LevelSession.CurrentLevel = level;
            PauseFlow.Configure(settings ?? NewSettings(), loader, null);
            var o = PauseOverlay.Build(Theme(), Host(w, h), false); o.fit.Apply();
            return o;
        }

        static Rect WorldRect(RectTransform rt) { var c = new Vector3[4]; rt.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }

        // ------------------------------------------------------------------ time scale
        [Test] public void Open_FreezesTheGame_CloseRestoresIt()
        {
            var o = Make(new FakeLoader());
            Assert.IsFalse(o.IsOpen); Assert.IsFalse(PauseFlow.IsOpen); Assert.IsFalse(GamePauseState.Paused);
            Assert.IsTrue(PauseFlow.Open());
            Assert.AreEqual(0f, Time.timeScale); Assert.IsTrue(GamePauseState.Paused); Assert.IsTrue(o.IsOpen);
            Assert.IsTrue(PauseFlow.Close());
            Assert.AreEqual(1f, Time.timeScale); Assert.IsFalse(GamePauseState.Paused); Assert.IsFalse(o.IsOpen);
        }

        [Test] public void Close_RestoresTheStoredScale_NotJustOne()
        {
            var o = Make(new FakeLoader()); Time.timeScale = 0.35f;
            PauseFlow.Open(); Assert.AreEqual(0f, Time.timeScale);
            PauseFlow.Close(); Assert.AreEqual(0.35f, Time.timeScale, 1e-6f);
            Time.timeScale = 2f; PauseFlow.Open(); PauseFlow.Close(); Assert.AreEqual(2f, Time.timeScale, 1e-6f);
        }

        [Test] public void OpenTwice_DoesNotStack()
        {
            var o = Make(new FakeLoader()); Time.timeScale = 0.5f;
            PauseFlow.Open(); PauseFlow.Open();   // the second call must not store 0 as the "previous" scale
            Assert.AreEqual(0.5f, PauseFlow.PreviousScale);
            PauseFlow.Close(); Assert.AreEqual(0.5f, Time.timeScale);
            Assert.IsFalse(PauseFlow.Close(), "closing a closed pause does nothing"); Assert.AreEqual(0.5f, Time.timeScale);
        }

        [Test] public void Open_WithoutAnOverlay_DoesNothing()
        {
            Assert.IsFalse(PauseFlow.Open()); Assert.AreEqual(1f, Time.timeScale); Assert.IsFalse(GamePauseState.Paused);
        }

        [Test] public void Reset_WhileOpen_RestoresTheScale()
        {
            Make(new FakeLoader()); Time.timeScale = 0.7f; PauseFlow.Open(); PauseFlow.Reset();
            Assert.AreEqual(0.7f, Time.timeScale, 1e-6f); Assert.IsFalse(GamePauseState.Paused); Assert.IsFalse(PauseFlow.IsOpen);
        }

        // ------------------------------------------------------------------ buttons
        [Test] public void Resume_Closes()
        {
            var o = Make(new FakeLoader()); PauseFlow.Open(); o.resumeButton.Click();
            Assert.IsFalse(PauseFlow.IsOpen); Assert.AreEqual(1f, Time.timeScale); Assert.IsFalse(o.IsOpen);
        }

        [Test] public void Back_WhilePaused_IsResume_AndPauseButtonTogglesBack()
        {
            var o = Make(new FakeLoader()); Assert.IsFalse(PauseFlow.Back(), "nothing to close when not paused");
            PauseFlow.Open(); Assert.IsTrue(PauseFlow.Back()); Assert.IsFalse(PauseFlow.IsOpen); Assert.AreEqual(1f, Time.timeScale);
            Assert.IsTrue(PauseFlow.Toggle()); Assert.IsTrue(PauseFlow.IsOpen); Assert.IsTrue(PauseFlow.Toggle()); Assert.IsFalse(PauseFlow.IsOpen);
        }

        [Test] public void Back_WithAConfirmOpen_ClosesOnlyTheConfirm()
        {
            var loader = new FakeLoader(); var o = Make(loader); PauseFlow.Open(); o.restartButton.Click();
            Assert.IsTrue(o.ConfirmOpen); PauseFlow.Back();
            Assert.IsFalse(o.ConfirmOpen); Assert.IsTrue(PauseFlow.IsOpen); Assert.AreEqual(0f, Time.timeScale); Assert.AreEqual(0, loader.Calls);
            PauseFlow.Back(); Assert.IsFalse(PauseFlow.IsOpen);
        }

        [Test] public void Restart_NeedsConfirm_AndOnlyActsOnYes()
        {
            var loader = new FakeLoader(); var o = Make(loader, 9); Time.timeScale = 1f; PauseFlow.Open();
            o.restartButton.Click();
            Assert.IsTrue(o.ConfirmOpen); Assert.AreEqual(PauseFlow.RestartQuestion, o.confirm.message.text); StringAssert.Contains("RESTART LEVEL?", o.confirm.message.text);
            Assert.AreEqual(0, loader.Calls, "nothing happens before YES"); Assert.IsTrue(PauseFlow.IsOpen);
            o.confirm.no.Click();   // NO: back to the pause screen
            Assert.IsFalse(o.ConfirmOpen); Assert.IsTrue(PauseFlow.IsOpen); Assert.AreEqual(0, loader.Calls); Assert.AreEqual(0f, Time.timeScale);
            o.restartButton.Click(); o.confirm.yes.Click();
            Assert.AreEqual(1, loader.Calls); Assert.AreEqual(1f, loader.ScaleAtLoad, "the time scale is restored BEFORE the load");
            Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.GameWorld, LoadingFlow.Target, "Loading -> World_Test");
            Assert.AreEqual(9, LevelSession.CurrentLevel, "the same level"); Assert.AreEqual(0, LevelSession.BonusSeconds);
            Assert.IsFalse(PauseFlow.IsOpen); Assert.IsFalse(GamePauseState.Paused); Assert.AreEqual(1f, Time.timeScale);
        }

        [Test] public void Home_NeedsConfirm_AndOnlyActsOnYes()
        {
            var loader = new FakeLoader(); var o = Make(loader, 9); Time.timeScale = 0.6f; PauseFlow.Open();
            o.homeButton.Click();
            Assert.IsTrue(o.ConfirmOpen); Assert.AreEqual(PauseFlow.LeaveQuestion, o.confirm.message.text); StringAssert.Contains("LEAVE LEVEL?", o.confirm.message.text); StringAssert.Contains("PROGRESS WILL BE LOST", o.confirm.message.text);
            Assert.AreEqual(0, loader.Calls);
            o.confirm.no.Click(); Assert.AreEqual(0, loader.Calls); Assert.IsTrue(PauseFlow.IsOpen);
            o.homeButton.Click(); o.confirm.yes.Click();
            Assert.AreEqual(1, loader.Calls); Assert.AreEqual(0.6f, loader.ScaleAtLoad, 1e-6f, "the previous time scale is restored before the load");
            Assert.AreEqual(SceneNames.Loading, loader.Loaded); Assert.AreEqual(SceneNames.MainMenu, LoadingFlow.Target);
            Assert.IsFalse(PauseFlow.IsOpen);
        }

        [Test] public void Settings_OpensTheSettingsPanel_ThroughTheSingleHook()
        {
            var o = Make(new FakeLoader()); PauseFlow.Open(); Assert.IsFalse(o.toast.IsShowing);
            o.settingsButton.Click();
            Assert.IsFalse(o.toast.IsShowing, "no more COMING SOON"); Assert.IsTrue(SettingsFlow.OverlayOpen); Assert.IsTrue(PauseFlow.IsOpen, "SETTINGS does not leave the pause");
            SettingsFlow.CloseOverlay();
            int calls = 0; PauseFlow.OnSettings = () => calls++; o.settingsButton.Click(); Assert.AreEqual(1, calls, "the hook replaces the panel");
        }

        // ------------------------------------------------------------------ free roam / level text
        [Test] public void Level_ShowsLevelAndName_AllFourButtons()
        {
            var o = Make(new FakeLoader(), 9); PauseFlow.Open();
            Assert.AreEqual("LEVEL 9 | " + LevelInfoCatalog.Get(9).name, o.levelLine.text); Assert.AreEqual("PAUSED", o.bannerText.text);
            Assert.IsTrue(o.restartButton.gameObject.activeSelf);
            for (int i = 0; i < 4; i++) Assert.AreEqual(342f + 105f * i, PauseOverlay.ButtonY(i, 4), "+0, +105, +210, +315 from y342 (relative to the panel +135, +240, +345, +450)");
            var order = new[] { o.resumeButton, o.restartButton, o.settingsButton, o.homeButton };
            for (int i = 0; i < 4; i++) Assert.AreEqual(-(342f + 105f * i), ((RectTransform)order[i].transform).anchoredPosition.y);
        }

        [Test] public void FreeRoam_ShowsFreeRoam_HidesRestart_AndRecentresTheOthers()
        {
            var o = Make(new FakeLoader(), 0); PauseFlow.Open();
            Assert.AreEqual("FREE ROAM", o.levelLine.text); Assert.IsFalse(o.restartButton.gameObject.activeSelf);
            var ys = new[] { o.resumeButton, o.settingsButton, o.homeButton };
            float top = float.MaxValue, bottom = float.MinValue;
            foreach (var b in ys) { float y = -((RectTransform)b.transform).anchoredPosition.y; top = Mathf.Min(top, y); bottom = Mathf.Max(bottom, y + 90f); }
            float zoneCentre = (342f + 747f) / 2f; Assert.AreEqual(zoneCentre, (top + bottom) / 2f, 0.5f, "the three buttons are centred in the button zone");
            Assert.AreEqual(105f, ((RectTransform)o.resumeButton.transform).anchoredPosition.y - ((RectTransform)o.settingsButton.transform).anchoredPosition.y, 0.01f, "pitch 105 (gap 15)");
            var list = new List<RectTransform>(); o.CollectButtons(list); Assert.IsFalse(list.Contains((RectTransform)o.restartButton.transform));
            // back to a level: RESTART returns
            PauseFlow.Close(); LevelSession.CurrentLevel = 4; PauseFlow.Open(); Assert.IsTrue(o.restartButton.gameObject.activeSelf); Assert.AreEqual("LEVEL 4 | " + LevelInfoCatalog.Get(4).name, o.levelLine.text);
        }

        // ------------------------------------------------------------------ sound / music
        [Test] public void Toggles_ChangeAndPersist_AndDoNotClosePause()
        {
            var save = new SaveService(_dir); var settings = new GameSettingsService(save, false);
            var o = Make(new FakeLoader(), 9, 1920f, 1080f, settings); PauseFlow.Open();
            Assert.IsTrue(settings.SoundOn); Assert.IsTrue(settings.MusicOn); Assert.IsFalse(o.soundSlash.gameObject.activeSelf);
            o.soundButton.Click(); Assert.IsFalse(settings.SoundOn); Assert.IsTrue(settings.MusicOn); Assert.IsTrue(o.soundSlash.gameObject.activeSelf); Assert.IsFalse(o.musicSlash.gameObject.activeSelf);
            o.musicButton.Click(); Assert.IsFalse(settings.MusicOn); Assert.IsTrue(o.musicSlash.gameObject.activeSelf);
            Assert.IsTrue(PauseFlow.IsOpen, "toggles do not close the pause"); Assert.AreEqual(0f, Time.timeScale);
            var again = new GameSettingsService(new SaveService(_dir), false);
            Assert.IsFalse(again.SoundOn); Assert.IsFalse(again.MusicOn, "saved in the settings file");
            o.soundButton.Click(); Assert.IsTrue(settings.SoundOn); Assert.IsFalse(o.soundSlash.gameObject.activeSelf);
            Assert.IsTrue(new GameSettingsService(new SaveService(_dir), false).SoundOn);
        }

        [Test] public void Toggles_UseBlueWhenOn_GreyWhenOff()
        {
            var o = Make(new FakeLoader()); var art = PauseArt.Load(); PauseFlow.Open();
            Assert.AreSame(art.toggleOn, o.soundButton.GetComponent<Image>().sprite);
            o.soundButton.Click(); Assert.AreSame(art.toggleOff, o.soundButton.GetComponent<Image>().sprite); Assert.AreNotSame(art.toggleOn, art.toggleOff);
            o.soundButton.Click(); Assert.AreSame(art.toggleOn, o.soundButton.GetComponent<Image>().sprite);
        }

        [Test] public void SettingsOff_SilencesTheAudioBuses_AndReopensShowTheSavedState()
        {
            var settings = NewSettings(); var go = new GameObject("Audio"); _made.Add(go); var audio = go.AddComponent<AudioManager>(); audio.Initialize(settings);
            Assert.Greater(audio.GetBusVolume(AudioBus.Sfx), 0f); Assert.Greater(audio.GetBusVolume(AudioBus.Music), 0f);
            settings.SetSoundOn(false); Assert.AreEqual(0f, audio.GetBusVolume(AudioBus.Sfx)); Assert.AreEqual(0f, audio.GetEffectiveVolume(AudioBus.Sfx)); Assert.Greater(audio.GetBusVolume(AudioBus.Music), 0f);
            settings.SetMusicOn(false); Assert.AreEqual(0f, audio.GetBusVolume(AudioBus.Music));
            settings.SetSoundOn(true); settings.SetMusicOn(true); Assert.Greater(audio.GetBusVolume(AudioBus.Sfx), 0f); Assert.Greater(audio.GetBusVolume(AudioBus.Music), 0f);
        }

        [Test] public void OpeningPause_PausesGameAudio_ThroughTheAudioService()
        {
            var settings = NewSettings(); var go = new GameObject("Audio"); _made.Add(go); var audio = go.AddComponent<AudioManager>(); audio.Initialize(settings);
            LevelSession.CurrentLevel = 9; PauseFlow.Configure(settings, new FakeLoader(), audio);
            var o = PauseOverlay.Build(Theme(), Host(1920f, 1080f), false);
            PauseFlow.Open(); Assert.IsTrue(AudioListener.pause); PauseFlow.Close(); Assert.IsFalse(AudioListener.pause);
            audio.PlaySfx(SfxId.UiClick); Assert.IsTrue(System.Array.Exists(go.GetComponentsInChildren<AudioSource>(), s => s.clip != null && s.ignoreListenerPause), "UI sounds keep working");
        }

        // ------------------------------------------------------------------ ads
        [Test] public void AdSlots_ExistOnlyWhileOpen_AndAreTheRightSize()
        {
            var o = Make(new FakeLoader());
            Assert.IsFalse(o.adSlot.gameObject.activeInHierarchy);
            PauseFlow.Open();
            Assert.IsTrue(o.adSlot.gameObject.activeInHierarchy);
            Assert.AreEqual(AdSlotType.MediumRectangle, o.adSlot.type); Assert.AreEqual(new Vector2(900f, 750f), o.adSlot.Rect.sizeDelta);
            Assert.AreEqual(1, o.GetComponentsInChildren<AdSlot>(true).Length, "PROMPT_65: one square ad");
            PauseFlow.Close();
            Assert.IsFalse(o.adSlot.gameObject.activeInHierarchy);
            // the prefab / scene root keeps nothing running: no Update on the component, content inactive
            Assert.IsFalse(o.content.activeSelf);
        }

        [Test] public void AdSlots_KeepAtLeast90pxFromEveryButton_OnThreeSizes_AndFreeRoam()
        {
            foreach (var (w, h) in new[] { (1920f, 1080f), (2146f, 966f), (2400f, 1080f) })
                foreach (int level in new[] { 9, 0 })
                {
                    PauseFlow.Reset();
                    var o = Make(new FakeLoader(), level, w, h); PauseFlow.Open(); o.fit.Apply();
                    var buttons = new List<RectTransform>(); o.CollectButtons(buttons); Assert.AreEqual(level == 0 ? 5 : 6, buttons.Count);
                    foreach (var slot in new[] { o.adSlot })
                    {
                        float gap = AdGap.Nearest(WorldRect(slot.Rect), buttons, o.fit.Scale);
                        Assert.GreaterOrEqual(gap, AdSlot.MinButtonGap, $"{slot.type}: gap {gap} to the nearest button at {w}x{h}, level {level}");
                        Assert.GreaterOrEqual(AdGap.Nearest(WorldRect(slot.Rect), new[] { o.panel.rectTransform }, o.fit.Scale), 0f);
                        var screen = new Rect(-w / 2f, -h / 2f, w, h); var r = WorldRect(slot.Rect);
                        Assert.IsTrue(screen.Contains(new Vector2(r.xMin, r.yMin)) && screen.Contains(new Vector2(r.xMax, r.yMax)), slot.type + " on screen");
                    }
                    var bannerGap = AdGap.Nearest(WorldRect(o.adSlot.Rect), new[] { o.banner.rectTransform }, o.fit.Scale);
                    Assert.GreaterOrEqual(bannerGap, 100f, "the PAUSED banner is 100+ px from the ad");
                    PauseFlow.Close(); UnityEngine.Object.DestroyImmediate(o.transform.parent.gameObject);
                }
        }

        // ------------------------------------------------------------------ layout
        [Test] public void Layout_MatchesTheReference()
        {
            var o = Make(new FakeLoader()); PauseFlow.Open();
            Assert.AreEqual(new Vector2(110f, 207f), PauseOverlay.PanelPosition); Assert.AreEqual(new Vector2(640f, 700f), o.panel.rectTransform.sizeDelta);
            Assert.AreEqual(new Vector2(230f, 173f), PauseOverlay.BannerPosition); Assert.AreEqual(new Vector2(400f, 100f), o.banner.rectTransform.sizeDelta);
            foreach (var b in new[] { o.resumeButton, o.restartButton, o.settingsButton, o.homeButton }) Assert.AreEqual(new Vector2(480f, 90f), ((RectTransform)b.transform).sizeDelta, b.name);
            foreach (var b in new[] { o.soundButton, o.musicButton }) Assert.AreEqual(new Vector2(90f, 90f), ((RectTransform)b.transform).sizeDelta, b.name);
            Assert.AreEqual(907f - 115f, PauseOverlay.ToggleTop, "panel bottom - 115");
            Assert.AreEqual(40f, PauseOverlay.ToggleLeft(1) - PauseOverlay.ToggleLeft(0) - 90f, "gap 40"); Assert.AreEqual(430f, (PauseOverlay.ToggleLeft(0) + PauseOverlay.ToggleLeft(1) + 90f) / 2f, "centred pair");
            Assert.AreEqual(new Vector2(920f, 165f), PauseOverlay.AdPosition);
            var buttons = new List<RectTransform>(); o.CollectButtons(buttons);
            foreach (var b in buttons) { Assert.GreaterOrEqual(b.rect.width, 90f, b.name); Assert.GreaterOrEqual(b.rect.height, 90f, b.name); Assert.IsTrue(b.GetComponent<Image>().raycastTarget, b.name + " takes taps"); }
            var panel = WorldRect(o.panel.rectTransform);
            foreach (var b in buttons) { var r = WorldRect(b); Assert.IsTrue(panel.Contains(new Vector2(r.xMin, r.yMin)) && panel.Contains(new Vector2(r.xMax, r.yMax)), b.name + " inside the panel"); }
        }

        [Test] public void Overlay_IsOneDimImage_OneCanvas_NoLayoutGroups_NoBlur()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/PauseOverlay.prefab");
            Assert.IsNotNull(prefab, "run Real Drive > UI > Build Pause Screen");
            Assert.AreEqual(1, prefab.GetComponentsInChildren<Canvas>(true).Length, "single canvas"); Assert.AreEqual(PauseOverlay.SortingOrder, prefab.GetComponent<Canvas>().sortingOrder);
            Assert.AreEqual(0, prefab.GetComponentsInChildren<LayoutGroup>(true).Length); Assert.AreEqual(0, prefab.GetComponentsInChildren<ContentSizeFitter>(true).Length);
            var po = prefab.GetComponent<PauseOverlay>(); Assert.IsNotNull(po); Assert.IsFalse(po.content.activeSelf, "closed by default");
            Assert.AreEqual(0.6f, po.dim.color.a, 1e-4f); Assert.AreEqual(Color.black, new Color(po.dim.color.r, po.dim.color.g, po.dim.color.b, 1f)); Assert.IsNull(po.dim.sprite);
            foreach (var g in prefab.GetComponentsInChildren<TextMeshProUGUI>(true)) Assert.IsFalse(g.raycastTarget, g.name + " must not take taps");
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(File.ReadAllText("Assets/_Project/Scripts/UI/Kit/PauseOverlay.cs"), "class PauseOverlay : MonoBehaviour").Count);
            Assert.IsFalse(File.ReadAllText("Assets/_Project/Scripts/UI/Kit/PauseOverlay.cs").Contains("void Update"), "no per-frame work");
        }

        [Test] public void Shimmer_OnlyResume_AtMostOne_AndHonoursTheSwitch()
        {
            var o = Make(new FakeLoader());
            Assert.LessOrEqual(o.ShimmerCount, 1); Assert.AreEqual(Theme().shimmerEnabled ? 1 : 0, o.ShimmerCount);
            if (Theme().shimmerEnabled) Assert.IsNotNull(o.resumeButton.shimmer);
            foreach (var b in new[] { o.restartButton, o.settingsButton, o.homeButton, o.soundButton, o.musicButton }) Assert.IsNull(b.shimmer, b.name);
            var t = Theme(); bool was = t.shimmerEnabled;
            try { t.shimmerEnabled = false; PauseFlow.Reset(); var off = Make(new FakeLoader()); Assert.AreEqual(0, off.ShimmerCount); }
            finally { t.shimmerEnabled = was; }
        }

        [Test] public void ButtonVariants_Colours_AndIcons()
        {
            var o = Make(new FakeLoader()); var t = Theme(); var art = PauseArt.Load();
            Assert.AreEqual(ButtonVariant.Green, o.resumeButton.Variant); Assert.AreEqual(ButtonVariant.Blue, o.restartButton.Variant); Assert.AreEqual(ButtonVariant.Red, o.homeButton.Variant);
            Assert.AreSame(t.red_.normal, o.homeButton.GetComponent<Image>().sprite, "HOME reuses the kit red");
            Assert.AreSame(art.indigo, o.settingsButton.GetComponent<Image>().sprite, "SETTINGS is the new indigo variant");
            Assert.AreSame(IconLibrary.Get(IconId.Gear), o.settingsButton.icon.sprite, "gear from IconLibrary");
            Assert.IsNotNull(o.resumeButton.icon.sprite); Assert.IsNotNull(o.restartButton.icon.sprite); Assert.IsNotNull(o.homeButton.icon.sprite);
            Assert.AreEqual("RESUME", o.resumeButton.label.text); Assert.AreEqual("RESTART", o.restartButton.label.text); Assert.AreEqual("SETTINGS", o.settingsButton.label.text); Assert.AreEqual("HOME", o.homeButton.label.text);
        }

        // ------------------------------------------------------------------ gameplay input, wiring, scenes
        [Test] public void GameplayInput_IsBlockedWhilePaused()
        {
            var src = File.ReadAllText("Assets/_Project/Scripts/Vehicles/VehicleInputHandler.cs");
            StringAssert.Contains("if (GamePauseState.Paused)", src); Assert.Less(src.IndexOf("GamePauseState.Paused"), src.IndexOf("_latched |= _service.Commands"), "no commands are latched while paused");
            var ui = File.ReadAllText("Assets/_Project/Scripts/Gameplay/GameplayUiController.cs");
            StringAssert.Contains("PauseFlow.Toggle()", ui); StringAssert.Contains("PauseFlow.Configure(", ui); StringAssert.Contains("PauseFlow.Reset()", ui);
            Make(new FakeLoader()); PauseFlow.Open(); Assert.IsTrue(GamePauseState.Paused); PauseFlow.Close(); Assert.IsFalse(GamePauseState.Paused);
        }

        [Test] public void HudPauseButton_GoesThroughInputPause_ToThePauseFlow()
        {
            StringAssert.Contains("_input.InjectPause()", File.ReadAllText("Assets/_Project/Scripts/UI/TouchControlsView.cs"));
            StringAssert.Contains("_input.PausePressed", File.ReadAllText("Assets/_Project/Scripts/Gameplay/GameplayUiController.cs"));
            StringAssert.Contains("\"<Keyboard>/escape\"", File.ReadAllText("Assets/_Project/Scripts/Core/Input/InputService.cs"));
        }

        [Test] public void DebugKeyF11_OpensTheOldDeveloperMenu_EscIsTheRealPause()
        {
            Assert.AreEqual(1 << 29, (int)DriveCommands.ToggleDevMenu);
            var all = new HashSet<int>(); foreach (DriveCommands c in Enum.GetValues(typeof(DriveCommands))) if (c != DriveCommands.None) Assert.IsTrue(all.Add((int)c), "unique command bit " + c);
            var src = File.ReadAllText("Assets/_Project/Scripts/Core/Input/InputService.cs");
            StringAssert.Contains("\"ToggleDevMenu\", \"<Keyboard>/f11\"", src);
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(src, "<Keyboard>/f11").Count, "F11 has one action");
            Assert.AreEqual(1, System.Text.RegularExpressions.Regex.Matches(src, "<Keyboard>/escape").Count, "Esc has one action: the pause");
            StringAssert.Contains("DriveCommands.ToggleDevMenu", File.ReadAllText("Assets/_Project/Scripts/Gameplay/GameplayUiController.cs"));
        }

        [Test] public void PrefabAndWorldScene_ContainThePauseOverlay_AndArtIsPainted()
        {
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/PauseOverlay.prefab"));
            var art = PauseArt.Load(); Assert.IsNotNull(art); Assert.IsTrue(art.Complete);
            Assert.IsNotNull(art.indigoPressed); Assert.IsNotNull(art.indigoDisabled); Assert.IsNotNull(art.toggleOnPressed); Assert.IsNotNull(art.toggleOffPressed);
            var scene = File.ReadAllText("Assets/_Project/Scenes/World_Test.unity");
            StringAssert.Contains(AssetDatabase.AssetPathToGUID("Assets/_Project/Prefabs/UI/PauseOverlay.prefab"), scene, "World_Test has the PauseOverlay prefab instance");
        }

        [Test] public void AllButtonsPressAnimation_UsesUnscaledTime()
        {
            StringAssert.Contains("Time.unscaledDeltaTime", File.ReadAllText("Assets/_Project/Scripts/UI/Kit/UIButton.cs"));
            StringAssert.Contains("Time.unscaledTime", File.ReadAllText("Assets/_Project/Scripts/UI/Kit/ToastView.cs"));
            StringAssert.Contains("Time.unscaledTime", File.ReadAllText("Assets/_Project/Scripts/UI/Kit/UIShimmer.cs"));
        }
    }
}

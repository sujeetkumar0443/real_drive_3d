using System.Collections.Generic;
using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealDrive.UI
{
    public enum SettingsMode { Menu, Overlay }

    /// <summary>
    /// Flow step 13: the Settings screen. One prefab, two uses: the <c>Settings</c> scene (Main Menu SETTINGS; background picture, BACK = Main Menu) and an overlay above the Pause screen inside the game scene
    /// (dark overlay instead of the picture, closing shows Pause). Changes apply at once through <see cref="IGameSettings"/> (live preview); SAVE keeps them, X / BACK puts back the values the panel had when it was opened; the screen has no Update, no layout groups and one canvas. Time never matters here (all timing is unscaled),
    /// so it works while the game is paused. CONTROLS offers ARROWS, TILT and WHEEL with a one-line hint for the chosen one.
    /// </summary>
    public sealed class SettingsScreen : UIScreen
    {
        // ---- places of layout_06 in its pixels (1536x864), top-left origin
        public const float RowX = 250f, RowY0 = 124f, RowPitch = 84f, RowWidth = 1036f, RowHeight = 72f;
        public const float LinkY = 646f, LinkWidth = 250f, LinkHeight = 66f, LinkPitch = 262f;
        public static readonly Vector2 ToggleSize = new Vector2(136f, 44f), SegmentSize = new Vector2(170f, 50f);
        public const float SliderLeft = 470f, SliderWidth = 430f, KnobSize = 38f;
        /// <summary>The Credits panel keeps its old look and places (PROMPT_74 changes only its text).</summary>
        public static readonly Vector2 BannerPosition = new Vector2(760f, 196f), BannerSize = new Vector2(400f, 100f);
        public static readonly Vector2 ClosePosition = new Vector2(1370f, 212f), CloseSize = new Vector2(90f, 90f);
        /// <summary>Darkness of the picture behind the rows (0.62 in the layout, converted for linear colour) and of the pause screen behind the panel.</summary>
        public const float MenuDim = 0.88f, OverlayDim = 0.6f;
        public const float HitMin = 90f;
        public const string ComingSoon = "COMING SOON";

        public static readonly string[] GraphicsLabels = { "LOW", "MEDIUM", "HIGH" }, ControlLabels = { "ARROWS", "TILT", "WHEEL" };
        public static readonly string[] ControlHints = { "Use the arrow buttons to steer", "Tilt your phone left or right to steer", "Drag the steering wheel to steer" };
        public static float RowY(int i) => RowY0 + i * RowPitch;
        /// <summary>Left edge of link button `i` of `count` (three without AD PRIVACY, else four), the group centred.</summary>
        public static float LinkX(int i, int count) => 768f - (count * LinkPitch - (LinkPitch - LinkWidth)) * 0.5f + i * LinkPitch;

        public RectTransform design, body;
        public TextMeshProUGUI titleText, versionText, valueText, controlHint;
        public UIButton saveButton, closeButton, backButton, soundToggle, musicToggle, vibrationToggle, privacyButton, rateButton, creditsButton;
        [Tooltip("AD PRIVACY: Google's privacy options. Visible only when UMP says it is needed.")] public UIButton adPrivacyButton;
        public CreditsPanel credits;
        public SegmentedSelector graphics, controls;
        public SettingsSlider slider;
        public ToastView toast;
        public DesignFit fit;
        public SlantFx fx;
        public RectTransform[] rows = new RectTransform[6];

        public SettingsMode Mode { get; private set; } = SettingsMode.Menu;
        IGameSettings _settings; ISceneLoader _loader; [SerializeField] UITheme _theme; [SerializeField] SlantArt _art;   // _theme/_art set by Build; serialized
        bool _bound, _wired;
        static readonly Vector2 TL = new Vector2(0f, 1f), MID = new Vector2(0.5f, 0.5f);
        static readonly Color Muted = new Color(0.6f, 0.64f, 0.72f), SegOff = new Color(0.68f, 0.72f, 0.79f), OffText = new Color(0.56f, 0.6f, 0.69f);

        public bool IsBound => _bound;
        public int ShimmerCount => GetComponentsInChildren<UIShimmer>(true).Length;

        // ------------------------------------------------------------------ build
        public static SettingsScreen Build(UITheme t, Transform parent)
        {
            var art = SlantArt.Need(); var pause = PauseArt.Load();
            if (pause == null || !pause.Complete) throw new System.InvalidOperationException("Pause art missing (the Credits panel uses it): run Real Drive > UI > Build Pause Screen first.");
            var root = UiFactory.CreateRect("SettingsScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<SettingsScreen>(); s._theme = t; s._art = art; s.fx = root.gameObject.AddComponent<SlantFx>();

            var bg = SlantKit.Background(t, root, BackgroundId.SharedRoad, null, false);
            bg.overlayAlpha = MenuDim; bg.Apply();
            s.BindBackground(bg);
            SlantKit.Particles(art, root, 0.6f);
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var corner = UiFactory.CreateRect("Corner", safe); UiFactory.Stretch(corner);   // under the layout: the Credits dim covers the X
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();
            s.design = SlantPage.Block("Design", layout);
            s.body = SlantPage.Layer("Body", s.design);
            var d = s.body;

            s.titleText = SlantPage.Title(art, s.fx, d, "SETTINGS", 20f);

            s.soundToggle = s.ToggleRow(0, "SOUND EFFECTS", art.iconSound, "Sound");
            s.musicToggle = s.ToggleRow(1, "MUSIC", art.iconMusic, "Music");
            s.vibrationToggle = s.ToggleRow(2, "VIBRATION", art.iconVibration, "Vibration");
            s.graphics = s.SelectorRow(3, "GRAPHICS", art.iconGraphics, "Graphics", GraphicsLabels);
            s.controls = s.SelectorRow(4, "CONTROLS", art.iconControls, "Controls", ControlLabels);
            s.SliderRow(5, "SENSITIVITY", art.iconSensitivity);
            s.ControlHint(4);

            // ---- links
            s.privacyButton = s.LinkButton("Privacy", "PRIVACY POLICY", 0);
            s.rateButton = s.LinkButton("Rate", "RATE US", 1);
            s.adPrivacyButton = s.LinkButton("AdPrivacy", "AD PRIVACY", 2);
            s.creditsButton = s.LinkButton("Credits", "CREDITS", 3);
            s.adPrivacyButton.gameObject.SetActive(false); s.PlaceLinks();

            // ---- SAVE and version
            s.saveButton = SlantKit.GoldButton(art, "Save", d, "SAVE", TL, 568f, 734f, 400f, 82f, 50f, 18f);
            SlantKit.Icon("Check", s.saveButton.transform, art.iconCheck, 128f, 20f, 44f, 44f);
            s.saveButton.label.alignment = TextAlignmentOptions.Left; SlantKit.Put(s.saveButton.label.rectTransform, 182f, 0f, 150f, 82f);
            SlantKit.Sweep(t, s.saveButton.transform, 18f, 2.6f, 0.7f, 90f, 0.35f);
            s.fx.Slide((RectTransform)s.saveButton.transform, 1.2f, 0f, -250f);
            s.versionText = SlantPage.Line(art, "Version", d, "VERSION " + Application.version, 468f, 826f, 600f, 26f, 20f, Muted, 4f);

            // ---- close (X) top right, BACK top left: both leave without saving
            s.closeButton = SlantPage.Tile(t, art, "Close", corner, Vector2.one, 44f, 28f, 96f, 66f);
            SlantKit.Icon("Icon", s.closeButton.transform, art.iconClose, 31f, 16f, 34f, 34f);
            s.backButton = SlantKit.BackChip(t, art, layout, 44f, 28f, 96f, 66f);

            s.credits = CreditsPanel.Build(t, s.design, pause);   // last in the design: drawn above the settings
            s.credits.hiddenWhileOpen = s.body.gameObject;
            s.toast = SlantPage.Toast(art, s.design, 768f, 610f);
            s.fit.targets = new[] { s.design, (RectTransform)s.backButton.transform, (RectTransform)s.closeButton.transform };
            SlantKit.Finish(s.fx, 0.4f);
            return s;
        }

        static void HitPad(Transform parent, Vector2 size)
        {
            var hit = UiFactory.CreateImage("Hit", parent, new Color(0f, 0f, 0f, 0f)); hit.raycastTarget = true;
            UiFactory.Place(hit.rectTransform, MID, MID, Vector2.zero, size); hit.transform.SetAsFirstSibling();
        }

        RectTransform Row(int i, string label, Sprite glyph)
        {
            var img = SlantKit.Pic("Row" + i + "_" + label, body, _art.settingsRow); SlantKit.Plate(img, SlantKit.Slant);
            var rt = img.rectTransform; SlantKit.Put(rt, RowX, RowY(i), RowWidth, RowHeight); rows[i] = rt; fx.Slide(rt, 0.3f + 0.08f * i, -1625f, 0f);
            var line = SlantKit.Pic("Line", rt, null, new Color(1f, 1f, 1f, 0.08f)); SlantKit.Put(line.rectTransform, SlantKit.Slant, 0f, RowWidth - SlantKit.Slant, 1f);
            SlantKit.Icon("Icon", rt, glyph, 40f, 16f, 40f, 40f);
            var text = SlantKit.Text(_art, "Label", rt, label, SlantWeight.Black, 32f, Color.white, TextAlignmentOptions.Left, 2f); SlantKit.Put(text.rectTransform, 112f, 16f, 330f, 40f);
            return rt;
        }

        UIButton ToggleRow(int i, string label, Sprite glyph, string name)
        {
            var row = Row(i, label, glyph);
            var face = SlantKit.Pic(name + "Toggle", row, _art.switchOn); SlantKit.PutCentred(face.rectTransform, TL, 856f, 14f, ToggleSize.x, ToggleSize.y);
            var b = face.gameObject.AddComponent<UIButton>(); b.SetupSprites(_art.switchOn);
            HitPad(b.transform, new Vector2(ToggleSize.x * SlantKit.U + 20f, HitMin));
            b.label = SlantKit.Text(_art, "Label", b.transform, "ON", SlantWeight.Black, 28f, SlantKit.Ink); SlantKit.Put(b.label.rectTransform, 24f, 4f, 56f, 36f);
            b.icon = SlantKit.Icon("Knob", b.transform, _art.knob, 92f, 4f, 36f, 36f);
            return b;
        }

        SegmentedSelector SelectorRow(int i, string label, Sprite glyph, string name, string[] options)
        {
            var row = Row(i, label, glyph);
            var tr = UiFactory.CreateRect(name + "Selector", row); SlantKit.Put(tr, 470f, 11f, 522f, SegmentSize.y);
            var sel = tr.gameObject.AddComponent<SegmentedSelector>();
            int n = options.Length; sel.segments = new Image[n]; sel.labels = new TextMeshProUGUI[n]; sel.glows = new Image[n]; sel.hitAreas = new RectTransform[n];
            for (int k = 0; k < n; k++)
            {
                float x = k * 176f;
                var glow = SlantKit.Pic("Glow" + k, tr, _theme.glow, SlantKit.Hex(0xffc21a, 0.18f)); SlantKit.Put(glow.rectTransform, x - 8f, -10f, SegmentSize.x + 16f, SegmentSize.y + 20f);
                var seg = SlantKit.Pic("Segment" + k, tr, _art.segmentOff); SlantKit.Plate(seg, 12f); SlantKit.Put(seg.rectTransform, x, 0f, SegmentSize.x, SegmentSize.y);
                var tx = SlantKit.Text(_art, "Text" + k, seg.transform, options[k], SlantWeight.Black, 25f, SegOff, TextAlignmentOptions.Center); UiFactory.Stretch(tx.rectTransform);
                var hit = SlantKit.Pic("Hit" + k, tr, null, Color.clear); hit.raycastTarget = true;
                UiFactory.Place(hit.rectTransform, TL, TL, new Vector2(x * SlantKit.U, (HitMin - SegmentSize.y * SlantKit.U) * 0.5f), new Vector2(176f * SlantKit.U, HitMin));
                var opt = hit.gameObject.AddComponent<SegmentedOption>(); opt.owner = sel; opt.index = k;
                sel.segments[k] = seg; sel.labels[k] = tx; sel.glows[k] = glow; sel.hitAreas[k] = hit.rectTransform;
            }
            sel.Init(_art.gold, _art.segmentOff, SlantKit.Ink, SegOff); sel.SetIndex(0);
            return sel;
        }

        /// <summary>The CONTROLS row holds two lines: its name moves up and the hint sits under it, left of the selector.</summary>
        void ControlHint(int i)
        {
            SlantKit.Put((RectTransform)rows[i].Find("Label"), 112f, 8f, 330f, 36f);
            controlHint = SlantKit.Text(_art, "Hint", rows[i], ControlHints[0], SlantWeight.SemiBold, 18f, Muted); controlHint.fontStyle = FontStyles.Normal;
            SlantKit.Put(controlHint.rectTransform, 112f, 45f, 340f, 22f);
        }

        void ShowControlHint() { if (controlHint != null && _settings != null) controlHint.text = ControlHints[(int)_settings.ControlScheme]; }

        void SliderRow(int i, string label, Sprite glyph)
        {
            var row = Row(i, label, glyph);
            var area = SlantKit.Pic("SensitivitySlider", row, null, Color.clear); area.raycastTarget = true;   // the whole padded strip is the touch target (90 units high)
            UiFactory.Place(area.rectTransform, TL, new Vector2(0f, 0.5f), new Vector2((SliderLeft - 24f) * SlantKit.U, -36f * SlantKit.U), new Vector2((SliderWidth + 48f) * SlantKit.U, HitMin));
            slider = area.gameObject.AddComponent<SettingsSlider>();
            var tr = SlantKit.Pic("Track", area.transform, null, SlantKit.Hex(0x05070b)); UiFactory.Place(tr.rectTransform, MID, MID, Vector2.zero, new Vector2(SliderWidth, 10f) * SlantKit.U);
            var fl = SlantKit.Pic("Fill", tr.transform, _art.sliderFill);
            var fr = fl.rectTransform; fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(0.6f, 1f); fr.offsetMin = fr.offsetMax = Vector2.zero;
            var hd = SlantKit.Pic("Handle", tr.transform, _art.knob);
            var hr = hd.rectTransform; hr.anchorMin = hr.anchorMax = new Vector2(0.6f, 0.5f); hr.pivot = MID; hr.anchoredPosition = Vector2.zero; hr.sizeDelta = new Vector2(KnobSize, KnobSize) * SlantKit.U;
            var glow = SlantKit.Pic("Glow", hd.transform, _art.flare, SlantKit.Hex(0xffc21a, 0.9f)); UiFactory.Place(glow.rectTransform, MID, MID, Vector2.zero, new Vector2(110f, 110f));
            slider.track = tr.rectTransform; slider.fill = fr; slider.handle = hr; slider.SetValue(SteeringSensitivityMap.DefaultSlider);
            valueText = SlantKit.Text(_art, "Value", row, "60", SlantWeight.Black, 38f, Color.white); SlantKit.Put(valueText.rectTransform, 930f, 13f, 80f, 46f);
        }

        UIButton LinkButton(string name, string label, int i)
        {
            var slot = SlantPage.Layer(name + "Slot", body);
            var b = SlantPage.Tile(_theme, _art, name, slot, TL, LinkX(i, 4), LinkY, LinkWidth, LinkHeight);
            b.label = SlantKit.Text(_art, "Label", b.transform, label, SlantWeight.Black, 27f, Color.white, TextAlignmentOptions.Center, 2f); SlantKit.Put(b.label.rectTransform, 18f, 0f, LinkWidth - 36f, LinkHeight);
            fx.Slide(slot, 0.9f + 0.07f * i, 0f, -250f);
            return b;
        }

        /// <summary>The link buttons stay centred, with or without AD PRIVACY.</summary>
        public void PlaceLinks()
        {
            bool ad = adPrivacyButton.gameObject.activeSelf; int count = ad ? 4 : 3, i = 0;
            foreach (var b in new[] { privacyButton, rateButton, adPrivacyButton, creditsButton })
            {
                if (b == adPrivacyButton && !ad) continue;
                SlantKit.PutCentred((RectTransform)b.transform, TL, LinkX(i++, count), LinkY, LinkWidth, LinkHeight);
            }
        }

        // ------------------------------------------------------------------ binding
        /// <summary>Connects the screen to the settings (and, in menu mode, the scene loader) and shows the saved values.</summary>
        public void Bind(IGameSettings settings, ISceneLoader loader, SettingsMode mode = SettingsMode.Menu)
        {
            _settings = settings; _loader = loader; _bound = true;
            if (_theme == null) _theme = UITheme.Load();
            SetMode(mode);
            Wire(); Refresh(); Snapshot();
            if (fit != null) fit.Apply();
        }

        // ------------------------------------------------------------------ save / discard
        bool _pending, _sound, _music, _vibration; QualityPreset _quality; ControlScheme _scheme; float _sensitivity;

        void Snapshot()
        {
            if (_settings == null) return;
            _sound = _settings.SoundOn; _music = _settings.MusicOn; _vibration = _settings.VibrationOn;
            _quality = _settings.Quality; _scheme = _settings.ControlScheme; _sensitivity = _settings.SteeringSensitivity;
            _pending = true;
        }

        /// <summary>Puts back the values of the moment the panel was opened. Does nothing after SAVE (or a second time).</summary>
        public void Discard()
        {
            if (!_pending) return;
            _pending = false;
            _settings.SetSoundOn(_sound); _settings.SetMusicOn(_music); _settings.SetVibrationOn(_vibration);
            if (_settings.Quality != _quality) _settings.SetQuality(_quality);
            if (_settings.ControlScheme != _scheme) _settings.SetControlScheme(_scheme);
            if (!Mathf.Approximately(_settings.SteeringSensitivity, _sensitivity)) _settings.SetSteeringSensitivity(_sensitivity);
        }

        /// <summary>SAVE: the values shown are written to the settings store (they are already applied) and the panel closes.</summary>
        public bool Save()
        {
            if (_settings == null) return false;
            if (slider != null) _settings.SetSteeringSensitivity01(slider.Value);
            _pending = false;
            return Leave();
        }

        /// <summary>Overlay mode: the slot and pause come back. Menu mode: the Main Menu (through Loading).</summary>
        bool Leave() => Mode == SettingsMode.Overlay ? SettingsFlow.CloseOverlay() : LoadingFlow.Go(_loader, SceneNames.MainMenu);

        /// <summary>Overlay mode: the picture replaced by the dark overlay (no new background). Menu mode: the normal look.</summary>
        public void SetMode(SettingsMode mode)
        {
            Mode = mode;
            bool menu = mode == SettingsMode.Menu;
            if (background != null)
            {
                background.Picture.gameObject.SetActive(menu); background.Fill.gameObject.SetActive(menu); background.Seam.gameObject.SetActive(menu); background.Vignette.gameObject.SetActive(menu);
                background.overlayAlpha = menu ? MenuDim : OverlayDim; var c = background.Overlay.color; c.a = background.overlayAlpha; background.Overlay.color = c; background.Overlay.enabled = true;
            }
            if (!menu && fx != null && fx.fade != null) fx.fade.gameObject.SetActive(false);   // no black flash over the pause screen
        }

        void Wire()
        {
            if (_wired) return; _wired = true;
            soundToggle.Clicked += () => { _settings.SetSoundOn(!_settings.SoundOn); RefreshToggles(); };
            musicToggle.Clicked += () => { _settings.SetMusicOn(!_settings.MusicOn); RefreshToggles(); };
            vibrationToggle.Clicked += () => { bool on = !_settings.VibrationOn; _settings.SetVibrationOn(on); RefreshToggles(); if (on) Haptics.Vibrate(40); };
            graphics.Changed += i => _settings.SetQuality((QualityPreset)i);
            controls.Changed += OnControlPicked;
            slider.Changed += v => valueText.text = Percent(v);
            slider.Released += v => _settings.SetSteeringSensitivity01(v);   // saved when the finger lifts
            privacyButton.Clicked += OnPrivacy;
            rateButton.Clicked += OnRate;
            backButton.Clicked += () => GoBack();
            closeButton.Clicked += () => GoBack();
            saveButton.Clicked += () => Save();
            creditsButton.Clicked += () => credits.Open();
            adPrivacyButton.Clicked += () => Ads.Service?.OpenPrivacy();
#if !RD_RELEASE
            if (versionText != null && versionText.GetComponentInChildren<FpsTapTarget>(true) == null)
            {
                var hit = UiFactory.CreateImage("FpsTap", versionText.transform, Color.clear); hit.raycastTarget = true;   // five quick taps on the version: the frame-rate label
                UiFactory.Place(hit.rectTransform, MID, MID, Vector2.zero, new Vector2(360f, 40f));
                hit.gameObject.AddComponent<FpsTapTarget>();
            }
#endif
        }

        public static string Percent(float v01) => Mathf.RoundToInt(Mathf.Clamp01(v01) * 100f).ToString();

        /// <summary>Re-reads every control from the settings.</summary>
        public void Refresh()
        {
            if (_settings == null) return;
            RefreshAdPrivacy(); Ads.Changed -= RefreshAdPrivacy; Ads.Changed += RefreshAdPrivacy;
            RefreshToggles();
            graphics.SetIndex((int)_settings.Quality);
            controls.SetIndex((int)_settings.ControlScheme); ShowControlHint();
            slider.SetValue(_settings.SteeringSensitivity01); valueText.text = Percent(slider.Value);
        }

        public void RefreshToggles()
        {
            if (_settings == null) return;
            ApplyToggle(soundToggle, _settings.SoundOn); ApplyToggle(musicToggle, _settings.MusicOn); ApplyToggle(vibrationToggle, _settings.VibrationOn);
        }

        /// <summary>ON = gold switch, knob right, dark "ON"; OFF = dark switch, knob left, grey "OFF".</summary>
        void ApplyToggle(UIButton b, bool on)
        {
            var sprite = on ? _art.switchOn : _art.switchOff; b.UseSet(sprite, sprite);
            b.label.text = on ? "ON" : "OFF"; b.label.color = on ? SlantKit.Ink : OffText;
            var label = b.label.rectTransform; label.anchoredPosition = new Vector2((on ? 24f : 66f) * SlantKit.U, label.anchoredPosition.y);
            var knob = b.icon.rectTransform; knob.anchoredPosition = new Vector2((on ? 96f : 4f) * SlantKit.U, knob.anchoredPosition.y);
        }

        void OnControlPicked(int i)
        {
            _settings.SetControlScheme((ControlScheme)i);
            ShowControlHint();
        }

        void RefreshAdPrivacy()
        {
            if (this == null) { Ads.Changed -= RefreshAdPrivacy; return; }
            bool on = Ads.Service != null && Ads.Service.PrivacyNeeded; if (adPrivacyButton != null && adPrivacyButton.gameObject.activeSelf != on) { adPrivacyButton.gameObject.SetActive(on); PlaceLinks(); }
        }

        void OnDestroy() => Ads.Changed -= RefreshAdPrivacy;

        void OnPrivacy() => SettingsFlow.OpenPrivacy(toast);
        void OnRate() => SettingsFlow.OpenRate(toast);

        /// <summary>X, BACK and Android Back: leave without saving.</summary>
        public bool GoBack()
        {
            if (CloseCredits()) return true;
            Discard();
            return Leave();
        }

        /// <summary>Closes the Credits panel. False when it was not open.</summary>
        public bool CloseCredits()
        {
            if (credits == null || !credits.IsOpen) return false;
            credits.Close();
            return true;
        }

        /// <summary>Android Back: always consumed (BACK).</summary>
        public override bool OnBack() { GoBack(); return true; }

        void Start()
        {
            if (!_bound)
            {
                var gs = GameServices.Instance;
                if (gs == null) { SceneManager.LoadScene(SceneNames.Bootstrap); return; }
                gs.TryGet(out IGameSettings settings); gs.TryGet(out ISceneLoader loader);
                Bind(settings, loader, SettingsMode.Menu);
            }
            if (Mode != SettingsMode.Menu) return;
            UiFactory.EnsureEventSystem();
            var mgr = FindAnyObjectByType<UIScreenManager>();
            if (mgr != null && mgr.Count == 0) mgr.Push(this, true);
        }

        /// <summary>Every button the player can press (visible ones): used by the ad-gap tests.</summary>
        public void CollectButtons(List<RectTransform> into)
        {
            foreach (var b in new[] { saveButton, closeButton, backButton, soundToggle, musicToggle, vibrationToggle, privacyButton, rateButton, creditsButton, adPrivacyButton }) if (b != null && b.gameObject.activeInHierarchy) into.Add((RectTransform)b.transform);
            foreach (var sel in new[] { graphics, controls }) if (sel != null) into.Add((RectTransform)sel.transform);
            if (slider != null) into.Add(slider.Area);
        }
    }
}

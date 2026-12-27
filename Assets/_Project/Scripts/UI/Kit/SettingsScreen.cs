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
        // ---- reference layout (1920x1080, top-left origin)
        public static readonly Vector2 PanelPosition = new Vector2(460f, 230f), PanelSize = new Vector2(1000f, 800f);
        public static readonly Vector2 BannerPosition = new Vector2(760f, 196f), BannerSize = new Vector2(400f, 100f);
        public static readonly Vector2 BackPosition = new Vector2(40f, 30f), BackSize = new Vector2(110f, 86f);
        public const float RowX = 510f, RowWidth = 900f, RowHeight = 80f, RowPitch = 92f, FirstRowY = 314f;
        public static readonly Vector2 ToggleSize = new Vector2(200f, 66f);
        public const float ToggleRightInset = 26f, SelectorTrackWidth = 456f, SelectorTrackHeight = 68f, SliderLeft = 402f, SliderWidth = 410f, ValueWidth = 70f;
        public const float HitMin = 90f;
        public const float BottomButtonY = 880f, BottomButtonHeight = 84f, BottomButtonGap = 90f, VersionY = 984f;   // 90 = free space either side of SAVE
        public const float SaveWidth = 220f;
        public static readonly Vector2 ClosePosition = new Vector2(1370f, 212f), CloseSize = new Vector2(90f, 90f);
        public static readonly Vector2 AdPrivacyPosition = new Vector2(1168f, 218f), AdPrivacySize = new Vector2(194f, 76f);
        public const float OverlayDim = 0.6f;
        public const string ComingSoon = "COMING SOON";
        public static readonly Vector2 CreditsPosition = new Vector2(470f, 214f), CreditsSize = new Vector2(250f, 84f);

        public static readonly string[] GraphicsLabels = { "LOW", "MEDIUM", "HIGH" }, ControlLabels = { "ARROWS", "TILT", "WHEEL" };
        public static readonly string[] ControlHints = { "Use the arrow buttons to steer", "Tilt your phone left or right to steer", "Drag the steering wheel to steer" };
        public static float RowY(int i) => FirstRowY + i * RowPitch;
        public static float BottomButtonWidth => (RowWidth - SaveWidth - 2f * BottomButtonGap) / 2f;

        public RectTransform design, panel;
        public Image panelImage, banner;
        public TextMeshProUGUI bannerText, versionText, valueText, controlHint;
        public UIButton saveButton, closeButton, backButton, soundToggle, musicToggle, vibrationToggle, privacyButton, rateButton, creditsButton;
        [Tooltip("AD PRIVACY: Google's privacy options. Visible only when UMP says it is needed.")] public UIButton adPrivacyButton;
        public CreditsPanel credits;
        public SegmentedSelector graphics, controls;
        public SettingsSlider slider;
        public ToastView toast;
        public DesignFit fit;
        public RectTransform[] rows = new RectTransform[6];

        public SettingsMode Mode { get; private set; } = SettingsMode.Menu;
        IGameSettings _settings; ISceneLoader _loader; [SerializeField] UITheme _theme; [SerializeField] SettingsArt _art;   // _theme/_art set by Build; serialized
        bool _bound, _wired;
        static readonly Vector2 TL = new Vector2(0f, 1f), MID = new Vector2(0.5f, 0.5f), LM = new Vector2(0f, 0.5f), RM = new Vector2(1f, 0.5f);
        static readonly Color Dark = new Color(0.02f, 0.10f, 0.07f), DarkNavy = new Color(0.02f, 0.06f, 0.2f), Muted = new Color(0.62f, 0.72f, 0.86f), SegOff = new Color(0.78f, 0.88f, 1f), SegOn = new Color(0.16f, 0.08f, 0.0f);

        public bool IsBound => _bound;
        public int ShimmerCount => GetComponentsInChildren<UIShimmer>(true).Length;

        // ------------------------------------------------------------------ build
        public static SettingsScreen Build(UITheme t, Transform parent)
        {
            var art = SettingsArt.Load(); var pause = PauseArt.Load();
            if (art == null || !art.Complete || pause == null || !pause.Complete) throw new System.InvalidOperationException("Settings art missing: run Real Drive > UI > Build Settings Screen first.");
            var root = UiFactory.CreateRect("SettingsScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<SettingsScreen>(); s._theme = t; s._art = art;

            var bg = UIBackground.Build(root, BackgroundId.SharedRoad, t.backgroundGradient);
            bg.overlayAlpha = 0.38f; bg.vignetteStrength = 1f; bg.Apply();
            s.BindBackground(bg);
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();
            s.design = UiFactory.CreateRect("Design", layout); UiFactory.Place(s.design, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1920f, 1080f));
            var d = s.design;

            s.panelImage = KitFactory.Panel(t, "Panel", d, PanelSize); s.panel = s.panelImage.rectTransform;
            s.panelImage.color = new Color(0.85f, 0.95f, 0.72f, 0.98f);   // duller steel blue like the demo (the kit glass is more saturated)
            UiFactory.Place(s.panel, TL, TL, new Vector2(PanelPosition.x, -PanelPosition.y), PanelSize);

            // ---- rows
            s.soundToggle = s.ToggleRow(0, "SOUND EFFECTS", art.iconSpeaker, "Sound");
            s.musicToggle = s.ToggleRow(1, "MUSIC", art.iconNote, "Music");
            s.vibrationToggle = s.ToggleRow(2, "VIBRATION", art.iconVibration, "Vibration");
            s.graphics = s.SelectorRow(3, "GRAPHICS", art.iconMonitor, "Graphics", GraphicsLabels);
            s.controls = s.SelectorRow(4, "CONTROLS", art.iconGamepad, "Controls", ControlLabels);
            s.SliderRow(5, "SENSITIVITY", art.iconArrows);
            s.ControlHint(4);

            // ---- bottom buttons + version
            s.privacyButton = s.LinkButton("Privacy", "PRIVACY POLICY", pause, IconLibrary.Get(IconId.Shield), RowX);
            s.rateButton = s.LinkButton("Rate", "RATE US", pause, IconLibrary.Get(IconId.Star), RowX + RowWidth - BottomButtonWidth);
            s.saveButton = KitFactory.Button(t, "Save", d, "SAVE", ButtonVariant.Green, new Vector2(SaveWidth, BottomButtonHeight), UiIcon.Check, null, false);
            UiFactory.Place((RectTransform)s.saveButton.transform, TL, TL, new Vector2(RowX + BottomButtonWidth + BottomButtonGap, -BottomButtonY), new Vector2(SaveWidth, BottomButtonHeight));
            HitPad(s.saveButton.transform, new Vector2(SaveWidth, HitMin));
            s.saveButton.icon.color = Dark; s.saveButton.icon.rectTransform.anchoredPosition = new Vector2(52f, 2f); s.saveButton.icon.rectTransform.sizeDelta = new Vector2(44f, 44f);
            var sl = s.saveButton.label; sl.color = Dark; sl.outlineWidth = 0f; sl.fontStyle = FontStyles.Bold | FontStyles.Italic | FontStyles.UpperCase; sl.fontSize = 40; sl.fontSizeMax = 40; sl.fontSizeMin = 26;
            sl.rectTransform.offsetMin = new Vector2(80f, 0f); sl.rectTransform.offsetMax = new Vector2(-28f, 0f);
            s.versionText = KitFactory.Text(t, "Version", d, "VERSION " + Application.version, 26, TextAlignmentOptions.Center, false, Muted);
            s.versionText.fontStyle = FontStyles.UpperCase; s.versionText.characterSpacing = 4f;
            UiFactory.Place(s.versionText.rectTransform, TL, TL, new Vector2(RowX, -VersionY), new Vector2(RowWidth, 32f));

            // ---- banner overlapping the panel top
            s.banner = UiFactory.CreateImage("Banner", d, Color.white); s.banner.sprite = pause.banner; s.banner.raycastTarget = false;
            UiFactory.Place(s.banner.rectTransform, TL, TL, new Vector2(BannerPosition.x, -BannerPosition.y), BannerSize);
            s.bannerText = KitFactory.Text(t, "Title", s.banner.transform, "SETTINGS", 58, TextAlignmentOptions.Center, false, Color.white);
            s.bannerText.fontStyle = FontStyles.Italic | FontStyles.UpperCase | FontStyles.Bold; s.bannerText.enableAutoSizing = true; s.bannerText.fontSizeMax = 58; s.bannerText.fontSizeMin = 36;
            s.bannerText.outlineColor = DarkNavy; s.bannerText.outlineWidth = 0.3f;
            UiFactory.Stretch(s.bannerText.rectTransform); s.bannerText.rectTransform.offsetMin = new Vector2(30f, 6f); s.bannerText.rectTransform.offsetMax = new Vector2(-30f, 0f);

            // ---- close (X) on the top-right corner of the panel: leave without saving
            s.closeButton = KitFactory.Button(t, "Close", d, "", ButtonVariant.Red, CloseSize, UiIcon.Close, null, false);
            UiFactory.Place((RectTransform)s.closeButton.transform, TL, TL, new Vector2(ClosePosition.x, -ClosePosition.y), CloseSize);

            // ---- CREDITS, top-left corner of the panel (there is no free row under SAVE)
            s.creditsButton = s.LinkButton("Credits", "CREDITS", pause, IconLibrary.Get(IconId.Star), CreditsPosition.x);
            UiFactory.Place((RectTransform)s.creditsButton.transform, TL, TL, new Vector2(CreditsPosition.x, -CreditsPosition.y), CreditsSize);
            s.creditsButton.icon.gameObject.SetActive(false); s.creditsButton.label.rectTransform.offsetMin = new Vector2(24f, 0f);

            // ---- AD PRIVACY, small, between the title and X
            s.adPrivacyButton = s.LinkButton("AdPrivacy", "AD PRIVACY", pause, IconLibrary.Get(IconId.Shield), AdPrivacyPosition.x);
            UiFactory.Place((RectTransform)s.adPrivacyButton.transform, TL, TL, new Vector2(AdPrivacyPosition.x, -AdPrivacyPosition.y), AdPrivacySize);
            s.adPrivacyButton.icon.gameObject.SetActive(false); s.adPrivacyButton.label.rectTransform.offsetMin = new Vector2(24f, 0f); s.adPrivacyButton.gameObject.SetActive(false);

            // ---- BACK (top-left corner of the screen, scaled around the corner)
            s.backButton = KitFactory.Button(t, "Back", layout, "", ButtonVariant.Blue, BackSize, UiIcon.Back, null, false);
            UiFactory.Place((RectTransform)s.backButton.transform, TL, TL, new Vector2(BackPosition.x, -BackPosition.y), BackSize);
            HitPad(s.backButton.transform, new Vector2(BackSize.x + 10f, HitMin + 6f));

            s.credits = CreditsPanel.Build(t, d, pause);   // last in the design: drawn above the settings
            s.credits.hiddenWhileOpen = s.creditsButton.gameObject;
            s.toast = ToastView.Build(t, safe);
            s.fit.targets = new[] { d, (RectTransform)s.backButton.transform };
            return s;
        }

        static void HitPad(Transform parent, Vector2 size)
        {
            var hit = UiFactory.CreateImage("Hit", parent, new Color(0f, 0f, 0f, 0f)); hit.raycastTarget = true;
            UiFactory.Place(hit.rectTransform, MID, MID, Vector2.zero, size); hit.transform.SetAsFirstSibling();
        }

        RectTransform Row(int i, string label, Sprite glyph)
        {
            var img = UiFactory.CreateImage("Row" + i + "_" + label, design, Color.white); img.sprite = _art.rowBg; img.type = Image.Type.Sliced; img.raycastTarget = false;
            var rt = img.rectTransform; UiFactory.Place(rt, TL, TL, new Vector2(RowX, -RowY(i)), new Vector2(RowWidth, RowHeight)); rows[i] = rt;
            var tile = UiFactory.CreateImage("IconTile", rt, Color.white); tile.sprite = _art.iconTile; tile.raycastTarget = false;
            UiFactory.Place(tile.rectTransform, LM, LM, new Vector2(18f, 0f), new Vector2(56f, 56f));
            var g = UiFactory.CreateImage("Icon", tile.transform, Color.white); g.sprite = glyph; g.preserveAspect = true; g.raycastTarget = false;
            UiFactory.Place(g.rectTransform, MID, MID, Vector2.zero, new Vector2(34f, 34f));
            var text = KitFactory.Text(_theme, "Label", rt, label, 34, TextAlignmentOptions.MidlineLeft, true);
            text.fontStyle = FontStyles.UpperCase; text.characterSpacing = 3f; text.enableAutoSizing = true; text.fontSizeMax = 34; text.fontSizeMin = 24;
            UiFactory.Place(text.rectTransform, LM, LM, new Vector2(94f, 0f), new Vector2(380f, RowHeight));
            return rt;
        }

        UIButton ToggleRow(int i, string label, Sprite glyph, string name)
        {
            var row = Row(i, label, glyph);
            var b = KitFactory.Button(_theme, name + "Toggle", row, "ON", ButtonVariant.Green, ToggleSize, UiIcon.Check, null, false);
            UiFactory.Place((RectTransform)b.transform, RM, RM, new Vector2(-ToggleRightInset, 0f), ToggleSize);
            HitPad(b.transform, new Vector2(ToggleSize.x + 20f, HitMin));
            b.icon.rectTransform.sizeDelta = new Vector2(40f, 40f); b.icon.rectTransform.anchoredPosition = new Vector2(52f, 2f);
            var lb = b.label; lb.fontSize = 38; lb.fontSizeMax = 38; lb.fontSizeMin = 26; lb.fontStyle = FontStyles.Bold | FontStyles.Italic | FontStyles.UpperCase;
            lb.rectTransform.offsetMin = new Vector2(84f, 0f); lb.rectTransform.offsetMax = new Vector2(-40f, 0f);
            return b;
        }

        SegmentedSelector SelectorRow(int i, string label, Sprite glyph, string name, string[] options)
        {
            var row = Row(i, label, glyph);
            var tr = UiFactory.CreateImage(name + "Selector", row, Color.white); tr.sprite = _art.selectorTrack; tr.type = Image.Type.Sliced; tr.raycastTarget = false;
            UiFactory.Place(tr.rectTransform, RM, RM, new Vector2(-ToggleRightInset, 0f), new Vector2(SelectorTrackWidth, SelectorTrackHeight));
            var sel = tr.gameObject.AddComponent<SegmentedSelector>();
            int n = options.Length; sel.segments = new Image[n]; sel.labels = new TextMeshProUGUI[n]; sel.glows = new Image[n]; sel.hitAreas = new RectTransform[n];
            float left = (SelectorTrackWidth - n * SegmentedSelector.OptionWidth) / 2f;
            for (int k = 0; k < n; k++)
            {
                float x = left + k * SegmentedSelector.OptionWidth;
                var glow = UiFactory.CreateImage("Glow" + k, tr.transform, new Color(1f, 0.78f, 0.15f, 0.45f)); glow.sprite = _theme.glow; glow.raycastTarget = false;
                UiFactory.Place(glow.rectTransform, LM, LM, new Vector2(x - 12f, 0f), new Vector2(SegmentedSelector.OptionWidth + 24f, SegmentedSelector.OptionHeight + 26f));
                var seg = UiFactory.CreateImage("Segment" + k, tr.transform, Color.white); seg.type = Image.Type.Sliced; seg.raycastTarget = false;
                UiFactory.Place(seg.rectTransform, LM, LM, new Vector2(x, 0f), new Vector2(SegmentedSelector.OptionWidth, SegmentedSelector.OptionHeight));
                var tx = KitFactory.Text(_theme, "Text" + k, seg.transform, options[k], 26, TextAlignmentOptions.Center, false);
                tx.fontStyle = FontStyles.UpperCase; tx.characterSpacing = 2f; tx.enableAutoSizing = true; tx.fontSizeMax = 26; tx.fontSizeMin = 20;
                UiFactory.Stretch(tx.rectTransform); tx.rectTransform.offsetMin = new Vector2(6f, 0f); tx.rectTransform.offsetMax = new Vector2(-6f, 0f);
                var hit = UiFactory.CreateImage("Hit" + k, tr.transform, new Color(0f, 0f, 0f, 0f)); hit.raycastTarget = true;
                UiFactory.Place(hit.rectTransform, LM, LM, new Vector2(x, 0f), new Vector2(SegmentedSelector.OptionWidth, HitMin));
                var opt = hit.gameObject.AddComponent<SegmentedOption>(); opt.owner = sel; opt.index = k;
                sel.segments[k] = seg; sel.labels[k] = tx; sel.glows[k] = glow; sel.hitAreas[k] = hit.rectTransform;
            }
            sel.Init(_art.segmentOn, _art.segmentOff, SegOn, SegOff); sel.SetIndex(0);
            return sel;
        }

        /// <summary>The CONTROLS row holds two lines: its name moves up and the hint sits under it, left of the selector.</summary>
        void ControlHint(int i)
        {
            var label = (RectTransform)rows[i].Find("Label"); label.anchoredPosition = new Vector2(label.anchoredPosition.x, 13f); label.sizeDelta = new Vector2(310f, 46f);
            controlHint = KitFactory.Text(_theme, "Hint", rows[i], ControlHints[0], 19, TextAlignmentOptions.MidlineLeft, false, Muted);
            controlHint.fontStyle = FontStyles.Normal; controlHint.enableAutoSizing = true; controlHint.fontSizeMax = 19; controlHint.fontSizeMin = 13;
            UiFactory.Place(controlHint.rectTransform, LM, LM, new Vector2(94f, -20f), new Vector2(316f, 26f));
        }

        void ShowControlHint() { if (controlHint != null && _settings != null) controlHint.text = ControlHints[(int)_settings.ControlScheme]; }

        void SliderRow(int i, string label, Sprite glyph)
        {
            var row = Row(i, label, glyph);
            var area = UiFactory.CreateImage("SensitivitySlider", row, new Color(0f, 0f, 0f, 0f)); area.raycastTarget = true;   // the whole padded strip is the touch target (90 px high)
            UiFactory.Place(area.rectTransform, LM, LM, new Vector2(SliderLeft - 24f, 0f), new Vector2(SliderWidth + 48f, HitMin));
            slider = area.gameObject.AddComponent<SettingsSlider>();
            var tr = UiFactory.CreateImage("Track", area.transform, Color.white); tr.sprite = _art.sliderTrack; tr.type = Image.Type.Sliced; tr.raycastTarget = false;
            UiFactory.Place(tr.rectTransform, MID, MID, Vector2.zero, new Vector2(SliderWidth, 26f));
            var fl = UiFactory.CreateImage("Fill", tr.transform, Color.white); fl.sprite = _art.sliderFill; fl.type = Image.Type.Sliced; fl.raycastTarget = false;
            var fr = fl.rectTransform; fr.anchorMin = new Vector2(0f, 0f); fr.anchorMax = new Vector2(0.6f, 1f); fr.offsetMin = new Vector2(4f, 4f); fr.offsetMax = new Vector2(0f, -4f);   // inside the track border
            var hd = UiFactory.CreateImage("Handle", tr.transform, Color.white); hd.sprite = _art.sliderHandle; hd.raycastTarget = false;
            var hr = hd.rectTransform; hr.anchorMin = hr.anchorMax = new Vector2(0.6f, 0.5f); hr.pivot = MID; hr.anchoredPosition = Vector2.zero; hr.sizeDelta = new Vector2(50f, 60f);
            slider.track = tr.rectTransform; slider.fill = fr; slider.handle = hr; slider.SetValue(SteeringSensitivityMap.DefaultSlider);
            valueText = KitFactory.Text(_theme, "Value", row, "60", 30, TextAlignmentOptions.MidlineRight, false, new Color(0.84f, 0.92f, 1f));
            valueText.fontStyle = FontStyles.UpperCase; valueText.characterSpacing = 1f;
            UiFactory.Place(valueText.rectTransform, RM, RM, new Vector2(-18f, 0f), new Vector2(ValueWidth, 50f));
        }

        UIButton LinkButton(string name, string label, PauseArt pause, Sprite icon, float x)
        {
            var size = new Vector2(BottomButtonWidth, BottomButtonHeight);
            var b = KitFactory.Button(_theme, name, design, label, ButtonVariant.Blue, size, UiIcon.None, null, false);
            UiFactory.Place((RectTransform)b.transform, TL, TL, new Vector2(x, -BottomButtonY), size);
            b.UseSet(pause.indigo, pause.indigoPressed, pause.indigoDisabled);
            var ic = UiFactory.CreateImage("Icon", b.transform, Color.white); ic.sprite = icon; ic.raycastTarget = false; ic.preserveAspect = true;
            UiFactory.Place(ic.rectTransform, LM, MID, new Vector2(52f, 3f), new Vector2(52f, 52f)); b.icon = ic;
            var lb = b.label; lb.fontSize = 28; lb.fontSizeMax = 28; lb.fontSizeMin = 18; lb.textWrappingMode = TextWrappingModes.Normal; lb.lineSpacing = -20f; lb.fontStyle = FontStyles.Bold | FontStyles.Italic | FontStyles.UpperCase;
            lb.rectTransform.offsetMin = new Vector2(82f, 0f); lb.rectTransform.offsetMax = new Vector2(-24f, 0f);
            return b;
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
                var c = background.Overlay.color; c.a = menu ? 0.38f : OverlayDim; background.Overlay.color = c;
            }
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

        /// <summary>ON = green kit button, check icon, dark "ON"; OFF = red kit button, X icon, white "OFF".</summary>
        void ApplyToggle(UIButton b, bool on)
        {
            var set = _theme.Button(on ? ButtonVariant.Green : ButtonVariant.Red);
            b.UseSet(set.normal, set.pressed, set.disabled);
            b.label.text = on ? "ON" : "OFF";
            b.label.color = on ? Dark : Color.white; b.label.outlineWidth = on ? 0f : 0.22f;
            b.icon.sprite = _theme.Icon(on ? UiIcon.Check : UiIcon.Close);
            b.icon.color = on ? Dark : Color.white;
        }

        void OnControlPicked(int i)
        {
            _settings.SetControlScheme((ControlScheme)i);
            ShowControlHint();
        }

        void RefreshAdPrivacy()
        {
            if (this == null) { Ads.Changed -= RefreshAdPrivacy; return; }
            bool on = Ads.Service != null && Ads.Service.PrivacyNeeded; if (adPrivacyButton != null && adPrivacyButton.gameObject.activeSelf != on) adPrivacyButton.gameObject.SetActive(on);
        }

        void OnDestroy() => Ads.Changed -= RefreshAdPrivacy;

        void OnPrivacy() { if (!AppLinks.OpenPrivacy()) toast.Show(SettingsFlow.LinkNotSet); }
        void OnRate() { if (!AppLinks.OpenRate()) toast.Show(SettingsFlow.LinkNotSet); }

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

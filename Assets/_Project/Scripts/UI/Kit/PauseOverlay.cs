using System.Collections.Generic;
using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// The Pause screen as an overlay of the game scene (not a screen of the UIScreenManager): one canvas above the HUD, a single dark Image over the frozen game (no blur), the glass panel with the PAUSED banner,
    /// "LEVEL n | NAME" (or FREE ROAM), RESUME / RESTART / SETTINGS / HOME, the SOUND and MUSIC toggles and a square ad to the right that exist only while the screen is open. Everything under <see cref="content"/> is inactive while closed
    /// and the component has no Update, so a closed pause costs nothing. All logic of opening, closing and loading is in <see cref="PauseFlow"/>.
    /// </summary>
    public sealed class PauseOverlay : MonoBehaviour
    {
        // ---- reference layout (1920x1080, top-left origin)
        public static readonly Vector2 PanelPosition = new Vector2(110f, 207f), PanelSize = new Vector2(640f, 700f);
        public static readonly Vector2 BannerPosition = new Vector2(230f, 173f), BannerSize = new Vector2(400f, 100f);
        public const float TitleY = 292f;                        // top of the "LEVEL n | NAME" line
        public static readonly Vector2 ButtonSize = new Vector2(480f, 90f);
        public const float ButtonX = 190f, ButtonTop = 342f, ButtonPitch = 105f, ButtonZoneBottom = 747f;
        public static readonly Vector2 ToggleSize = new Vector2(90f, 90f);
        public const float ToggleGap = 40f, ToggleBottomInset = 115f;
        public static readonly Vector2 AdPosition = new Vector2(920f, 165f);
        public const int SortingOrder = 60;
        public const float DimAlpha = 0.6f;

        public GameObject content;
        public Image dim, panel, banner;
        public TextMeshProUGUI bannerText, levelLine;
        public UIButton resumeButton, restartButton, settingsButton, homeButton, soundButton, musicButton;
        public Image soundIcon, musicIcon, soundSlash, musicSlash;
        public AdSlot adSlot;
        public PopupDialog confirm;
        public ToastView toast;
        public DesignFit fit;

        [SerializeField] PauseArt _art;   // set by Build; serialized
        static readonly Vector2 TL = new Vector2(0f, 1f), MID = new Vector2(0.5f, 0.5f), LM = new Vector2(0f, 0.5f);
        static readonly Color DarkNavy = new Color(0.02f, 0.06f, 0.2f), LevelBlue = new Color(0.66f, 0.8f, 1f);

        public bool IsOpen => content != null && content.activeSelf;
        public bool ConfirmOpen => confirm != null && confirm.gameObject.activeSelf;
        public int ShimmerCount => GetComponentsInChildren<UIShimmer>(true).Length;
        public static float ToggleTop => PanelPosition.y + PanelSize.y - ToggleBottomInset;   // panel bottom - 115
        public static float ToggleLeft(int i) => PanelPosition.x + PanelSize.x * 0.5f - (ToggleSize.x * 2 + ToggleGap) / 2f + i * (ToggleSize.x + ToggleGap);

        /// <summary>Top of button `index` when `count` buttons are shown: 4 buttons start at y342, 3 buttons are centred in the same zone.</summary>
        public static float ButtonY(int index, int count) => ButtonTop + (4 - count) * ButtonPitch * 0.5f + index * ButtonPitch;

        // ------------------------------------------------------------------ build
        /// <summary>Builds the overlay under `parent`. withCanvas = true gives the root its own Canvas (sorting order 60), CanvasScaler and GraphicRaycaster (the prefab / the game scene); false keeps it a plain child of an existing canvas (tests, stills).</summary>
        public static PauseOverlay Build(UITheme t, Transform parent, bool withCanvas)
        {
            var art = PauseArt.Load();
            if (art == null || !art.Complete) throw new System.InvalidOperationException("Pause art missing: run Real Drive > UI > Build Pause Screen first.");
            if (IconLibrary.Get(IconId.Gear) == null) throw new System.InvalidOperationException("Gear icon missing: run Real Drive > UI > Build Menu Art first.");

            var go = new GameObject("PauseOverlay", typeof(RectTransform));
            if (parent != null) go.transform.SetParent(parent, false);
            var o = go.AddComponent<PauseOverlay>(); o._art = art;
            var root = (RectTransform)go.transform;
            if (withCanvas)
            {
                var c = go.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = SortingOrder;
                var sc = go.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
                go.AddComponent<GraphicRaycaster>();
            }
            UiFactory.Stretch(root);

            var content = UiFactory.CreateRect("Content", root); UiFactory.Stretch(content); o.content = content.gameObject;
            o.dim = UiFactory.CreateImage("Dim", content, new Color(0f, 0f, 0f, DimAlpha)); UiFactory.Stretch(o.dim.rectTransform);   // one Image over the frozen game; it also swallows every tap
            var safe = UiFactory.CreateRect("SafeArea", content); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); o.fit = layout.gameObject.AddComponent<DesignFit>();
            var design = UiFactory.CreateRect("Design", layout); UiFactory.Place(design, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1920f, 1080f));

            o.panel = KitFactory.Panel(t, "Panel", design, PanelSize);
            o.panel.color = new Color(0.5f, 0.74f, 0.82f, 0.98f);   // darker navy glass like the demo
            UiFactory.Place(o.panel.rectTransform, TL, TL, new Vector2(PanelPosition.x, -PanelPosition.y), PanelSize);

            o.levelLine = KitFactory.Text(t, "LevelLine", design, "", 32, TextAlignmentOptions.Center, false, LevelBlue);
            o.levelLine.fontStyle = FontStyles.UpperCase | FontStyles.Bold; o.levelLine.characterSpacing = 6f; o.levelLine.enableAutoSizing = true; o.levelLine.fontSizeMax = 32; o.levelLine.fontSizeMin = 22;
            UiFactory.Place(o.levelLine.rectTransform, TL, TL, new Vector2(PanelPosition.x + 20f, -TitleY), new Vector2(PanelSize.x - 40f, 44f));

            o.resumeButton = Big(t, o, design, "Resume", "RESUME", ButtonVariant.Green, UiIcon.Play, true);
            o.restartButton = Big(t, o, design, "Restart", "RESTART", ButtonVariant.Blue, UiIcon.Retry, false);
            o.settingsButton = Big(t, o, design, "Settings", "SETTINGS", ButtonVariant.Blue, UiIcon.None, false);
            o.settingsButton.UseSet(art.indigo, art.indigoPressed, art.indigoDisabled);
            var gear = UiFactory.CreateImage("Icon", o.settingsButton.transform, Color.white); gear.sprite = IconLibrary.Get(IconId.Gear); gear.raycastTarget = false; gear.preserveAspect = true;
            UiFactory.Place(gear.rectTransform, LM, MID, new Vector2(84f, 2f), new Vector2(64f, 64f));
            o.settingsButton.icon = gear; o.settingsButton.label.rectTransform.offsetMin = new Vector2(124f, 0f);
            o.homeButton = Big(t, o, design, "Home", "HOME", ButtonVariant.Red, UiIcon.Home, false);

            o.soundButton = Toggle(t, o, design, "Sound", 0, t.Icon(UiIcon.Sound), out o.soundIcon, out o.soundSlash);
            o.musicButton = Toggle(t, o, design, "Music", 1, art.musicNote, out o.musicIcon, out o.musicSlash);

            o.banner = UiFactory.CreateImage("Banner", design, Color.white); o.banner.sprite = art.banner; o.banner.raycastTarget = false;
            UiFactory.Place(o.banner.rectTransform, TL, TL, new Vector2(BannerPosition.x, -BannerPosition.y), BannerSize);
            o.bannerText = KitFactory.Text(t, "Title", o.banner.transform, "PAUSED", 58, TextAlignmentOptions.Center, false, Color.white);
            o.bannerText.fontStyle = FontStyles.Italic | FontStyles.UpperCase | FontStyles.Bold; o.bannerText.enableAutoSizing = true; o.bannerText.fontSizeMax = 58; o.bannerText.fontSizeMin = 36;
            o.bannerText.outlineColor = DarkNavy; o.bannerText.outlineWidth = 0.3f;
            UiFactory.Stretch(o.bannerText.rectTransform); o.bannerText.rectTransform.offsetMin = new Vector2(40f, 6f); o.bannerText.rectTransform.offsetMax = new Vector2(-40f, 0f);

            o.adSlot = AdSlot.Build(t, design, AdSlotType.MediumRectangle, AdPlacement.MrecPause);
            UiFactory.Place(o.adSlot.Rect, TL, TL, new Vector2(AdPosition.x, -AdPosition.y), AdSlot.MediumRectangleSize);

            o.toast = ToastView.Build(t, safe);
            o.confirm = KitFactory.CreatePopup(t, content);   // full-screen dim + the kit popup, above everything else
            var ys = o.confirm.yes;   // RESUME is the only shimmer of this screen: the popup's YES loses the kit's sweep
            if (ys.shimmer != null) { Object.DestroyImmediate(ys.shimmer.streak.gameObject); Object.DestroyImmediate(ys.shimmer); var mk = ys.GetComponent<Mask>(); if (mk != null) Object.DestroyImmediate(mk); ys.shimmer = null; }
            o.adSlot.blockers = new[] { o.confirm.gameObject, o.toast.gameObject };   // Settings above the pause switches the whole content off
            o.fit.targets = new[] { design };
            content.gameObject.SetActive(false);
            PauseFlow.Register(o); o.Wire();   // Awake does not run in edit mode (tests, stills); at runtime Awake registers again, harmlessly
            return o;
        }

        static UIButton Big(UITheme t, PauseOverlay o, Transform parent, string name, string label, ButtonVariant variant, UiIcon icon, bool shimmer)
        {
            var b = KitFactory.Button(t, name, parent, label, variant, ButtonSize, icon, null, shimmer);   // only RESUME asks for the shimmer (the kit still honours UITheme.shimmerEnabled)
            UiFactory.Place((RectTransform)b.transform, TL, TL, new Vector2(ButtonX, -ButtonTop), ButtonSize);
            var lb = b.label; lb.fontSize = 54; lb.fontSizeMax = 54; lb.fontSizeMin = 34; lb.fontStyle = FontStyles.Bold | FontStyles.Italic | FontStyles.UpperCase;
            if (b.icon != null) { b.icon.rectTransform.sizeDelta = new Vector2(64f, 64f); b.icon.rectTransform.anchoredPosition = new Vector2(84f, 2f); b.label.rectTransform.offsetMin = new Vector2(124f, 0f); }
            return b;
        }

        static UIButton Toggle(UITheme t, PauseOverlay o, Transform parent, string name, int index, Sprite iconSprite, out Image icon, out Image slash)
        {
            var b = KitFactory.Button(t, name, parent, "", ButtonVariant.SquareRed, ToggleSize, UiIcon.None, null, false);
            b.gameObject.AddComponent<UiSound>().role = UiSoundRole.Toggle;
            UiFactory.Place((RectTransform)b.transform, TL, TL, new Vector2(ToggleLeft(index), -ToggleTop), ToggleSize);
            b.UseSet(o._art.toggleOn, o._art.toggleOnPressed, o._art.toggleOff);
            icon = UiFactory.CreateImage("Icon", b.transform, Color.white); icon.sprite = iconSprite; icon.raycastTarget = false; icon.preserveAspect = true;
            UiFactory.Place(icon.rectTransform, MID, MID, new Vector2(0f, 4f), new Vector2(54f, 54f));
            b.icon = icon;
            slash = UiFactory.CreateImage("Slash", b.transform, Color.white); slash.sprite = o._art.slash; slash.raycastTarget = false; slash.preserveAspect = true;
            UiFactory.Place(slash.rectTransform, MID, MID, new Vector2(0f, 4f), new Vector2(70f, 70f));
            slash.gameObject.SetActive(false);
            return b;
        }

        // ------------------------------------------------------------------ show / hide
        void Awake() { PauseFlow.Register(this); Wire(); }
        void OnDestroy() { PauseFlow.Unregister(this); }

        bool _wired;
        public void Wire()
        {
            if (_wired || resumeButton == null) return; _wired = true;
            resumeButton.Clicked += () => PauseFlow.Close();
            restartButton.Clicked += AskRestart;
            settingsButton.Clicked += () => PauseFlow.OnSettings?.Invoke();
            homeButton.Clicked += AskHome;
            soundButton.Clicked += () => { var s = PauseFlow.Settings; if (s != null) s.SetSoundOn(!s.SoundOn); RefreshToggles(); };
            musicButton.Clicked += () => { var s = PauseFlow.Settings; if (s != null) s.SetMusicOn(!s.MusicOn); RefreshToggles(); };
        }

        public void AskRestart() { if (!PauseFlow.IsOpen) return; confirm.transform.SetAsLastSibling(); confirm.Show("RESTART", PauseFlow.RestartQuestion, () => PauseFlow.ConfirmedRestart()); }
        public void AskHome() { if (!PauseFlow.IsOpen) return; confirm.transform.SetAsLastSibling(); confirm.Show("HOME", PauseFlow.LeaveQuestion, () => PauseFlow.ConfirmedHome()); }
        public void CloseConfirm() { if (confirm != null) confirm.no.Click(); }
        public void ShowToast(string message) { if (toast != null) toast.Show(message); }

        /// <summary>Called by <see cref="PauseFlow.Open"/>: fills the texts, lays out the buttons and switches the content (and the ad slot) on.</summary>
        public void Show()
        {
            Wire();
            Refresh();
            if (!content.activeSelf) Sfx.Play(SfxId.UiOpen, 0.7f);
            content.SetActive(true);
            fit.Apply();
        }

        /// <summary>True while the Settings panel covers the pause (content hidden, the game stays paused).</summary>
        public bool Suspended { get; private set; }

        /// <summary>SETTINGS opened above: hides the pause content (and its ad) without leaving the pause.</summary>
        public void Suspend()
        {
            Suspended = true;
            if (confirm != null) confirm.Hide();
            if (toast != null) toast.Hide();
            content.SetActive(false);
        }

        /// <summary>BACK from Settings: shows the pause again (toggles re-read because SOUND / MUSIC may have changed).</summary>
        public void Resume() { Suspended = false; Show(); }

        public void Hide()
        {
            Suspended = false;
            if (confirm != null) confirm.Hide();
            if (toast != null) toast.Hide();
            if (content.activeSelf) Sfx.Play(SfxId.UiClose, 0.7f);
            content.SetActive(false);   // also switches the ad off
        }

        /// <summary>Texts, RESTART visibility with the re-centred layout, and the two toggles.</summary>
        public void Refresh()
        {
            levelLine.text = PauseFlow.TitleLine();
            bool free = PauseFlow.IsFreeRoam;
            restartButton.gameObject.SetActive(!free);
            var order = new UIButton[] { resumeButton, restartButton, settingsButton, homeButton };
            int count = free ? 3 : 4, n = 0;
            for (int i = 0; i < order.Length; i++)
            {
                if (order[i] == restartButton && free) continue;
                ((RectTransform)order[i].transform).anchoredPosition = new Vector2(ButtonX, -ButtonY(n, count)); n++;
            }
            RefreshToggles();
        }

        public void RefreshToggles()
        {
            var s = PauseFlow.Settings;
            Apply(soundButton, soundSlash, soundIcon, s == null || s.SoundOn);
            Apply(musicButton, musicSlash, musicIcon, s == null || s.MusicOn);
        }

        void Apply(UIButton b, Image slash, Image icon, bool on)
        {
            if (on) b.UseSet(_art != null ? _art.toggleOn : null, _art != null ? _art.toggleOnPressed : null);
            else b.UseSet(_art != null ? _art.toggleOff : null, _art != null ? _art.toggleOffPressed : null);
            slash.gameObject.SetActive(!on);
            icon.color = on ? Color.white : new Color(1f, 1f, 1f, 0.7f);
        }

        /// <summary>Every button the player can press while the screen is open (visible ones only): used by the layout tests.</summary>
        public void CollectButtons(List<RectTransform> into)
        {
            foreach (var b in new[] { resumeButton, restartButton, settingsButton, homeButton, soundButton, musicButton })
                if (b != null && b.gameObject.activeInHierarchy) into.Add((RectTransform)b.transform);
        }
    }
}

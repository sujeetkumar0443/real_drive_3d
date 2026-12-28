using System.Collections.Generic;
using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// The Pause screen as an overlay of the game scene (not a screen of the UIScreenManager): one canvas above the HUD, a dark Image over the frozen game (no blur), a shade on the left, the PAUSED title,
    /// "LEVEL n | NAME" (or FREE ROAM), RESUME / RESTART / SETTINGS / HOME, the SOUND and MUSIC toggles and a square ad to the right that exist only while the screen is open. Everything under <see cref="content"/> is inactive while closed
    /// and the component has no Update, so a closed pause costs nothing. All logic of opening, closing and loading is in <see cref="PauseFlow"/>.
    /// </summary>
    public sealed class PauseOverlay : MonoBehaviour
    {
        // ---- reference layout (1920x1080 units, top-left origin = the layout pixels of layout_07 x 1.25)
        public const float ButtonX = 165f, ButtonWidth = 650f, ResumeHeight = 140f, RowHeight = 115f;
        public static readonly Vector2 ToggleSize = new Vector2(110f, 110f);
        public const float ToggleTop = 902.5f, ToggleFirstLeft = 200f, ToggleGap = 27.5f;
        public static readonly Vector2 AdPosition = new Vector2(920f, 165f);
        public const int SortingOrder = 60;
        public const float DimAlpha = 0.8f, RowSlant = 30f;
        static readonly float[] LevelTops = { 300f, 465f, 600f, 735f }, FreeTops = { 367.5f, 532.5f, 667.5f };   // FREE ROAM: three rows in the middle of the same zone

        public GameObject content;
        public Image dim;
        public TextMeshProUGUI bannerText, levelLine;
        public UIButton resumeButton, restartButton, settingsButton, homeButton, soundButton, musicButton;
        public Image soundIcon, musicIcon, soundSlash, musicSlash;
        public AdSlot adSlot;
        public PopupDialog confirm;
        public ToastView toast;
        public DesignFit fit;
        public SlantFx fx;

        static readonly Vector2 TL = new Vector2(0f, 1f);

        public bool IsOpen => content != null && content.activeSelf;
        public bool ConfirmOpen => confirm != null && confirm.gameObject.activeSelf;
        public int ShimmerCount => GetComponentsInChildren<UIShimmer>(true).Length;
        public static float ToggleLeft(int i) => ToggleFirstLeft + i * (ToggleSize.x + ToggleGap);

        /// <summary>Top of row `index` when `count` rows are shown (4 in a level, 3 in Free Roam).</summary>
        public static float ButtonY(int index, int count) => count == 4 ? LevelTops[index] : FreeTops[index];

        // ------------------------------------------------------------------ build
        /// <summary>Builds the overlay under `parent`. withCanvas = true gives the root its own Canvas (sorting order 60), CanvasScaler and GraphicRaycaster (the prefab / the game scene); false keeps it a plain child of an existing canvas (tests, stills).</summary>
        public static PauseOverlay Build(UITheme t, Transform parent, bool withCanvas)
        {
            var art = SlantArt.Need();

            var go = new GameObject("PauseOverlay", typeof(RectTransform));
            if (parent != null) go.transform.SetParent(parent, false);
            var o = go.AddComponent<PauseOverlay>();
            var root = (RectTransform)go.transform;
            if (withCanvas)
            {
                var c = go.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = SortingOrder;
                var sc = go.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
                go.AddComponent<GraphicRaycaster>();
            }
            UiFactory.Stretch(root);

            var content = UiFactory.CreateRect("Content", root); UiFactory.Stretch(content); o.content = content.gameObject;
            var fx = o.fx = content.gameObject.AddComponent<SlantFx>();
            o.dim = UiFactory.CreateImage("Dim", content, new Color(0f, 0f, 0f, DimAlpha)); UiFactory.Stretch(o.dim.rectTransform);   // one Image over the frozen game; it also swallows every tap
            var shade = SlantResult.SideShade(content, art.sideShadePause, 0.56f);
            var safe = UiFactory.CreateRect("SafeArea", content); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); o.fit = layout.gameObject.AddComponent<DesignFit>();
            var design = UiFactory.CreateRect("Design", layout); UiFactory.Place(design, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1920f, 1080f));

            o.bannerText = SlantKit.MetalTitle(art, "Title", design, "PAUSED", 108f, 0.6f); SlantKit.Put(o.bannerText.rectTransform, 150f, 50f, 500f, 118f);
            o.levelLine = SlantKit.Text(art, "LevelLine", design, "", SlantWeight.Bold, 30f, SlantKit.Gold, TextAlignmentOptions.Left, 5f); SlantKit.Put(o.levelLine.rectTransform, 156f, 174f, 496f, 36f);

            // each row slides in inside its own holder, so FREE ROAM can move a button without fighting the slide
            var holders = new RectTransform[4]; for (int i = 0; i < 4; i++) { holders[i] = UiFactory.CreateRect("Row" + i, design); UiFactory.Stretch(holders[i]); }
            o.resumeButton = Row(t, art, holders[0], "Resume", "RESUME", art.gold, art.iconPlay, SlantKit.Ink, SlantKit.Ink, 62f, 240f, 112f);
            o.restartButton = Row(t, art, holders[1], "Restart", "RESTART", art.pauseRow, art.iconRetry, SlantKit.Gold, Color.white, 46f, 372f, 92f);
            o.settingsButton = Row(t, art, holders[2], "Settings", "SETTINGS", art.pauseRow, art.iconGear, SlantKit.Gold, Color.white, 46f, 480f, 92f);
            o.homeButton = Row(t, art, holders[3], "Home", "HOME", art.pauseRow, art.iconHome, SlantKit.Gold, Color.white, 46f, 588f, 92f);
            SlantKit.MainSweep(t, o.resumeButton, art.gold, RowSlant, 160f, 4f, 0.8f, 0.6f, 0f);   // only RESUME shimmers

            var round = UiFactory.CreateRect("Toggles", design); UiFactory.Stretch(round);
            o.soundButton = Toggle(art, round, "Sound", 0, art.iconSound, out o.soundIcon, out o.soundSlash);
            var second = UiFactory.CreateRect("Toggles2", design); UiFactory.Stretch(second);
            o.musicButton = Toggle(art, second, "Music", 1, art.iconMusic, out o.musicIcon, out o.musicSlash);

            o.adSlot = AdSlot.Build(t, design, AdSlotType.MediumRectangle, AdPlacement.MrecPause);
            UiFactory.Place(o.adSlot.Rect, TL, TL, new Vector2(AdPosition.x, -AdPosition.y), AdSlot.MediumRectangleSize);
            SlantResult.FrameAd(art, o.adSlot);   // the ad itself does not slide: a real ad must not move under a finger

            fx.Slide(o.dim.rectTransform, 0f, 0f, 0f); fx.Slide(shade.rectTransform, 0f, 0f, 0f);
            fx.Slide(o.bannerText.rectTransform, 0.1f, 0f, 90f * SlantKit.U); fx.Slide(o.levelLine.rectTransform, 0.25f, -200f * SlantKit.U, 0f);
            for (int i = 0; i < 4; i++) fx.Slide(holders[i], 0.35f + 0.09f * i, -700f * SlantKit.U, 0f);
            fx.Slide(round, 0.75f, 0f, -220f * SlantKit.U); fx.Slide(second, 0.82f, 0f, -220f * SlantKit.U);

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

        static UIButton Row(UITheme t, SlantArt art, Transform parent, string name, string label, Sprite plate, Sprite icon, Color iconColor, Color textColor, float size, float y, float h)
        {
            var b = SlantResult.Button(art, name, parent, plate, 132f, y, 520f, h, RowSlant, icon, iconColor, 44f, 76f, label, size, textColor);
            b.label.alignment = TextAlignmentOptions.Left; b.label.characterSpacing = 2f / size * 100f; b.label.rectTransform.offsetMin = new Vector2(130f * SlantKit.U, 0f);
            if (plate != art.gold) SlantResult.GoldEdge(b.transform, RowSlant, SlantKit.Hex(0xffc21a, 0.75f));
            SlantKit.Sweep(t, b.transform, RowSlant, 1f + y / 600f, 0.7f);
            return b;
        }

        static UIButton Toggle(SlantArt art, Transform parent, string name, int index, Sprite iconSprite, out Image icon, out Image slash)
        {
            float x = ToggleLeft(index) / SlantKit.U, y = ToggleTop / SlantKit.U, size = ToggleSize.x / SlantKit.U;
            var glow = SlantKit.Pic(name + "Glow", parent, art.dot, SlantKit.Hex(0xffc21a, 0.35f)); SlantKit.Put(glow.rectTransform, x - 22f, y - 22f, size + 44f, size + 44f);
            var face = SlantKit.Pic(name, parent, art.roundButton); SlantKit.PutCentred(face.rectTransform, TL, x, y, size, size);
            var b = face.gameObject.AddComponent<UIButton>(); b.SetupSprites(art.roundButton);
            b.gameObject.AddComponent<UiSound>().role = UiSoundRole.Toggle;
            icon = SlantKit.Icon("Icon", b.transform, iconSprite, (size - 44f) * 0.5f, (size - 44f) * 0.5f, 44f, 44f); b.icon = icon;
            slash = SlantKit.Icon("Slash", b.transform, art.iconMuteSlash, (size - 62f) * 0.5f, (size - 62f) * 0.5f, 62f, 62f);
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
        public void Show() => Show(true);

        void Show(bool replay)
        {
            Wire();
            Refresh();
            if (!content.activeSelf) Sfx.Play(SfxId.UiOpen, 0.7f);
            bool opening = !content.activeSelf;
            content.SetActive(true);
            if (opening && replay && Application.isPlaying) fx.Show(0f);   // runs on unscaled time, so it moves while the game stands still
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
        public void Resume() { Suspended = false; Show(false); }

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
                var rt = (RectTransform)order[i].transform; rt.anchoredPosition = new Vector2(ButtonX + ButtonWidth * 0.5f, -ButtonY(n, count) - rt.sizeDelta.y * 0.5f); n++;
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
            var art = SlantArt.Load(); b.UseSet(on ? art.roundButton : art.roundButtonOff, null);
            slash.gameObject.SetActive(!on);
            icon.color = on ? Color.white : new Color(0.55f, 0.55f, 0.55f, 1f);
        }

        /// <summary>Every button the player can press while the screen is open (visible ones only): used by the layout tests.</summary>
        public void CollectButtons(List<RectTransform> into)
        {
            foreach (var b in new[] { resumeButton, restartButton, settingsButton, homeButton, soundButton, musicButton })
                if (b != null && b.gameObject.activeInHierarchy) into.Add((RectTransform)b.transform);
        }
    }
}

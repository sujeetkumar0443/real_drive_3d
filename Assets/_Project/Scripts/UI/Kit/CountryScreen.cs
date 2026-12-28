using System;
using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Flow step 3: choose the country (first launch only, see <see cref="ProfileFlow.EntryScene(ProfileService, CountryService)"/>). Right panel with a scrolling 4-column flag grid and ACCEPT, and a square ad to the left
    /// (<see cref="AdSlot"/>). Nothing is selected on a first start and the phone's region is never read. ACCEPT is always active: without a choice it saves <see cref="CountryData.DefaultCode"/>, like SKIP. Android back opens "QUIT GAME?".
    /// Opened from EDIT on the profile screen (<see cref="ProfileFlow.EditId"/>) it changes that driver's country and returns there; SKIP is then CANCEL.
    /// Foreground only: the background is the replaceable <see cref="UIScreen.backgroundSprite"/>. No layout group and no per-frame work: the grid is placed once in Build.
    /// </summary>
    public sealed class CountryScreen : UIScreen
    {
        public const int Columns = 4;
        public const float RowPitch = 250f, GridTop = 16f, GridLeft = 22f, ColumnPitch = CountryTileView.TileSize + 22f;
        public static readonly Vector2 PanelSize = new Vector2(870f, 930f), ViewportSize = new Vector2(826f, 510f);

        public RectTransform panel, viewport, content;
        public ScrollRect scroll;
        public Scrollbar scrollbar;
        public CountryTileView[] tiles;
        public UIButton acceptButton, skipButton;
        public TextMeshProUGUI titleText, subtitleText, selectedText;
        public PopupDialog quitPopup;
        public AdSlot adSlot;
        public DesignFit fit;

        /// <summary>What "YES" on the quit popup does. Tests replace it.</summary>
        public Action QuitAction = DefaultQuit;

        CountryService _country;
        ProfileService _profiles;
        ISceneLoader _loader;
        string _selected;
        bool _bound, _wired;

        public string SelectedCode => _selected;
        public bool AcceptEnabled => acceptButton != null && acceptButton.Interactable;
        public bool QuitPopupVisible => quitPopup != null && quitPopup.gameObject.activeSelf;

        static void DefaultQuit() { Application.Quit(); }

        /// <summary>Content height for `rows` grid rows (peek of the next row is simply the next row being clipped by the viewport).</summary>
        public static float ContentHeight(int rows) => GridTop + rows * RowPitch;
        public static Vector2 CellPosition(int index) => new Vector2(GridLeft + (index % Columns) * ColumnPitch + CountryTileView.CellWidth * 0.5f - (CountryTileView.CellWidth - CountryTileView.TileSize) * 0.5f, -(GridTop + (index / Columns) * RowPitch));

        public static CountryScreen Build(UITheme t, Transform parent)
        {
            var art = SlantArt.Need();
            var root = UiFactory.CreateRect("CountryScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var screen = root.gameObject.AddComponent<CountryScreen>();
            var fx = root.gameObject.AddComponent<SlantFx>();

            var back = UIBackground.Build(root, BackgroundId.SharedRoad, t.backgroundGradient); screen.BindBackground(back);
            back.gameObject.AddComponent<SlantZoom>().background = back;
            SlantDialog.Dim(root, SlantDialog.Shade);
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); screen.fit = layout.gameObject.AddComponent<DesignFit>();

            // ---- square ad (it never moves)
            screen.adSlot = AdSlot.Build(t, layout, AdSlotType.MediumRectangle, AdPlacement.MrecCountry);
            UiFactory.Place(screen.adSlot.Rect, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -185f), AdSlot.MediumRectangleSize);
            SlantResult.FrameAd(art, screen.adSlot);

            // ---- right panel (x1010 y75 w870 h930)
            var box = SlantDialog.Box(art, "Panel", layout, Vector2.zero, PanelSize); box.raycastTarget = true;
            screen.panel = box.rectTransform;
            UiFactory.Place(screen.panel, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -75f), PanelSize);
            screen.fit.targets = new[] { screen.adSlot.Rect, screen.panel };
            var inner = SlantPage.Layer("Inner", screen.panel);   // slides in; the panel itself keeps its place for the fit
            box.enabled = false; var face = SlantKit.Pic("Face", inner, art.dialogBox); face.type = Image.Type.Sliced; face.raycastTarget = true; UiFactory.Stretch(face.rectTransform);

            var top = new Vector2(0.5f, 1f);
            screen.titleText = SlantKit.MetalTitle(art, "Title", inner, "SELECT COUNTRY", 58f, 0.8f); screen.titleText.alignment = TextAlignmentOptions.Center;
            UiFactory.Place(screen.titleText.rectTransform, top, top, new Vector2(0f, -24f), new Vector2(820f, 84f));
            screen.subtitleText = SlantKit.Text(art, "Subtitle", inner, "CHOOSE YOUR COUNTRY AND START THE DRIVE", SlantWeight.Bold, 20f, SlantKit.Gold, TextAlignmentOptions.Center, 4f);
            UiFactory.Place(screen.subtitleText.rectTransform, top, top, new Vector2(0f, -116f), new Vector2(820f, 36f));

            // ---- scrolling grid: ScrollRect + RectMask2D viewport + vertical scrollbar
            var vp = UiFactory.CreateRect("Viewport", inner); screen.viewport = vp;
            UiFactory.Place(vp, top, new Vector2(0f, 1f), new Vector2(10f - PanelSize.x * 0.5f, -170f), ViewportSize);
            vp.gameObject.AddComponent<RectMask2D>();
            var hit = UiFactory.CreateImage("ScrollHit", vp, new Color(0f, 0f, 0f, 0f)); UiFactory.Stretch(hit.rectTransform);   // lets a drag that starts between tiles scroll
            int n = CountryData.Count, rows = (n + Columns - 1) / Columns;
            var ct = UiFactory.CreateRect("Content", vp); screen.content = ct;
            ct.anchorMin = new Vector2(0f, 1f); ct.anchorMax = new Vector2(1f, 1f); ct.pivot = new Vector2(0.5f, 1f); ct.anchoredPosition = Vector2.zero; ct.sizeDelta = new Vector2(0f, ContentHeight(rows));
            screen.tiles = new CountryTileView[n];
            for (int i = 0; i < n; i++)
            {
                var tv = CountryTileView.Build(art, ct, CountryData.All[i]);
                ((RectTransform)tv.transform).anchoredPosition = CellPosition(i);
                screen.tiles[i] = tv;
            }
            var sr = vp.gameObject.AddComponent<ScrollRect>();
            sr.content = ct; sr.viewport = vp; sr.horizontal = false; sr.vertical = true; sr.movementType = ScrollRect.MovementType.Clamped; sr.inertia = true; sr.decelerationRate = 0.135f; sr.scrollSensitivity = 40f;
            screen.scroll = sr;

            var sb = UiFactory.CreateImage("Scrollbar", inner, SlantKit.Hex(0x1a2130)); sb.raycastTarget = true; sb.raycastPadding = new Vector4(-12f, 0f, -12f, 0f);
            UiFactory.Place(sb.rectTransform, top, new Vector2(0.5f, 1f), new Vector2(PanelSize.x * 0.5f - 20f, -170f), new Vector2(8f, ViewportSize.y));
            var area = UiFactory.CreateRect("SlidingArea", sb.rectTransform); UiFactory.Stretch(area);
            var handle = UiFactory.CreateImage("Handle", area, SlantKit.Gold); handle.raycastTarget = true;
            handle.rectTransform.anchorMin = Vector2.zero; handle.rectTransform.anchorMax = Vector2.one; handle.rectTransform.offsetMin = handle.rectTransform.offsetMax = Vector2.zero;
            var bar = sb.gameObject.AddComponent<Scrollbar>(); bar.handleRect = handle.rectTransform; bar.targetGraphic = handle; bar.direction = Scrollbar.Direction.BottomToTop; bar.transition = Selectable.Transition.None;
            bar.SetValueWithoutNotify(1f);   // BottomToTop: 1 = scrolled to the top (the default 0 would jump the grid to the bottom)
            sr.verticalScrollbar = bar; sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent; sr.verticalScrollbarSpacing = 0f;
            screen.scrollbar = bar;

            // ---- selected text, ACCEPT and SKIP
            screen.selectedText = SlantKit.Text(art, "Selected", inner, "", SlantWeight.Bold, 24f, SlantDialog.Pale, TextAlignmentOptions.Center, 3f);
            screen.selectedText.richText = true;
            UiFactory.Place(screen.selectedText.rectTransform, top, top, new Vector2(0f, -710f), new Vector2(760f, 44f));
            screen.acceptButton = SlantDialog.Button(art, "Accept", inner, "ACCEPT", SlantDialog.Look.Gold, 34f, 624f, 420f, 80f, 42f, art.iconCheck);
            screen.skipButton = SlantDialog.Button(art, "Skip", inner, "SKIP", SlantDialog.Look.Dark, 478f, 624f, 184f, 80f, 36f);
            SlantDialog.Shine(t, art, screen.acceptButton);
            SlantResult.Enter(fx, inner, 0.15f, 240f, 0f);

            // ---- quit popup (full screen dim, above everything)
            screen.quitPopup = KitFactory.CreatePopup(t, root); screen.adSlot.blockers = new[] { screen.quitPopup.gameObject };
            SlantKit.Finish(fx, 0.3f);
            screen.Refresh();
            return screen;
        }

        public void Bind(CountryService country, ProfileService profiles, ISceneLoader loader)
        {
            _country = country; _profiles = profiles; _loader = loader; _bound = true;
            var edited = Edited; string pre = edited != null && edited.countryCode.Length > 0 ? edited.countryCode : country != null && country.HasCountry ? country.CountryCode : null;
            _selected = pre; skipButton.label.text = edited != null ? "CANCEL" : "SKIP";
            Wire(); Refresh();
            if (pre != null) ScrollTo(pre);
        }

        /// <summary>The driver being edited; null on a normal first start.</summary>
        ProfileEntry Edited => _profiles != null ? _profiles.Get(ProfileFlow.EditId) : null;

        void Wire()
        {
            if (_wired) return; _wired = true;
            foreach (var tv in tiles) { var code = tv.code; tv.button.onClick.AddListener(() => Select(code)); }
            acceptButton.Clicked += () => Accept(); skipButton.Clicked += () => Skip();
        }

        void Start()
        {
            if (!_bound)
            {
                var gs = GameServices.Instance;
                if (gs == null) { SceneManager.LoadScene(SceneNames.Bootstrap); return; }
                gs.TryGet(out ISceneLoader loader); gs.TryGet(out CountryService country); gs.TryGet(out ProfileService profiles);
                Bind(country, profiles, loader);
            }
            UiFactory.EnsureEventSystem();
            var mgr = FindAnyObjectByType<UIScreenManager>();
            if (mgr != null && mgr.Count == 0) mgr.Push(this, true);
        }

        public override void OnShown() { Refresh(); }

        public CountryTileView TileFor(string code) { int i = CountryData.IndexOf(code); return i >= 0 && tiles != null && i < tiles.Length ? tiles[i] : null; }

        /// <summary>Selects one country (only one at a time). Unknown codes are ignored.</summary>
        public bool Select(string code)
        {
            var next = TileFor(code); if (next == null) return false;
            var old = TileFor(_selected); if (old != null && old != next) old.SetSelected(false);
            _selected = next.code; Refresh();
            return true;
        }

        public void Refresh()
        {
            if (tiles == null) return;
            foreach (var tv in tiles) { bool on = tv.code == _selected; if (tv.Selected != on) tv.SetSelected(on); }
            if (selectedText != null)
            {
                string hex = ColorUtility.ToHtmlStringRGB(SlantKit.Gold);
                selectedText.text = _selected != null ? "SELECTED: <color=#" + hex + ">" + CountryData.NameOf(_selected) + "</color>" : "SELECT YOUR COUNTRY";
            }
        }

        /// <summary>Scrolls the grid so the row of this country is fully visible (nothing happens when it already is).</summary>
        public void ScrollTo(string code)
        {
            int i = CountryData.IndexOf(code); if (i < 0 || content == null) return;
            float cellTop = GridTop + (i / Columns) * RowPitch, rowTop = cellTop - 12f, rowBottom = cellTop + CountryTileView.CellHeight + 12f;   // flag + name, with a little air
            float view = ViewportSize.y, max = Mathf.Max(0f, content.sizeDelta.y - view), cur = content.anchoredPosition.y, y = cur;
            if (rowTop < cur) y = rowTop; else if (rowBottom > cur + view) y = rowBottom - view;
            content.anchoredPosition = new Vector2(0f, Mathf.Clamp(y, 0f, max));
            if (scroll != null) { scroll.velocity = Vector2.zero; if (max > 0f) scroll.verticalNormalizedPosition = 1f - content.anchoredPosition.y / max; }
        }

        /// <summary>ACCEPT: save the chosen country, or the default when none is chosen; then the next screen.</summary>
        public bool Accept() => Leave(_selected ?? CountryData.DefaultCode);

        /// <summary>SKIP: the default country, whatever is marked. While a driver is edited the button is CANCEL: back to the profile screen, nothing changes.</summary>
        public bool Skip() => Edited != null ? LoadingFlow.Go(_loader, SceneNames.Profile) : Leave(CountryData.DefaultCode);

        /// <summary>Saves the country (also on the current driver if that has none), then the next screen through Loading: the profile screen on a first launch. An edited driver always gets it, and so do drivers created later.</summary>
        bool Leave(string code)
        {
            if (_country == null || !_country.Set(code)) return false;
            if (Edited != null) { _profiles.SetCountry(ProfileFlow.EditId, code); return Ads.Through(AdPlacement.CountryDone, () => LoadingFlow.Go(_loader, SceneNames.Profile), false); }
            if (_profiles != null && _profiles.HasCurrent && _profiles.Current.countryCode.Length == 0) _profiles.SetCountry(_profiles.CurrentId, code);
            return Ads.Through(AdPlacement.CountryDone, () => LoadingFlow.Go(_loader, ProfileFlow.EntryScene(_profiles, null)));
        }

        /// <summary>Android back: opens QUIT GAME? (YES / NO); while it is open, back means NO. While a driver is edited it is CANCEL. Always consumed.</summary>
        public override bool OnBack()
        {
            if (Edited != null) { Skip(); return true; }
            if (quitPopup == null) return true;
            if (QuitPopupVisible) { quitPopup.gameObject.SetActive(false); return true; }
            quitPopup.Show("QUIT GAME?", "DO YOU WANT TO QUIT THE GAME?", () => QuitAction?.Invoke());
            return true;
        }
    }
}

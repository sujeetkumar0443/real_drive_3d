using RealDrive.Core;
using RealDrive.Levels;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Flow step 9: SELECT LEVEL. A road with 10 level badges per page (levels 1-10 / 11-20), arrows to change page, an info panel with the selected level and PLAY, the stars and coins pills and one bottom banner ad.
    /// Everything lives in one 1920x1080 "Content" block that <see cref="DesignFit"/> shrinks on wider phones. Shimmer: only PLAY. One canvas, no layout groups; the road mesh is rebuilt only on a page change.
    /// </summary>
    public sealed class LevelSelectionScreen : UIScreen
    {
        public static readonly Vector2 ArrowSize = new Vector2(168f, 76f), ArrowLeftPos = new Vector2(6f, 382f), ArrowRightPos = new Vector2(1746f, 382f);   // back / next plates, 512x232 scaled by height
        public static readonly Vector2 BackPos = new Vector2(17f, 35f);
        public static readonly Vector2 PanelPosition = new Vector2(330f, 640f), PanelSize = new Vector2(1260f, 195f), PlaySize = new Vector2(359f, 124f);
        /// <summary>panel_info has 150 px corners; this scales them down to 58 reference pixels (the gold line then sits about 22 px inside the edge).</summary>
        public const float PanelPixelsPerUnit = 2.6f;
        public static readonly Vector2 BannerPosition = new Vector2(475f, 926f);   // room for 960x150 (360 dp); the panel ends at y835 -> 91 px gap (AdSlot.MinButtonGap = 90)
        public const float PageSeconds = 0.22f, SlidePixels = 70f;

        public RectTransform content, pageRoot;
        public CanvasGroup pageGroup;
        public LevelRoadGraphic road;
        public LevelBadgeView[] badges = new LevelBadgeView[LevelSelectionFlow.PerPage];
        public UIButton backButton, prevButton, nextButton, playButton;
        public TextMeshProUGUI titleText, starsText, coinsText, levelText, detailText;
        public Image[] bestStars = new Image[3];
        public Image panel;
        public AdSlot bottomBanner;
        public ToastView toast;
        public DesignFit fit;

        LevelProgressService _progress; ISceneLoader _loader; ProfileService _profiles; ISaveService _save;
        bool _bound, _wired; float _anim = PageSeconds; int _slideDir;

        public int Page { get; private set; }
        public int SelectedLevel { get; private set; }
        public int ShimmerCount => GetComponentsInChildren<UIShimmer>(true).Length;
        public bool PrevVisible => prevButton.gameObject.activeSelf;
        public bool NextVisible => nextButton.gameObject.activeSelf;
        public LevelBadgeView BadgeFor(int level) { int i = level - 1 - Page * LevelSelectionFlow.PerPage; return i >= 0 && i < badges.Length ? badges[i] : null; }

        static readonly Vector2 TL = new Vector2(0f, 1f), TR = new Vector2(1f, 1f), TC = new Vector2(0.5f, 1f), BC = new Vector2(0.5f, 0f), MID = new Vector2(0.5f, 0.5f), LM = new Vector2(0f, 0.5f);
        static readonly Color Brown = new Color(0.2f, 0.08f, 0f), Gold = new Color(1f, 0.82f, 0.2f);

        public static LevelSelectionScreen Build(UITheme t, Transform parent)
        {
            var art = LevelArt.Load(); var menu = MenuArt.Load();
            if (art == null || art.badgeBlue == null || art.panelInfo == null || menu == null) throw new System.InvalidOperationException("LevelArt / MenuArt missing: run Real Drive > UI > Build Level Selection Screen first.");
            var root = UiFactory.CreateRect("LevelSelectionScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<LevelSelectionScreen>();

            var bg = UIBackground.Build(root, BackgroundId.LevelSelect, t.backgroundGradient); bg.overlayAlpha = 0.30f;   // lighter overlay: the city stays visible
            s.BindBackground(bg);
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();
            s.content = UiFactory.CreateRect("Content", layout); UiFactory.Place(s.content, TC, TC, Vector2.zero, new Vector2(1920f, 1080f));

            BuildTopBar(t, art, menu, s);
            BuildPage(t, art, s);
            BuildArrows(art, s);
            BuildInfoPanel(t, art, s);

            s.bottomBanner = AdSlot.Build(t, s.content, AdSlotType.BottomBanner, AdPlacement.BannerLevel);
            UiFactory.Place(s.bottomBanner.Rect, TL, TL, new Vector2(BannerPosition.x, -BannerPosition.y), AdSlot.BottomBannerSize);
            s.toast = ToastView.Build(t, safe); ((RectTransform)s.toast.transform).anchoredPosition = new Vector2(0f, ModeSelectionScreen.ToastBottom);
            s.fit.targets = new[] { s.content };
            return s;
        }

        static void BuildTopBar(UITheme t, LevelArt art, MenuArt menu, LevelSelectionScreen s)
        {
            s.backButton = KitFactory.ArtButton("Back", s.content, art.btnBack, ArrowSize);
            UiFactory.Place((RectTransform)s.backButton.transform, TL, TL, new Vector2(BackPos.x, -BackPos.y), ArrowSize);

            var glow = UiFactory.CreateImage("TitleGlow", s.content, new Color(0.4f, 0.8f, 1f, 0.22f)); glow.sprite = t.glow; glow.raycastTarget = false;
            UiFactory.Place(glow.rectTransform, TL, TL, new Vector2(150f, 30f), new Vector2(640f, 190f));
            s.titleText = KitFactory.Text(t, "Title", s.content, "SELECT LEVEL", 84, TextAlignmentOptions.Left, true, new Color(0.78f, 0.93f, 1f));
            s.titleText.outlineColor = new Color(0.05f, 0.25f, 0.55f); s.titleText.outlineWidth = 0.18f;
            s.titleText.fontStyle = FontStyles.Italic | FontStyles.UpperCase | FontStyles.Bold;
            s.titleText.enableVertexGradient = true; s.titleText.colorGradient = new VertexGradient(new Color(0.95f, 1f, 1f), new Color(0.95f, 1f, 1f), new Color(0.35f, 0.7f, 1f), new Color(0.35f, 0.7f, 1f));
            s.titleText.enableAutoSizing = true; s.titleText.fontSizeMax = 84; s.titleText.fontSizeMin = 50;
            UiFactory.Place(s.titleText.rectTransform, TL, TL, new Vector2(185f, -22f), new Vector2(820f, 100f));

            // stars pill (left of the coins pill) and coins pill: same art, same layout as the Main Menu / Mode Selection pill
            s.starsText = Pill(t, menu, s.content, "StarsPill", new Vector2(-415f, -38f), IconLibrary.Get(IconId.Star), "0/60");
            s.coinsText = Pill(t, menu, s.content, "CoinsPill", new Vector2(-105f, -38f), IconLibrary.Get(IconId.Coin), "0");
        }

        static TextMeshProUGUI Pill(UITheme t, MenuArt menu, Transform parent, string name, Vector2 offset, Sprite icon, string text)
        {
            var pill = UiFactory.CreateImage(name, parent, Color.white); pill.sprite = menu.coinsPill; pill.type = Image.Type.Sliced; pill.raycastTarget = false;
            UiFactory.Place(pill.rectTransform, TR, TR, offset, new Vector2(280f, 65f));
            var ic = UiFactory.CreateImage("Icon", pill.transform, Color.white); ic.sprite = icon; ic.enabled = icon != null; ic.raycastTarget = false; ic.preserveAspect = true;
            UiFactory.Place(ic.rectTransform, LM, LM, new Vector2(10f, 0f), new Vector2(58f, 58f));
            var tx = KitFactory.Text(t, "Amount", pill.transform, text, 42, TextAlignmentOptions.Center, true, Gold);
            tx.outlineColor = Brown; tx.outlineWidth = 0.25f; tx.enableAutoSizing = true; tx.fontSizeMax = 42; tx.fontSizeMin = 26;
            UiFactory.Place(tx.rectTransform, MID, MID, new Vector2(26f, 1f), new Vector2(180f, 54f));
            return tx;
        }

        static void BuildPage(UITheme t, LevelArt art, LevelSelectionScreen s)
        {
            s.pageRoot = UiFactory.CreateRect("Page", s.content); UiFactory.Stretch(s.pageRoot);
            s.pageGroup = s.pageRoot.gameObject.AddComponent<CanvasGroup>(); s.pageGroup.blocksRaycasts = true;
            var roadRect = UiFactory.CreateRect("Road", s.pageRoot);
            roadRect.anchorMin = roadRect.anchorMax = TL; roadRect.pivot = TL; roadRect.anchoredPosition = Vector2.zero; roadRect.sizeDelta = new Vector2(1920f, 1080f);
            s.road = roadRect.gameObject.AddComponent<LevelRoadGraphic>(); s.road.raycastTarget = false;
            for (int i = 0; i < s.badges.Length; i++) s.badges[i] = BuildBadge(t, art, s.pageRoot, i);
        }

        static LevelBadgeView BuildBadge(UITheme t, LevelArt art, Transform parent, int index)
        {
            var face = UiFactory.CreateImage("Badge" + (index + 1), parent, Color.white); face.sprite = art.badgeBlue; face.raycastTarget = true; face.preserveAspect = true;
            var pos = LevelSelectionFlow.BadgeCenter(index);
            UiFactory.Place(face.rectTransform, TL, MID, new Vector2(pos.x, -pos.y), LevelBadgeView.NormalSize);
            var v = face.gameObject.AddComponent<LevelBadgeView>(); v.face = face;
            v.button = face.gameObject.AddComponent<UIButton>(); v.button.SetupSprites(art.badgeBlue);

            v.glow = UiFactory.CreateImage("Glow", face.transform, new Color(1f, 0.8f, 0.2f, 0.55f)); v.glow.sprite = t.glow; v.glow.raycastTarget = false;
            Fill(v.glow.rectTransform, 55f); v.glow.transform.SetAsFirstSibling();
            v.selectRing = UiFactory.CreateImage("Selected", face.transform, Color.white); v.selectRing.sprite = art.selectRing; v.selectRing.raycastTarget = false;
            Fill(v.selectRing.rectTransform, 12f);
            v.number = KitFactory.Text(t, "Number", face.transform, "1", 60, TextAlignmentOptions.Center, true);
            v.number.fontStyle = FontStyles.Bold | FontStyles.Italic; v.number.outlineWidth = 0.28f; v.number.enableAutoSizing = false; v.number.raycastTarget = false;
            Fill(v.number.rectTransform, 0f);
            v.lockIcon = UiFactory.CreateImage("Lock", face.transform, Color.white); v.lockIcon.sprite = t.Icon(UiIcon.Lock); v.lockIcon.raycastTarget = false; v.lockIcon.preserveAspect = true;
            UiFactory.Place(v.lockIcon.rectTransform, MID, MID, new Vector2(0f, 2f), new Vector2(66f, 66f));

            var starsRoot = UiFactory.CreateRect("Stars", face.transform);
            UiFactory.Place(starsRoot, BC, TC, new Vector2(0f, 2f), new Vector2(132f, 40f));
            for (int i = 0; i < 3; i++)
            {
                var st = UiFactory.CreateImage("Star" + i, starsRoot, Color.white); st.sprite = art.starEmpty; st.raycastTarget = false; st.preserveAspect = true;
                UiFactory.Place(st.rectTransform, MID, MID, new Vector2((i - 1) * 42f, i == 1 ? -2f : 3f), new Vector2(40f, 40f));
                v.stars[i] = st;
            }

            v.taxi = UiFactory.CreateImage("Taxi", face.transform, Color.white); v.taxi.sprite = IconLibrary.Get(IconId.CarGarage); v.taxi.enabled = v.taxi.sprite != null; v.taxi.raycastTarget = false; v.taxi.preserveAspect = true;
            UiFactory.Place(v.taxi.rectTransform, TC, BC, new Vector2(0f, -22f), new Vector2(140f, 110f));
            v.bob = v.taxi.gameObject.AddComponent<UiBob>();
            return v;
        }

        static void Fill(RectTransform rt, float margin) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = new Vector2(-margin, -margin); rt.offsetMax = new Vector2(margin, margin); }

        static void BuildArrows(LevelArt art, LevelSelectionScreen s)
        {
            s.prevButton = KitFactory.ArtButton("Prev", s.content, art.btnBack, ArrowSize);
            UiFactory.Place((RectTransform)s.prevButton.transform, TL, TL, new Vector2(ArrowLeftPos.x, -ArrowLeftPos.y), ArrowSize);
            s.nextButton = KitFactory.ArtButton("Next", s.content, art.btnNext, ArrowSize);
            UiFactory.Place((RectTransform)s.nextButton.transform, TL, TL, new Vector2(ArrowRightPos.x, -ArrowRightPos.y), ArrowSize);
        }

        static void BuildInfoPanel(UITheme t, LevelArt art, LevelSelectionScreen s)
        {
            s.panel = UiFactory.CreateImage("InfoPanel", s.content, Color.white);
            s.panel.sprite = art.panelInfo; s.panel.type = Image.Type.Sliced; s.panel.fillCenter = true; s.panel.raycastTarget = true;
            s.panel.pixelsPerUnitMultiplier = PanelPixelsPerUnit;
            UiFactory.Place(s.panel.rectTransform, TL, TL, new Vector2(PanelPosition.x, -PanelPosition.y), PanelSize);

            s.levelText = KitFactory.Text(t, "Level", s.panel.transform, "LEVEL 1", 62, TextAlignmentOptions.Left, true);
            s.levelText.fontStyle = FontStyles.Bold | FontStyles.Italic; s.levelText.outlineWidth = 0.22f; s.levelText.enableAutoSizing = true; s.levelText.fontSizeMax = 62; s.levelText.fontSizeMin = 46;
            UiFactory.Place(s.levelText.rectTransform, TL, TL, new Vector2(62f, -26f), new Vector2(700f, 64f));
            s.detailText = KitFactory.Text(t, "Detail", s.panel.transform, "", 30, TextAlignmentOptions.Left, false, new Color(0.84f, 0.92f, 1f));
            s.detailText.enableAutoSizing = true; s.detailText.fontSizeMax = 30; s.detailText.fontSizeMin = 22; s.detailText.textWrappingMode = TextWrappingModes.NoWrap;
            UiFactory.Place(s.detailText.rectTransform, TL, TL, new Vector2(62f, -94f), new Vector2(740f, 38f));
            var best = KitFactory.Text(t, "BestLabel", s.panel.transform, "BEST:", 30, TextAlignmentOptions.Left, false, new Color(0.7f, 0.82f, 0.95f));
            UiFactory.Place(best.rectTransform, TL, TL, new Vector2(62f, -136f), new Vector2(110f, 38f));
            for (int i = 0; i < 3; i++)
            {
                var st = UiFactory.CreateImage("Best" + i, s.panel.transform, Color.white); st.sprite = art.starEmpty; st.raycastTarget = false; st.preserveAspect = true;
                UiFactory.Place(st.rectTransform, TL, MID, new Vector2(202f + i * 44f, -155f), new Vector2(38f, 38f));
                s.bestStars[i] = st;
            }

            // the kit button gives the label, the shimmer and the click; its sprites are swapped for the PLAY plate
            s.playButton = KitFactory.Button(t, "Play", s.panel.transform, "PLAY", ButtonVariant.Green, PlaySize, UiIcon.None, null, true);
            s.playButton.UseSet(art.btnPlay, art.btnPlay, art.btnPlayDisabled);
            s.playButton.GetComponent<Image>().type = Image.Type.Simple;
            s.playButton.label.fontSize = s.playButton.label.fontSizeMax = 60; s.playButton.label.fontSizeMin = 40;
            UiFactory.Place((RectTransform)s.playButton.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-50f, 0f), PlaySize);
        }

        // ------------------------------------------------------------------ binding
        public void Bind(ProfileService profiles, ISaveService save, ISceneLoader loader)
        {
            _profiles = profiles; _save = save;
            var p = profiles != null ? profiles.Current : null;
            var store = save != null && p != null ? new ProgressStore(save, ProfileService.ProgressKey(p.id)) : new ProgressStore(null);
            Bind(new LevelProgressService(store), store.Coins, loader);
        }

        /// <summary>Shows the profile: starts on the page of the current level with the current level selected.</summary>
        public void Bind(LevelProgressService progress, int coins, ISceneLoader loader)
        {
            _progress = progress; _loader = loader; _bound = true;
            Wire();
            coinsText.text = coins.ToString("N0");
            Refresh();
        }

        void Wire()
        {
            if (_wired) return; _wired = true;
            backButton.Clicked += () => GoBack();
            prevButton.Clicked += () => ChangePage(-1);
            nextButton.Clicked += () => ChangePage(1);
            playButton.Clicked += () => Play();
            foreach (var b in badges) { var badge = b; badge.button.Clicked += () => Tap(badge); }
        }

        void Start()
        {
            if (!_bound)
            {
                var gs = GameServices.Instance;
                if (gs == null) { SceneManager.LoadScene(SceneNames.Bootstrap); return; }   // opened directly in the editor: go through Bootstrap so services exist
                gs.TryGet(out ISaveService save); gs.TryGet(out ISceneLoader loader); gs.TryGet(out ProfileService profiles);
                Bind(profiles, save, loader);
            }
            UiFactory.EnsureEventSystem();
            var mgr = FindAnyObjectByType<UIScreenManager>();
            if (mgr != null && mgr.Count == 0) mgr.Push(this, true);
            enabled = _anim < PageSeconds;
        }

        /// <summary>Re-reads progress: start on the current level's page with the current level selected.</summary>
        public void Refresh()
        {
            int current = _progress.HighestUnlocked;
            starsText.text = _progress.TotalStars + "/" + LevelProgressService.MaxStars;
            Page = LevelSelectionFlow.PageOf(current); SelectedLevel = current;
            ApplyPage(); ApplyInfo();
        }

        // ------------------------------------------------------------------ pages
        /// <summary>Jumps to a page without animation (tests, stills).</summary>
        public void ShowPage(int page) { Page = Mathf.Clamp(page, 0, LevelSelectionFlow.PageCount - 1); ApplyPage(); }

        /// <summary>Arrow tap: changes the page now and plays a short slide + fade (PageSeconds) on the road and badges.</summary>
        public bool ChangePage(int delta)
        {
            int target = Page + delta;
            if (target < 0 || target >= LevelSelectionFlow.PageCount) return false;
            ShowPage(target);
            _slideDir = delta; _anim = 0f; enabled = true; ApplySlide(0f);
            return true;
        }

        void ApplyPage()
        {
            for (int i = 0; i < badges.Length; i++)
            {
                int level = LevelSelectionFlow.LevelAt(Page, i);
                badges[i].Set(level, _progress.StateOf(level), _progress.StarsFor(level), level == SelectedLevel, LevelArt.Load());
            }
            int local = _progress.HighestUnlocked - 1 - Page * LevelSelectionFlow.PerPage;   // index of the current badge on this page (may be off the page)
            road.SetCompletedUpTo(Mathf.Clamp(local, 0, LevelSelectionFlow.PerPage - 1));
            prevButton.gameObject.SetActive(Page > 0);
            nextButton.gameObject.SetActive(Page < LevelSelectionFlow.PageCount - 1);
        }

        void Update()
        {
            if (_anim >= PageSeconds) { enabled = false; return; }
            _anim += Time.unscaledDeltaTime;
            ApplySlide(Mathf.Clamp01(_anim / PageSeconds));
            if (_anim >= PageSeconds) enabled = false;
        }

        void ApplySlide(float k)
        {
            float e = 1f - (1f - k) * (1f - k);   // ease out
            pageGroup.alpha = e;
            var p = pageRoot.anchoredPosition; p.x = _slideDir * SlidePixels * (1f - e); pageRoot.anchoredPosition = p;
        }

        // ------------------------------------------------------------------ selection
        void Tap(LevelBadgeView b)
        {
            if (b.State == LevelState.Locked) { toast.Show(LevelSelectionFlow.LockedMessage); return; }
            Select(b.Level);
        }

        /// <summary>Selects a completed or current level (cyan ring, info panel). A locked level is rejected: toast, selection unchanged.</summary>
        public bool Select(int level)
        {
            if (!LevelInfoCatalog.IsValid(level)) return false;
            if (_progress.StateOf(level) == LevelState.Locked) { toast.Show(LevelSelectionFlow.LockedMessage); return false; }
            SelectedLevel = level;
            foreach (var b in badges) b.SetSelected(b.Level == level);
            ApplyInfo();
            return true;
        }

        void ApplyInfo()
        {
            var info = LevelInfoCatalog.Get(SelectedLevel);
            levelText.text = "LEVEL " + info.number;
            detailText.text = info.name + "  |  " + info.passengerCount + (info.passengerCount == 1 ? " PASSENGER" : " PASSENGERS") + "  |  TIME LIMIT " + info.TimeText;
            LevelBadgeView.SetStars(bestStars, _progress.StarsFor(SelectedLevel));
            playButton.Interactable = _progress.StateOf(SelectedLevel) != LevelState.Locked;
        }

        /// <summary>PLAY: remembers the level in <see cref="LevelSession"/> and loads the game through Loading.</summary>
        public bool Play()
        {
            if (_progress.StateOf(SelectedLevel) == LevelState.Locked) return false;
            if (!LevelSelectionFlow.HasMission(SelectedLevel)) { if (toast != null) toast.Show(LevelSelectionFlow.ComingSoon); return false; }   // levels 13-20: no mission yet
            return LevelSelectionFlow.OnPlay(SelectedLevel, _loader);
        }

        public bool GoBack() => LevelSelectionFlow.OnBack(_loader);

        public override void OnShown() { SetShimmer(false); if (_bound) Refresh(); }
        public override void OnHidden() { SetShimmer(true); if (toast != null) toast.Hide(); }
        void SetShimmer(bool suppressed) { var sh = playButton != null ? playButton.shimmer : null; if (sh != null) sh.Suppressed = suppressed; }

        /// <summary>Android back = BACK to Mode Selection. Always consumed.</summary>
        public override bool OnBack() { GoBack(); return true; }
    }
}

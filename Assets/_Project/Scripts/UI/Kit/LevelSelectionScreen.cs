using RealDrive.Core;
using RealDrive.Levels;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Flow step 9: SELECT LEVEL in the slanted night-taxi style (PROMPT_73, Documentation/NewUI/ref_03). A road with 10 hexagon badges per page (levels 1-10 / 11-20), arrows to change page, an info panel with the selected level and PLAY, the stars and coins chips and one bottom banner ad.
    /// Everything lives in one 1920x1080 "Content" block that <see cref="DesignFit"/> shrinks on wider phones. One canvas, no layout groups.
    /// Road and panel sit a little higher than in the picture: the panel must end 90 units above the banner (<see cref="AdSlot.MinButtonGap"/>).
    /// </summary>
    public sealed class LevelSelectionScreen : UIScreen
    {
        /// <summary>Info panel in layout pixels (1536x864).</summary>
        public static readonly Rect Panel = new Rect(268f, 512.5f, 1000f, 156f);
        public static readonly Vector2 ArrowSize = new Vector2(70f, 96f);
        public static readonly Vector2 BannerPosition = new Vector2(475f, 926f);   // room for 960x150 (360 dp); the panel ends at y836 -> 90 px gap (AdSlot.MinButtonGap = 90)
        public const float PageSeconds = 0.22f, SlidePixels = 70f, PanelSlant = 34f;

        public RectTransform content, pageRoot;
        public CanvasGroup pageGroup;
        public LevelRoadGraphic road;
        public LevelBadgeView[] badges = new LevelBadgeView[LevelSelectionFlow.PerPage];
        public UIButton backButton, prevButton, nextButton, playButton;
        public TextMeshProUGUI titleText, starsText, coinsText, levelText, nameText, passengersText, timeText;
        public Image[] bestStars = new Image[3];
        public Image panel;
        public AdSlot bottomBanner;
        public ToastView toast;
        public DesignFit fit;
        public SlantFx fx;

        LevelProgressService _progress; ISceneLoader _loader; ProfileService _profiles; ISaveService _save;
        bool _bound, _wired; float _anim = PageSeconds; int _slideDir;

        public int Page { get; private set; }
        public int SelectedLevel { get; private set; }
        public int ShimmerCount => GetComponentsInChildren<UIShimmer>(true).Length;
        public bool PrevVisible => prevButton.gameObject.activeSelf;
        public bool NextVisible => nextButton.gameObject.activeSelf;
        public LevelBadgeView BadgeFor(int level) { int i = level - 1 - Page * LevelSelectionFlow.PerPage; return i >= 0 && i < badges.Length ? badges[i] : null; }

        static readonly Vector2 TL = new Vector2(0f, 1f), TR = Vector2.one, TC = new Vector2(0.5f, 1f), BC = new Vector2(0.5f, 0f), MID = new Vector2(0.5f, 0.5f);

        public static LevelSelectionScreen Build(UITheme t, Transform parent)
        {
            var art = SlantArt.Need();
            var root = UiFactory.CreateRect("LevelSelectionScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<LevelSelectionScreen>(); s.fx = root.gameObject.AddComponent<SlantFx>();

            var bg = SlantKit.Background(t, root, BackgroundId.LevelSelect, null, true); s.BindBackground(bg);
            var zoom = bg.GetComponent<SlantZoom>(); zoom.rest = 1.02f; zoom.amount = 0.03f; zoom.period = 10f; zoom.intro = 0f;
            SlantKit.Shade(root, art.levelShade); SlantKit.Particles(art, root, 0.7f);
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();
            s.content = UiFactory.CreateRect("Content", layout); UiFactory.Place(s.content, TC, TC, Vector2.zero, new Vector2(1920f, 1080f));

            s.backButton = SlantKit.BackChip(t, art, s.content, 52f, 30f, 92f, 66f); s.fx.Slide((RectTransform)s.backButton.transform, 0.1f, -125f, 0f);
            s.titleText = SlantKit.MetalTitle(art, "Title", s.content, "SELECT LEVEL", 70f, 1.2f); SlantKit.Put(s.titleText.rectTransform, 172f, 24f, 560f, 78f); s.fx.Slide(s.titleText.rectTransform, 0.15f, -375f, 0f);
            var stars = SlantKit.ValueChip(t, art, s.content, "StarsChip", 308f, 30f, 210f, 66f, art.iconStar, 38f, 2.2f, out s.starsText); s.fx.Slide(stars.rectTransform, 0.2f, 0f, 75f);
            var coins = SlantKit.ValueChip(t, art, s.content, "CoinsChip", 52f, 30f, 240f, 66f, art.iconCoin, 36f, 2.4f, out s.coinsText); s.fx.Slide(coins.rectTransform, 0.25f, 0f, 75f);

            BuildPage(t, art, s);
            s.prevButton = Arrow(art, s, "Prev", TL, 500f, art.iconBack, -125f);
            s.nextButton = Arrow(art, s, "Next", TR, 470f, art.iconNext, 125f);
            BuildInfoPanel(t, art, s);

            s.bottomBanner = AdSlot.Build(t, s.content, AdSlotType.BottomBanner, AdPlacement.BannerLevel);
            UiFactory.Place(s.bottomBanner.Rect, TL, TL, new Vector2(BannerPosition.x, -BannerPosition.y), AdSlot.BottomBannerSize);
            s.toast = ToastView.Build(t, safe); ((RectTransform)s.toast.transform).anchoredPosition = new Vector2(0f, ModeSelectionScreen.ToastBottom);
            s.fit.targets = new[] { s.content };
            SlantKit.Finish(s.fx, 0.4f);
            return s;
        }

        static UIButton Arrow(SlantArt art, LevelSelectionScreen s, string name, Vector2 corner, float y, Sprite icon, float from)
        {
            var b = SlantKit.GlassButton(art, name, s.content, corner, 34f, y, ArrowSize.x, ArrowSize.y); SlantKit.Icon("Arrow", b.transform, icon, 17f, 32f, 36f, 32f); s.fx.Slide((RectTransform)b.transform, 1.4f, from, 0f); return b;
        }

        static void BuildPage(UITheme t, SlantArt art, LevelSelectionScreen s)
        {
            s.pageRoot = UiFactory.CreateRect("Page", s.content); UiFactory.Stretch(s.pageRoot);
            s.pageGroup = s.pageRoot.gameObject.AddComponent<CanvasGroup>(); s.pageGroup.blocksRaycasts = true;
            var roadRect = UiFactory.CreateRect("Road", s.pageRoot); UiFactory.Place(roadRect, TL, TL, Vector2.zero, new Vector2(1920f, 1080f));
            s.road = roadRect.gameObject.AddComponent<LevelRoadGraphic>(); s.road.raycastTarget = false;
            for (int i = 0; i < s.badges.Length; i++) { s.badges[i] = BuildBadge(art, s.pageRoot, i); s.fx.Pop(s.badges[i].Rect, 0.55f + 0.09f * i); }
        }

        static LevelBadgeView BuildBadge(SlantArt art, Transform parent, int index)
        {
            var face = SlantKit.Pic("Badge" + (index + 1), parent, art.hexDone); face.raycastTarget = true; face.preserveAspect = true;
            var pos = LevelSelectionFlow.BadgeCenter(index); UiFactory.Place(face.rectTransform, TL, MID, new Vector2(pos.x, -pos.y), LevelBadgeView.NormalSize);
            var v = face.gameObject.AddComponent<LevelBadgeView>(); v.face = face; v.button = face.gameObject.AddComponent<UIButton>(); v.button.SetupSprites(art.hexDone);

            v.shadow = SlantKit.Pic("Shadow", face.transform, art.shadow); Anchor(v.shadow.rectTransform, 0.045f, -0.215f, 0.955f, 0.025f);
            v.rings = new Image[2];
            for (int i = 0; i < 2; i++)
            {
                var ring = SlantKit.Pic("Ring" + i, face.transform, art.hexRing); Anchor(ring.rectTransform, -0.013f, -0.015f, 1.013f, 1.015f); v.rings[i] = ring;
                var p = ring.gameObject.AddComponent<SlantPulse>(); p.kind = SlantPulse.Kind.Ring; p.target = ring; p.high = 1f; p.period = 1.25f; p.phase = i * 0.5f; ring.color = new Color(1f, 1f, 1f, 0f);
            }
            v.selectRing = SlantKit.Pic("Selected", face.transform, art.hexSelect); Anchor(v.selectRing.rectTransform, -0.0995f, -0.1035f, 1.0995f, 1.1035f);
            v.number = SlantKit.Text(art, "Number", face.transform, "1", SlantWeight.Black, 44f, Color.white, TextAlignmentOptions.Center); v.number.enableAutoSizing = false; Anchor(v.number.rectTransform, -0.03f, 0f, 0.97f, 1f);
            v.lockIcon = SlantKit.Pic("Lock", face.transform, art.iconLockGrey); v.lockIcon.preserveAspect = true; UiFactory.Place(v.lockIcon.rectTransform, MID, MID, Vector2.zero, new Vector2(30f, 38.75f));

            v.starsRoot = UiFactory.CreateRect("Stars", face.transform); UiFactory.Place(v.starsRoot, MID, MID, Vector2.zero, Vector2.zero);
            for (int i = 0; i < 3; i++) { v.stars[i] = SlantKit.Pic("Star" + i, v.starsRoot, art.starEmpty); v.stars[i].preserveAspect = true; }

            v.taxi = SlantKit.Pic("Taxi", face.transform, art.cabSign); UiFactory.Place(v.taxi.rectTransform, TC, BC, new Vector2(0f, -5f), new Vector2(130f, 80f));
            var word = SlantKit.Text(art, "Word", v.taxi.transform, "TAXI", SlantWeight.Black, 34f, SlantKit.Ink, TextAlignmentOptions.Center); SlantKit.Put(word.rectTransform, 2f, 2f, 98f, 46f);
            v.bob = v.taxi.gameObject.AddComponent<UiBob>(); v.bob.amplitude = 8.75f; v.bob.speed = 4f;
            v.Layout(false);
            return v;
        }

        static void Anchor(RectTransform rt, float x0, float y0, float x1, float y1) { rt.anchorMin = new Vector2(x0, y0); rt.anchorMax = new Vector2(x1, y1); rt.offsetMin = rt.offsetMax = Vector2.zero; }

        static void BuildInfoPanel(UITheme t, SlantArt art, LevelSelectionScreen s)
        {
            s.panel = SlantKit.Glass(art, "InfoPanel", s.content, PanelSlant, true); s.panel.raycastTarget = true; SlantKit.Put(s.panel.rectTransform, Panel.x, Panel.y, Panel.width, Panel.height); var p = s.panel.transform;
            SlantKit.Sweep(t, p, PanelSlant, 2.6f, 0.8f); s.fx.Slide(s.panel.rectTransform, 0.9f, 0f, -330f * SlantKit.U);

            TextMeshProUGUI Tx(string name, string text, SlantWeight w, float size, Color c, float spacing, float x, float y, float width, float height) { var tx = SlantKit.Text(art, name, p, text, w, size, c, TextAlignmentOptions.Left, spacing); SlantKit.Put(tx.rectTransform, x, y, width, height); return tx; }
            s.levelText = Tx("Level", "LEVEL 1", SlantWeight.Bold, 28f, SlantKit.Gold, 4f, 64f, 9f, 300f, 34f);
            s.nameText = Tx("Name", "", SlantWeight.Black, 52f, Color.white, 0f, 58f, 41f, 560f, 58f);
            var white = SlantKit.Hex(0xdfe5ef);
            Tx("PassengersLabel", "PASSENGERS", SlantWeight.Bold, 20f, SlantKit.Gold, 3f, 48f, 109f, 130f, 34f); s.passengersText = Tx("Passengers", "1", SlantWeight.Bold, 28f, white, 1f, 184f, 107f, 60f, 34f);
            Tx("TimeLabel", "TIME", SlantWeight.Bold, 20f, SlantKit.Gold, 3f, 282f, 109f, 56f, 34f); s.timeText = Tx("Time", "0:00", SlantWeight.Bold, 28f, white, 1f, 344f, 107f, 80f, 34f);
            Tx("BestLabel", "BEST", SlantWeight.Bold, 20f, SlantKit.Gold, 3f, 446f, 109f, 56f, 34f);
            for (int i = 0; i < 3; i++) s.bestStars[i] = SlantKit.Icon("Best" + i, p, art.starEmpty, 507f + i * 32f, 109f, 30f, 30f);

            s.playButton = SlantKit.GoldButton(art, "Play", p, "PLAY", TR, 52f, 28f, 310f, 100f, 62f, 30f);
            SlantKit.MainSweep(t, s.playButton, art.gold, 30f, 60f, 2f, 0.6f, 0.75f, 0f); s.playButton.label.transform.SetAsLastSibling();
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
                badges[i].Set(level, _progress.StateOf(level), _progress.StarsFor(level), level == SelectedLevel, SlantArt.Load());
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

        /// <summary>Selects a completed or current level (hexagon outline, info panel). A locked level is rejected: toast, selection unchanged.</summary>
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
            nameText.text = info.name; passengersText.text = info.passengerCount.ToString(); timeText.text = info.TimeText;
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

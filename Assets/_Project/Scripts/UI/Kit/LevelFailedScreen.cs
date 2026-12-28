using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Results;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using LevelResult = RealDrive.Results.LevelResult;
using FailReason = RealDrive.Results.FailReason;   // the mission job has its own FailReason in RealDrive.Levels

namespace RealDrive.UI
{
    /// <summary>
    /// Flow step 11: LEVEL FAILED, look of PROMPT_75: the night picture with rain, red metal title, three empty stars that drop in (0.3 s), a headline by reason, the "YOU DELIVERED n OF m" line, four statistic rows (coins count up),
    /// the gold WATCH AD TO CONTINUE button (rewarded ad through <see cref="IRewardedAdService"/>, once per failure, hidden without an ad service), HOME / RETRY and one framed square ad to the right.
    /// Shimmer: only RETRY and WATCH AD TO CONTINUE. One canvas, no layout groups. The only per-frame work is the intro animation
    /// (the component switches itself off when it is over) and the fake-ad wait; numbers go through TMP's allocation-free SetText.
    /// </summary>
    public sealed class LevelFailedScreen : UIScreen
    {
        // ---- reference layout (1920x1080 units, top-left origin = the layout pixels of layout_09 x 1.25)
        public static readonly Vector2 SideStarSize = new Vector2(138f, 138f), CentreStarSize = new Vector2(181f, 181f);
        public const float HeadlineY = 327.5f, SubLineY = 387.5f;   // top of the text boxes
        public static readonly Vector2 RowSize = new Vector2(650f, 75f);
        public const float RowX = 150f, RowTop = 425f, RowPitch = 85f;
        public static readonly Vector2 ContinueSize = new Vector2(650f, 107.5f);
        public static readonly Vector2 ContinuePosition = new Vector2(150f, 790f);
        public const float ButtonsTop = 940f;
        public static readonly Vector2 HomePosition = new Vector2(150f, ButtonsTop), RetryPosition = new Vector2(320f, ButtonsTop);
        public static readonly Vector2 HomeSize = new Vector2(150f, 105f), RetrySize = new Vector2(480f, 105f);
        public static readonly Vector2 AdPosition = new Vector2(970f, 125f);

        // ---- animation
        public const float DropSeconds = 0.3f, DropStagger = 0.05f, DropDistance = 70f, CountStart = 1.35f, CountSeconds = 0.6f;   // the coins count once their row has slid in

        public RectTransform content;
        public TextMeshProUGUI bannerText, headline, subLine, passengersValue, timeValue, moodValue, coinsValue;
        public Image[] stars = new Image[3];
        public Image coinIcon;
        public UIButton homeButton, retryButton, continueButton;
        public AdSlot adSlot;
        public ToastView toast;
        public DesignFit fit;

        ISceneLoader _loader; ProgressStore _store; IRewardedAdService _ads;
        LevelResult _result; FailReason _reason;
        bool _bound, _wired, _adPending, _counted;
        float _t;
        int _countTo, _lastShown = -1;
        [SerializeField] Vector2[] _starHome = new Vector2[3];   // filled by Build; serialized so the star drop-in survives a scene load

        static readonly Vector2 TL = new Vector2(0f, 1f), MID = new Vector2(0.5f, 0.5f);

        public LevelResult Result => _result;
        public FailReason Reason => _reason;
        public int ShimmerCount => GetComponentsInChildren<UIShimmer>(true).Length;
        public int CoinsShown => _lastShown;
        public bool ContinueVisible => continueButton != null && continueButton.gameObject.activeSelf;
        public bool AdPending => _adPending;
        public bool Animating => _t < DropEnd || _t < CountEnd;
        static float DropEnd => 2 * DropStagger + DropSeconds;
        static float CountEnd => CountStart + CountSeconds;

        public static Vector2 StarCentre(int i) => LevelCompleteScreen.StarCentre(i);
        public static Vector2 StarSizeOf(int i) => i == 1 ? CentreStarSize : SideStarSize;
        public static float RowY(int i) => RowTop + i * RowPitch;

        // ------------------------------------------------------------------ pure animation rules (tested)
        static float EaseOut(float k) { k = Mathf.Clamp01(k); return 1f - (1f - k) * (1f - k); }

        /// <summary>Progress 0..1 of star `i` dropping in at time `t` (each star starts <see cref="DropStagger"/> after the one before and takes <see cref="DropSeconds"/>).</summary>
        public static float DropProgress(int i, float t) => Mathf.Clamp01((t - i * DropStagger) / DropSeconds);

        /// <summary>The coins value `t` seconds after the screen opened: waits for its row (<see cref="CountStart"/>), then counts up over <see cref="CountSeconds"/>.</summary>
        public static int CountValue(int to, float t) => Mathf.RoundToInt(to * EaseOut((t - CountStart) / CountSeconds));

        // ------------------------------------------------------------------ build
        public static LevelFailedScreen Build(UITheme t, Transform parent)
        {
            var art = SlantArt.Need();
            var root = UiFactory.CreateRect("LevelFailedScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<LevelFailedScreen>();
            var fx = root.gameObject.AddComponent<SlantFx>();

            s.BindBackground(SlantKit.Background(t, root, BackgroundId.LevelFailed, null, true));
            SlantResult.SideShade(root, art.sideShadeResult, 0.56f);
            var rain = UiFactory.CreateRect("Rain", root); UiFactory.Stretch(rain); var drops = rain.gameObject.AddComponent<SlantRain>(); drops.raycastTarget = false; drops.color = SlantKit.Hex(0xb4cdeb, 0.3f);
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();
            s.content = UiFactory.CreateRect("Content", layout); UiFactory.Place(s.content, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1920f, 1080f));

            s.bannerText = SlantResult.Title(art, "Title", s.content, "LEVEL FAILED", 92f, art.metalRed, 1f); s.bannerText.alignment = TextAlignmentOptions.Center;
            SlantKit.Put(s.bannerText.rectTransform, 100f, 10f, 560f, 104f);
            var line = SlantKit.Pic("Line", s.content, art.streak, SlantKit.Hex(0xff5a4a)); SlantKit.Put(line.rectTransform, 230f, 112f, 300f, 5f);
            fx.Slide(s.bannerText.rectTransform, 0.15f, 0f, 90f * SlantKit.U); fx.Slide(line.rectTransform, 0.3f, 0f, 90f * SlantKit.U);

            for (int i = 0; i < 3; i++)
            {
                var c = StarCentre(i); var size = StarSizeOf(i); s._starHome[i] = new Vector2(c.x, -c.y);
                var st = UiFactory.CreateImage("Star" + i, s.content, Color.white); st.sprite = art.resultStarOff; st.raycastTarget = false; st.preserveAspect = true;
                UiFactory.Place(st.rectTransform, TL, MID, s._starHome[i], size);
                s.stars[i] = st;
            }

            s.headline = SlantKit.Text(art, "Headline", s.content, "TIME IS UP!", SlantWeight.Black, 44f, Color.white, TextAlignmentOptions.Center);
            SlantKit.Put(s.headline.rectTransform, 100f, HeadlineY / SlantKit.U, 560f, 48f);
            s.subLine = SlantKit.Text(art, "SubLine", s.content, "", SlantWeight.Bold, 21f, SlantKit.Hex(0xc9d2e0), TextAlignmentOptions.Center);
            SlantKit.Put(s.subLine.rectTransform, 100f, SubLineY / SlantKit.U, 560f, 28f);
            fx.Slide(s.headline.rectTransform, 0.6f, 0f, -40f * SlantKit.U); fx.Slide(s.subLine.rectTransform, 0.6f, 0f, -40f * SlantKit.U);

            BuildRows(art, s, fx);
            BuildButtons(t, art, s, fx);

            s.adSlot = AdSlot.Build(t, s.content, AdSlotType.MediumRectangle, AdPlacement.MrecLevelFailed);
            UiFactory.Place(s.adSlot.Rect, TL, TL, AdPosition * new Vector2(1f, -1f), AdSlot.MediumRectangleSize);
            SlantResult.FrameAd(art, s.adSlot);
            s.toast = ToastView.Build(t, safe); s.adSlot.blockers = new[] { s.toast.gameObject };
            s.fit.targets = new[] { s.content };
            SlantKit.Finish(fx, 0.4f);
            return s;
        }

        static void BuildRows(SlantArt art, LevelFailedScreen s, SlantFx fx)
        {
            var labels = new[] { "PASSENGERS DELIVERED", "TIME", "PASSENGER MOOD", "COINS EARNED" }; var values = new TextMeshProUGUI[4];
            for (int i = 0; i < 4; i++)
            {
                values[i] = SlantResult.StatRow(art, s.content, i, RowY(i) / SlantKit.U, labels[i], i == 3 ? SlantKit.Gold : Color.white);
                fx.Slide((RectTransform)values[i].transform.parent, 0.8f + 0.15f * i, -700f * SlantKit.U, 0f);
            }
            s.passengersValue = values[0]; s.timeValue = values[1]; s.moodValue = values[2]; s.coinsValue = values[3];
            s.coinIcon = SlantKit.Icon("Coin", s.coinsValue.transform.parent, IconLibrary.Get(IconId.Coin), 350f, 12f, 36f, 36f); s.coinIcon.enabled = s.coinIcon.sprite != null;
        }

        static void BuildButtons(UITheme t, SlantArt art, LevelFailedScreen s, SlantFx fx)
        {
            float Lx(float units) => units / SlantKit.U;
            s.continueButton = SlantResult.Button(art, "Continue", s.content, art.gold, Lx(ContinuePosition.x), Lx(ContinuePosition.y), Lx(ContinueSize.x), Lx(ContinueSize.y), 24f, art.iconAdVideo, SlantKit.Ink, 46f, 70f, "WATCH AD TO CONTINUE", 36f, SlantKit.Ink);
            SlantKit.MainSweep(t, s.continueButton, art.gold, 24f, 150f, 4f, 0.8f, 0.6f, 0f);
            s.homeButton = SlantResult.Button(art, "Home", s.content, art.darkButton, Lx(HomePosition.x), Lx(HomePosition.y), Lx(HomeSize.x), Lx(HomeSize.y), 22f, art.iconHome, SlantKit.Gold, 40f, Lx(HomeSize.x) * 0.5f, null, 0f, Color.white);
            SlantResult.GoldEdge(s.homeButton.transform, 22f, SlantKit.Gold);
            s.retryButton = SlantResult.Button(art, "Retry", s.content, art.gold, Lx(RetryPosition.x), Lx(RetryPosition.y), Lx(RetrySize.x), Lx(RetrySize.y), 22f, art.iconRetry, SlantKit.Ink, 40f, 135f, "RETRY", 52f, SlantKit.Ink);
            s.retryButton.label.rectTransform.offsetMin = new Vector2(155f * SlantKit.U, 0f); s.retryButton.label.rectTransform.offsetMax = new Vector2(-80f * SlantKit.U, 0f);   // icon and word together in the middle
            SlantKit.MainSweep(t, s.retryButton, art.gold, 22f, 120f, 4f, 0.8f, 0.55f, 1.4f);

            SlantResult.Enter(fx, (RectTransform)s.continueButton.transform, 1.5f, 0f, -220f);
            SlantResult.Enter(fx, (RectTransform)s.homeButton.transform, 1.8f, 0f, -220f); SlantResult.Enter(fx, (RectTransform)s.retryButton.transform, 1.9f, 0f, -220f);
        }

        // ------------------------------------------------------------------ binding
        public void Bind(ProfileService profiles, ISaveService save, ISceneLoader loader, LevelResult result, FailReason reason, bool commit)
        {
            var p = profiles != null ? profiles.Current : null;
            var store = save != null && p != null ? new ProgressStore(save, ProfileService.ProgressKey(p.id)) : null;
            Bind(result, reason, store, loader, RewardedAds.Current, commit);
        }

        /// <summary>Shows a failed result. `commit` saves its coins once (never stars or unlocks, see <see cref="LevelResultSession.Commit"/>). The intro animation starts from zero.</summary>
        public void Bind(LevelResult result, FailReason reason, ProgressStore store, ISceneLoader loader, IRewardedAdService ads, bool commit)
        {
            result.stars = 0;
            _result = result; _reason = reason; _store = store; _loader = loader; _ads = ads; _bound = true; _adPending = _counted = false; Ads.Changed -= AdsChanged; Ads.Changed += AdsChanged;
            if (commit) { if (!LevelResultSession.Has || !LevelResultSession.Failed) LevelResultSession.SetFailed(result, reason); LevelResultFlow.Commit(store); }
            Wire();

            headline.text = LevelResultFlow.HeadlineFor(reason);
            subLine.text = LevelResultFlow.SubLine(result);
            passengersValue.text = result.passengersDelivered + " / " + result.passengersTotal;
            int secs = Mathf.Max(0, Mathf.RoundToInt(result.timeSeconds)); timeValue.text = (secs / 60) + ":" + (secs % 60).ToString("00");
            moodValue.text = Mathf.RoundToInt(result.moodPercent) + "%";

            _countTo = Mathf.Max(0, result.coinsEarned); _lastShown = -1;
            RefreshContinue();
            _t = 0f; Advance(0f);
            enabled = true;
        }

        /// <summary>Hidden without ads or after it was used; active only while a video can start.</summary>
        void RefreshContinue()
        {
            continueButton.gameObject.SetActive(_ads != null && _ads.IsAvailable && Ads.IsOn(AdPlacement.RewardContinue) && !LevelResultSession.ContinueUsed);
            bool ready = !_adPending && _ads != null && _ads.IsReady; if (continueButton.Interactable != ready) continueButton.Interactable = ready;
        }

        void AdsChanged() { if (this == null) { Ads.Changed -= AdsChanged; return; } if (!_adPending) RefreshContinue(); }
        void OnDestroy() => Ads.Changed -= AdsChanged;

        void Wire()
        {
            if (_wired) return; _wired = true;
            homeButton.Clicked += () => Home();
            retryButton.Clicked += () => Retry();
            continueButton.Clicked += () => RequestContinue();
        }

        void Start()
        {
            if (!_bound)
            {
                var gs = GameServices.Instance;
                if (gs == null) { SceneManager.LoadScene(SceneNames.Bootstrap); return; }   // opened directly in the editor: go through Bootstrap so services exist
                gs.TryGet(out ISaveService save); gs.TryGet(out ISceneLoader loader); gs.TryGet(out ProfileService profiles);
                bool real = LevelResultSession.Has && LevelResultSession.Failed;
                var r = real ? LevelResultSession.Result : LevelResultFlow.SampleFailedResult(LevelSession.CurrentLevel > 0 ? LevelSession.CurrentLevel : 1);   // a sample is only shown, never saved
                Bind(profiles, save, loader, r, real ? LevelResultSession.Reason : FailReason.TimeUp, real);
            }
            Sfx.Play(SfxId.LevelFailed);
            UiFactory.EnsureEventSystem();
            var mgr = FindAnyObjectByType<UIScreenManager>();
            if (mgr != null && mgr.Count == 0) mgr.Push(this, true);
        }

        // ------------------------------------------------------------------ animation
        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_adPending && _ads != null) _ads.Tick(dt);
            bool running = Advance(Mathf.Min(dt, SlantFx.MaxStep));
            if (!running && !_adPending) enabled = false;
        }

        /// <summary>Moves the intro animation on by `dt` seconds and applies it. Returns true while something is still animating.</summary>
        public bool Advance(float dt)
        {
            _t += dt;
            for (int i = 0; i < 3; i++)
            {
                float p = EaseOut(DropProgress(i, _t));
                var rt = stars[i].rectTransform;
                var pos = _starHome[i] + new Vector2(0f, (1f - p) * DropDistance);   // drops in from above
                if (rt.anchoredPosition != pos) rt.anchoredPosition = pos;
                var c = stars[i].color; if (c.a != p) { c.a = p; stars[i].color = c; }
            }
            int v = CountValue(_countTo, _t);
            if (_t >= CountEnd) v = _countTo;
            if (v != _lastShown)
            {
                _lastShown = v;
                if (v == _countTo) coinsValue.text = "+" + v; else coinsValue.SetText("+{0:0}", v);   // SetText with a number does not allocate a string
            }
            return _t < DropEnd || _t < CountEnd;
        }

        /// <summary>Jumps to the end of the intro animation (tests, stills).</summary>
        public void FinishAnimations() { Advance(1000f); }

        // ------------------------------------------------------------------ continue
        /// <summary>WATCH AD TO CONTINUE: asks the ad service. The reward arrives in <see cref="OnRewarded"/>; once per failure. Returns false when nothing was started.</summary>
        public bool RequestContinue()
        {
            if (_adPending || _ads == null || LevelResultSession.ContinueUsed || !_ads.IsAvailable || !_ads.IsReady) return false;
            AdsRewardedService.Placement = AdPlacement.RewardContinue;
            _adPending = true; continueButton.Interactable = false;
            enabled = true;
            bool started = _ads.Show(OnRewarded, OnAdFailed);
            if (!started && _adPending) OnAdFailed();
            return started;
        }

        void OnRewarded()
        {
            _adPending = false;
            LevelResultFlow.ContinueRequested(_result.levelNumber, LevelResultFlow.ContinueBonusSeconds, _loader);   // sets LevelSession.BonusSeconds once and loads the game
            RefreshContinue();   // used: hidden
        }

        void OnAdFailed() { _adPending = false; RefreshContinue(); }

        // ------------------------------------------------------------------ buttons
        public bool Home() => Leave(() => LevelResultFlow.OnHome(_loader));
        public bool Retry() => Leave(() => LevelResultFlow.OnRetry(_result.levelNumber, _loader));

        /// <summary>The game is finished (WATCH AD TO CONTINUE is not: that game goes on): it counts once, then every 2nd one a full-screen ad, then the wanted screen.</summary>
        bool Leave(System.Func<bool> go)
        {
            if (_adPending || Ads.InputBlocked) return false;
            if (!_counted) { _counted = true; Ads.GameFinished(); }
            return Ads.Through(AdPlacement.LevelResult, go);
        }

        /// <summary>Android back = HOME. Always consumed.</summary>
        public override bool OnBack() { Home(); return true; }
    }
}

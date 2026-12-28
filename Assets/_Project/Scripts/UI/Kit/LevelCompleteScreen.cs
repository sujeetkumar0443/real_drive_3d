using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Results;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using LevelResult = RealDrive.Results.LevelResult;

namespace RealDrive.UI
{
    /// <summary>
    /// Flow step 10: LEVEL COMPLETE, look of PROMPT_75: the level picture with a shade on the left, gold metal title, three stars (they pop in one after another), four statistic rows (the coins count up), the DOUBLE REWARD button
    /// (rewarded ad through <see cref="IRewardedAdService"/>, once per result), HOME / RETRY / NEXT, confetti and one framed square ad to the right. Layout is one 1920x1080 "Content" block that
    /// <see cref="DesignFit"/> shrinks on wider phones. Shimmer: only NEXT and DOUBLE REWARD. One canvas, no layout groups. Its own per-frame work is the star and coin animation (the component switches itself off when it is over; SlantFx moves the rest)
    /// and the 1 s fake ad wait; numbers go through TMP's allocation-free SetText.
    /// </summary>
    public sealed class LevelCompleteScreen : UIScreen
    {
        // ---- reference layout (1920x1080 units, top-left origin = the layout pixels of layout_08 x 1.25)
        public static readonly Vector2 SideStarSize = new Vector2(138f, 138f), CentreStarSize = new Vector2(181f, 181f);
        public static readonly Vector2 RowSize = new Vector2(650f, 75f);
        public const float RowX = 150f, RowTop = 337.5f, RowPitch = 85f;
        public static readonly Vector2 DoublePosition = new Vector2(150f, 710f), DoubleSize = new Vector2(650f, 107.5f);
        public const float ButtonsTop = 940f;
        public static readonly Vector2 HomePosition = new Vector2(150f, ButtonsTop), RetryPosition = new Vector2(320f, ButtonsTop), NextPosition = new Vector2(490f, ButtonsTop);
        public static readonly Vector2 SmallButtonSize = new Vector2(150f, 105f), NextSize = new Vector2(310f, 105f);
        public static readonly Vector2 AdPosition = new Vector2(970f, 125f);

        // ---- animation
        public const float GlowAlpha = 0.4f, StarStart = 1f, StarPopSeconds = 0.3f, SparkleSeconds = 0.4f, CountSeconds = 0.8f, StarOvershoot = 1.15f;

        public RectTransform content;
        public TextMeshProUGUI bannerText, passengersValue, timeValue, moodValue, coinsValue;
        public Image[] stars = new Image[3], starGlows = new Image[3], sparkles = new Image[3];
        public Image coinIcon;
        public UIButton homeButton, retryButton, nextButton, doubleButton;
        public AdSlot adSlot;
        public ToastView toast;
        public DesignFit fit;

        ISceneLoader _loader; ProgressStore _store; IRewardedAdService _ads;
        LevelResult _result;
        bool _bound, _wired, _adPending, _counted;
        float _t;
        int _earned, _countFrom, _countTo, _lastShown = -1;
        float _countStart;

        static readonly Vector2 TL = new Vector2(0f, 1f), MID = new Vector2(0.5f, 0.5f);

        public LevelResult Result => _result;
        public int ShimmerCount => GetComponentsInChildren<UIShimmer>(true).Length;
        public int CoinsShown => _lastShown;
        public int CoinsTarget => _countTo;
        public bool DoubleVisible => doubleButton != null && doubleButton.gameObject.activeSelf;
        public bool AdPending => _adPending;
        public bool Animating => _t < Mathf.Max(CountEnd, StarEnd + SparkleSeconds);
        float StarEnd => StarStart + _earned * StarPopSeconds;
        float CountEnd => _countStart + CountSeconds;

        public static Vector2 StarCentre(int i) => i == 1 ? new Vector2(475f, 232.5f) : new Vector2(i == 0 ? 287.5f : 662.5f, 255f);
        public static Vector2 StarSizeOf(int i) => i == 1 ? CentreStarSize : SideStarSize;
        public static float StarSpin(float p) => -90f * (1f - Mathf.Clamp01(p / 0.7f));   // a star turns upright as it pops in
        public static float RowY(int i) => RowTop + i * RowPitch;

        // ------------------------------------------------------------------ pure animation rules (tested)
        static float EaseOut(float k) { k = Mathf.Clamp01(k); return 1f - (1f - k) * (1f - k); }

        /// <summary>Scale of a star while it pops in, p = 0..1 over <see cref="StarPopSeconds"/>: 0 -> 1.15 (70%) -> 1.</summary>
        public static float StarPop(float p)
        {
            if (p <= 0f) return 0f;
            if (p >= 1f) return 1f;
            return p < 0.7f ? Mathf.Lerp(0f, StarOvershoot, EaseOut(p / 0.7f)) : Mathf.Lerp(StarOvershoot, 1f, (p - 0.7f) / 0.3f);
        }

        /// <summary>The coins value `t` seconds into a count-up from `from` to `to` (<see cref="CountSeconds"/>, ease out).</summary>
        public static int CountValue(int from, int to, float t) => from + Mathf.RoundToInt((to - from) * EaseOut(t / CountSeconds));

        // ------------------------------------------------------------------ build
        public static LevelCompleteScreen Build(UITheme t, Transform parent)
        {
            var art = SlantArt.Need();
            var root = UiFactory.CreateRect("LevelCompleteScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<LevelCompleteScreen>();
            var fx = root.gameObject.AddComponent<SlantFx>();

            s.BindBackground(SlantKit.Background(t, root, BackgroundId.LevelComplete, null, true));
            SlantResult.SideShade(root, art.sideShadeResult, 0.56f);
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();
            s.content = UiFactory.CreateRect("Content", layout); UiFactory.Place(s.content, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1920f, 1080f));

            s.bannerText = SlantResult.Title(art, "Title", s.content, "LEVEL COMPLETE", 92f, art.metalGold, 1f); s.bannerText.alignment = TextAlignmentOptions.Center;
            SlantKit.Put(s.bannerText.rectTransform, 100f, 10f, 560f, 104f);
            var line = SlantKit.Pic("Line", s.content, art.goldFade); SlantKit.Put(line.rectTransform, 230f, 112f, 300f, 5f);
            fx.Slide(s.bannerText.rectTransform, 0.15f, 0f, 90f * SlantKit.U); fx.Slide(line.rectTransform, 0.3f, 0f, 90f * SlantKit.U);

            BuildStars(t, art, s);
            BuildRows(art, s, fx);
            BuildButtons(t, art, s, fx);

            s.adSlot = AdSlot.Build(t, s.content, AdSlotType.MediumRectangle, AdPlacement.MrecLevelComplete);
            UiFactory.Place(s.adSlot.Rect, TL, TL, AdPosition * new Vector2(1f, -1f), AdSlot.MediumRectangleSize);
            SlantResult.FrameAd(art, s.adSlot);
            s.toast = ToastView.Build(t, safe); s.adSlot.blockers = new[] { s.toast.gameObject };
            var paper = UiFactory.CreateRect("Confetti", root); UiFactory.Stretch(paper); paper.gameObject.AddComponent<SlantConfetti>().raycastTarget = false;
            s.fit.targets = new[] { s.content };
            SlantKit.Finish(fx, 0.4f);
            return s;
        }

        static void BuildStars(UITheme t, SlantArt art, LevelCompleteScreen s)
        {
            for (int i = 0; i < 3; i++)
            {
                var c = StarCentre(i); var size = StarSizeOf(i);
                var glow = UiFactory.CreateImage("Glow" + i, s.content, new Color(1f, 0.69f, 0f, GlowAlpha)); glow.sprite = art.resultStarGlow; glow.raycastTarget = false;
                UiFactory.Place(glow.rectTransform, TL, MID, new Vector2(c.x, -c.y), size * 1.47f);
                var st = UiFactory.CreateImage("Star" + i, s.content, Color.white); st.sprite = art.resultStarOn; st.raycastTarget = false; st.preserveAspect = true;
                UiFactory.Place(st.rectTransform, TL, MID, new Vector2(c.x, -c.y), size);
                var sp = UiFactory.CreateImage("Sparkle" + i, s.content, new Color(1f, 0.97f, 0.8f, 0f)); sp.sprite = t.glow; sp.raycastTarget = false;
                UiFactory.Place(sp.rectTransform, TL, MID, new Vector2(c.x, -c.y), size); sp.gameObject.SetActive(false);
                s.stars[i] = st; s.starGlows[i] = glow; s.sparkles[i] = sp;
            }
        }

        static void BuildRows(SlantArt art, LevelCompleteScreen s, SlantFx fx)
        {
            var labels = new[] { "PASSENGERS DELIVERED", "TIME", "PASSENGER MOOD", "COINS EARNED" }; var values = new TextMeshProUGUI[4];
            for (int i = 0; i < 4; i++)
            {
                values[i] = SlantResult.StatRow(art, s.content, i, RowY(i) / SlantKit.U, labels[i], i == 3 ? SlantKit.Gold : Color.white);
                fx.Slide((RectTransform)values[i].transform.parent, 1.5f + 0.15f * i, -700f * SlantKit.U, 0f);
            }
            s.passengersValue = values[0]; s.timeValue = values[1]; s.moodValue = values[2]; s.coinsValue = values[3];
            s.coinIcon = SlantKit.Icon("Coin", s.coinsValue.transform.parent, IconLibrary.Get(IconId.Coin), 350f, 12f, 36f, 36f); s.coinIcon.enabled = s.coinIcon.sprite != null;
        }

        static void BuildButtons(UITheme t, SlantArt art, LevelCompleteScreen s, SlantFx fx)
        {
            float Lx(float units) => units / SlantKit.U;
            s.doubleButton = SlantResult.Button(art, "DoubleReward", s.content, art.gold, Lx(DoublePosition.x), Lx(DoublePosition.y), Lx(DoubleSize.x), Lx(DoubleSize.y), 24f, art.iconAdVideo, SlantKit.Ink, 46f, 70f, "DOUBLE REWARD", 38f, SlantKit.Ink);
            SlantKit.MainSweep(t, s.doubleButton, art.gold, 24f, 150f, 4f, 0.8f, 0.6f, 0f);
            s.homeButton = SlantResult.Button(art, "Home", s.content, art.darkButton, Lx(HomePosition.x), Lx(HomePosition.y), Lx(SmallButtonSize.x), Lx(SmallButtonSize.y), 22f, art.iconHome, SlantKit.Gold, 40f, Lx(SmallButtonSize.x) * 0.5f, null, 0f, Color.white);
            s.retryButton = SlantResult.Button(art, "Retry", s.content, art.darkButton, Lx(RetryPosition.x), Lx(RetryPosition.y), Lx(SmallButtonSize.x), Lx(SmallButtonSize.y), 22f, art.iconRetry, SlantKit.Gold, 40f, Lx(SmallButtonSize.x) * 0.5f, null, 0f, Color.white);
            SlantResult.GoldEdge(s.homeButton.transform, 22f, SlantKit.Gold); SlantResult.GoldEdge(s.retryButton.transform, 22f, SlantKit.Gold);
            s.nextButton = SlantResult.Button(art, "Next", s.content, art.greenButton, Lx(NextPosition.x), Lx(NextPosition.y), Lx(NextSize.x), Lx(NextSize.y), 22f, art.iconChevrons, Color.white, 38f, Lx(NextSize.x) - 56f, "NEXT", 52f, Color.white);
            SlantKit.MainSweep(t, s.nextButton, art.greenButton, 22f, 120f, 4f, 0.8f, 0.55f, 1.4f);

            SlantResult.Enter(fx, (RectTransform)s.doubleButton.transform, 2.3f, 0f, -220f);
            SlantResult.Enter(fx, (RectTransform)s.homeButton.transform, 2.5f, 0f, -220f); SlantResult.Enter(fx, (RectTransform)s.retryButton.transform, 2.6f, 0f, -220f); SlantResult.Enter(fx, (RectTransform)s.nextButton.transform, 2.7f, 0f, -220f);
        }

        // ------------------------------------------------------------------ binding
        public void Bind(ProfileService profiles, ISaveService save, ISceneLoader loader, LevelResult result, bool commit)
        {
            var p = profiles != null ? profiles.Current : null;
            var store = save != null && p != null ? new ProgressStore(save, ProfileService.ProgressKey(p.id)) : null;
            Bind(result, store, loader, RewardedAds.Current, commit);
        }

        /// <summary>Shows a result; the coins shown and doubled are the ones that were paid. `commit` saves its stars and coins once (see <see cref="LevelResultSession.Commit"/>). The intro animation starts from zero.</summary>
        public void Bind(LevelResult result, ProgressStore store, ISceneLoader loader, IRewardedAdService ads, bool commit)
        {
            _result = result; _store = store; _loader = loader; _ads = ads; _bound = true; _adPending = _counted = false; Ads.Changed -= AdsChanged; Ads.Changed += AdsChanged;
            if (commit) { if (!LevelResultSession.Has) LevelResultSession.Set(result); LevelResultFlow.Commit(store); _result = result = LevelResultSession.Result; }   // from here on the coins are the amount that was paid (a replay pays less)
            Wire();

            _earned = Mathf.Clamp(result.stars, 0, 3);
            passengersValue.text = result.passengersDelivered + " / " + result.passengersTotal;
            int secs = Mathf.Max(0, Mathf.RoundToInt(result.timeSeconds)); timeValue.text = (secs / 60) + ":" + (secs % 60).ToString("00");
            moodValue.text = Mathf.RoundToInt(result.moodPercent) + "%";
            for (int i = 0; i < 3; i++) { bool on = i < _earned; stars[i].sprite = on ? SlantArt.Load().resultStarOn : SlantArt.Load().resultStarOff; starGlows[i].gameObject.SetActive(on); sparkles[i].gameObject.SetActive(false); }

            _countFrom = 0; _countTo = Mathf.Max(0, result.coinsEarned); _countStart = StarEnd; _lastShown = -1;
            bool used = LevelResultSession.RewardUsed;
            doubleButton.gameObject.SetActive(ads != null && ads.IsAvailable && Ads.IsOn(AdPlacement.RewardDouble) && result.coinsEarned > 0);
            SetDoubleLabel(used);
            _t = 0f; Advance(0f);
            enabled = true;
        }

        void Wire()
        {
            if (_wired) return; _wired = true;
            homeButton.Clicked += () => Home();
            retryButton.Clicked += () => Retry();
            nextButton.Clicked += () => Next();
            doubleButton.Clicked += () => RequestDouble();
        }

        void OnEnable() => Sfx.Service?.SetEngineDuck(true);
        void OnDisable() => Sfx.Service?.SetEngineDuck(false);

        void Start()
        {
            if (!_bound)
            {
                var gs = GameServices.Instance;
                if (gs == null) { SceneManager.LoadScene(SceneNames.Bootstrap); return; }   // opened directly in the editor: go through Bootstrap so services exist
                gs.TryGet(out ISaveService save); gs.TryGet(out ISceneLoader loader); gs.TryGet(out ProfileService profiles);
                bool real = LevelResultSession.Has;
                var r = real ? LevelResultSession.Result : LevelResultFlow.SampleResult(LevelSession.CurrentLevel > 0 ? LevelSession.CurrentLevel : 1);   // a sample is only shown, never saved
                Bind(profiles, save, loader, r, real);
            }
            Sfx.Play(SfxId.LevelComplete);
            UiFactory.EnsureEventSystem();
            var mgr = FindAnyObjectByType<UIScreenManager>();
            if (mgr != null && mgr.Count == 0) mgr.Push(this, true);
        }

        // ------------------------------------------------------------------ animation
        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_adPending && _ads != null) _ads.Tick(dt);
            bool running = Advance(Mathf.Min(dt, SlantFx.MaxStep));   // the same steps as the slide-in: a slow first frame does not skip the stars
            if (!running && !_adPending) enabled = false;
        }

        /// <summary>Moves the intro animation on by `dt` seconds and applies it. Returns true while something is still animating.</summary>
        public bool Advance(float dt)
        {
            _t += dt;
            for (int i = 0; i < 3; i++)
            {
                var rt = stars[i].rectTransform; var gl = starGlows[i]; var sp = sparkles[i];
                if (i >= _earned) { SetScale(rt, 1f); continue; }
                float start = StarStart + i * StarPopSeconds, p = (_t - start) / StarPopSeconds, sc = StarPop(p);
                SetScale(rt, sc); rt.localEulerAngles = new Vector3(0f, 0f, StarSpin(p));
                var gc = gl.color; gc.a = GlowAlpha * Mathf.Clamp01(sc); gl.color = gc; gl.rectTransform.localScale = new Vector3(sc, sc, 1f);
                float ps = (_t - start - StarPopSeconds * 0.5f) / SparkleSeconds;   // the sparkle starts halfway through the pop
                bool spark = ps > 0f && ps < 1f;
                if (sp.gameObject.activeSelf != spark) sp.gameObject.SetActive(spark);
                if (spark) { float k = 1f + 0.9f * EaseOut(ps); sp.rectTransform.localScale = new Vector3(k, k, 1f); var c = sp.color; c.a = 0.9f * (1f - ps); sp.color = c; }
            }
            int v = _t >= CountEnd ? _countTo : CountValue(_countFrom, _countTo, _t - _countStart);
            if (_t < _countStart) v = _countFrom;
            if (v != _lastShown)
            {
                _lastShown = v;
                if (v == _countTo) coinsValue.text = "+" + v; else coinsValue.SetText("+{0:0}", v);   // SetText with a number does not allocate a string
            }
            return _t < Mathf.Max(CountEnd, StarEnd + SparkleSeconds);
        }

        static void SetScale(RectTransform rt, float s) { if (rt.localScale.x != s) rt.localScale = new Vector3(s, s, 1f); }

        /// <summary>Jumps to the end of the intro animation (tests, stills, tapping through).</summary>
        public void FinishAnimations() { Advance(1000f); }

        // ------------------------------------------------------------------ double reward
        void SetDoubleLabel(bool used)
        {
            doubleButton.label.text = used ? "DOUBLED!" : "DOUBLE REWARD +" + _result.coinsEarned;
            doubleButton.label.color = SlantKit.Ink;
            if (doubleButton.icon != null) doubleButton.icon.color = used ? SlantKit.Hex(0x15110a, 0.5f) : SlantKit.Ink;
            doubleButton.Interactable = !used && !_adPending && _ads != null && _ads.IsReady;
        }

        /// <summary>A video became ready, or none is left: DOUBLE REWARD is active only while one can start.</summary>
        void AdsChanged() { if (this == null) { Ads.Changed -= AdsChanged; return; } if (!_adPending) SetDoubleLabel(LevelResultSession.RewardUsed); }
        void OnDestroy() => Ads.Changed -= AdsChanged;

        /// <summary>DOUBLE REWARD: asks the ad service. The reward (the coins a second time) arrives in <see cref="OnRewarded"/>; once per result. Returns false when nothing was started.</summary>
        public bool RequestDouble()
        {
            if (_adPending || _ads == null || LevelResultSession.RewardUsed || !_ads.IsAvailable || !_ads.IsReady) return false;
            AdsRewardedService.Placement = AdPlacement.RewardDouble;
            _adPending = true; doubleButton.Interactable = false; doubleButton.label.text = "WATCHING AD...";
            enabled = true;
            bool started = _ads.Show(OnRewarded, OnAdFailed);
            if (!started && _adPending) OnAdFailed();
            return started;
        }

        void OnRewarded()
        {
            _adPending = false;
            int added = LevelResultFlow.GrantDouble(_store);
            if (added > 0) { _countFrom = Mathf.Max(0, _lastShown); _countTo += added; _countStart = _t; enabled = true; }   // from what is shown now to the old total + the reward
            SetDoubleLabel(true);
            if (added > 0) Sfx.Play(SfxId.Coin);
        }

        void OnAdFailed() { _adPending = false; SetDoubleLabel(LevelResultSession.RewardUsed); }

        // ------------------------------------------------------------------ buttons
        public bool Home() => Leave(() => LevelResultFlow.OnHome(_loader));
        public bool Retry() => Leave(() => LevelResultFlow.OnRetry(_result.levelNumber, _loader));
        public bool Next() => Leave(() => LevelResultFlow.OnNext(_result.levelNumber, _loader));

        /// <summary>The game is finished: it counts once, then every 2nd one a full-screen ad, then the wanted screen.</summary>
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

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
    /// Flow step 10: LEVEL COMPLETE. Left panel with the green banner, three big stars (earned = gold + glow, they pop in one after another), four statistic rows (the coins count up), the DOUBLE REWARD button
    /// (rewarded ad through <see cref="IRewardedAdService"/>, once per result), HOME / RETRY / NEXT under the panel and one square ad to the right. Layout is one 1920x1080 "Content" block that
    /// <see cref="DesignFit"/> shrinks on wider phones. Shimmer: only NEXT and DOUBLE REWARD. One canvas, no layout groups. The only per-frame work is the intro animation (the component switches itself off when it is over)
    /// and the 1 s fake ad wait; numbers go through TMP's allocation-free SetText.
    /// </summary>
    public sealed class LevelCompleteScreen : UIScreen
    {
        // ---- reference layout (1920x1080, top-left origin)
        public static readonly Vector2 PanelPosition = new Vector2(40f, 80f), PanelSize = new Vector2(800f, 780f);
        public static readonly Vector2 BannerPosition = new Vector2(160f, 46f), BannerSize = new Vector2(560f, 100f);
        public static readonly Vector2 SideStarSize = new Vector2(170f, 170f), CentreStarSize = new Vector2(210f, 210f);
        public static readonly Vector2 RowSize = new Vector2(660f, 56f);
        public const float RowX = 110f, RowTop = 410f, RowPitch = 66f;
        public static readonly Vector2 DoublePosition = new Vector2(120f, 730f), DoubleSize = new Vector2(640f, 96f);
        public const float ButtonsTop = 892f;
        public static readonly Vector2 HomePosition = new Vector2(40f, ButtonsTop), RetryPosition = new Vector2(255f, ButtonsTop), NextPosition = new Vector2(470f, ButtonsTop);
        public static readonly Vector2 SmallButtonSize = new Vector2(150f, 100f), NextSize = new Vector2(370f, 100f);
        public static readonly Vector2 AdPosition = new Vector2(970f, 125f);

        // ---- animation
        public const float GlowAlpha = 0.4f, StarStart = 0.25f, StarPopSeconds = 0.3f, SparkleSeconds = 0.4f, CountSeconds = 0.8f, StarOvershoot = 1.15f;

        public RectTransform content;
        public Image panel, banner;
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

        static readonly Vector2 TL = new Vector2(0f, 1f), MID = new Vector2(0.5f, 0.5f), LM = new Vector2(0f, 0.5f), RM = new Vector2(1f, 0.5f);
        static readonly Color Gold = new Color(1f, 0.82f, 0.2f), Brown = new Color(0.2f, 0.08f, 0f), Dark = new Color(0.03f, 0.13f, 0.09f), Label = new Color(0.9f, 0.95f, 1f);

        public LevelResult Result => _result;
        public int ShimmerCount => GetComponentsInChildren<UIShimmer>(true).Length;
        public int CoinsShown => _lastShown;
        public int CoinsTarget => _countTo;
        public bool DoubleVisible => doubleButton != null && doubleButton.gameObject.activeSelf;
        public bool AdPending => _adPending;
        public bool Animating => _t < Mathf.Max(CountEnd, StarEnd + SparkleSeconds);
        float StarEnd => StarStart + _earned * StarPopSeconds;
        float CountEnd => _countStart + CountSeconds;

        public static Vector2 StarCentre(int i) => i == 1 ? new Vector2(440f, 262f) : new Vector2(i == 0 ? 270f : 610f, 290f);
        public static Vector2 StarSizeOf(int i) => i == 1 ? CentreStarSize : SideStarSize;
        public static float StarAngle(int i) => i == 0 ? 8f : i == 2 ? -8f : 0f;   // the side stars lean away from the centre one, like the picture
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
            var art = LevelCompleteArt.Load();
            if (art == null || art.starOn == null || art.banner == null) throw new System.InvalidOperationException("LevelCompleteArt missing: run Real Drive > UI > Build Level Complete Screen first.");
            var root = UiFactory.CreateRect("LevelCompleteScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<LevelCompleteScreen>();

            s.BindBackground(UIBackground.Build(root, BackgroundId.LevelComplete, t.backgroundGradient));   // default 35% overlay + vignette
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();
            s.content = UiFactory.CreateRect("Content", layout); UiFactory.Place(s.content, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1920f, 1080f));

            s.panel = KitFactory.Panel(t, "Panel", s.content, PanelSize);
            s.panel.color = new Color(0.8f, 1f, 0.72f, 0.98f);   // steel blue like the picture (the kit panel alone is a saturated royal blue)
            UiFactory.Place(s.panel.rectTransform, TL, TL, PanelPosition * new Vector2(1f, -1f), PanelSize);

            BuildStars(t, art, s);
            BuildRows(t, art, s);
            BuildButtons(t, s);

            s.banner = UiFactory.CreateImage("Banner", s.content, Color.white); s.banner.sprite = art.banner; s.banner.raycastTarget = false;
            UiFactory.Place(s.banner.rectTransform, TL, TL, BannerPosition * new Vector2(1f, -1f), BannerSize);
            s.bannerText = KitFactory.Text(t, "Title", s.banner.transform, "LEVEL COMPLETE", 54, TextAlignmentOptions.Center, false, Dark);
            s.bannerText.fontStyle = FontStyles.Italic | FontStyles.UpperCase | FontStyles.Bold; s.bannerText.enableAutoSizing = true; s.bannerText.fontSizeMax = 54; s.bannerText.fontSizeMin = 36;
            UiFactory.Stretch(s.bannerText.rectTransform); s.bannerText.rectTransform.offsetMin = new Vector2(40f, 6f); s.bannerText.rectTransform.offsetMax = new Vector2(-40f, 0f);

            s.adSlot = AdSlot.Build(t, s.content, AdSlotType.MediumRectangle, AdPlacement.MrecLevelComplete);
            UiFactory.Place(s.adSlot.Rect, TL, TL, AdPosition * new Vector2(1f, -1f), AdSlot.MediumRectangleSize);
            s.toast = ToastView.Build(t, safe); s.adSlot.blockers = new[] { s.toast.gameObject };
            s.fit.targets = new[] { s.content };
            return s;
        }

        static void BuildStars(UITheme t, LevelCompleteArt art, LevelCompleteScreen s)
        {
            for (int i = 0; i < 3; i++)
            {
                var c = StarCentre(i); var size = StarSizeOf(i);
                var glow = UiFactory.CreateImage("Glow" + i, s.content, new Color(1f, 0.78f, 0.15f, GlowAlpha)); glow.sprite = t.glow; glow.raycastTarget = false;
                UiFactory.Place(glow.rectTransform, TL, MID, new Vector2(c.x, -c.y), size * 1.35f);
                var st = UiFactory.CreateImage("Star" + i, s.content, Color.white); st.sprite = art.starOn; st.raycastTarget = false; st.preserveAspect = true;
                UiFactory.Place(st.rectTransform, TL, MID, new Vector2(c.x, -c.y), size); st.rectTransform.localEulerAngles = new Vector3(0f, 0f, StarAngle(i));
                var sp = UiFactory.CreateImage("Sparkle" + i, s.content, new Color(1f, 0.97f, 0.8f, 0f)); sp.sprite = t.glow; sp.raycastTarget = false;
                UiFactory.Place(sp.rectTransform, TL, MID, new Vector2(c.x, -c.y), size); sp.gameObject.SetActive(false);
                s.stars[i] = st; s.starGlows[i] = glow; s.sparkles[i] = sp;
            }
        }

        static TextMeshProUGUI BuildRow(UITheme t, LevelCompleteArt art, LevelCompleteScreen s, int index, string label, Color valueColor, bool gold)
        {
            var row = UiFactory.CreateImage("Row" + index, s.content, Color.white); row.sprite = art.row; row.raycastTarget = false;
            UiFactory.Place(row.rectTransform, TL, TL, new Vector2(RowX, -RowY(index)), RowSize);
            var l = KitFactory.Text(t, "Label", row.transform, label, 34, TextAlignmentOptions.Left, false, Label);
            l.fontStyle = FontStyles.Bold | FontStyles.Italic | FontStyles.UpperCase; l.enableAutoSizing = true; l.fontSizeMax = 34; l.fontSizeMin = 24;
            UiFactory.Place(l.rectTransform, LM, LM, new Vector2(26f, 1f), new Vector2(380f, 50f));
            var v = KitFactory.Text(t, "Value", row.transform, "", 44, TextAlignmentOptions.Right, gold, valueColor);
            v.fontStyle = FontStyles.Bold | FontStyles.Italic; v.enableAutoSizing = true; v.fontSizeMax = 44; v.fontSizeMin = 28;
            if (gold) { v.outlineColor = Brown; v.outlineWidth = 0.25f; }
            UiFactory.Place(v.rectTransform, RM, RM, new Vector2(-24f, 1f), new Vector2(220f, 52f));
            return v;
        }

        static void BuildRows(UITheme t, LevelCompleteArt art, LevelCompleteScreen s)
        {
            s.passengersValue = BuildRow(t, art, s, 0, "PASSENGERS DELIVERED", Color.white, false);
            s.timeValue = BuildRow(t, art, s, 1, "TIME", Color.white, false);
            s.moodValue = BuildRow(t, art, s, 2, "PASSENGER MOOD", Color.white, false);
            s.coinsValue = BuildRow(t, art, s, 3, "COINS EARNED", Gold, true);
            var coinRow = s.coinsValue.transform.parent;
            s.coinIcon = UiFactory.CreateImage("Coin", coinRow, Color.white); s.coinIcon.sprite = IconLibrary.Get(IconId.Coin); s.coinIcon.enabled = s.coinIcon.sprite != null; s.coinIcon.raycastTarget = false; s.coinIcon.preserveAspect = true;
            UiFactory.Place(s.coinIcon.rectTransform, RM, RM, new Vector2(-190f, 0f), new Vector2(50f, 50f));   // fixed spot left of the value, like the picture
        }

        static void BuildButtons(UITheme t, LevelCompleteScreen s)
        {
            s.doubleButton = KitFactory.Button(t, "DoubleReward", s.content, "DOUBLE REWARD", ButtonVariant.Yellow, DoubleSize, UiIcon.None, null, true);
            UiFactory.Place((RectTransform)s.doubleButton.transform, TL, TL, new Vector2(DoublePosition.x, -DoublePosition.y), DoubleSize);
            s.doubleButton.label.color = new Color(0.2f, 0.08f, 0f); s.doubleButton.label.outlineWidth = 0f; s.doubleButton.label.fontStyle = FontStyles.Bold | FontStyles.Italic | FontStyles.UpperCase;
            s.doubleButton.label.fontSize = 40; s.doubleButton.label.fontSizeMax = 40; s.doubleButton.label.fontSizeMin = 26;
            s.doubleButton.label.rectTransform.offsetMin = new Vector2(150f, 0f); s.doubleButton.label.rectTransform.offsetMax = new Vector2(-40f, 0f);
            var ic = UiFactory.CreateImage("Icon", s.doubleButton.transform, Color.white); ic.sprite = IconLibrary.Get(IconId.VideoCoins); ic.enabled = ic.sprite != null; ic.raycastTarget = false; ic.preserveAspect = true;
            UiFactory.Place(ic.rectTransform, LM, MID, new Vector2(88f, 6f), new Vector2(112f, 112f));
            s.doubleButton.icon = ic;

            s.homeButton = KitFactory.Button(t, "Home", s.content, "", ButtonVariant.Blue, SmallButtonSize, UiIcon.Home, null, false);
            s.homeButton.icon.rectTransform.sizeDelta = new Vector2(72f, 72f);
            UiFactory.Place((RectTransform)s.homeButton.transform, TL, TL, new Vector2(HomePosition.x, -HomePosition.y), SmallButtonSize);
            s.retryButton = KitFactory.Button(t, "Retry", s.content, "", ButtonVariant.Blue, SmallButtonSize, UiIcon.Retry, null, false);
            s.retryButton.icon.rectTransform.sizeDelta = new Vector2(72f, 72f);
            UiFactory.Place((RectTransform)s.retryButton.transform, TL, TL, new Vector2(RetryPosition.x, -RetryPosition.y), SmallButtonSize);
            s.nextButton = KitFactory.Button(t, "Next", s.content, "NEXT", ButtonVariant.Green, NextSize, UiIcon.None, null, true);
            UiFactory.Place((RectTransform)s.nextButton.transform, TL, TL, new Vector2(NextPosition.x, -NextPosition.y), NextSize);
            s.nextButton.label.fontSize = 56; s.nextButton.label.fontSizeMax = 56; s.nextButton.label.fontStyle = FontStyles.Bold | FontStyles.Italic | FontStyles.UpperCase;
            s.nextButton.label.rectTransform.offsetMin = new Vector2(40f, 0f); s.nextButton.label.rectTransform.offsetMax = new Vector2(-96f, 0f);
            var chev = UiFactory.CreateImage("Chevron", s.nextButton.transform, Color.white); chev.sprite = t.Icon(UiIcon.Next); chev.raycastTarget = false; chev.preserveAspect = true;
            UiFactory.Place(chev.rectTransform, RM, MID, new Vector2(-82f, 4f), new Vector2(60f, 60f));
            s.nextButton.icon = chev;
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
            for (int i = 0; i < 3; i++) { bool on = i < _earned; stars[i].sprite = on ? LevelCompleteArt.Load().starOn : LevelCompleteArt.Load().starOff; starGlows[i].gameObject.SetActive(on); sparkles[i].gameObject.SetActive(false); }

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
            bool running = Advance(dt);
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
                SetScale(rt, sc);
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
            doubleButton.label.color = used ? new Color(0.12f, 0.16f, 0.26f) : new Color(0.2f, 0.08f, 0f);   // readable on the grey disabled face
            if (doubleButton.icon != null) doubleButton.icon.color = used ? new Color(0.7f, 0.7f, 0.75f, 1f) : Color.white;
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

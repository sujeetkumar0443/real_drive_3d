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
    /// Flow step 11: LEVEL FAILED. Same panel as Level Complete with a red banner, three empty stars that drop in (0.3 s), a headline by reason, the "YOU DELIVERED n OF m" line, four statistic rows (coins count up),
    /// the gold WATCH AD TO CONTINUE button (rewarded ad through <see cref="IRewardedAdService"/>, once per failure, hidden without an ad service), HOME / RETRY under the panel and one square ad to the right.
    /// Reuses <see cref="LevelCompleteArt"/> (empty star, stat row, red banner). Shimmer: only RETRY and WATCH AD TO CONTINUE. One canvas, no layout groups. The only per-frame work is the intro animation
    /// (the component switches itself off when it is over) and the fake-ad wait; numbers go through TMP's allocation-free SetText.
    /// </summary>
    public sealed class LevelFailedScreen : UIScreen
    {
        // ---- reference layout (1920x1080, top-left origin)
        public static readonly Vector2 PanelPosition = new Vector2(40f, 80f), PanelSize = new Vector2(800f, 800f);
        public static readonly Vector2 BannerPosition = new Vector2(160f, 46f), BannerSize = new Vector2(560f, 100f);
        public static readonly Vector2 SideStarSize = new Vector2(170f, 170f), CentreStarSize = new Vector2(210f, 210f);
        public const float HeadlineY = 372f, SubLineY = 436f;   // top of the text boxes
        public static readonly Vector2 RowSize = new Vector2(660f, 54f);
        public const float RowX = 110f, RowTop = 502f, RowPitch = 62f;
        public static readonly Vector2 ContinueSize = new Vector2(600f, 80f);
        public static readonly Vector2 ContinuePosition = new Vector2(140f, PanelPosition.y + PanelSize.y - 100f);   // PanelBottom - 100
        public const float ButtonsTop = 900f;
        public static readonly Vector2 HomePosition = new Vector2(40f, ButtonsTop), RetryPosition = new Vector2(280f, ButtonsTop);
        public static readonly Vector2 HomeSize = new Vector2(150f, 100f), RetrySize = new Vector2(560f, 100f);
        public static readonly Vector2 AdPosition = new Vector2(970f, 125f);

        // ---- animation
        public const float DropSeconds = 0.3f, DropStagger = 0.05f, DropDistance = 70f, CountSeconds = 0.6f;

        public RectTransform content;
        public Image panel, banner;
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

        static readonly Vector2 TL = new Vector2(0f, 1f), MID = new Vector2(0.5f, 0.5f), LM = new Vector2(0f, 0.5f), RM = new Vector2(1f, 0.5f);
        static readonly Color Gold = new Color(1f, 0.82f, 0.2f), Brown = new Color(0.2f, 0.08f, 0f), DarkRed = new Color(0.36f, 0.02f, 0.06f), Label = new Color(0.9f, 0.95f, 1f);

        public LevelResult Result => _result;
        public FailReason Reason => _reason;
        public int ShimmerCount => GetComponentsInChildren<UIShimmer>(true).Length;
        public int CoinsShown => _lastShown;
        public bool ContinueVisible => continueButton != null && continueButton.gameObject.activeSelf;
        public bool AdPending => _adPending;
        public bool Animating => _t < DropEnd || _t < CountEnd;
        static float DropEnd => 2 * DropStagger + DropSeconds;
        static float CountEnd => DropSeconds + CountSeconds;

        public static Vector2 StarCentre(int i) => i == 1 ? new Vector2(440f, 262f) : new Vector2(i == 0 ? 270f : 610f, 290f);
        public static Vector2 StarSizeOf(int i) => i == 1 ? CentreStarSize : SideStarSize;
        public static float StarAngle(int i) => i == 0 ? 8f : i == 2 ? -8f : 0f;
        public static float RowY(int i) => RowTop + i * RowPitch;

        // ------------------------------------------------------------------ pure animation rules (tested)
        static float EaseOut(float k) { k = Mathf.Clamp01(k); return 1f - (1f - k) * (1f - k); }

        /// <summary>Progress 0..1 of star `i` dropping in at time `t` (each star starts <see cref="DropStagger"/> after the one before and takes <see cref="DropSeconds"/>).</summary>
        public static float DropProgress(int i, float t) => Mathf.Clamp01((t - i * DropStagger) / DropSeconds);

        /// <summary>The coins value `t` seconds after the screen opened: waits for the stars (<see cref="DropSeconds"/>), then counts up over <see cref="CountSeconds"/>.</summary>
        public static int CountValue(int to, float t) => Mathf.RoundToInt(to * EaseOut((t - DropSeconds) / CountSeconds));

        // ------------------------------------------------------------------ build
        public static LevelFailedScreen Build(UITheme t, Transform parent)
        {
            var art = LevelCompleteArt.Load();
            if (art == null || art.starOff == null || art.row == null || art.bannerRed == null) throw new System.InvalidOperationException("Level result art missing: run Real Drive > UI > Build Level Complete Screen and Build Level Failed Screen first.");
            var root = UiFactory.CreateRect("LevelFailedScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<LevelFailedScreen>();

            s.BindBackground(UIBackground.Build(root, BackgroundId.LevelFailed, t.backgroundGradient));   // default 35% overlay + vignette
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();
            s.content = UiFactory.CreateRect("Content", layout); UiFactory.Place(s.content, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1920f, 1080f));

            s.panel = KitFactory.Panel(t, "Panel", s.content, PanelSize);
            s.panel.color = new Color(0.8f, 1f, 0.72f, 0.98f);   // same steel blue as Level Complete
            UiFactory.Place(s.panel.rectTransform, TL, TL, PanelPosition * new Vector2(1f, -1f), PanelSize);

            for (int i = 0; i < 3; i++)
            {
                var c = StarCentre(i); var size = StarSizeOf(i); s._starHome[i] = new Vector2(c.x, -c.y);
                var st = UiFactory.CreateImage("Star" + i, s.content, Color.white); st.sprite = art.starOff; st.raycastTarget = false; st.preserveAspect = true;
                UiFactory.Place(st.rectTransform, TL, MID, s._starHome[i], size); st.rectTransform.localEulerAngles = new Vector3(0f, 0f, StarAngle(i));
                s.stars[i] = st;
            }

            s.headline = KitFactory.Text(t, "Headline", s.content, "TIME IS UP!", 52, TextAlignmentOptions.Center, false, Color.white);
            s.headline.fontStyle = FontStyles.Italic | FontStyles.UpperCase | FontStyles.Bold; s.headline.enableAutoSizing = true; s.headline.fontSizeMax = 52; s.headline.fontSizeMin = 34;
            UiFactory.Place(s.headline.rectTransform, TL, TL, new Vector2(80f, -HeadlineY), new Vector2(720f, 64f));
            s.subLine = KitFactory.Text(t, "SubLine", s.content, "", 28, TextAlignmentOptions.Center, false, Label);
            s.subLine.fontStyle = FontStyles.UpperCase; s.subLine.enableAutoSizing = true; s.subLine.fontSizeMax = 28; s.subLine.fontSizeMin = 20;
            UiFactory.Place(s.subLine.rectTransform, TL, TL, new Vector2(70f, -SubLineY), new Vector2(740f, 40f));

            BuildRows(t, art, s);
            BuildButtons(t, s);

            s.banner = UiFactory.CreateImage("Banner", s.content, Color.white); s.banner.sprite = art.bannerRed; s.banner.raycastTarget = false;
            UiFactory.Place(s.banner.rectTransform, TL, TL, BannerPosition * new Vector2(1f, -1f), BannerSize);
            s.bannerText = KitFactory.Text(t, "Title", s.banner.transform, "LEVEL FAILED", 54, TextAlignmentOptions.Center, false, Color.white);
            s.bannerText.fontStyle = FontStyles.Italic | FontStyles.UpperCase | FontStyles.Bold; s.bannerText.enableAutoSizing = true; s.bannerText.fontSizeMax = 54; s.bannerText.fontSizeMin = 36;
            s.bannerText.outlineColor = DarkRed; s.bannerText.outlineWidth = 0.3f;
            UiFactory.Stretch(s.bannerText.rectTransform); s.bannerText.rectTransform.offsetMin = new Vector2(40f, 6f); s.bannerText.rectTransform.offsetMax = new Vector2(-40f, 0f);

            s.adSlot = AdSlot.Build(t, s.content, AdSlotType.MediumRectangle, AdPlacement.MrecLevelFailed);
            UiFactory.Place(s.adSlot.Rect, TL, TL, AdPosition * new Vector2(1f, -1f), AdSlot.MediumRectangleSize);
            s.toast = ToastView.Build(t, safe); s.adSlot.blockers = new[] { s.toast.gameObject };
            s.fit.targets = new[] { s.content };
            return s;
        }

        static TextMeshProUGUI BuildRow(UITheme t, LevelCompleteArt art, LevelFailedScreen s, int index, string label, Color valueColor, bool gold)
        {
            var row = UiFactory.CreateImage("Row" + index, s.content, Color.white); row.sprite = art.row; row.raycastTarget = false;
            UiFactory.Place(row.rectTransform, TL, TL, new Vector2(RowX, -RowY(index)), RowSize);
            var l = KitFactory.Text(t, "Label", row.transform, label, 32, TextAlignmentOptions.Left, false, Label);
            l.fontStyle = FontStyles.Bold | FontStyles.Italic | FontStyles.UpperCase; l.enableAutoSizing = true; l.fontSizeMax = 32; l.fontSizeMin = 24;
            UiFactory.Place(l.rectTransform, LM, LM, new Vector2(26f, 1f), new Vector2(380f, 48f));
            var v = KitFactory.Text(t, "Value", row.transform, "", 42, TextAlignmentOptions.Right, gold, valueColor);
            v.fontStyle = FontStyles.Bold | FontStyles.Italic; v.enableAutoSizing = true; v.fontSizeMax = 42; v.fontSizeMin = 28;
            if (gold) { v.outlineColor = Brown; v.outlineWidth = 0.25f; }
            UiFactory.Place(v.rectTransform, RM, RM, new Vector2(-24f, 1f), new Vector2(220f, 50f));
            return v;
        }

        static void BuildRows(UITheme t, LevelCompleteArt art, LevelFailedScreen s)
        {
            s.passengersValue = BuildRow(t, art, s, 0, "PASSENGERS DELIVERED", Color.white, false);
            s.timeValue = BuildRow(t, art, s, 1, "TIME", Color.white, false);
            s.moodValue = BuildRow(t, art, s, 2, "PASSENGER MOOD", Color.white, false);
            s.coinsValue = BuildRow(t, art, s, 3, "COINS EARNED", Gold, true);
            var coinRow = s.coinsValue.transform.parent;
            s.coinIcon = UiFactory.CreateImage("Coin", coinRow, Color.white); s.coinIcon.sprite = IconLibrary.Get(IconId.Coin); s.coinIcon.enabled = s.coinIcon.sprite != null; s.coinIcon.raycastTarget = false; s.coinIcon.preserveAspect = true;
            UiFactory.Place(s.coinIcon.rectTransform, RM, RM, new Vector2(-190f, 0f), new Vector2(46f, 46f));
        }

        static void BuildButtons(UITheme t, LevelFailedScreen s)
        {
            s.continueButton = KitFactory.Button(t, "Continue", s.content, "WATCH AD TO CONTINUE", ButtonVariant.Yellow, ContinueSize, UiIcon.None, null, true);
            UiFactory.Place((RectTransform)s.continueButton.transform, TL, TL, new Vector2(ContinuePosition.x, -ContinuePosition.y), ContinueSize);
            var lb = s.continueButton.label; lb.color = Brown; lb.outlineWidth = 0f; lb.fontStyle = FontStyles.Bold | FontStyles.Italic | FontStyles.UpperCase;
            lb.enableAutoSizing = true; lb.fontSize = 34; lb.fontSizeMax = 34; lb.fontSizeMin = 22;
            lb.rectTransform.offsetMin = new Vector2(150f, 0f); lb.rectTransform.offsetMax = new Vector2(-50f, 0f);
            var ic = UiFactory.CreateImage("Icon", s.continueButton.transform, Color.white); ic.sprite = IconLibrary.Get(IconId.VideoCoins); ic.enabled = ic.sprite != null; ic.raycastTarget = false; ic.preserveAspect = true;
            UiFactory.Place(ic.rectTransform, LM, MID, new Vector2(82f, 4f), new Vector2(92f, 92f));
            s.continueButton.icon = ic;

            s.homeButton = KitFactory.Button(t, "Home", s.content, "", ButtonVariant.Blue, HomeSize, UiIcon.Home, null, false);
            s.homeButton.icon.rectTransform.sizeDelta = new Vector2(72f, 72f);
            UiFactory.Place((RectTransform)s.homeButton.transform, TL, TL, new Vector2(HomePosition.x, -HomePosition.y), HomeSize);
            s.retryButton = KitFactory.Button(t, "Retry", s.content, "RETRY", ButtonVariant.Green, RetrySize, UiIcon.Retry, null, true);
            UiFactory.Place((RectTransform)s.retryButton.transform, TL, TL, new Vector2(RetryPosition.x, -RetryPosition.y), RetrySize);
            s.retryButton.label.fontSize = 60; s.retryButton.label.fontSizeMax = 60; s.retryButton.label.fontStyle = FontStyles.Bold | FontStyles.Italic | FontStyles.UpperCase;
            s.retryButton.icon.rectTransform.sizeDelta = new Vector2(68f, 68f);
            s.retryButton.icon.rectTransform.anchorMin = s.retryButton.icon.rectTransform.anchorMax = MID; s.retryButton.icon.rectTransform.pivot = MID;
            s.retryButton.icon.rectTransform.anchoredPosition = new Vector2(-150f, 4f);
            s.retryButton.label.rectTransform.offsetMin = new Vector2(60f, 0f); s.retryButton.label.rectTransform.offsetMax = new Vector2(-40f, 0f);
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
            bool running = Advance(dt);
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

using RealDrive.Core;
using RealDrive.Levels;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Flow step 6: the 7-day login reward in the slanted night-taxi style (PROMPT_74, Documentation/NewUI/ref_04). Seven day cards and CLAIM; the coin balance top right. No ad. CLAIM pays through <see cref="DailyRewardService"/> and opens the
    /// "YOUR REWARD" popup while coins fly to the balance; OK marks the card claimed and, when the flow brought the player here, continues to the Main Menu. Shimmer: the TODAY card and CLAIM only (at most 2). BACK / Android back = Main Menu.
    /// PROMPT_54: the Main Menu shows the same prefab as a pop-up over itself (<see cref="OpenOver"/>); there BACK and OK close it. While nothing can be claimed the subtitle counts down to the next reward.
    /// </summary>
    public sealed class DailyRewardScreen : UIScreen
    {
        public const string ClaimedLabel = "COME BACK TOMORROW", Subtitle = "LOG IN EVERY DAY FOR BIGGER REWARDS";

        /// <summary>The page block with the cards and CLAIM.</summary>
        public RectTransform panel;
        public DailyCardView[] cards = new DailyCardView[DailyRewardService.Days];
        public UIButton claimButton, backButton;
        public RewardPopup popup;
        public DesignFit fit;
        public TextMeshProUGUI titleText, subtitleText, coinsText;
        public RectTransform coinsChip;
        public SlantCoinFly coinFly;
        public SlantFx fx;

        DailyRewardService _daily;
        ISceneLoader _loader;
        System.Func<int> _balance;
        [SerializeField] UITheme _theme;   // set by Build; serialized (Bind still falls back to UITheme.Load())
        bool _bound, _wired;
        System.Action _closed;   // set when it is a pop-up over the Main Menu
        float _tick; string _shownSubtitle;

        public bool PopupOpen => popup != null && popup.IsOpen;

        static readonly Vector2 TL = new Vector2(0f, 1f), TR = Vector2.one, MID = new Vector2(0.5f, 0.5f), BC = new Vector2(0.5f, 0f);

        public static DailyRewardScreen Build(UITheme t, Transform parent)
        {
            var art = SlantArt.Need();
            var root = UiFactory.CreateRect("DailyRewardScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<DailyRewardScreen>(); s._theme = t; s.fx = root.gameObject.AddComponent<SlantFx>();

            s.BindBackground(SlantKit.Background(t, root, BackgroundId.SharedRoad, art.menuBackgroundBlur, false));
            SlantKit.Shade(root, art.dailyShade); SlantKit.Particles(art, root, 0.8f);
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();
            s.panel = SlantPage.Block("Content", layout);

            s.titleText = SlantPage.Title(art, s.fx, s.panel, "DAILY REWARD", 30f);
            s.subtitleText = SlantPage.Line(art, "Subtitle", s.panel, Subtitle, 268f, 124f, 1000f, 34f, 24f, SlantKit.Gold, 5f); s.subtitleText.font = art.bold; s.fx.Slide(s.subtitleText.rectTransform, 0.3f, 0f, -38f);

            for (int d = 1; d <= DailyRewardService.Days; d++)
            {
                var c = DailyCardView.Build(t, art, s.panel, d); int col = (d - 1) % 4, row = (d - 1) / 4;
                var rt = (RectTransform)c.transform; SlantKit.Put(rt, d == DailyRewardService.FreeCarDay ? 774f : 150f + 312f * col, 190f + 250f * row, c.IsWide ? DailyCardView.WideWidth : DailyCardView.Width, DailyCardView.Height);
                s.fx.Slide(rt, 0.4f + 0.09f * (d - 1), 0f, -100f); s.cards[d - 1] = c;
            }

            s.claimButton = SlantKit.GoldButton(art, "Claim", s.panel, "CLAIM", TL, 543f, 722f, 450f, 100f, 60f, 24f);
            var claim = s.claimButton.label; claim.enableAutoSizing = true; claim.fontSizeMax = claim.fontSize; claim.fontSizeMin = 24f; claim.margin = new Vector4(44f, 0f, 44f, 0f);   // "COME BACK TOMORROW" is smaller than "CLAIM"
            SlantKit.MainSweep(t, s.claimButton, art.gold, 24f, 200f, 2.6f, 0.75f, 0.6f, 0f);
            s.fx.Slide((RectTransform)s.claimButton.transform, 1.2f, 0f, -250f);

            s.backButton = SlantKit.BackChip(t, art, layout, 44f, 30f, 96f, 66f); s.fit.targets = new[] { s.panel, (RectTransform)s.backButton.transform };
            s.popup = RewardPopup.Build(t, root);

            // the balance lies above the popup's dark layer: it counts up while the reward is shown
            var above = UiFactory.CreateRect("Balance", root); UiFactory.Stretch(above); above.gameObject.AddComponent<SafeAreaFitter>();
            var chip = SlantKit.ValueChip(t, art, above, "CoinsChip", 44f, 30f, 250f, 66f, art.coin, 44f, 3f, out s.coinsText); s.coinsChip = chip.rectTransform;
            s.coinFly = above.gameObject.AddComponent<SlantCoinFly>(); s.coinFly.amount = s.coinsText; s.coinFly.target = chip.rectTransform; s.coinFly.coins = new Image[10];
            for (int i = 0; i < 10; i++) { var coin = SlantKit.Pic("Fly" + i, above, art.coin); UiFactory.Place(coin.rectTransform, MID, MID, Vector2.zero, new Vector2(65f, 65f)); coin.enabled = false; s.coinFly.coins[i] = coin; }
            s.coinFly.enabled = false;
            SlantKit.Finish(s.fx, 0.4f);
            return s;
        }

        /// <summary>Shows the saved prefab over the Main Menu; the screen's own picture covers the menu and a layer under it keeps touches away. `closed` runs after it is gone. `balance`: the saved coins, shown top right.</summary>
        public static DailyRewardScreen OpenOver(DailyRewardScreen prefab, Transform menu, DailyRewardService daily, System.Action closed, System.Func<int> balance = null)
        {
            var s = Instantiate(prefab, menu, false); s.name = "DailyRewardPopup"; UiFactory.Stretch((RectTransform)s.transform); s.transform.SetAsLastSibling(); s._closed = closed ?? (() => { });
            var dim = UiFactory.CreateImage("Dim", s.transform, Color.clear); UiFactory.Stretch(dim.rectTransform); dim.raycastTarget = true; dim.transform.SetAsFirstSibling();
            s.Bind(daily, null, balance); s.fit.Apply(); return s;
        }

        bool ClosePopup()
        {
            if (_closed == null) return false;
            var closed = _closed; gameObject.SetActive(false); if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject); closed(); return true;
        }

        void Update()
        {
            if (_daily == null) return;
            _tick -= Time.unscaledDeltaTime; if (_tick > 0f) return; _tick = 0.25f;
            if (!PopupOpen && _daily.Peek().claimable != claimButton.Interactable) Refresh(); else ShowSubtitle();
        }

        void ShowSubtitle()
        {
            string text = _daily.Peek().claimable ? Subtitle : DailyRewardService.CountdownText(_daily.TimeToNext);
            if (text != _shownSubtitle) { _shownSubtitle = text; subtitleText.text = text; }
        }

        public void Bind(DailyRewardService daily, ISceneLoader loader, System.Func<int> balance = null)
        {
            _daily = daily; _loader = loader; _balance = balance; _bound = true;
            if (_theme == null) _theme = UITheme.Load();   // _theme is set only by Build(); a screen loaded from the saved scene/prefab has none (same as SettingsScreen.Bind)
            var st = daily.Peek();
            cards[st.day - 1].AddShimmer(_theme);   // the single TODAY sweep (CLAIM has the other one)
            coinsChip.gameObject.SetActive(balance != null); if (balance != null) coinFly.Set(balance());
            Wire(); Refresh();
        }

        void Wire()
        {
            if (_wired) return; _wired = true;
            claimButton.Clicked += () => Claim();
            backButton.Clicked += () => GoBack();
            popup.OnOk = CloseReward;
        }

        void Start()
        {
            if (!_bound)
            {
                var gs = GameServices.Instance;
                if (gs == null) { SceneManager.LoadScene(SceneNames.Bootstrap); return; }
                gs.TryGet(out ISceneLoader loader); gs.TryGet(out ISaveService save); var profiles = gs.Get<ProfileService>();
                if (!profiles.HasCurrent) { LoadingFlow.Go(loader, SceneNames.Profile); return; }
                var progress = new ProgressStore(save, profiles.CurrentProgressKey);
                Bind(new DailyRewardService(save, profiles.CurrentId, null, progress.AddCoins), loader, () => progress.Coins);
            }
            UiFactory.EnsureEventSystem();
            var mgr = FindAnyObjectByType<UIScreenManager>();
            if (mgr != null && mgr.Count == 0) mgr.Push(this, true);
            Sfx.Play(SfxId.UiOpen, 0.7f);
        }

        public override void OnShown() { if (_bound) Refresh(); }

        /// <summary>Card states from the service: days before today's are claimed, today's is TODAY (or claimed once taken), the rest upcoming. CLAIM greys out with "COME BACK TOMORROW".</summary>
        public void Refresh()
        {
            if (_daily == null) return;
            ShowSubtitle();
            var st = _daily.Peek();
            for (int d = 1; d <= DailyRewardService.Days; d++)
                cards[d - 1].SetState(d < st.day ? DayState.Claimed : d == st.day ? (st.claimedToday ? DayState.Claimed : DayState.Today) : DayState.Upcoming);
            claimButton.label.text = st.claimable ? "CLAIM" : ClaimedLabel;
            claimButton.Interactable = st.claimable;
        }

        /// <summary>CLAIM: pays the reward (coins are in the profile at once) and opens the popup. False when nothing is claimable.</summary>
        public bool Claim()
        {
            if (_daily == null || PopupOpen) return false;
            var st = _daily.Peek(); if (!st.claimable) return false;
            int before = _balance != null ? _balance() : 0;
            int paid = _daily.Claim(); if (paid <= 0) return false;
            claimButton.Interactable = false;
            popup.Show(paid, st.FreeCar);
            if (_balance != null) coinFly.Play(popup.bag.rectTransform, before, _balance());
            Sfx.Play(SfxId.Coin);
            return true;
        }

        /// <summary>OK on the popup: the card becomes claimed; over the Main Menu the whole pop-up closes; when the flow brought the player here the Main Menu follows.</summary>
        void CloseReward()
        {
            if (_balance != null) coinFly.Set(_balance());
            Refresh(); if (ClosePopup()) return;
            if (!DailyFlow.OpenedFromMenu) LoadingFlow.Go(_loader, SceneNames.MainMenu);
        }

        public bool GoBack() { Sfx.Play(SfxId.UiClose, 0.7f); if (ClosePopup()) return true; return LoadingFlow.Go(_loader, SceneNames.MainMenu); }

        /// <summary>Android back: while the popup is open it is OK, otherwise BACK to the Main Menu. Always consumed.</summary>
        public override bool OnBack()
        {
            if (PopupOpen) { popup.Close(); return true; }
            GoBack(); return true;
        }
    }
}

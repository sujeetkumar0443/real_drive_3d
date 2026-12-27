using RealDrive.Core;
using RealDrive.Levels;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Flow step 6: the 7-day login reward. Right glass panel with seven day cards, CLAIM (500x92). No ad. CLAIM pays through <see cref="DailyRewardService"/> and opens the
    /// "YOUR REWARD" popup; OK marks the card claimed and, when the flow brought the player here, continues to the Main Menu. Shimmer: the TODAY card and CLAIM only (at most 2). BACK / Android back = Main Menu.
    /// PROMPT_54: the Main Menu shows the same prefab as a pop-up over itself (<see cref="OpenOver"/>); there BACK and OK close it. While nothing can be claimed the subtitle counts down to the next reward.
    /// Static layout, no layout groups, one canvas; per-frame code: the short count-up in the popup and the countdown (four checks a second).
    /// </summary>
    public sealed class DailyRewardScreen : UIScreen
    {
        public static readonly Vector2 PanelSize = new Vector2(1180f, 860f);
        public const float CardGap = 33f, GridLeft = 40f, GridTop = 178f;
        public const string ClaimedLabel = "COME BACK TOMORROW", Subtitle = "LOG IN EVERY DAY FOR BIGGER REWARDS!";

        public RectTransform panel;
        public DailyCardView[] cards = new DailyCardView[DailyRewardService.Days];
        public UIButton claimButton, backButton;
        public RewardPopup popup;
        public DesignFit fit;
        public TextMeshProUGUI titleText, subtitleText;

        DailyRewardService _daily;
        ISceneLoader _loader;
        [SerializeField] UITheme _theme;   // set by Build; serialized (Bind still falls back to UITheme.Load())
        bool _bound, _wired;
        System.Action _closed;   // set when it is a pop-up over the Main Menu
        float _tick; string _shownSubtitle;

        public bool PopupOpen => popup != null && popup.IsOpen;

        public static Vector2 CardPosition(int day)
        {
            int i = day - 1, col = i % 4, row = i / 4;
            return new Vector2(GridLeft + col * (DailyCardView.Size + CardGap), -(GridTop + row * (DailyCardView.Size + CardGap)));
        }

        public static DailyRewardScreen Build(UITheme t, Transform parent)
        {
            var art = RewardArt.Load(); var panelArt = CountryArt.Load();
            if (art == null || art.dayBlue == null || panelArt == null || panelArt.panel == null) throw new System.InvalidOperationException("RewardArt / CountryArt missing: run Real Drive > UI > Build Daily Reward Screen first.");
            var root = UiFactory.CreateRect("DailyRewardScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<DailyRewardScreen>(); s._theme = t;

            s.BindBackground(UIBackground.Build(root, BackgroundId.SharedRoad, t.backgroundGradient));
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();

            var pr = UiFactory.CreateImage("Panel", layout, Color.white); pr.sprite = panelArt.panel; pr.type = Image.Type.Sliced; pr.raycastTarget = true;
            s.panel = pr.rectTransform;
            UiFactory.Place(s.panel, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -140f), PanelSize);
            UiPanels.TitleBlock(t, s.panel, PanelSize.x, "DAILY REWARD", Subtitle, out s.titleText, out s.subtitleText);

            for (int d = 1; d <= DailyRewardService.Days; d++)
            {
                var c = DailyCardView.Build(t, art, s.panel, d);
                var rt = (RectTransform)c.transform; var p = CardPosition(d);
                if (d == DailyRewardService.FreeCarDay) p = new Vector2(GridLeft + 2 * (DailyCardView.Size + CardGap), -(GridTop + (DailyCardView.Size + CardGap)));
                rt.anchoredPosition = p; s.cards[d - 1] = c;
            }

            s.claimButton = KitFactory.Button(t, "Claim", s.panel, "CLAIM", ButtonVariant.Green, new Vector2(500f, 92f), UiIcon.Coin);
            UiFactory.Place((RectTransform)s.claimButton.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(500f, 92f));
            var dark = new Color(0.02f, 0.10f, 0.07f); s.claimButton.label.color = dark; s.claimButton.label.outlineWidth = 0f;
            s.claimButton.label.fontStyle = FontStyles.Bold | FontStyles.Italic; s.claimButton.label.fontSizeMax = 56; s.claimButton.label.fontSize = 56;

            s.backButton = KitFactory.Button(t, "Back", layout, "BACK", ButtonVariant.Red, new Vector2(270f, t.buttonHeight), UiIcon.Back, null, false);
            UiFactory.Place((RectTransform)s.backButton.transform, Vector2.zero, Vector2.zero, new Vector2(40f, 34f), new Vector2(270f, t.buttonHeight));

            s.fit.targets = new[] { s.panel };
            s.popup = RewardPopup.Build(t, panelArt, root);
            var yes = s.popup.okButton; if (yes.shimmer != null) { /* none by construction */ }
            return s;
        }

        /// <summary>Shows the saved prefab over the Main Menu: a dark layer instead of the picture, which also keeps touches away from the menu. `closed` runs after it is gone.</summary>
        public static DailyRewardScreen OpenOver(DailyRewardScreen prefab, Transform menu, DailyRewardService daily, System.Action closed)
        {
            var s = Instantiate(prefab, menu, false); s.name = "DailyRewardPopup"; UiFactory.Stretch((RectTransform)s.transform); s.transform.SetAsLastSibling(); s._closed = closed ?? (() => { });
            if (s.background != null) s.background.gameObject.SetActive(false);
            var dim = UiFactory.CreateImage("Dim", s.transform, new Color(0f, 0.02f, 0.06f, 0.92f)); UiFactory.Stretch(dim.rectTransform); dim.raycastTarget = true; dim.transform.SetAsFirstSibling();
            s.Bind(daily, null); s.fit.Apply(); return s;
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

        public void Bind(DailyRewardService daily, ISceneLoader loader)
        {
            _daily = daily; _loader = loader; _bound = true;
            if (_theme == null) _theme = UITheme.Load();   // _theme is set only by Build(); a screen loaded from the saved scene/prefab has none (same as SettingsScreen.Bind)
            var st = daily.Peek();
            cards[st.day - 1].AddShimmer(_theme);   // the single TODAY sweep (CLAIM has the other one)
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
                Bind(new DailyRewardService(save, profiles.CurrentId, null, progress.AddCoins), loader);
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
            if (claimButton.icon != null) claimButton.icon.gameObject.SetActive(st.claimable);
            var lr = claimButton.label.rectTransform; lr.offsetMin = new Vector2(st.claimable ? 104f : 40f, 0f);
        }

        /// <summary>CLAIM: pays the reward (coins are in the profile at once) and opens the popup. False when nothing is claimable.</summary>
        public bool Claim()
        {
            if (_daily == null || PopupOpen) return false;
            var st = _daily.Peek(); if (!st.claimable) return false;
            int paid = _daily.Claim(); if (paid <= 0) return false;
            claimButton.Interactable = false;
            popup.Show(paid, st.FreeCar);
            Sfx.Play(SfxId.Coin);
            return true;
        }

        /// <summary>OK on the popup: the card becomes claimed; over the Main Menu the whole pop-up closes; when the flow brought the player here the Main Menu follows.</summary>
        void CloseReward()
        {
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

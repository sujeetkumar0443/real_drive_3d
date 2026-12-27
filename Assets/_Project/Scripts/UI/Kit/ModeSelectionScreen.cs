using RealDrive.Levels;
using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Flow step 8: SELECT MODE. Three cards (TAXI MISSIONS, FREE ROAM, CHALLENGES) over the MenuHero background, BACK, the coins pill and one bottom banner ad (<see cref="AdSlot"/>).
    /// Everything lives in one 1920x1080 "Content" block that <see cref="DesignFit"/> shrinks on wider phones. CHALLENGES is locked below level <see cref="ModeSelectionFlow.ChallengesUnlockLevel"/>.
    /// Shimmer: only the TAXI MISSIONS PLAY pill. Static layout, one canvas, no layout groups, no per-frame code of its own.
    /// </summary>
    public sealed class ModeSelectionScreen : UIScreen
    {
        public static readonly Vector2 CardSize = new Vector2(520f, 640f), PlaySize = new Vector2(340f, 86f);
        public static readonly Vector2 BackSize = new Vector2(168f, 76f), BackPos = new Vector2(17f, 35f);   // same place as on Level Selection
        public static readonly Vector2 WindowSize = new Vector2(476f, 300f);
        /// <summary>The picture is masked this far inside the window, under the border drawn on top.</summary>
        public const float PictureInset = 3f;
        public const float CardGap = 60f, CardsTop = 190f;
        public static readonly Vector2 BannerPosition = new Vector2(475f, 926f);   // room for 960x150 (360 dp); the cards end at y830 -> 97 px gap (AdSlot.MinButtonGap = 90)
        /// <summary>Messages appear above the banner.</summary>
        public const float ToastBottom = 170f;
        public const string ComingSoon = "COMING SOON";

        public RectTransform content, cardsRoot;
        public ModeCardView[] cards = new ModeCardView[3];
        public UIButton backButton;
        public TextMeshProUGUI titleText, coinsText;
        public AdSlot bottomBanner;
        public ToastView toast;
        public DesignFit fit;

        ProfileService _profiles; ISaveService _save; ISceneLoader _loader;
        bool _bound, _wired;

        public int Level { get; private set; } = 1;
        public ModeCardView Card(GameMode m) => cards[(int)m];
        public bool ChallengesLocked => !ModeSelectionFlow.IsUnlocked(GameMode.Challenges, Level);
        public int ShimmerCount => GetComponentsInChildren<UIShimmer>(true).Length;

        static readonly Vector2 TL = new Vector2(0f, 1f), TR = new Vector2(1f, 1f), TC = new Vector2(0.5f, 1f), BC = new Vector2(0.5f, 0f), MID = new Vector2(0.5f, 0.5f), BottomLeft = Vector2.zero;
        static readonly Color Brown = new Color(0.2f, 0.08f, 0f), Gold = new Color(1f, 0.82f, 0.2f), Navy = new Color(0.02f, 0.05f, 0.16f);

        public static Vector2 CardPosition(int i) => new Vector2(i * (CardSize.x + CardGap), 0f);

        public static ModeSelectionScreen Build(UITheme t, Transform parent)
        {
            var art = ModeArt.Load(); var menu = MenuArt.Load();
            if (art == null || art.card == null || art.taxi == null || menu == null) throw new System.InvalidOperationException("ModeArt / MenuArt missing: run Real Drive > UI > Build Mode Selection Screen first.");
            var root = UiFactory.CreateRect("ModeSelectionScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<ModeSelectionScreen>();

            s.BindBackground(UIBackground.Build(root, BackgroundId.MenuHero, t.backgroundGradient));   // car stays visible between / behind the cards in the picture: no horizontal shift
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();
            s.content = UiFactory.CreateRect("Content", layout); UiFactory.Place(s.content, TC, TC, Vector2.zero, new Vector2(1920f, 1080f));

            BuildTopBar(t, art, menu, s);

            s.cardsRoot = UiFactory.CreateRect("Cards", s.content);
            UiFactory.Place(s.cardsRoot, TL, TL, new Vector2(120f, -CardsTop), new Vector2(3 * CardSize.x + 2 * CardGap, CardSize.y));
            s.cards[0] = BuildCard(t, art, s.cardsRoot, GameMode.TaxiMissions, "TAXI MISSIONS", "PICK UP PASSENGERS, DRIVE THEM TO THEIR STOP, EARN COINS AND STARS.", art.taxi, art.taxi, true);
            s.cards[1] = BuildCard(t, art, s.cardsRoot, GameMode.FreeRoam, "FREE ROAM", "EXPLORE THE OPEN CITY AT YOUR OWN PACE. NO TIMER, NO RULES.", art.freeRoam, art.freeRoam, false);
            s.cards[2] = BuildCard(t, art, s.cardsRoot, GameMode.Challenges, "CHALLENGES", "SPECIAL DRIVING TESTS WITH BIG REWARDS.", art.challenges, art.challengesLocked, false);
            s.cards[2].SetLocked(true, ModeSelectionFlow.ChallengesUnlockLevel);

            s.bottomBanner = AdSlot.Build(t, s.content, AdSlotType.BottomBanner, AdPlacement.BannerMode);
            UiFactory.Place(s.bottomBanner.Rect, TL, TL, new Vector2(BannerPosition.x, -BannerPosition.y), AdSlot.BottomBannerSize);

            s.toast = ToastView.Build(t, safe); ((RectTransform)s.toast.transform).anchoredPosition = new Vector2(0f, ToastBottom);
            s.fit.targets = new[] { s.content };
            return s;
        }

        static void BuildTopBar(UITheme t, ModeArt art, MenuArt menu, ModeSelectionScreen s)
        {
            s.backButton = KitFactory.ArtButton("Back", s.content, art.btnBack, BackSize);
            UiFactory.Place((RectTransform)s.backButton.transform, TL, TL, new Vector2(BackPos.x, -BackPos.y), BackSize);

            var glow = UiFactory.CreateImage("TitleGlow", s.content, new Color(0.4f, 0.8f, 1f, 0.22f)); glow.sprite = t.glow; glow.raycastTarget = false;
            UiFactory.Place(glow.rectTransform, TL, TL, new Vector2(150f, 30f), new Vector2(640f, 190f));
            s.titleText = KitFactory.Text(t, "Title", s.content, "SELECT MODE", 84, TextAlignmentOptions.Left, true, new Color(0.78f, 0.93f, 1f));
            s.titleText.outlineColor = new Color(0.05f, 0.25f, 0.55f); s.titleText.outlineWidth = 0.18f;
            s.titleText.fontStyle = FontStyles.Italic | FontStyles.UpperCase | FontStyles.Bold;
            s.titleText.enableVertexGradient = true; s.titleText.colorGradient = new VertexGradient(new Color(0.95f, 1f, 1f), new Color(0.95f, 1f, 1f), new Color(0.35f, 0.7f, 1f), new Color(0.35f, 0.7f, 1f));
            s.titleText.enableAutoSizing = true; s.titleText.fontSizeMax = 84; s.titleText.fontSizeMin = 50;
            UiFactory.Place(s.titleText.rectTransform, TL, TL, new Vector2(185f, -22f), new Vector2(720f, 100f));

            var pill = UiFactory.CreateImage("CoinsPill", s.content, Color.white); pill.sprite = menu.coinsPill; pill.type = Image.Type.Sliced; pill.raycastTarget = false;
            UiFactory.Place(pill.rectTransform, TR, TR, new Vector2(-105f, -38f), new Vector2(280f, 65f));
            var coin = UiFactory.CreateImage("Coin", pill.transform, Color.white); coin.sprite = IconLibrary.Get(IconId.Coin); coin.enabled = coin.sprite != null; coin.raycastTarget = false; coin.preserveAspect = true;
            UiFactory.Place(coin.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(58f, 58f));
            s.coinsText = KitFactory.Text(t, "Amount", pill.transform, "0", 42, TextAlignmentOptions.Center, true, Gold);
            s.coinsText.outlineColor = Brown; s.coinsText.outlineWidth = 0.25f; s.coinsText.enableAutoSizing = true; s.coinsText.fontSizeMax = 42; s.coinsText.fontSizeMin = 26;
            UiFactory.Place(s.coinsText.rectTransform, MID, MID, new Vector2(26f, 1f), new Vector2(180f, 54f));
        }

        static ModeCardView BuildCard(UITheme t, ModeArt art, Transform parent, GameMode mode, string title, string text, Sprite picture, Sprite lockedPicture, bool shimmer)
        {
            var img = UiFactory.CreateImage(mode.ToString(), parent, Color.white); img.sprite = art.card; img.type = Image.Type.Sliced; img.raycastTarget = true;
            var rt = img.rectTransform; UiFactory.Place(rt, TL, TL, CardPosition((int)mode), CardSize);
            var v = img.gameObject.AddComponent<ModeCardView>(); v.mode = mode; v.frame = img; v.SetSprites(art, t); v.SetPictures(picture, lockedPicture);
            v.button = img.gameObject.AddComponent<UIButton>(); v.button.SetupSprites(art.card); img.type = Image.Type.Sliced;

            v.inset = UiFactory.CreateImage("Inset", rt, Color.white); v.inset.sprite = art.inset; v.inset.type = Image.Type.Sliced; v.inset.raycastTarget = false;
            UiFactory.Place(v.inset.rectTransform, TC, TC, new Vector2(0f, -22f), WindowSize);
            var window = UiFactory.CreateImage("Window", v.inset.transform, Color.white); window.sprite = art.inset; window.type = Image.Type.Sliced; window.raycastTarget = false;
            var maskSize = WindowSize - Vector2.one * (2f * PictureInset);
            UiFactory.Place(window.rectTransform, MID, MID, Vector2.zero, maskSize);
            window.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            v.icon = UiFactory.CreateImage("Picture", window.transform, Color.white); v.icon.sprite = picture; v.icon.raycastTarget = false;
            float aspect = picture.rect.width / picture.rect.height;   // cover the window and keep the picture's shape: the overflow is cut off by the mask
            var cover = new Vector2(Mathf.Max(maskSize.x, maskSize.y * aspect), Mathf.Max(maskSize.y, maskSize.x / aspect));
            UiFactory.Place(v.icon.rectTransform, MID, MID, Vector2.zero, cover);
            v.border = UiFactory.CreateImage("Border", v.inset.transform, Color.white); v.border.sprite = art.border; v.border.type = Image.Type.Sliced; v.border.raycastTarget = false;
            UiFactory.Stretch(v.border.rectTransform);

            v.title = KitFactory.Text(t, "Title", rt, title, 54, TextAlignmentOptions.Center, true);
            v.title.fontStyle = FontStyles.Bold | FontStyles.Italic; v.title.outlineWidth = 0.22f; v.title.enableAutoSizing = true; v.title.fontSizeMax = 54; v.title.fontSizeMin = 40;
            UiFactory.Place(v.title.rectTransform, TC, TC, new Vector2(0f, -340f), new Vector2(480f, 76f));
            v.description = KitFactory.Text(t, "Description", rt, text, 25, TextAlignmentOptions.Top, false, new Color(0.84f, 0.92f, 1f));
            v.description.enableAutoSizing = true; v.description.fontSizeMax = 25; v.description.fontSizeMin = 18; v.description.textWrappingMode = TextWrappingModes.Normal;
            UiFactory.Place(v.description.rectTransform, TC, TC, new Vector2(0f, -418f), new Vector2(488f, 84f));

            v.pill = UiFactory.CreateImage("Play", rt, Color.white); v.pill.sprite = t.Button(ButtonVariant.Green).normal; v.pill.type = Image.Type.Sliced; v.pill.raycastTarget = false;
            UiFactory.Place(v.pill.rectTransform, BC, BC, new Vector2(0f, 33f), PlaySize);
            if (shimmer && t.shimmerEnabled && t.shimmerStreak != null)
            {
                var mask = v.pill.gameObject.AddComponent<Mask>(); mask.showMaskGraphic = true;
                var streak = UiFactory.CreateImage("Shimmer", v.pill.transform, Color.white); streak.sprite = t.shimmerStreak; streak.raycastTarget = false;
                var sr = streak.rectTransform; sr.anchorMin = sr.anchorMax = new Vector2(0f, 0.5f); sr.pivot = MID; sr.sizeDelta = new Vector2(UIShimmer.StreakWidth, PlaySize.y);
                streak.gameObject.SetActive(false);
                v.shimmer = v.pill.gameObject.AddComponent<UIShimmer>(); v.shimmer.streak = streak; v.shimmer.Configure(3f, 1.1f, 0.6f, -20f, 0f);
                v.button.shimmer = v.shimmer;
            }
            v.pillLabel = KitFactory.Text(t, "Label", v.pill.transform, "PLAY", 52, TextAlignmentOptions.Center, true, new Color(0.02f, 0.12f, 0.07f));
            v.pillLabel.fontStyle = FontStyles.Bold | FontStyles.Italic; v.pillLabel.enableAutoSizing = true; v.pillLabel.fontSizeMax = 52; v.pillLabel.fontSizeMin = 34; v.pillLabel.outlineWidth = 0f;
            UiFactory.Stretch(v.pillLabel.rectTransform);
            v.lockIcon = UiFactory.CreateImage("Lock", v.pill.transform, Color.white); v.lockIcon.sprite = t.Icon(UiIcon.Lock); v.lockIcon.raycastTarget = false; v.lockIcon.preserveAspect = true;
            UiFactory.Place(v.lockIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(54f, 3f), new Vector2(40f, 40f));
            v.lockIcon.gameObject.SetActive(false);
            if (v.shimmer != null) v.pillLabel.transform.SetAsLastSibling();
            return v;
        }

        // ------------------------------------------------------------------ binding
        public void Bind(ProfileService profiles, ISaveService save, ISceneLoader loader)
        {
            _profiles = profiles; _save = save; _loader = loader; _bound = true;
            Wire(); Refresh();
        }

        void Wire()
        {
            if (_wired) return; _wired = true;
            backButton.Clicked += () => GoBack();
            foreach (var c in cards) { var mode = c.mode; c.button.Clicked += () => Choose(mode); }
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
        }

        /// <summary>Reads coins and level from the current profile and sets the CHALLENGES lock.</summary>
        public void Refresh()
        {
            var p = _profiles != null ? _profiles.Current : null;
            int coins = 0, level = 1;
            if (p != null && _save != null)
            {
                var store = new ProgressStore(_save, ProfileService.ProgressKey(p.id));
                coins = store.Coins; level = ModeSelectionFlow.ProfileLevel(store);
            }
            coinsText.text = coins.ToString("N0");
            SetLevel(level);
        }

        /// <summary>Applies a profile level to the lock state (Refresh uses it; tests and stills call it directly).</summary>
        public void SetLevel(int level)
        {
            Level = level;
            Card(GameMode.Challenges).SetLocked(ChallengesLocked, ModeSelectionFlow.ChallengesUnlockLevel);
        }

        /// <summary>A card (or its PLAY pill) was tapped. Locked: toast, nothing else. Unlocked: <see cref="ModeSelectionFlow.OnModeChosen"/>; Challenges has no content yet and shows COMING SOON.</summary>
        public void Choose(GameMode mode)
        {
            if (!ModeSelectionFlow.IsUnlocked(mode, Level)) { toast.Show(ModeSelectionFlow.LockedMessage); return; }
            bool ok = mode == GameMode.TaxiMissions ? Ads.Through(AdPlacement.ModeTaxi, () => ModeSelectionFlow.OnModeChosen(mode, _loader)) : ModeSelectionFlow.OnModeChosen(mode, _loader);   // never an ad before FREE ROAM: driving starts there
            if (!ok && mode == GameMode.Challenges) toast.Show(ComingSoon);
        }

        public bool GoBack() => ModeSelectionFlow.OnBack(_loader);

        public override void OnShown() { SetShimmer(false); if (_bound) Refresh(); }
        public override void OnHidden() { SetShimmer(true); if (toast != null) toast.Hide(); }
        void SetShimmer(bool suppressed) { var sh = cards[0] != null ? cards[0].shimmer : null; if (sh != null) sh.Suppressed = suppressed; }

        /// <summary>Android back = BACK to the Main Menu. Always consumed.</summary>
        public override bool OnBack() { GoBack(); return true; }
    }
}

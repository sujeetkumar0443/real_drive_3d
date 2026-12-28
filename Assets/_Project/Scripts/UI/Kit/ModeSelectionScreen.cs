using RealDrive.Levels;
using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Flow step 8: SELECT MODE in the slanted night-taxi style (PROMPT_73, Documentation/NewUI/ref_02): one large card (TAXI MISSIONS), two small ones (FREE ROAM, CHALLENGES) that interlock along their slanted edges, BACK, coins and one bottom banner ad (<see cref="AdSlot"/>).
    /// Everything lives in one 1920x1080 "Content" block that <see cref="DesignFit"/> shrinks on wider phones. CHALLENGES is locked below level <see cref="ModeSelectionFlow.ChallengesUnlockLevel"/>.
    /// The cards are 80 layout pixels less tall than in the picture: they must end 90 units above the banner (<see cref="AdSlot.MinButtonGap"/>).
    /// </summary>
    public sealed class ModeSelectionScreen : UIScreen
    {
        /// <summary>Cards in layout pixels (1536x864): x, y, width, height.</summary>
        public static readonly Rect TaxiCard = new Rect(52f, 128f, 838f, 540f), FreeRoamCard = new Rect(878f, 128f, 606f, 263f), ChallengesCard = new Rect(878f, 405f, 606f, 263f);
        public const float CardSlant = 34f, EdgeLine = 3f;
        public static readonly Vector2 BannerPosition = new Vector2(475f, 926f);   // room for 960x150 (360 dp); the cards end at y835 -> 91 px gap (AdSlot.MinButtonGap = 90)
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
        public SlantFx fx;

        ProfileService _profiles; ISaveService _save; ISceneLoader _loader;
        bool _bound, _wired;

        public int Level { get; private set; } = 1;
        public ModeCardView Card(GameMode m) => cards[(int)m];
        public bool ChallengesLocked => !ModeSelectionFlow.IsUnlocked(GameMode.Challenges, Level);
        public int ShimmerCount => GetComponentsInChildren<UIShimmer>(true).Length;

        static readonly Vector2 TL = new Vector2(0f, 1f), TC = new Vector2(0.5f, 1f), BL = Vector2.zero, BR = new Vector2(1f, 0f), MID = new Vector2(0.5f, 0.5f);

        public static Rect CardRect(GameMode m) => m == GameMode.TaxiMissions ? TaxiCard : m == GameMode.FreeRoam ? FreeRoamCard : ChallengesCard;

        public static ModeSelectionScreen Build(UITheme t, Transform parent)
        {
            var pictures = ModeArt.Load(); var art = SlantArt.Need();
            if (pictures == null || pictures.taxi == null) throw new System.InvalidOperationException("ModeArt missing: run Real Drive > UI > Build Mode Selection Screen first.");
            var root = UiFactory.CreateRect("ModeSelectionScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<ModeSelectionScreen>(); s.fx = root.gameObject.AddComponent<SlantFx>();

            s.BindBackground(SlantKit.Background(t, root, BackgroundId.MenuHero, art.menuBackgroundBlur, false));
            SlantKit.Particles(art, root, 0.6f);
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();
            s.content = UiFactory.CreateRect("Content", layout); UiFactory.Place(s.content, TC, TC, Vector2.zero, new Vector2(1920f, 1080f));

            s.backButton = SlantKit.BackChip(t, art, s.content, 52f, 30f, 92f, 66f); s.fx.Slide((RectTransform)s.backButton.transform, 0.1f, -125f, 0f);
            s.titleText = SlantKit.MetalTitle(art, "Title", s.content, "SELECT MODE", 70f, 1.2f); SlantKit.Put(s.titleText.rectTransform, 172f, 24f, 560f, 78f); s.fx.Slide(s.titleText.rectTransform, 0.15f, -375f, 0f);
            var coins = SlantKit.ValueChip(t, art, s.content, "CoinsChip", 52f, 30f, 240f, 66f, art.iconCoin, 36f, 3.15f, out s.coinsText); s.fx.Slide(coins.rectTransform, 0.2f, 0f, 75f);

            s.cardsRoot = UiFactory.CreateRect("Cards", s.content); UiFactory.Stretch(s.cardsRoot);
            var glow = SlantKit.Pic("TaxiGlow", s.cardsRoot, art.cardGlow, SlantKit.Hex(0xffb400, 0.45f)); SlantKit.Put(glow.rectTransform, TaxiCard.x - 60f, TaxiCard.y - 60f, TaxiCard.width + 120f, TaxiCard.height + 120f);
            var pulse = glow.gameObject.AddComponent<SlantPulse>(); pulse.target = glow; pulse.low = 0.06f; pulse.high = 0.24f; s.fx.Slide(glow.rectTransform, 0.25f, -1125f, 0f);
            s.cards[0] = BuildCard(t, art, s, GameMode.TaxiMissions, "TAXI MISSIONS", "PICK UP PASSENGERS. EARN COINS AND STARS.", pictures.taxi, pictures.taxi, new Vector2(0.35f, 0.5f), 0.25f, -1125f);
            s.cards[1] = BuildCard(t, art, s, GameMode.FreeRoam, "FREE ROAM", "NO TIMER. NO RULES.", pictures.freeRoam, pictures.freeRoam, new Vector2(0.5f, 0.42f), 0.4f, 1125f);
            s.cards[2] = BuildCard(t, art, s, GameMode.Challenges, "CHALLENGES", "BIG REWARDS", pictures.challenges, pictures.challengesLocked, new Vector2(0.5f, 0.55f), 0.52f, 1125f);
            s.cards[2].SetLocked(true, ModeSelectionFlow.ChallengesUnlockLevel);

            s.bottomBanner = AdSlot.Build(t, s.content, AdSlotType.BottomBanner, AdPlacement.BannerMode);
            UiFactory.Place(s.bottomBanner.Rect, TL, TL, new Vector2(BannerPosition.x, -BannerPosition.y), AdSlot.BottomBannerSize);

            s.toast = ToastView.Build(t, safe); ((RectTransform)s.toast.transform).anchoredPosition = new Vector2(0f, ToastBottom);
            s.fit.targets = new[] { s.content };
            SlantKit.Finish(s.fx, 0.4f);
            return s;
        }

        static ModeCardView BuildCard(UITheme t, SlantArt art, ModeSelectionScreen s, GameMode mode, string title, string text, Sprite picture, Sprite lockedPicture, Vector2 focus, float delay, float from)
        {
            bool big = mode == GameMode.TaxiMissions; var r = CardRect(mode); int i = (int)mode;
            var edge = SlantKit.Pic(mode.ToString(), s.cardsRoot, art.cardEdge); edge.raycastTarget = true; var rt = edge.rectTransform; SlantKit.PutCentred(rt, TL, r.x, r.y, r.width, r.height);
            var v = edge.gameObject.AddComponent<ModeCardView>(); v.mode = mode; v.frame = edge; v.SetSprites(art); v.SetPictures(picture, lockedPicture);
            v.button = edge.gameObject.AddComponent<UIButton>(); v.button.SetupSprites(art.cardEdge); SlantKit.Plate(edge, CardSlant);
            edge.gameObject.AddComponent<SlantHit>().slant = CardSlant * SlantKit.U; s.fx.Slide(rt, delay, from, 0f);

            var pic = UiFactory.CreateRect("Picture", rt); SlantKit.Put(pic, EdgeLine, EdgeLine, r.width - 2f * EdgeLine, r.height - 2f * EdgeLine);
            v.icon = pic.gameObject.AddComponent<SlantPicture>(); v.icon.raycastTarget = false; v.icon.slant = (CardSlant - 1f) * SlantKit.U; v.icon.focus = focus; v.icon.phase = i * 0.23f; v.icon.sprite = picture;
            SlantKit.Sweep(t, pic, CardSlant - 1f, 1.4f + (i == 0 ? 0f : 0.3f + 0.5f * i), 0.9f, big ? 200f : 130f, 0.07f);

            var pill = big ? new Vector2(200f, 86f) : new Vector2(140f, 60f);
            v.title = SlantKit.Text(art, "Title", rt, title, SlantWeight.Black, big ? 84f : 54f, Color.white); v.title.fontSharedMaterial = art.blackShadow;
            SlantKit.Put(v.title.rectTransform, BL, big ? 59f : 49f, big ? 91f : 55f, big ? 520f : 350f, big ? 84f : 54f);
            v.description = SlantKit.Text(art, "Description", rt, text, SlantWeight.SemiBold, big ? 25f : 19f, SlantKit.Light, TextAlignmentOptions.Left, 1.5f);
            SlantKit.Put(v.description.rectTransform, BL, big ? 55f : 45f, big ? 51f : 23f, big ? 515f : 330f, big ? 30f : 23f);

            v.pill = SlantKit.Pic("Play", rt, art.gold); SlantKit.Put(v.pill.rectTransform, BR, big ? 59f : 47f, big ? 41f : 25f, pill.x, pill.y); SlantKit.Plate(v.pill, 22f);
            v.pillLine = SlantKit.Pic("TopLine", v.pill.transform, art.topLine); UiFactory.Place(v.pillLine.rectTransform, TL, TL, new Vector2(27.5f, 0f), new Vector2(ModeCardView.LockedPill.x * SlantKit.U - 27.5f, 1.6f)); v.pillLine.gameObject.SetActive(false);
            if (big) v.shimmer = SlantKit.MainSweep(t, v.pill, v.button, art.gold, 22f, 60f, 2f, 0.6f, 0.75f, 0f);
            v.pillLabel = SlantKit.GoldLabel(art, v.pill.transform, "PLAY", big ? 50f : 35f, 22f);
            v.lockIcon = SlantKit.Icon("Lock", v.pill.transform, art.iconLock, 32f, 14f, 24f, 30f); v.lockIcon.gameObject.SetActive(false);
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

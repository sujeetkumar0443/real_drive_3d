using RealDrive.Core;
using RealDrive.Levels;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Screen 6: the main menu (1920x1080 reference, landscape, safe-area aware) over the MenuHero background shifted so the car sits in the middle.
    /// Top bar: BACK (to the profile screen), real portrait, name, "LEVEL n | GEN: x" chip, title, coins and "+". Left column: DAILY REWARD, GET COINS. Right: GARAGE, START.
    /// PROMPT_54: the Daily Reward opens by itself as a pop-up over the menu (<see cref="DailyRewardPrompter"/>); after a claim the card counts down to the next one.
    /// Bottom left: SETTINGS, PRIVACY, RATE US. The middle stays free. Light sweep only on START, DAILY REWARD and GARAGE (staggered). Actions live in <see cref="MainMenuFlow"/>. Android Back asks "QUIT GAME?".
    /// </summary>
    public sealed class MainMenuScreen : UIScreen
    {
        public const float ShimmerCycle = 3f, ShimmerSweep = 1.2f, ShimmerStagger = 0.7f, ShimmerTilt = -20f, ShimmerWidth = 260f;
        /// <summary>Fraction of the screen width the background is shifted right so the car is in the centre (0 = off).</summary>
        public const float BackgroundShift = 0.18f;

        public UIButton playButton, backButton, plusButton, dailyButton, coinsButton, garageButton, settingsButton, privacyButton, rateButton;
        public Image avatarPortrait, dailyBadge;
        public GameObject readyBadge;
        public TextMeshProUGUI nameText, levelText, coinsText, versionText, titleText, nextRewardText;
        [Tooltip("Shown over the menu; empty = the card opens the Daily Reward scene.")] public DailyRewardScreen dailyPopupPrefab;
        [Tooltip("FREE COINS: opened by GET COINS and +.")] public GetCoinsScreen getCoinsPrefab;
        public PopupDialog quitPopup;
        public ToastView toast;
        public UIBackground heroBackground;

        ProfileService _profiles; ISaveService _save; ISceneLoader _loader;
        bool _bound, _wired;
        DailyRewardService _daily; DailyRewardScreen _dailyPopup; readonly DailyRewardPrompter _prompter = new DailyRewardPrompter(); float _tick;
        UIScreenManager _screens; GetCoinsScreen _coins; bool _backFromCoins;

        /// <summary>START, DAILY REWARD, GARAGE: the only three buttons with the light sweep.</summary>
        public UIButton[] ShimmerButtons => new[] { playButton, dailyButton, garageButton };
        public UIButton[] ComingSoonButtons => new[] { privacyButton, rateButton };
        public bool QuitPopupOpen => quitPopup != null && quitPopup.gameObject.activeSelf;
        public DailyRewardScreen DailyPopup => _dailyPopup;
        /// <summary>The Get Coins screen (made the first time it is opened, then kept).</summary>
        public GetCoinsScreen Coins => _coins;
        public bool CoinsOpen => _coins != null && _screens != null && _screens.Top == _coins;

        // ------------------------------------------------------------------ build helpers
        static readonly Vector2 TL = new Vector2(0f, 1f), TR = new Vector2(1f, 1f), BL = new Vector2(0f, 0f), BR = new Vector2(1f, 0f), TC = new Vector2(0.5f, 1f), MID = new Vector2(0.5f, 0.5f), ML = new Vector2(0f, 0.5f), MR = new Vector2(1f, 0.5f);
        static readonly Color Brown = new Color(0.2f, 0.08f, 0.0f), Navy = new Color(0.02f, 0.05f, 0.16f), Gold = new Color(1f, 0.82f, 0.2f);

        static Image Pic(string name, Transform parent, Sprite sprite, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, bool raycast = false)
        {
            var im = UiFactory.CreateImage(name, parent, Color.white); im.sprite = sprite; im.raycastTarget = raycast; im.preserveAspect = false; im.enabled = sprite != null;
            UiFactory.Place(im.rectTransform, anchor, pivot, pos, size);
            return im;
        }

        /// <summary>Text that shrinks (never below 60%) instead of overflowing its box, so nothing is clipped or runs out of its card.</summary>
        static TextMeshProUGUI Txt(UITheme t, Transform parent, string name, string text, int size, TextAlignmentOptions align, Color color, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 box, Color? outline = null, float outlineWidth = 0.22f)
        {
            var tmp = KitFactory.Text(t, name, parent, text, size, align, outline.HasValue, color);
            if (outline.HasValue) { tmp.outlineColor = outline.Value; tmp.outlineWidth = outlineWidth; }
            tmp.enableAutoSizing = true; tmp.fontSizeMax = size; tmp.fontSizeMin = size * 0.6f;
            UiFactory.Place(tmp.rectTransform, anchor, pivot, pos, box);
            return tmp;
        }

        static MenuIconSlot Icon(Transform parent, string name, Sprite sprite, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var im = Pic(name, parent, sprite, anchor, pivot, pos, size); im.preserveAspect = true;
            var slot = im.gameObject.AddComponent<MenuIconSlot>(); slot.image = im; slot.sprite = sprite;
            return slot;
        }

        /// <summary>A button with a drawn frame. With `shimmerOffset` >= 0 it gets the light sweep: a mask child in the shape of the card holds the streak, so icons that pop out of the card are not clipped.</summary>
        static UIButton Card(UITheme t, Transform parent, string name, Sprite frame, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, float shimmerOffset = -1f, float streakAlpha = 0.5f)
        {
            var img = Pic(name, parent, frame, anchor, pivot, pos, size, true);
            img.enabled = true;
            var b = img.gameObject.AddComponent<UIButton>(); b.SetupSprites(frame);
            if (shimmerOffset >= 0f && t.shimmerEnabled && t.shimmerStreak != null && frame != null)
            {
                var clip = Pic("ShimmerClip", img.transform, frame, MID, MID, Vector2.zero, size);
                clip.color = Color.white;
                var mask = clip.gameObject.AddComponent<Mask>(); mask.showMaskGraphic = false;
                var streak = UiFactory.CreateImage("Shimmer", clip.transform, Color.white); streak.sprite = t.shimmerStreak; streak.raycastTarget = false;
                var r = streak.rectTransform; r.anchorMin = r.anchorMax = ML; r.pivot = MID; r.sizeDelta = new Vector2(ShimmerWidth, size.y);
                streak.gameObject.SetActive(false);
                var sh = clip.gameObject.AddComponent<UIShimmer>(); sh.streak = streak;
                sh.Configure(ShimmerCycle, ShimmerSweep, streakAlpha, ShimmerTilt, shimmerOffset);
                b.shimmer = sh;
            }
            return b;
        }

        // ------------------------------------------------------------------ build
        public static MainMenuScreen Build(UITheme t, Transform parent)
        {
            var art = MenuArt.Load(); var icons = IconLibrary.Load();
            Sprite Ic(IconId id) => icons != null ? icons.Sprite(id) : null;
            var root = UiFactory.CreateRect("MainMenuScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<MainMenuScreen>();
            s.heroBackground = UIBackground.Build(root, BackgroundId.MenuHero, t.backgroundGradient, "Background", BackgroundShift);
            s.BindBackground(s.heroBackground);

            // ---- top bar: the band is full width, its contents stay inside the safe area
            var band = Pic("TopBar", root, art.topBar, TC, TC, Vector2.zero, new Vector2(0f, 168f), true);
            band.type = Image.Type.Sliced; band.rectTransform.anchorMin = TL; band.rectTransform.anchorMax = TR; band.rectTransform.sizeDelta = new Vector2(0f, 168f);
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            BuildTopBar(t, art, icons, s, safe);

            // ---- left column (about 24% of the width)
            var col = UiFactory.CreateRect("Column", safe); UiFactory.Place(col, TL, TL, Vector2.zero, new Vector2(480f, 1080f));
            var sz = new Vector2(460f, 146f);
            s.dailyButton = Card(t, col, "DailyReward", art.cardGold, TL, TL, new Vector2(40f, -265f), new Vector2(460f, 166f), ShimmerStagger, 0.55f);
            Txt(t, s.dailyButton.transform, "Title", "DAILY\nREWARD", 52, TextAlignmentOptions.TopLeft, Color.white, TL, TL, new Vector2(44f, -10f), new Vector2(270f, 100f), Brown, 0.55f).lineSpacing = -22f;
            var ready = Pic("Ready", s.dailyButton.transform, art.readyBadge, BL, BL, new Vector2(46f, 12f), new Vector2(150f, 40f));
            s.readyBadge = ready.gameObject;
            Txt(t, ready.transform, "Text", "READY!", 26, TextAlignmentOptions.Center, Color.white, MID, MID, new Vector2(-4f, 1f), new Vector2(130f, 34f), new Color(0.02f, 0.25f, 0.05f), 0.25f);
            s.nextRewardText = Txt(t, s.dailyButton.transform, "NextReward", "", 24, TextAlignmentOptions.Left, Color.white, BL, BL, new Vector2(46f, 12f), new Vector2(256f, 40f), Brown, 0.3f); s.nextRewardText.gameObject.SetActive(false);
            Icon(s.dailyButton.transform, "Icon", Ic(IconId.CoinBag), MR, MR, new Vector2(-8f, 0f), new Vector2(136f, 136f));
            var dotRing = Pic("BadgeRing", s.dailyButton.transform, t.circle, TR, MID, new Vector2(-4f, -2f), new Vector2(40f, 40f));
            s.dailyBadge = Pic("Badge", dotRing.transform, t.circle, MID, MID, Vector2.zero, new Vector2(32f, 32f)); s.dailyBadge.color = new Color(0.95f, 0.15f, 0.18f);

            s.coinsButton = Card(t, col, "GetCoins", art.cardBlue, TL, TL, new Vector2(40f, -461f), sz);
            Txt(t, s.coinsButton.transform, "Small", "GET COINS", 38, TextAlignmentOptions.Left, Color.white, TL, TL, new Vector2(44f, -12f), new Vector2(300f, 48f), Navy, 0.22f);
            Txt(t, s.coinsButton.transform, "Big", "FREE COINS", 58, TextAlignmentOptions.Left, Gold, TL, TL, new Vector2(44f, -58f), new Vector2(284f, 70f), Brown, 0.3f);
            Icon(s.coinsButton.transform, "Icon", Ic(IconId.VideoCoins), MR, MR, new Vector2(-8f, -4f), new Vector2(110f, 110f));

            // ---- right column: GARAGE in the middle between the top bar and START
            s.garageButton = Card(t, safe, "Garage", art.garageCard, new Vector2(1f, 0.6037f), TR, new Vector2(-40f, 0f), new Vector2(465f, 184f), ShimmerStagger * 2f, 0.5f);
            Txt(t, s.garageButton.transform, "Small", "SELECT YOUR CAR", 23, TextAlignmentOptions.Left, new Color(0.8f, 0.9f, 1f), TL, TL, new Vector2(66f, -26f), new Vector2(230f, 36f), Navy, 0.2f);
            Txt(t, s.garageButton.transform, "Big", "GARAGE", 62, TextAlignmentOptions.Left, Color.white, TL, TL, new Vector2(62f, -62f), new Vector2(240f, 80f), Navy, 0.25f);
            Icon(s.garageButton.transform, "Icon", Ic(IconId.CarGarage), MR, MR, new Vector2(16f, 14f), new Vector2(200f, 150f));

            // ---- START
            s.playButton = Card(t, safe, "Start", art.startButton, BR, BR, new Vector2(-45f, 52f), new Vector2(510f, 156f), 0f, 0.65f);
            var st = Txt(t, s.playButton.transform, "Label", "START", 100, TextAlignmentOptions.Center, new Color(0.02f, 0.04f, 0.03f), MID, MID, new Vector2(-28f, 4f), new Vector2(320f, 120f));
            st.fontStyle = FontStyles.Italic | FontStyles.UpperCase | FontStyles.Bold;
            s.playButton.label = st;
            Pic("Chevron", s.playButton.transform, art.chevron, MR, MR, new Vector2(-62f, 4f), new Vector2(62f, 50f));

            // ---- bottom left: three indigo buttons and the version
            var small = new Vector2(300f, 106f);
            s.settingsButton = SmallButton(t, art, safe, "Settings", "SETTINGS", Ic(IconId.Gear), 44f, small);
            s.privacyButton = SmallButton(t, art, safe, "Privacy", "PRIVACY", Ic(IconId.Shield), 372f, small);
            s.rateButton = SmallButton(t, art, safe, "RateUs", "RATE US", Ic(IconId.Star), 700f, small);
            s.versionText = KitFactory.Text(t, "Version", safe, "V" + Application.version, 22, TextAlignmentOptions.Left, false, new Color(0.9f, 0.95f, 1f));
            UiFactory.Place(s.versionText.rectTransform, BL, BL, new Vector2(46f, 8f), new Vector2(240f, 30f));

            s.toast = ToastView.Build(t, safe);
            s.quitPopup = KitFactory.CreatePopup(t, root);
            var yes = s.quitPopup.yes;   // the screen shows exactly three shimmers: START, DAILY REWARD, GARAGE
            if (yes.shimmer != null) { DestroyImmediate(yes.shimmer.streak.gameObject); var m = yes.GetComponent<Mask>(); DestroyImmediate(yes.shimmer); if (m != null) DestroyImmediate(m); yes.shimmer = null; }
            return s;
        }

        static void BuildTopBar(UITheme t, MenuArt art, IconLibrary icons, MainMenuScreen s, RectTransform safe)
        {
            // BACK (red, angled right edge, white arrow)
            s.backButton = Card(t, safe, "Back", art.backButton, TL, TL, new Vector2(6f, -4f), new Vector2(160f, 132f));
            Pic("Arrow", s.backButton.transform, t.Icon(UiIcon.Back), MID, MID, new Vector2(-8f, 2f), new Vector2(72f, 72f)).preserveAspect = true;

            // avatar: the real portrait (CharacterLibrary) in a thin cyan frame
            var frame = Pic("AvatarFrame", safe, art.avatarFrame, TL, TL, new Vector2(188f, -16f), new Vector2(100f, 100f));
            frame.type = Image.Type.Sliced; frame.pixelsPerUnitMultiplier = 1f;
            var clip = UiFactory.CreateRect("PortraitClip", frame.transform); UiFactory.Place(clip, MID, MID, Vector2.zero, new Vector2(84f, 84f)); clip.gameObject.AddComponent<RectMask2D>();
            s.avatarPortrait = UiFactory.CreateImage("Portrait", clip, Color.white); s.avatarPortrait.raycastTarget = false; s.avatarPortrait.preserveAspect = true;
            UiFactory.Place(s.avatarPortrait.rectTransform, TC, TC, new Vector2(0f, 2f), new Vector2(84f, 105f));

            s.nameText = Txt(t, safe, "Name", "DRIVER", 44, TextAlignmentOptions.Left, Color.white, TL, TL, new Vector2(308f, -8f), new Vector2(330f, 54f), Navy, 0.3f);
            var chip = Pic("LevelChip", safe, art.levelChip, TL, TL, new Vector2(308f, -66f), new Vector2(280f, 42f));
            s.levelText = Txt(t, chip.transform, "Text", "LEVEL 1 | GEN: MALE", 22, TextAlignmentOptions.Center, new Color(0.02f, 0.12f, 0.3f), MID, MID, new Vector2(0f, 1f), new Vector2(236f, 34f));

            // title with a soft glow behind it
            Pic("TitleGlow", safe, t.glow, TC, TC, new Vector2(0f, 10f), new Vector2(820f, 190f)).color = new Color(0.4f, 0.8f, 1f, 0.55f);
            s.titleText = Txt(t, safe, "Title", "MAIN MENU", 84, TextAlignmentOptions.Center, new Color(0.78f, 0.93f, 1f), TC, TC, new Vector2(0f, -22f), new Vector2(720f, 100f), new Color(0.05f, 0.25f, 0.55f), 0.18f);
            s.titleText.fontStyle = FontStyles.Italic | FontStyles.UpperCase | FontStyles.Bold;
            s.titleText.enableVertexGradient = true; s.titleText.colorGradient = new VertexGradient(new Color(0.95f, 1f, 1f), new Color(0.95f, 1f, 1f), new Color(0.35f, 0.7f, 1f), new Color(0.35f, 0.7f, 1f));

            // coins pill (coin icon + gold amount) and the green "+"
            var pill = Pic("CoinsPill", safe, art.coinsPill, TR, TR, new Vector2(-128f, -30f), new Vector2(320f, 65f));
            pill.type = Image.Type.Sliced;
            var coinIcon = Pic("Coin", pill.transform, icons != null ? icons.coin : null, ML, ML, new Vector2(10f, 0f), new Vector2(58f, 58f)); coinIcon.preserveAspect = true;
            s.coinsText = Txt(t, pill.transform, "Amount", "0", 44, TextAlignmentOptions.Center, Gold, MID, MID, new Vector2(24f, 1f), new Vector2(210f, 54f), Brown, 0.25f);
            s.plusButton = Card(t, safe, "Plus", art.plusButton, TR, TR, new Vector2(-40f, -30f), new Vector2(72f, 72f));
        }

        static UIButton SmallButton(UITheme t, MenuArt art, RectTransform parent, string name, string label, Sprite icon, float x, Vector2 size)
        {
            var b = Card(t, parent, name, art.indigoButton, BL, BL, new Vector2(x, 52f), size);
            var tx = Txt(t, b.transform, "Label", label, 30, TextAlignmentOptions.Left, Color.white, ML, ML, new Vector2(34f, 2f), new Vector2(170f, 50f), Navy, 0.22f);
            b.label = tx;
            Icon(b.transform, "Icon", icon, MR, MR, new Vector2(-32f, 2f), new Vector2(66f, 66f));
            return b;
        }

        // ------------------------------------------------------------------ binding
        public void Bind(ProfileService profiles, ISaveService save, ISceneLoader loader)
        {
            _profiles = profiles; _save = save; _loader = loader; _bound = true;
            Wire(); Refresh();
        }

        void Start()
        {
            if (!_bound)
            {
                if (GameServices.Instance == null) { SceneManager.LoadScene(SceneNames.Bootstrap); return; }   // opened directly in the editor: go through Bootstrap so services exist
                var gs = GameServices.Instance; gs.TryGet(out ISaveService save); gs.TryGet(out ISceneLoader loader); gs.TryGet(out ProfileService profiles);
                Bind(profiles, save, loader);
            }
            UiFactory.EnsureEventSystem();
            var mgr = FindAnyObjectByType<UIScreenManager>();
            if (mgr != null && mgr.Count == 0) mgr.Push(this, true); else if (mgr == null) OnShown();
        }

        void Wire()
        {
            if (_wired) return; _wired = true;
            playButton.Clicked += () => MainMenuFlow.OnPlay(_loader);
            backButton.Clicked += () => MainMenuFlow.OnBack(_loader);
            dailyButton.Clicked += OpenDaily;
            coinsButton.Clicked += OpenCoins;
            garageButton.Clicked += () => MainMenuFlow.OnGarage(_loader);
            plusButton.Clicked += OpenCoins;
            settingsButton.Clicked += () => MainMenuFlow.OnSettings(_loader);
            privacyButton.Clicked += () => MainMenuFlow.OnPrivacy(toast);
            rateButton.Clicked += () => MainMenuFlow.OnRateUs(toast);
        }

        // ------------------------------------------------------------------ view
        public static string ChipText(int level, Gender g) => $"LEVEL {level} | GEN: " + (g == Gender.Male ? "MALE" : g == Gender.Female ? "FEMALE" : "-");

        public void Refresh()
        {
            var p = _profiles != null ? _profiles.Current : null;
            nameText.text = p != null ? p.name : "DRIVER";
            int coins = 0, level = 1;
            if (p != null && _save != null)
            {
                var store = new ProgressStore(_save, ProfileService.ProgressKey(p.id));
                coins = store.Coins; level = 1 + store.CompletedLevels();
            }
            coinsText.text = coins.ToString("N0");
            var look = _profiles != null ? _profiles.CurrentLook : new DriverLook(Gender.Unset, 0);
            levelText.text = ChipText(level, look.gender);
            var lib = CharacterLibrary.Load(); var entry = lib != null && look.gender != Gender.Unset ? lib.Get(look.gender, look.index) : null;
            avatarPortrait.sprite = entry != null ? entry.portrait : null; avatarPortrait.enabled = avatarPortrait.sprite != null;
            _daily = DailyRewardService.ForCurrent(_profiles, _save, p != null && _save != null ? new ProgressStore(_save, ProfileService.ProgressKey(p.id)).AddCoins : (System.Action<int>)null);
            ShowDailyCard();
        }

        // ------------------------------------------------------------------ daily reward
        /// <summary>READY! and the red dot while a reward waits, else the countdown to the next one.</summary>
        void ShowDailyCard()
        {
            bool claim = _daily != null && _daily.Peek().claimable, wait = _daily != null && !claim;
            if (dailyBadge.transform.parent.gameObject.activeSelf != claim) dailyBadge.transform.parent.gameObject.SetActive(claim);
            if (readyBadge != null && readyBadge.activeSelf != claim) readyBadge.SetActive(claim);
            if (nextRewardText == null) return;
            if (nextRewardText.gameObject.activeSelf != wait) nextRewardText.gameObject.SetActive(wait);
            if (wait) { string text = DailyRewardService.CountdownText(_daily.TimeToNext); if (nextRewardText.text != text) nextRewardText.text = text; }
        }

        /// <summary>The DAILY REWARD card and the prompter: the pop-up over the menu.</summary>
        void OpenDaily()
        {
            if (_dailyPopup != null) return;
            if (dailyPopupPrefab == null || _daily == null) { MainMenuFlow.OnDailyReward(_loader); return; }
            _prompter.OpenedByHand(_daily.Period); SetShimmer(true); CountShimmer(false); toast.Hide(); Sfx.Play(SfxId.UiOpen, 0.7f);
            _dailyPopup = DailyRewardScreen.OpenOver(dailyPopupPrefab, transform, _daily, () => { _dailyPopup = null; CountShimmer(true); SetShimmer(false); Refresh(); });
        }

        // ------------------------------------------------------------------ get coins
        /// <summary>GET COINS and "+": the Get Coins screen on top of the menu in the same screen stack, so the menu is hidden and Android Back works.</summary>
        void OpenCoins()
        {
            if (CoinsOpen || _dailyPopup != null) return;
            if (_screens == null) _screens = FindAnyObjectByType<UIScreenManager>();
            if (getCoinsPrefab == null || _screens == null) { Debug.LogError("[MainMenu] Get Coins cannot open: run Real Drive > UI > Build Main Menu Screen."); return; }
            if (_coins == null) { _coins = Instantiate(getCoinsPrefab, transform.parent, false); _coins.name = "GetCoinsScreen"; UiFactory.Stretch((RectTransform)_coins.transform); }
            _coins.transform.SetAsLastSibling(); toast.Hide(); Sfx.Play(SfxId.UiOpen, 0.7f); _backFromCoins = true;
            _coins.Bind(_profiles, _save, _loader, () => { if (CoinsOpen) _screens.Pop(); }); _screens.Push(_coins);
        }

        void Update() { StepDaily(Mathf.Min(Time.unscaledDeltaTime, 0.1f)); }

        /// <summary>Countdown and auto-open, ten times a second (also called by the tests and the stills).</summary>
        public void StepDaily(float dt)
        {
            if (!_bound || _daily == null) return;
            _tick += dt; if (_tick < 0.1f) return; dt = _tick; _tick = 0f;
            ShowDailyCard();
            if (_prompter.Step(dt, _daily.Peek().claimable, _daily.Period, _dailyPopup != null || QuitPopupOpen || CoinsOpen || (_loader != null && _loader.IsLoading))) OpenDaily();
        }

        /// <summary>Back from the background: coins, card and countdown are read again from the saved data; the auto-open check goes on by itself.</summary>
        void OnApplicationPause(bool paused) { if (!paused && _bound && _dailyPopup == null) Refresh(); }

        public override void OnShown()
        {
            SetShimmer(false); Refresh(); _prompter.MenuAppeared();
            if (_backFromCoins) { _backFromCoins = false; if (_daily != null) _prompter.OpenedByHand(_daily.Period); }   // Get Coins has the same CLAIM: do not ask again right after it
        }
        public override void OnHidden() { SetShimmer(true); _prompter.MenuLeft(); if (toast != null) toast.Hide(); }
        /// <summary>While the pop-up is open the menu's three sweeps give up their places: only <see cref="UIShimmer.MaxActive"/> may run at once, and TODAY and CLAIM need two.</summary>
        void CountShimmer(bool on) { foreach (var b in ShimmerButtons) if (b != null && b.shimmer != null) { if (on) b.shimmer.Register(); else b.shimmer.Unregister(); } }
        void SetShimmer(bool suppressed) { foreach (var b in ShimmerButtons) if (b != null && b.shimmer != null) b.shimmer.Suppressed = suppressed; }

        /// <summary>Android back: goes to the Daily Reward pop-up if open, closes the quit popup if open, else asks "QUIT GAME?". Always consumed.</summary>
        public override bool OnBack()
        {
            if (_dailyPopup != null) return _dailyPopup.OnBack();
            if (QuitPopupOpen) { quitPopup.gameObject.SetActive(false); return true; }
            quitPopup.Show("QUIT GAME?", "ARE YOU SURE YOU WANT TO QUIT?", () => MainMenuFlow.Quit?.Invoke());
            return true;
        }
    }
}



using RealDrive.Core;
using RealDrive.Levels;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Screen 6: the main menu in the slanted night-taxi style (PROMPT_73, Documentation/NewUI/ref_01). Built from <see cref="SlantKit"/>; places are the pixels of layout_01 (1536x864).
    /// Top: BACK (to the profile screen), driver chip (portrait, name, level, gender), coins with "+", gear. Left: OPEN CITY TAXI, GARAGE, DAILY REWARD, GET COINS. Bottom: SETTINGS, PRIVACY, RATE US, version, START.
    /// PROMPT_54: the Daily Reward opens by itself as a pop-up over the menu (<see cref="DailyRewardPrompter"/>); after a claim the card counts down to the next one.
    /// Actions live in <see cref="MainMenuFlow"/>. Android Back asks "QUIT GAME?".
    /// </summary>
    public sealed class MainMenuScreen : UIScreen
    {
        /// <summary>START: one sweep of 0.75 s every 2 s. DAILY REWARD and GARAGE: 0.8 s every 4 s, one after the other.</summary>
        public const float ShimmerCycle = 2f, ShimmerSweep = 0.75f, RowCycle = 4f, RowSweep = 0.8f, ShimmerStagger = 0.22f, ShimmerWidth = 200f;

        public UIButton playButton, backButton, plusButton, dailyButton, coinsButton, garageButton, settingsButton, privacyButton, rateButton;
        [Tooltip("The gear in the top bar: the same action as SETTINGS.")] public UIButton gearButton;
        public Image avatarPortrait, dailyBadge;
        [Tooltip("Shown while the driver has no portrait.")] public Image avatarIcon;
        public GameObject readyBadge;
        public TextMeshProUGUI nameText, levelText, coinsText, versionText, titleText, nextRewardText;
        [Tooltip("Shown over the menu; empty = the card opens the Daily Reward scene.")] public DailyRewardScreen dailyPopupPrefab;
        [Tooltip("FREE COINS: opened by GET COINS and +.")] public GetCoinsScreen getCoinsPrefab;
        public PopupDialog quitPopup;
        public ToastView toast;
        public UIBackground heroBackground;
        public SlantFx fx;

        ProfileService _profiles; ISaveService _save; ISceneLoader _loader;
        bool _bound, _wired;
        DailyRewardService _daily; DailyRewardScreen _dailyPopup; readonly DailyRewardPrompter _prompter = new DailyRewardPrompter(); float _tick;
        UIScreenManager _screens; GetCoinsScreen _coins; bool _backFromCoins;

        /// <summary>START, DAILY REWARD, GARAGE: the only three buttons with the light sweep.</summary>
        public UIButton[] ShimmerButtons => new[] { playButton, dailyButton, garageButton };
        public bool QuitPopupOpen => quitPopup != null && quitPopup.gameObject.activeSelf;
        public DailyRewardScreen DailyPopup => _dailyPopup;
        /// <summary>The Get Coins screen (made the first time it is opened, then kept).</summary>
        public GetCoinsScreen Coins => _coins;
        public bool CoinsOpen => _coins != null && _screens != null && _screens.Top == _coins;

        // ------------------------------------------------------------------ build
        static readonly Color Blue = SlantKit.Hex(0x40aaff), Purple = SlantKit.Hex(0xba6eff), Green = SlantKit.Hex(0x46d76e);
        static readonly Vector2 TL = new Vector2(0f, 1f), TR = Vector2.one, BL = Vector2.zero, BR = new Vector2(1f, 0f), MID = new Vector2(0.5f, 0.5f);

        public static MainMenuScreen Build(UITheme t, Transform parent)
        {
            var art = SlantArt.Need();
            var root = UiFactory.CreateRect("MainMenuScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<MainMenuScreen>(); s.fx = root.gameObject.AddComponent<SlantFx>();
            s.heroBackground = SlantKit.Background(t, root, BackgroundId.MenuHero, art.menuBackground, true); s.BindBackground(s.heroBackground);
            Lights(art, s.heroBackground.PictureRect);
            SlantKit.Shade(root, art.menuShade); SlantKit.Particles(art, root, 1f);
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();

            BuildTopBar(t, art, s, safe);
            BuildTitle(t, art, s, safe);

            s.garageButton = Row(t, art, s, safe, "Garage", art.iconGarageWhite, art.bluePlate, Blue, "GARAGE", 346f, 0.55f, true, 2f * ShimmerStagger);
            Subtitle(art, s.garageButton.transform, "Small", "CHOOSE YOUR CAR");
            s.dailyButton = Row(t, art, s, safe, "DailyReward", art.iconGiftWhite, art.purplePlate, Purple, "DAILY REWARD", 450f, 0.67f, true, ShimmerStagger);
            s.readyBadge = Subtitle(art, s.dailyButton.transform, "Ready", "YOUR GIFT IS READY").gameObject;
            s.nextRewardText = Subtitle(art, s.dailyButton.transform, "NextReward", ""); s.nextRewardText.gameObject.SetActive(false);
            var ring = SlantKit.Icon("BadgeRing", s.dailyButton.transform, t.circle, 346f, 12f, 20f, 20f); ring.color = SlantKit.Ink;
            s.dailyBadge = SlantKit.Icon("Badge", ring.transform, t.circle, 2f, 2f, 16f, 16f); s.dailyBadge.color = new Color(0.95f, 0.15f, 0.18f);
            s.coinsButton = Row(t, art, s, safe, "GetCoins", art.iconVideoWhite, art.greenButton, Green, "GET COINS", 554f, 0.79f, false, 0f);
            Subtitle(art, s.coinsButton.transform, "Small", "WATCH AND EARN");

            BuildStart(t, art, s, safe);
            s.settingsButton = SmallButton(art, s, safe, "Settings", "SETTINGS", 52f, 0.9f); s.settingsButton.gameObject.SetActive(false);   // the gear in the top bar opens Settings
            // beside the menu column, not under it: on wide phones the rows reach down to the bottom edge
            s.privacyButton = SmallButton(art, s, safe, "Privacy", "PRIVACY", 470f, 0.97f);
            s.rateButton = SmallButton(art, s, safe, "RateUs", "RATE US", 650f, 1.04f);
            s.versionText = SlantKit.Text(art, "Version", safe, "V" + Application.version, SlantWeight.SemiBold, 16f, SlantKit.Grey, TextAlignmentOptions.Left, 1f);
            SlantKit.Put(s.versionText.rectTransform, BL, 54f, 5f, 200f, 20f);

            s.toast = ToastView.Build(t, safe);
            s.quitPopup = KitFactory.CreatePopup(t, root);
            var yes = s.quitPopup.yes;   // the screen has exactly three main sweeps: START, DAILY REWARD, GARAGE
            if (yes.shimmer != null) { DestroyImmediate(yes.shimmer.streak.gameObject); var m = yes.GetComponent<Mask>(); DestroyImmediate(yes.shimmer); if (m != null) DestroyImmediate(m); yes.shimmer = null; }
            SlantKit.Finish(s.fx, 0.5f);
            return s;
        }

        /// <summary>Headlights and roof sign: soft lights that belong to the picture and move with its zoom.</summary>
        static void Lights(SlantArt art, RectTransform picture)
        {
            void Light(string name, Sprite sprite, float x, float y, float w, float h, Color c, float low, float high, float from)
            {
                var im = SlantKit.Pic(name, picture, sprite, c); UiFactory.Place(im.rectTransform, new Vector2(x / 1536f, 1f - y / 864f), MID, Vector2.zero, new Vector2(w, h) * SlantKit.U);
                var p = im.gameObject.AddComponent<SlantPulse>(); p.target = im; p.low = low; p.high = high; p.period = 2f; p.from = from; c.a = low; im.color = c;
            }
            foreach (float x in new[] { 1003f, 1392f })
            {
                Light("Headlight", art.flare, x, 529f, 200f, 200f, SlantKit.Hex(0xc4dcff), 0.55f, 0.95f, 0.9f);
                Light("Streak", art.streak, x, 529f, 420f, 3f, SlantKit.Hex(0xc8e4ff), 0.1f, 0.28f, 0.9f);
            }
            Light("RoofSign", art.dot, 1025f, 321f, 200f, 200f, SlantKit.Hex(0xffc828), 0.12f, 0.3f, 0f);
        }

        static void BuildTopBar(UITheme t, SlantArt art, MainMenuScreen s, RectTransform safe)
        {
            const float Drop = 60f * SlantKit.U;
            s.backButton = SlantKit.BackChip(t, art, safe, 52f, 30f, 78f, 62f); s.fx.Slide((RectTransform)s.backButton.transform, 0.1f, 0f, Drop);

            var chip = SlantKit.Glass(art, "Driver", safe); SlantKit.Put(chip.rectTransform, 138f, 30f, 330f, 62f); s.fx.Slide(chip.rectTransform, 0.1f, 0f, Drop);
            var ring = SlantKit.Icon("AvatarRing", chip.transform, t.circle, 24f, 7f, 48f, 48f); ring.color = SlantKit.Gold;
            var face = SlantKit.Icon("AvatarFace", ring.transform, t.circle, 2f, 2f, 44f, 44f); face.color = SlantKit.Hex(0x1b2436); face.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            s.avatarIcon = SlantKit.Icon("Person", face.transform, art.iconPerson, 2f, 2f, 40f, 40f);
            s.avatarPortrait = SlantKit.Icon("Portrait", face.transform, null, 0f, 2f, 44f, 55f); s.avatarPortrait.enabled = false;
            s.nameText = SlantKit.Text(art, "Name", chip.transform, "DRIVER", SlantWeight.Black, 30f, Color.white); SlantKit.Put(s.nameText.rectTransform, 86f, 4f, 220f, 36f);
            s.levelText = SlantKit.Text(art, "Level", chip.transform, "LEVEL 1", SlantWeight.Bold, 17f, SlantKit.Gold, TextAlignmentOptions.Left, 2f); SlantKit.Put(s.levelText.rectTransform, 87f, 36f, 222f, 20f);
            SlantKit.Sweep(t, chip.transform, SlantKit.Slant, 3.2f, 0.7f);

            var coins = SlantKit.ValueChip(t, art, safe, "CoinsChip", 138f, 30f, 276f, 62f, art.iconCoin, 36f, 3.35f, out s.coinsText, 48f); s.fx.Slide(coins.rectTransform, 0.2f, 0f, Drop);
            var plus = SlantKit.Pic("Plus", coins.transform, art.greenButton); SlantKit.PutCentred(plus.rectTransform, TR, 20f, 11f, 44f, 40f); s.plusButton = SlantKit.MakeButton(plus, 11f, art.goldDisabled);
            SlantKit.Icon("Icon", plus.transform, art.iconPlus, 10f, 8f, 24f, 24f);

            s.gearButton = SlantKit.GlassButton(art, "SettingsGear", safe, TR, 52f, 30f, 78f, 62f); var gear = s.gearButton.GetComponent<Image>(); gear.sprite = art.bluePlate; s.gearButton.SetupSprites(art.bluePlate, null, null); SlantKit.Plate(gear, SlantKit.Slant); SlantKit.Icon("Icon", s.gearButton.transform, art.iconGear, 22f, 14f, 34f, 34f); s.fx.Slide((RectTransform)s.gearButton.transform, 0.3f, 0f, Drop);
        }

        static void BuildTitle(UITheme t, SlantArt art, MainMenuScreen s, RectTransform safe)
        {
            const float Left = -500f * SlantKit.U;
            s.titleText = SlantKit.MetalTitle(art, "Title", safe, "OPEN CITY", 104f, 1.8f); SlantKit.Put(s.titleText.rectTransform, 52f, 128f, 440f, 104f); s.fx.Slide(s.titleText.rectTransform, 0.25f, Left, 0f);
            var plate = SlantKit.Pic("TaxiPlate", safe, art.plate); SlantKit.Plate(plate, 20f); SlantKit.Put(plate.rectTransform, 58f, 232f, 300f, 66f); s.fx.Slide(plate.rectTransform, 0.4f, Left, 0f);
            var taxi = SlantKit.Text(art, "Taxi", plate.transform, "TAXI", SlantWeight.Black, 58f, SlantKit.Hex(0x10131a), TextAlignmentOptions.Center, 22f); SlantKit.Put(taxi.rectTransform, 20f, 0f, 280f, 66f);
            SlantKit.Sweep(t, plate.transform, 20f, 2.4f, 0.7f, 90f, 0.3f);
            var check = SlantKit.Pic("Checker", safe, art.checker); SlantKit.Put(check.rectTransform, 368f, 232f, 74f, 66f); s.fx.Slide(check.rectTransform, 0.45f, Left, 0f);
        }

        /// <summary>A menu row: glass, gold left edge, icon, title. The subtitle is added by the caller.</summary>
        static UIButton Row(UITheme t, SlantArt art, MainMenuScreen s, RectTransform safe, string name, Sprite icon, Sprite tile, Color colour, string title, float y, float delay, bool main, float offset)
        {
            const float W = 390f, H = 92f;
            var b = SlantKit.GlassButton(art, name, safe, TL, 52f, y, W, H); s.fx.Slide((RectTransform)b.transform, delay, -500f * SlantKit.U, 0f);
            var wash = SlantKit.Pic("Wash", b.transform, art.fadeRight, new Color(colour.r, colour.g, colour.b, 0.55f)); SlantKit.Plate(wash, SlantKit.Slant); SlantKit.Put(wash.rectTransform, 0f, 0f, W, H);
            var box = SlantKit.Pic("Tile", b.transform, tile); SlantKit.Plate(box, SlantKit.Slant); SlantKit.Put(box.rectTransform, 0f, 0f, 96f, H);
            var line = b.transform.Find("TopLine").GetComponent<Image>(); line.sprite = art.white; line.color = colour;
            SlantKit.Icon("Icon", b.transform, icon, 34f, 22f, 50f, 48f);
            b.label = SlantKit.Text(art, "Title", b.transform, title, SlantWeight.Black, 40f, Color.white, TextAlignmentOptions.Left, 1f); SlantKit.Put(b.label.rectTransform, 104f, 13f, 262f, 44f);
            if (main) SlantKit.MainSweep(t, b, art.glass, SlantKit.Slant, 160f, RowCycle, RowSweep, 0.16f, offset); else SlantKit.Sweep(t, b.transform, SlantKit.Slant, 2.44f, RowSweep, 90f, 0.12f, RowCycle);
            return b;
        }

        static TextMeshProUGUI Subtitle(SlantArt art, Transform row, string name, string text)
        {
            var tx = SlantKit.Text(art, name, row, text, SlantWeight.SemiBold, 20f, SlantKit.Grey, TextAlignmentOptions.Left, 1.5f); SlantKit.Put(tx.rectTransform, 105f, 57f, 258f, 24f); return tx;
        }

        static void BuildStart(UITheme t, SlantArt art, MainMenuScreen s, RectTransform safe)
        {
            var wrap = UiFactory.CreateRect("StartBlock", safe); SlantKit.Put(wrap, BR, 52f, 38f, 440f, 128f); s.fx.Slide(wrap, 0.85f, 520f * SlantKit.U, 0f);
            var glow = SlantKit.Pic("Glow", wrap, art.startGlow, SlantKit.Hex(0xffb000, 0.4f)); UiFactory.Place(glow.rectTransform, MID, MID, Vector2.zero, new Vector2(602f, 290f) * SlantKit.U);
            var pulse = glow.gameObject.AddComponent<SlantPulse>(); pulse.target = glow; pulse.low = 0.14f; pulse.high = 0.36f;
            var edge = SlantKit.Pic("Start", wrap, art.goldEdge); SlantKit.PutCentred(edge.rectTransform, TL, 0f, 0f, 440f, 128f); s.playButton = SlantKit.MakeButton(edge, 38f);
            var face = SlantKit.Pic("Face", edge.transform, art.gold); SlantKit.Plate(face, 37f); SlantKit.Put(face.rectTransform, 3f, 3f, 434f, 122f);
            SlantKit.MainSweep(t, s.playButton, art.goldEdge, 38f, ShimmerWidth, ShimmerCycle, ShimmerSweep, 0.6f, 0f);
            s.playButton.label = SlantKit.Text(art, "Label", edge.transform, "START", SlantWeight.Black, 66f, SlantKit.Ink); SlantKit.Put(s.playButton.label.rectTransform, 65f, 17f, 220f, 66f);
            SlantKit.Put(SlantKit.Text(art, "Small", edge.transform, "TAXI MISSIONS", SlantWeight.Bold, 21f, SlantKit.Ink, TextAlignmentOptions.Left, 5f).rectTransform, 67f, 87f, 230f, 26f);
            for (int i = 0; i < 3; i++)
            {
                var c = SlantKit.Icon("Chevron" + i, edge.transform, art.chevron, 283f + 28f * i, 43f, 40f, 48f); c.color = new Color(1f, 1f, 1f, 0.6f);
                var p = c.gameObject.AddComponent<SlantPulse>(); p.kind = SlantPulse.Kind.Arrow; p.target = c; p.low = 0.25f; p.high = 1f; p.period = 1f / 1.5f; p.phase = i * 0.22f;
            }
        }

        static UIButton SmallButton(SlantArt art, MainMenuScreen s, RectTransform safe, string name, string label, float x, float delay)
        {
            var b = SlantKit.GlassButton(art, name, safe, BL, x, 30f, 170f, 52f); s.fx.Slide((RectTransform)b.transform, delay, 0f, -80f * SlantKit.U);
            b.label = SlantKit.Text(art, "Label", b.transform, label, SlantWeight.Bold, 24f, SlantKit.Soft, TextAlignmentOptions.Center, 2f); SlantKit.Put(b.label.rectTransform, 14f, 0f, 142f, 52f); return b;
        }

        // ------------------------------------------------------------------ binding
        public void Bind(ProfileService profiles, ISaveService save, ISceneLoader loader)
        {
            _profiles = profiles; _save = save; _loader = loader; _bound = true;
            MainMenuFlow.GarageFromStart = false;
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
            gearButton.Clicked += () => MainMenuFlow.OnSettings(_loader);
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
            avatarPortrait.sprite = entry != null ? entry.portrait : null; avatarPortrait.enabled = avatarPortrait.sprite != null; avatarIcon.enabled = !avatarPortrait.enabled;
            _daily = DailyRewardService.ForCurrent(_profiles, _save, p != null && _save != null ? new ProgressStore(_save, ProfileService.ProgressKey(p.id)).AddCoins : (System.Action<int>)null);
            ShowDailyCard();
        }

        // ------------------------------------------------------------------ daily reward
        /// <summary>YOUR GIFT IS READY and the red dot while a reward waits, else the countdown to the next one.</summary>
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
            _dailyPopup = DailyRewardScreen.OpenOver(dailyPopupPrefab, transform, _daily, () => { _dailyPopup = null; CountShimmer(true); SetShimmer(false); Refresh(); }, SavedCoins);
        }

        int SavedCoins() => _profiles != null && _profiles.Current != null && _save != null ? new ProgressStore(_save, ProfileService.ProgressKey(_profiles.Current.id)).Coins : 0;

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



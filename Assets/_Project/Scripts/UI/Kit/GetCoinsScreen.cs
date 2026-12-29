using System;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Results;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// PROMPT_60: FREE COINS, the approved picture Documentation/Art59/getcoins_demo.png. Opened over the Main Menu by GET COINS and "+" (a screen of the menu's <see cref="UIScreenManager"/>, so the menu itself is not drawn).
    /// WATCH AD: the ad comes from <see cref="RewardedAds.Real"/>, the coins from <see cref="CoinAdRewards"/>; without a real ad it only says so. CLAIM: today's reward of the existing <see cref="DailyRewardService"/> with the existing
    /// "YOUR REWARD" window. PLAY: Level Selection. The slanted night-taxi style (PROMPT_74, Documentation/NewUI/ref_05); no layout groups; per-frame code: four checks a second for the countdown.
    /// </summary>
    public sealed class GetCoinsScreen : UIScreen
    {
        public const string NoAd = "AD NOT AVAILABLE YET", Loading = "LOADING AD...", NoAdNow = "NO AD RIGHT NOW, TRY LATER", NotFinished = "VIDEO NOT FINISHED";
        /// <summary>Without ads (an APK while the IDs are empty, or the switch is off) there is no WATCH button.</summary>
        public static bool WatchVisible(bool available) => available;

        public UIButton backButton, watchButton, claimButton, playButton;
        public TextMeshProUGUI titleText, coinsText, adAmount, adLeft, dailyAmount, dailyDay, dailyNote, levelAmount;
        [Tooltip("USE COINS IN THE GARAGE: makes room while the message is shown.")] public GameObject note;
        public ToastView toast;
        public RewardPopup popup;
        public DesignFit fit;
        public SlantFx fx;

        ProfileService _profiles; ISaveService _save; ISceneLoader _loader; Action _close;
        ProgressStore _progress; DailyRewardService _daily; CoinAdRewards _ads;
        bool _wired, _adPending; float _tick;

        public bool PopupOpen => popup != null && popup.IsOpen;
        public bool AdPending => _adPending;

        // ------------------------------------------------------------------ build
        static readonly Vector2 TL = new Vector2(0f, 1f);
        static readonly Color Pale = new Color(0.87f, 0.9f, 0.94f), Muted = new Color(0.6f, 0.64f, 0.72f);

        /// <summary>One tall card of layout_05: header, gold line, amount, two lines and a button. The pictures are added by the caller.</summary>
        static RectTransform Card(UITheme t, SlantArt art, Transform parent, string name, Sprite head, Sprite plate, Color colour, Color ink, float x, float delay, int order, string header, string amount, string line1, string line2, string buttonName, string button, out TextMeshProUGUI amountText, out TextMeshProUGUI text1, out TextMeshProUGUI text2, out UIButton b, SlantFx fx)
        {
            var root = UiFactory.CreateRect(name, parent); SlantKit.Put(root, x, 148f, 420f, 590f); fx.Slide(root, delay, 0f, -625f);
            var frame = SlantKit.Pic("Frame", root, art.cardBox); frame.type = Image.Type.Sliced; frame.pixelsPerUnitMultiplier = 1f / SlantKit.U; UiFactory.Stretch(frame.rectTransform);
            var wash = SlantKit.Pic("Wash", root, art.fadeDown, new Color(colour.r, colour.g, colour.b, 0.38f)); SlantKit.Put(wash.rectTransform, 2f, 80f, 416f, 265f);
            SlantKit.Put(SlantKit.Pic("Head", root, head).rectTransform, 0f, 0f, 420f, 80f);
            SlantPage.Line(art, "HeaderText", root, header, 16f, 20f, 388f, 42f, 36f, ink, 2f);
            void Edge(string side, float ex, float ey, float w, float h) => SlantKit.Put(SlantKit.Pic(side, root, art.white, colour).rectTransform, ex, ey, w, h);
            Edge("Top", 0f, 0f, 420f, 3f); Edge("Bottom", 0f, 587f, 420f, 3f); Edge("Left", 0f, 0f, 3f, 590f); Edge("Right", 417f, 0f, 3f, 590f);
            amountText = SlantPage.Line(art, "Amount", root, amount, 14f, 318f, 392f, 90f, 82f, Color.white, 1f);
            text1 = SlantPage.Line(art, "Line1", root, line1, 14f, 414f, 392f, 36f, 28f, Pale, 1f);
            text2 = SlantPage.Line(art, "Line2", root, line2, 14f, 452f, 392f, 30f, 22f, Muted, 2f);
            b = SlantKit.GoldButton(art, buttonName, root, button, TL, 60f, 494f, 300f, 74f, 44f, 24f);
            if (plate != art.gold) { var face = b.GetComponent<Image>(); face.sprite = plate; b.SetupSprites(plate, null, art.goldDisabled); SlantKit.Plate(face, 24f); b.label.color = Color.white; }
            SlantKit.Sweep(t, b.transform, 24f, 1.9f + order * 0.14f, 0.7f, 90f, 0.35f);
            SlantKit.Sweep(t, root, 0f, 1.6f + order * 0.14f, 0.7f, 90f, 0.07f);
            return root;
        }

        static void Art(Transform card, string name, Sprite sprite, float x, float y, float w, float h, float phase) => SlantPage.Bob(SlantPage.Picture(name, card, sprite, x, y, w, h), phase);

        public static GetCoinsScreen Build(UITheme t, Transform parent)
        {
            var art = SlantArt.Need();
            var root = UiFactory.CreateRect("GetCoinsScreen", parent); UiFactory.Stretch(root); root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<GetCoinsScreen>(); s.fx = root.gameObject.AddComponent<SlantFx>();
            s.BindBackground(SlantKit.Background(t, root, BackgroundId.SharedRoad, null, false));
            var shade = SlantKit.Shade(root, art.pageShade); shade.raycastTarget = true;   // no touch goes through to the menu during the fade
            SlantKit.Particles(art, root, 0.8f);
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();
            var content = SlantPage.Block("Content", layout);

            // ---- top: back and balance in the corners, title on the page
            s.backButton = SlantKit.BackChip(t, art, layout, 44f, 30f, 96f, 66f);
            var chip = SlantKit.ValueChip(t, art, layout, "CoinsChip", 44f, 30f, 250f, 66f, art.coin, 44f, 3f, out s.coinsText);
            s.titleText = SlantPage.Title(art, s.fx, content, "FREE COINS", 28f);
            s.fit.targets = new[] { content, (RectTransform)s.backButton.transform, chip.rectTransform };

            var ad = Card(t, art, content, "WatchAd", art.greenHead, art.greenButton, SlantKit.Hex(0x46d76e), Color.white, 100f, 0.35f, 0, "WATCH AD", "+" + CoinAdRewards.CoinsPerAd, "WATCH A SHORT VIDEO", LeftText(CoinAdRewards.AdsPerDay), "Watch", "WATCH", out s.adAmount, out _, out s.adLeft, out s.watchButton, s.fx);
            Art(ad, "Camera", art.camera, 65f, 103f, 250f, 190f, 0f); Art(ad, "Coin", art.coin, 273f, 217f, 86f, 86f, 1f);
            var daily = Card(t, art, content, "DailyReward", art.purpleHead, art.purplePlate, SlantKit.Hex(0xba6eff), Color.white, 558f, 0.49f, 1, "DAILY REWARD", "+100", "DAY 1 OF 7", "COME BACK EVERY DAY", "Claim", "CLAIM", out s.dailyAmount, out s.dailyDay, out s.dailyNote, out s.claimButton, s.fx);
            Art(daily, "Pouch", art.pouch, 85f, 98f, 250f, 200f, 2f);
            var level = Card(t, art, content, "TaxiLevel", art.goldHead, art.gold, SlantKit.Gold, SlantKit.Ink, 1016f, 0.63f, 2, "PLAY A TAXI LEVEL", "UP TO +930", "MORE STARS, MORE COINS", "HAPPY PASSENGERS PAY A BONUS", "Play", "PLAY", out s.levelAmount, out _, out _, out s.playButton, s.fx);
            Art(level, "Car", art.cityTaxi, 45f, 95f, 330f, 206f, 3f);

            var note = SlantKit.Glass(art, "Note", content, SlantKit.Slant, true); SlantKit.Put(note.rectTransform, 418f, 772f, 700f, 58f); SlantPage.GoldLine(note.transform); s.note = note.gameObject; s.fx.Slide(note.rectTransform, 0.9f, 0f, -150f);
            SlantPage.Line(art, "Text", note.transform, "USE COINS IN THE GARAGE TO BUY NEW CARS", 20f, 0f, 660f, 58f, 25f, Color.white, 3f);

            s.toast = SlantPage.Toast(art, content, 768f, 801f);   // in the place of the note, under the cards
            s.popup = RewardPopup.Build(t, root);
            SlantKit.Finish(s.fx, 0.4f);
            return s;
        }

        // ------------------------------------------------------------------ binding
        /// <param name="close">Goes back to the Main Menu (BACK and Android Back).</param>
        public void Bind(ProfileService profiles, ISaveService save, ISceneLoader loader, Action close)
        {
            _profiles = profiles; _save = save; _loader = loader; _close = close;
            Wire(); Reload();
        }

        void Wire()
        {
            if (_wired) return; _wired = true;
            backButton.Clicked += () => GoBack(); watchButton.Clicked += () => Watch(); claimButton.Clicked += () => Claim(); playButton.Clicked += () => Play();
            popup.OnOk = Refresh;
        }

        /// <summary>Reads the saved data again. One ProgressStore for everything on this screen: two of them would overwrite each other's coins.</summary>
        void Reload()
        {
            _progress = null; _daily = null; _ads = null;
            if (_profiles != null && _save != null && _profiles.HasCurrent)
            {
                _progress = new ProgressStore(_save, _profiles.CurrentProgressKey);
                _daily = new DailyRewardService(_save, _profiles.CurrentId, null, _progress.AddCoins); _ads = new CoinAdRewards(_save, _profiles.CurrentId, null, _progress.AddCoins);
            }
            int best = BestLevelCoins(); if (best > 0) Set(levelAmount, "UP TO +" + best.ToString("N0"));
            Refresh();
        }

        /// <summary>The most one level can pay: three stars and a mood of 100, from the real level data.</summary>
        public static int BestLevelCoins()
        {
            int best = 0; var catalog = LevelCatalog.Load(); if (catalog == null) return 0;
            foreach (var l in catalog.levels) if (l != null) best = Mathf.Max(best, StarRules.Coins(l, 3, 100f));
            return best;
        }

        // ------------------------------------------------------------------ view
        public static string LeftText(int left) => $"{left} OF {CoinAdRewards.AdsPerDay} LEFT TODAY";
        static void Set(TextMeshProUGUI tx, string text) { if (tx.text != text) tx.text = text; }

        public void Refresh()
        {
            Set(coinsText, (_progress != null ? _progress.Coins : 0).ToString("N0"));
            int left = _ads != null ? _ads.Left : 0; 
            var ad = RewardedAds.Real; bool real = ad.IsAvailable && Ads.IsOn(AdPlacement.RewardGetCoins), waiting = real && left > 0 && !_adPending && !ad.IsReady;
            Set(adLeft, !real ? NoAd : waiting ? (ad.LoadFailed ? NoAdNow : Loading) : LeftText(left)); Set(watchButton.label, left > 0 ? "WATCH" : "TOMORROW");
            Button(watchButton, left > 0 && !_adPending && !waiting);
            bool show = WatchVisible(real); if (watchButton.gameObject.activeSelf != show) watchButton.gameObject.SetActive(show);
            var st = _daily != null ? _daily.Peek() : new DailyStatus(1, DailyRewardService.RewardFor(1), false, false);
            Set(dailyAmount, "+" + st.reward.ToString("N0")); Set(dailyDay, $"DAY {st.day} OF {DailyRewardService.Days}"); Set(dailyNote, st.claimable || _daily == null ? "COME BACK EVERY DAY" : DailyRewardService.CountdownText(_daily.TimeToNext));
            Set(claimButton.label, st.claimable ? "CLAIM" : "CLAIMED"); Button(claimButton, st.claimable);
        }

        static void Button(UIButton b, bool on) { if (b.Interactable != on) b.Interactable = on; }

        void ShowMessage(string text) { toast.Show(text); note.SetActive(false); }

        void Update()
        {
            if (note.activeSelf == toast.IsShowing) note.SetActive(!toast.IsShowing);
            if (_adPending) RewardedAds.Real.Tick(Time.unscaledDeltaTime);
            _tick += Time.unscaledDeltaTime; if (_tick < 0.25f) return; _tick = 0f;
            if (!PopupOpen) Refresh();
        }

        void OnApplicationPause(bool paused) { if (!paused && _wired && !PopupOpen && !_adPending) Reload(); }
        public override void OnShown() { if (_wired) Refresh(); }
        void OnEnable() { if (Application.isPlaying && fx != null) fx.Show(0f); }   // the slide-in replays with each opening, during the fade and not after it
        public override void OnHidden() { toast.Hide(); if (popup.IsOpen) popup.gameObject.SetActive(false); }

        // ------------------------------------------------------------------ actions
        /// <summary>WATCH. Coins and the daily count change only in <see cref="OnAdWatched"/>, so without a real ad nothing is paid and no ad is used up. True when an ad was started.</summary>
        public bool Watch()
        {
            if (_adPending || PopupOpen || _ads == null || _ads.Left <= 0) return false;
            var ad = RewardedAds.Real;
            if (!ad.IsAvailable) { ShowMessage(NoAd); return false; }
            if (!Ads.IsOn(AdPlacement.RewardGetCoins)) return false;
            if (!ad.IsReady) { ShowMessage(ad.LoadFailed ? NoAdNow : Loading); return false; }
            AdsRewardedService.Placement = AdPlacement.RewardGetCoins;
            _adPending = true;
            if (!ad.Show(OnAdWatched, OnAdFailed)) { if (_adPending) OnAdFailed(); return false; }
            Refresh(); return true;
        }

        void OnAdWatched()
        {
            if (!_adPending) return; _adPending = false;
            int paid = _ads.Grant(); if (this == null) return;   // the scene was left meanwhile: the coins are saved, there is nothing to show
            Refresh(); if (paid > 0 && isActiveAndEnabled) { popup.Show(paid, false); Sfx.Play(SfxId.Coin); }
        }

        void OnAdFailed() { if (!_adPending) return; _adPending = false; if (this == null) return; Refresh(); ShowMessage(RewardedAds.Real.LoadFailed ? NoAdNow : NotFinished); }

        /// <summary>CLAIM: today's Daily Reward (the same saved streak as the Daily Reward pop-up).</summary>
        public bool Claim()
        {
            if (_daily == null || PopupOpen) return false;
            var st = _daily.Peek(); int paid = _daily.Claim(); if (paid <= 0) return false;
            toast.Hide(); Refresh(); popup.Show(paid, st.FreeCar); Sfx.Play(SfxId.Coin); return true;
        }

        /// <summary>PLAY: Level Selection, the same way as the TAXI MISSIONS card of Mode Selection.</summary>
        public bool Play() => ModeSelectionFlow.OnModeChosen(GameMode.TaxiMissions, _loader);

        public void GoBack() { Sfx.Play(SfxId.UiClose, 0.7f); _close?.Invoke(); }

        /// <summary>Android back: OK while the reward window is open, otherwise BACK.</summary>
        public override bool OnBack() { if (PopupOpen) popup.Close(); else GoBack(); return true; }
    }
}

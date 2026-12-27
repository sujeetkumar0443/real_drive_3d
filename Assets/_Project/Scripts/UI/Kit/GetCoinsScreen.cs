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
    /// "YOUR REWARD" window. PLAY: Level Selection. No light sweep, one shared text material, no layout groups; per-frame code: four checks a second for the countdown.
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

        ProfileService _profiles; ISaveService _save; ISceneLoader _loader; Action _close;
        ProgressStore _progress; DailyRewardService _daily; CoinAdRewards _ads;
        bool _wired, _adPending; float _tick;

        public bool PopupOpen => popup != null && popup.IsOpen;
        public bool AdPending => _adPending;

        // ------------------------------------------------------------------ build
        static readonly Vector2 TL = new Vector2(0f, 1f), TC = new Vector2(0.5f, 1f), TR = Vector2.one, MID = new Vector2(0.5f, 0.5f), BC = new Vector2(0.5f, 0f), ML = new Vector2(0f, 0.5f);
        static readonly Color Gold = new Color(1f, 0.82f, 0.2f), Strip = new Color(0.03f, 0.07f, 0.16f, 0.82f);

        static Image Pic(string name, Transform parent, Sprite sprite, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, bool sliced = false)
        {
            var im = UiFactory.CreateImage(name, parent, Color.white); im.sprite = sprite; im.raycastTarget = false; if (sliced) im.type = Image.Type.Sliced; else im.preserveAspect = true;
            UiFactory.Place(im.rectTransform, anchor, pivot, pos, size); return im;
        }

        /// <summary>Text without an outline: all texts of the screen then share the font's own material (one SetPass). Shrinks to 60% instead of leaving its box.</summary>
        static TextMeshProUGUI Txt(UITheme t, Transform parent, string name, string text, int size, Color color, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 box, bool italic = true)
        {
            var tx = KitFactory.Text(t, name, parent, text, size, TextAlignmentOptions.Center, false, color); tx.enableAutoSizing = true; tx.fontSizeMax = size; tx.fontSizeMin = size * 0.6f;
            tx.fontStyle = italic ? FontStyles.Bold | FontStyles.Italic : FontStyles.Bold; UiFactory.Place(tx.rectTransform, anchor, pivot, pos, box); return tx;
        }

        /// <summary>One tall card: frame, header strip, picture, amount, two lines and a button.</summary>
        static RectTransform Card(UITheme t, Transform parent, string name, float x, Sprite frame, string header, Sprite icon, float iconSize, string amount, string line1, string line2, string buttonName, string button, out TextMeshProUGUI amountText, out TextMeshProUGUI text1, out TextMeshProUGUI text2, out UIButton b)
        {
            var root = UiFactory.CreateRect(name, parent); UiFactory.Place(root, TL, TL, new Vector2(x, -236f), new Vector2(540f, 640f));
            Pic("Frame", root, frame, MID, MID, Vector2.zero, new Vector2(540f, 640f), true).pixelsPerUnitMultiplier = 0.8f;
            var strip = Pic("Header", root, t.roundedRect, TC, TC, new Vector2(0f, -22f), new Vector2(490f, 76f), true); strip.color = Strip;
            Txt(t, strip.transform, "HeaderText", header, 42, Color.white, MID, MID, new Vector2(0f, 1f), new Vector2(420f, 64f));
            Pic("Icon", root, icon, TC, TC, new Vector2(0f, -116f), new Vector2(iconSize, 210f));
            amountText = Txt(t, root, "Amount", amount, 80, Color.white, TC, TC, new Vector2(0f, -330f), new Vector2(430f, 92f));
            text1 = Txt(t, root, "Line1", line1, 30, Color.white, TC, TC, new Vector2(0f, -424f), new Vector2(480f, 42f), false);
            text2 = Txt(t, root, "Line2", line2, 26, new Color(0.88f, 0.95f, 1f), TC, TC, new Vector2(0f, -466f), new Vector2(450f, 38f), false);
            b = KitFactory.Button(t, buttonName, root, button, ButtonVariant.Green, new Vector2(400f, 96f), UiIcon.None, null, false); UiFactory.Place((RectTransform)b.transform, BC, BC, new Vector2(0f, 28f), new Vector2(400f, 96f));
            return root;
        }

        public static GetCoinsScreen Build(UITheme t, Transform parent)
        {
            var art = MenuArt.Load(); var reward = RewardArt.Load(); var panelArt = CountryArt.Load();
            if (art == null || reward == null || panelArt == null) throw new InvalidOperationException("MenuArt / RewardArt / CountryArt missing: build the menu art and the Daily Reward screen first.");
            var root = UiFactory.CreateRect("GetCoinsScreen", parent); UiFactory.Stretch(root); root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<GetCoinsScreen>();
            s.BindBackground(UIBackground.Build(root, BackgroundId.SharedRoad, t.backgroundGradient));
            var dim = UiFactory.CreateImage("Dim", root, new Color(0f, 0.02f, 0.08f, 0.35f)); UiFactory.Stretch(dim.rectTransform); dim.raycastTarget = true;   // no touch goes through to the menu during the fade

            // ---- top bar, the same as the Main Menu: the band is full width, its contents stay inside the safe area
            var band = Pic("TopBar", root, art.topBar, TC, TC, Vector2.zero, new Vector2(0f, 168f), true); band.rectTransform.anchorMin = TL; band.rectTransform.anchorMax = TR; band.rectTransform.sizeDelta = new Vector2(0f, 168f);
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var back = Pic("Back", safe, art.backButton, TL, TL, new Vector2(6f, -4f), new Vector2(160f, 132f)); s.backButton = back.gameObject.AddComponent<UIButton>(); s.backButton.SetupSprites(art.backButton);
            Pic("Arrow", back.transform, t.Icon(UiIcon.Back), MID, MID, new Vector2(-8f, 2f), new Vector2(72f, 72f));
            Pic("TitleGlow", safe, t.glow, TC, TC, new Vector2(0f, 10f), new Vector2(820f, 190f)).color = new Color(0.4f, 0.8f, 1f, 0.45f);
            s.titleText = Txt(t, safe, "Title", "FREE COINS", 84, Color.white, TC, TC, new Vector2(0f, -22f), new Vector2(760f, 100f));
            s.titleText.enableVertexGradient = true; s.titleText.colorGradient = new VertexGradient(new Color(0.95f, 1f, 1f), new Color(0.95f, 1f, 1f), new Color(0.35f, 0.7f, 1f), new Color(0.35f, 0.7f, 1f));
            var pill = Pic("CoinsPill", safe, art.coinsPill, TR, TR, new Vector2(-40f, -30f), new Vector2(320f, 65f), true);
            Pic("Coin", pill.transform, IconLibrary.Get(IconId.Coin), ML, ML, new Vector2(10f, 0f), new Vector2(58f, 58f));
            s.coinsText = Txt(t, pill.transform, "Amount", "0", 44, Gold, MID, MID, new Vector2(24f, 1f), new Vector2(210f, 54f));

            // ---- cards: one 1920x1080 block that shrinks on other screen shapes
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();
            var content = UiFactory.CreateRect("Content", layout); UiFactory.Place(content, TC, TC, Vector2.zero, new Vector2(1920f, 1080f)); s.fit.targets = new[] { content };
            Card(t, content, "WatchAd", 110f, reward.dayBlue, "WATCH AD", IconLibrary.Get(IconId.VideoCoins), 230f, "+" + CoinAdRewards.CoinsPerAd, "WATCH A SHORT VIDEO", LeftText(CoinAdRewards.AdsPerDay), "Watch", "WATCH", out s.adAmount, out _, out s.adLeft, out s.watchButton);
            Card(t, content, "DailyReward", 690f, reward.dayGold, "DAILY REWARD", IconLibrary.Get(IconId.CoinBag), 230f, "+100", "DAY 1 OF 7", "COME BACK EVERY DAY", "Claim", "CLAIM", out s.dailyAmount, out s.dailyDay, out s.dailyNote, out s.claimButton);
            Card(t, content, "TaxiLevel", 1270f, reward.dayGreen, "PLAY A TAXI LEVEL", IconLibrary.Get(IconId.CarGarage), 300f, "UP TO +930", "MORE STARS, MORE COINS", "HAPPY PASSENGERS PAY A BONUS", "Play", "PLAY", out s.levelAmount, out _, out _, out s.playButton);

            var note = Pic("Note", content, t.roundedRect, BC, BC, new Vector2(0f, 62f), new Vector2(1000f, 72f), true); note.color = new Color(0.03f, 0.07f, 0.16f, 0.85f); s.note = note.gameObject;
            Txt(t, note.transform, "Text", "USE COINS IN THE GARAGE TO BUY NEW CARS", 32, new Color(0.75f, 0.92f, 1f), MID, MID, Vector2.zero, new Vector2(960f, 56f));

            s.toast = ToastView.Build(t, content); ((RectTransform)s.toast.transform).anchoredPosition = new Vector2(0f, 50f);   // over the note, under the cards
            s.popup = RewardPopup.Build(t, panelArt, root);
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
            int best = BestLevelCoins(); if (best > 0) Set(levelAmount, "UP TO +" + best);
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
            Set(dailyAmount, "+" + st.reward); Set(dailyDay, $"DAY {st.day} OF {DailyRewardService.Days}"); Set(dailyNote, st.claimable || _daily == null ? "COME BACK EVERY DAY" : DailyRewardService.CountdownText(_daily.TimeToNext));
            Set(claimButton.label, st.claimable ? "CLAIM" : "CLAIMED"); Button(claimButton, st.claimable);
        }

        static void Button(UIButton b, bool on) { if (b.Interactable != on) b.Interactable = on; }

        void ShowMessage(string text) { if (!toast.text.enableAutoSizing) { toast.text.fontSizeMax = toast.text.fontSize; toast.text.fontSizeMin = 18f; toast.text.margin = new Vector4(40f, 0f, 40f, 0f); toast.text.enableAutoSizing = true; } toast.Show(text); note.SetActive(false); }

        void Update()
        {
            if (note.activeSelf == toast.IsShowing) note.SetActive(!toast.IsShowing);
            if (_adPending) RewardedAds.Real.Tick(Time.unscaledDeltaTime);
            _tick += Time.unscaledDeltaTime; if (_tick < 0.25f) return; _tick = 0f;
            if (!PopupOpen) Refresh();
        }

        void OnApplicationPause(bool paused) { if (!paused && _wired && !PopupOpen && !_adPending) Reload(); }
        public override void OnShown() { if (_wired) Refresh(); }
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
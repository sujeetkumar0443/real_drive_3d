using System.Collections.Generic;
using System.Globalization;
using RealDrive.Core;
using RealDrive.Levels;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Flow step 14: CAR SELECTION. Top bar (BACK, driver, title, coins, "+"), SPECIFICATION panel, BUY / SELECT, one card per car and one medium ad space.
    /// The centre is the 3D car of <see cref="GarageCarViewer"/>, turned through the <see cref="CarDragArea"/> behind everything. The background picture sits on its own camera canvas behind the car.
    /// Purchases and the selection are saved at once through <see cref="CarService"/>. Only the specification bars animate here (0.25 s after a change).
    /// </summary>
    public sealed class GarageScreen : UIScreen
    {
        // ---- reference layout (1920x1080, top-left origin)
        public const float BarHeight = 104f, CardPitch = 302f, BarSeconds = 0.25f;
        public static readonly Vector2 BackPosition = new Vector2(30f, 14f), BackSize = new Vector2(130f, 76f);
        public static readonly Vector2 CoinsPosition = new Vector2(1500f, 16f), CoinsSize = new Vector2(280f, 70f);
        public static readonly Vector2 PlusPosition = new Vector2(1790f, 16f), PlusSize = new Vector2(90f, 70f);
        public static readonly Vector2 SpecPosition = new Vector2(36f, 170f), SpecSize = new Vector2(330f, 330f);
        public static readonly Vector2 BuyPosition = new Vector2(1380f, 540f), SelectPosition = new Vector2(1380f, 672f), ActionSize = new Vector2(480f, 110f);
        public static readonly Vector2 CardSize = new Vector2(286f, 140f);
        public const float StripY = 885f, StripHeight = 170f, StripWidth = 1836f, StripPadding = 14f;

        public const string ComingSoon = "COMING SOON", NotEnough = "NOT ENOUGH COINS", Unlocked = "CAR UNLOCKED", SelectText = "SELECT", SelectedText = "SELECTED";
        public static readonly string[] StatLabels = { "SPEED", "POWER", "HANDLING", "ACCELERATION" };

        public CarDragArea dragArea;
        public UIButton backButton, plusButton, buyButton, selectButton;
        public Image portrait;
        public TextMeshProUGUI titleText, nameText, levelText, coinsText, priceText, selectLabel;
        public Image[] bars = new Image[4];
        public ToastView toast;
        public DesignFit fit;
        public ScrollRect strip;
        public RectTransform stripContent, specPanel, actionsGroup;
        public List<GarageCardView> cards = new List<GarageCardView>();
        public GarageCarViewer viewer;

        [SerializeField] UITheme _theme;
        [SerializeField] GarageArt _art;
        CarService _cars; ProfileService _profiles; ISceneLoader _loader;
        readonly float[] _from = new float[4], _to = new float[4];
        float _barTime = BarSeconds;
        string _preview = "";
        bool _bound, _wired;

        static readonly Vector2 TL = new Vector2(0f, 1f), TR = new Vector2(1f, 1f), BL = new Vector2(0f, 0f), TC = new Vector2(0.5f, 1f), BC = new Vector2(0.5f, 0f), MID = new Vector2(0.5f, 0.5f), LM = new Vector2(0f, 0.5f);
        static readonly Color Navy = new Color(0.02f, 0.05f, 0.16f), Brown = new Color(0.2f, 0.08f, 0f), Gold = new Color(1f, 0.82f, 0.2f), Ink = new Color(0.16f, 0.09f, 0f), DeepGreen = new Color(0.02f, 0.12f, 0.08f);

        public CarService Cars => _cars;
        public string PreviewId => _preview;
        public bool IsBound => _bound;
        public float BarTarget(int i) => _to[i];

        // ------------------------------------------------------------------ build helpers
        static Image Pic(string name, Transform parent, Sprite sprite, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size, bool raycast = false)
        {
            var im = UiFactory.CreateImage(name, parent, Color.white); im.sprite = sprite; im.raycastTarget = raycast;
            UiFactory.Place(im.rectTransform, anchor, pivot, pos, size);
            return im;
        }

        /// <summary>Image placed by its top-left corner in the reference layout.</summary>
        static Image At(string name, Transform parent, Sprite sprite, float x, float y, Vector2 size, bool raycast = false) => Pic(name, parent, sprite, TL, TL, new Vector2(x, -y), size, raycast);

        static TextMeshProUGUI Txt(UITheme t, Transform parent, string name, string text, int size, TextAlignmentOptions align, Color color, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 box, Color? outline = null)
        {
            var tmp = KitFactory.Text(t, name, parent, text, size, align, outline.HasValue, color);
            if (outline.HasValue) tmp.outlineColor = outline.Value;
            tmp.enableAutoSizing = true; tmp.fontSizeMax = size; tmp.fontSizeMin = size * 0.6f;
            UiFactory.Place(tmp.rectTransform, anchor, pivot, pos, box);
            return tmp;
        }

        static UIButton Btn(string name, Transform parent, Sprite normal, Sprite pressed, float x, float y, Vector2 size)
        {
            var img = At(name, parent, normal, x, y, size, true);
            var b = img.gameObject.AddComponent<UIButton>(); b.SetupSprites(normal, pressed);
            return b;
        }

        /// <summary>An invisible top-left anchored block that DesignFit scales around its own corner.</summary>
        static RectTransform Group(string name, Transform parent, Vector2 anchor, Vector2 size)
        {
            var r = UiFactory.CreateRect(name, parent); UiFactory.Place(r, anchor, anchor, Vector2.zero, size);
            return r;
        }

        // ------------------------------------------------------------------ build
        public static GarageScreen Build(UITheme t, Transform parent, CarCatalog catalog)
        {
            var art = GarageArt.Load();
            if (art == null || !art.Complete) throw new System.InvalidOperationException("Garage art missing: run Real Drive > UI > Build Garage Screen first.");
            var root = UiFactory.CreateRect("GarageScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<GarageScreen>(); s._theme = t; s._art = art;

            // ---- the drag area is the FIRST child: everything else is drawn above it and takes its own taps
            var drag = UiFactory.CreateImage("CarDragArea", root, new Color(0f, 0f, 0f, 0f)); UiFactory.Stretch(drag.rectTransform); drag.raycastTarget = true;
            s.dragArea = drag.gameObject.AddComponent<CarDragArea>();

            // ---- top bar band (full width, also behind the notch)
            var band = UiFactory.CreateImage("TopBand", root, new Color(0.02f, 0.07f, 0.16f, 0.9f)); band.raycastTarget = true;
            var br = band.rectTransform; br.anchorMin = TL; br.anchorMax = TR; br.pivot = TC; br.anchoredPosition = Vector2.zero; br.sizeDelta = new Vector2(0f, BarHeight);
            var edge = UiFactory.CreateImage("Edge", band.transform, new Color(0.3f, 0.82f, 1f, 1f)); edge.raycastTarget = false;
            var er = edge.rectTransform; er.anchorMin = Vector2.zero; er.anchorMax = new Vector2(1f, 0f); er.pivot = BC; er.anchoredPosition = Vector2.zero; er.sizeDelta = new Vector2(0f, 4f);

            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();

            // ---- top left: BACK, portrait, name, level chip
            var topLeft = Group("TopLeft", layout, TL, new Vector2(590f, BarHeight));
            s.backButton = Btn("Back", topLeft, art.back, null, BackPosition.x, BackPosition.y, BackSize);
            Pic("Arrow", s.backButton.transform, t.Icon(UiIcon.Back), MID, MID, new Vector2(-4f, 3f), new Vector2(50f, 50f)).preserveAspect = true;
            var frame = At("PortraitFrame", topLeft, art.portraitFrame, 184f, 10f, new Vector2(84f, 84f));
            var clip = UiFactory.CreateRect("PortraitClip", frame.transform); UiFactory.Place(clip, MID, MID, Vector2.zero, new Vector2(76f, 76f)); clip.gameObject.AddComponent<RectMask2D>();
            s.portrait = Pic("Portrait", clip, null, TC, TC, new Vector2(0f, 2f), new Vector2(76f, 95f)); s.portrait.preserveAspect = true;
            s.nameText = Txt(t, topLeft, "Name", "DRIVER", 34, TextAlignmentOptions.MidlineLeft, Color.white, TL, TL, new Vector2(292f, -10f), new Vector2(290f, 46f), Navy);
            var chip = At("LevelChip", topLeft, art.chip, 292f, 58f, new Vector2(250f, 38f));
            s.levelText = Txt(t, chip.transform, "Text", "LEVEL 1 | GEN: MALE", 20, TextAlignmentOptions.Center, Color.white, MID, MID, new Vector2(0f, 1f), new Vector2(232f, 30f));

            // ---- title
            var top = Group("TopCentre", layout, TC, new Vector2(720f, BarHeight));
            s.titleText = Txt(t, top, "Title", "CAR SELECTION", 62, TextAlignmentOptions.Center, Color.white, MID, MID, Vector2.zero, new Vector2(720f, 90f), new Color(0.05f, 0.22f, 0.5f));
            s.titleText.fontStyle = FontStyles.Italic | FontStyles.UpperCase | FontStyles.Bold;
            s.titleText.enableVertexGradient = true; s.titleText.colorGradient = new VertexGradient(new Color(0.9f, 0.98f, 1f), new Color(0.9f, 0.98f, 1f), new Color(0.35f, 0.7f, 1f), new Color(0.35f, 0.7f, 1f));

            // ---- top right: coins and "+" (positions relative to a 1920 wide layout)
            var topRight = Group("TopRight", layout, TR, new Vector2(440f, BarHeight));
            float rx = 1920f - 440f;
            var pill = At("CoinsPill", topRight, art.coinPill, CoinsPosition.x - rx, CoinsPosition.y, CoinsSize);
            Pic("Coin", pill.transform, IconLibrary.Get(IconId.Coin), LM, LM, new Vector2(12f, 0f), new Vector2(56f, 56f)).preserveAspect = true;
            s.coinsText = Txt(t, pill.transform, "Amount", "0", 40, TextAlignmentOptions.Center, Gold, MID, MID, new Vector2(24f, 1f), new Vector2(190f, 52f), Brown);
            s.plusButton = Btn("Plus", topRight, art.plus, null, PlusPosition.x - rx, PlusPosition.y, PlusSize);
            Pic("Glyph", s.plusButton.transform, t.Icon(UiIcon.Plus), MID, MID, new Vector2(0f, 3f), new Vector2(40f, 40f)).preserveAspect = true;

            // ---- SPECIFICATION panel
            var left = Group("Left", layout, TL, new Vector2(SpecPosition.x + SpecSize.x, SpecPosition.y + SpecSize.y));
            var spec = At("Specification", left, art.specPanel, SpecPosition.x, SpecPosition.y, SpecSize, true); s.specPanel = spec.rectTransform;
            var tab = At("Tab", spec.transform, art.specTab, -6f, -24f, new Vector2(272f, 54f));
            Txt(t, tab.transform, "Text", "SPECIFICATION", 26, TextAlignmentOptions.Center, Color.white, MID, MID, new Vector2(0f, 2f), new Vector2(240f, 40f), Navy);
            for (int i = 0; i < 4; i++)
            {
                float y = 56f + i * 66f;
                Txt(t, spec.transform, "Label" + i, StatLabels[i], 22, TextAlignmentOptions.MidlineLeft, Color.white, TL, TL, new Vector2(24f, -y), new Vector2(282f, 30f), Navy);
                var track = At("Track" + i, spec.transform, art.barTrack, 24f, y + 34f, new Vector2(282f, 14f)); track.type = Image.Type.Sliced;
                var fill = UiFactory.CreateImage("Fill", track.transform, Color.white); fill.sprite = art.barFill; fill.type = Image.Type.Sliced; fill.raycastTarget = false;
                var fr = fill.rectTransform; fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(0f, 1f); fr.offsetMin = new Vector2(1f, 2f); fr.offsetMax = new Vector2(-1f, -2f);
                s.bars[i] = fill;
            }

            // ---- right: ad, BUY, SELECT
            var right = Group("Right", layout, TR, new Vector2(540f, SelectPosition.y + ActionSize.y)); s.actionsGroup = right;
            float ax = 1920f - 540f;

            s.buyButton = Btn("Buy", right, art.buy, art.buyPressed, BuyPosition.x - ax, BuyPosition.y, ActionSize);
            s.buyButton.gameObject.AddComponent<UiSound>().role = UiSoundRole.Silent;   // Buy() plays confirm or error
            Txt(t, s.buyButton.transform, "Label", "BUY", 66, TextAlignmentOptions.Center, Ink, LM, LM, new Vector2(56f, 4f), new Vector2(160f, 84f));
            Pic("Coin", s.buyButton.transform, IconLibrary.Get(IconId.Coin), LM, LM, new Vector2(232f, 3f), new Vector2(56f, 56f)).preserveAspect = true;
            s.priceText = Txt(t, s.buyButton.transform, "Price", "0", 40, TextAlignmentOptions.MidlineLeft, Ink, LM, LM, new Vector2(298f, 4f), new Vector2(150f, 56f));
            Shimmer(t, s.buyButton, art.buy, ActionSize);

            s.selectButton = Btn("Select", right, art.select, art.selectPressed, SelectPosition.x - ax, SelectPosition.y, ActionSize);
            s.selectButton.UseSet(art.select, art.selectPressed, art.selected);
            s.selectButton.icon = Pic("Check", s.selectButton.transform, t.Icon(UiIcon.Check), LM, LM, new Vector2(52f, 4f), new Vector2(60f, 60f));
            s.selectButton.icon.preserveAspect = true; s.selectButton.icon.color = DeepGreen;
            s.selectLabel = Txt(t, s.selectButton.transform, "Label", SelectText, 64, TextAlignmentOptions.Center, DeepGreen, LM, LM, new Vector2(120f, 4f), new Vector2(310f, 84f));
            s.selectButton.label = s.selectLabel;

            // ---- card strip
            var bottom = Group("Bottom", layout, BC, new Vector2(StripWidth, 1080f - StripY));
            var view = At("Strip", bottom, null, 0f, 0f, new Vector2(StripWidth, StripHeight), true); view.color = new Color(0f, 0f, 0f, 0f);
            view.gameObject.AddComponent<RectMask2D>();
            s.strip = view.gameObject.AddComponent<ScrollRect>(); s.strip.horizontal = true; s.strip.vertical = false; s.strip.movementType = ScrollRect.MovementType.Elastic;
            var content = UiFactory.CreateRect("Content", view.transform); s.stripContent = content;
            int count = catalog.cars.Count;
            float contentWidth = count * CardPitch - (CardPitch - CardSize.x) + StripPadding * 2f;
            content.anchorMin = TL; content.anchorMax = TL; content.pivot = TL; content.sizeDelta = new Vector2(contentWidth, StripHeight);
            content.anchoredPosition = new Vector2(Mathf.Max(0f, (StripWidth - contentWidth) * 0.5f), 0f);   // few cards sit in the middle
            s.strip.content = content; s.strip.viewport = view.rectTransform;
            s.strip.enabled = contentWidth > StripWidth;
            for (int i = 0; i < count; i++) s.cards.Add(BuildCard(t, art, content, catalog.cars[i], StripPadding + i * CardPitch));

            s.toast = ToastView.Build(t, safe);
            s.fit.targets = new[] { topLeft, top, topRight, left, right, bottom };
            return s;
        }

        static void Shimmer(UITheme t, UIButton b, Sprite shape, Vector2 size)
        {
            if (!t.shimmerEnabled || t.shimmerStreak == null) return;
            var clip = Pic("ShimmerClip", b.transform, shape, MID, MID, Vector2.zero, size);
            clip.transform.SetAsFirstSibling();   // under the label, the coin and the price
            clip.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var streak = UiFactory.CreateImage("Shimmer", clip.transform, Color.white); streak.sprite = t.shimmerStreak; streak.raycastTarget = false;
            var r = streak.rectTransform; r.anchorMin = r.anchorMax = LM; r.pivot = MID; r.sizeDelta = new Vector2(240f, size.y);
            streak.gameObject.SetActive(false);
            var sh = clip.gameObject.AddComponent<UIShimmer>(); sh.streak = streak; sh.Configure(3f, 1.2f, 0.6f, -20f, 0f);
            b.shimmer = sh;
        }

        static GarageCardView BuildCard(UITheme t, GarageArt art, RectTransform content, CarInfo car, float x)
        {
            var holder = UiFactory.CreateRect("Card_" + car.id, content); UiFactory.Place(holder, TL, TL, new Vector2(x, -15f), CardSize);
            var v = holder.gameObject.AddComponent<GarageCardView>(); v.carId = car.id;
            v.glow = Pic("Glow", holder, art.cardGlow, MID, MID, Vector2.zero, CardSize + new Vector2(28f, 28f));
            v.face = Pic("Face", holder, art.cardOwned, MID, MID, Vector2.zero, CardSize, true);
            v.button = v.face.gameObject.AddComponent<UIButton>(); v.button.SetupSprites(art.cardOwned);
            var band = Pic("NameBand", v.face.transform, null, TL, TL, new Vector2(10f, -10f), new Vector2(CardSize.x - 20f, 30f)); band.color = new Color(0f, 0f, 0f, 0.28f);
            v.thumbnail = Pic("Thumbnail", v.face.transform, car.thumbnail, BL, BL, new Vector2(78f, 2f), new Vector2(204f, 128f)); v.thumbnail.preserveAspect = true; v.thumbnail.enabled = car.thumbnail != null;
            v.title = Txt(t, v.face.transform, "Name", car.displayName.ToUpperInvariant(), 20, TextAlignmentOptions.MidlineLeft, Color.white, TL, TL, new Vector2(18f, -10f), new Vector2(CardSize.x - 36f, 30f), Navy);
            v.padlock = Pic("Padlock", v.face.transform, art.padlock, BL, BL, new Vector2(24f, 38f), new Vector2(40f, 48f));
            v.locked = Txt(t, v.face.transform, "Locked", "LOCKED", 18, TextAlignmentOptions.MidlineLeft, Color.white, BL, BL, new Vector2(16f, 10f), new Vector2(100f, 26f), Navy);
            return v;
        }

        // ------------------------------------------------------------------ binding
        public void Bind(CarService cars, ProfileService profiles, ISceneLoader loader, GarageCarViewer carViewer)
        {
            _cars = cars; _profiles = profiles; _loader = loader; _bound = true;
            viewer = carViewer;
            if (dragArea != null) dragArea.viewer = carViewer;
            if (_theme == null) _theme = UITheme.Load();
            if (_art == null) _art = GarageArt.Load();
            Wire();
            Thumbnails();
            RefreshDriver();
            Preview(_cars.Selected, false);
            for (int i = 0; i < 4; i++) SetBar(i, _to[i]);
            _barTime = BarSeconds;
            Relayout();
            ScrollTo(_preview);
        }

        /// <summary>Applies the screen fit and centres the car between the SPECIFICATION panel and the buttons.</summary>
        public void Relayout()
        {
            if (fit != null) fit.Apply();
            if (viewer == null || viewer.viewCamera == null) return;
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;
            var full = (RectTransform)canvas.transform;
            if (full.rect.width <= 1f) return;
            var corners = new Vector3[4];
            specPanel.GetWorldCorners(corners); float l = full.InverseTransformPoint(corners[2]).x;
            ((RectTransform)buyButton.transform).GetWorldCorners(corners); float r = full.InverseTransformPoint(corners[0]).x;
            viewer.CentreAt(((l + r) * 0.5f - full.rect.xMin) / full.rect.width);
        }

        /// <summary>Cars without a thumbnail get ONE snapshot, kept for the life of the screen.</summary>
        void Thumbnails()
        {
            foreach (var card in cards)
            {
                var car = _cars.Catalog.Get(card.carId);
                if (car == null || card.thumbnail.sprite != null || car.previewPrefab == null) continue;
                var tex = GarageCarViewer.Snapshot(car.previewPrefab, 256, 160);
                card.thumbnail.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), MID);
                card.thumbnail.enabled = true;
            }
        }

        void Wire()
        {
            if (_wired) return; _wired = true;
            backButton.Clicked += () => GoBack();
            plusButton.Clicked += () => toast.Show(ComingSoon);
            buyButton.Clicked += Buy;
            selectButton.Clicked += Select;
            foreach (var card in cards) { var id = card.carId; card.button.Clicked += () => Preview(id); }
        }

        /// <summary>Shows a car on the turntable (does not select or buy it).</summary>
        public void Preview(string id, bool animate = true)
        {
            var car = _cars.Catalog.Get(id);
            if (car == null) return;
            _preview = id;
            if (viewer != null) viewer.Show(car, animate);
            for (int i = 0; i < 4; i++) _from[i] = bars[i].rectTransform.anchorMax.x;
            _to[0] = car.speed; _to[1] = car.power; _to[2] = car.handling; _to[3] = car.acceleration;
            _barTime = 0f;
            Refresh();
        }

        public void Select() { if (_cars.Select(_preview)) Refresh(); }

        public void Buy()
        {
            var result = _cars.TryBuy(_preview);
            if (result == BuyResult.NotEnoughCoins) { toast.Show(NotEnough); Sfx.Play(SfxId.UiError, 0.7f); }
            else if (result == BuyResult.Bought) { toast.Show(Unlocked); Sfx.Play(SfxId.UiConfirm, 0.7f); }
            Refresh();
        }

        /// <summary>Coins, BUY / SELECT / SELECTED for the previewed car and the card colours.</summary>
        public void Refresh()
        {
            var car = _cars.Catalog.Get(_preview);
            if (car == null) return;
            coinsText.text = _cars.Coins.ToString("N0", CultureInfo.InvariantCulture);
            string selected = _cars.Selected;
            bool owned = _cars.IsOwned(_preview), isSelected = owned && selected == _preview;
            buyButton.gameObject.SetActive(!owned);
            priceText.text = car.price.ToString("N0", CultureInfo.InvariantCulture);
            selectButton.gameObject.SetActive(owned);
            selectButton.Interactable = !isSelected;
            selectLabel.text = isSelected ? SelectedText : SelectText;
            foreach (var card in cards)
                card.SetState(!_cars.IsOwned(card.carId) ? CarCardState.Locked : card.carId == selected ? CarCardState.Selected : CarCardState.Owned, _art);
        }

        void RefreshDriver()
        {
            var p = _profiles != null ? _profiles.Current : null;
            nameText.text = p != null ? p.name : "DRIVER";
            var look = _profiles != null ? _profiles.CurrentLook : new DriverLook(Gender.Unset, 0);
            levelText.text = MainMenuScreen.ChipText(_cars.Level, look.gender);
            var lib = CharacterLibrary.Load();
            var entry = lib != null && look.gender != Gender.Unset ? lib.Get(look.gender, look.index) : null;
            portrait.sprite = entry != null ? entry.portrait : null; portrait.enabled = portrait.sprite != null;
        }

        void ScrollTo(string id)
        {
            if (strip == null || !strip.enabled) return;
            int i = cards.FindIndex(c => c.carId == id);
            if (i < 0) return;
            float width = stripContent.sizeDelta.x;
            float x = Mathf.Clamp(StripPadding + i * CardPitch + CardSize.x * 0.5f - StripWidth * 0.5f, 0f, Mathf.Max(0f, width - StripWidth));
            stripContent.anchoredPosition = new Vector2(-x, 0f);
        }

        void SetBar(int i, float value)
        {
            var r = bars[i].rectTransform;
            r.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
        }

        /// <summary>One animation step of the specification bars (Update passes unscaled time).</summary>
        public void Tick(float dt)
        {
            if (_barTime >= BarSeconds) return;
            _barTime = Mathf.Min(BarSeconds, _barTime + dt);
            float k = Mathf.SmoothStep(0f, 1f, _barTime / BarSeconds);
            for (int i = 0; i < 4; i++) SetBar(i, Mathf.Lerp(_from[i], _to[i], k));
        }

        void Update() { Tick(Time.unscaledDeltaTime); }

        void OnRectTransformDimensionsChange() { if (_bound) Relayout(); }

        public bool GoBack() => LoadingFlow.Go(_loader, SceneNames.MainMenu);

        /// <summary>Android Back: always consumed (BACK).</summary>
        public override bool OnBack() { GoBack(); return true; }

        void Start()
        {
            if (!_bound)
            {
                var gs = GameServices.Instance;
                if (gs == null) { SceneManager.LoadScene(SceneNames.Bootstrap); return; }
                gs.TryGet(out ISaveService save); gs.TryGet(out ISceneLoader loader); gs.TryGet(out ProfileService profiles);
                var catalog = CarCatalog.Load();
                Bind(new CarService(catalog, save, profiles), profiles, loader, viewer);
            }
            else Relayout();
            UiFactory.EnsureEventSystem();
            var mgr = FindAnyObjectByType<UIScreenManager>();
            if (mgr != null && mgr.Count == 0) mgr.Push(this, true);
        }

        /// <summary>Every button that is visible now (ad-gap tests).</summary>
        public void CollectButtons(List<RectTransform> into)
        {
            foreach (var b in new[] { backButton, plusButton, buyButton, selectButton })
                if (b != null && b.gameObject.activeInHierarchy) into.Add((RectTransform)b.transform);
        }
    }
}

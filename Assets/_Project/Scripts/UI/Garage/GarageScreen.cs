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
    /// Flow step 14: CAR SELECTION (layout_11, PROMPT_77). BACK, driver, title, coins and "+", the car name, SPECIFICATION, BUY / SELECT and one card per car.
    /// The centre is the 3D showroom with the car of <see cref="GarageCarViewer"/>, turned through the <see cref="CarDragArea"/> behind everything.
    /// Purchases and the selection are saved at once through <see cref="CarService"/>. The screen slides in (<see cref="SlantFx"/>); the specification bars run to a new value in 0.25 s.
    /// </summary>
    public sealed class GarageScreen : UIScreen
    {
        // ---- layout_11 (1536x864 pixels, x 1.25)
        public const float CardPitch = 247f * 1.25f, BarSeconds = 0.25f;
        public static readonly Vector2 CardSize = new Vector2(240f, 128f) * 1.25f;
        public const float StripWidth = 1486f * 1.25f, StripHeight = 140f * 1.25f, StripBottom = 16f * 1.25f, StripPadding = 2f;
        /// <summary>Layout pixels from the right edge at which the SPECIFICATION panel and the button begin, with a little air.</summary>
        public const float RightColumn = 340f;

        public const string NextText = "NEXT >>", ComingSoon = "COMING SOON", NotEnough = "NOT ENOUGH COINS", Unlocked = "CAR UNLOCKED", SelectText = "SELECT", SelectedText = "SELECTED";
        public static readonly string[] StatLabels = { "SPEED", "POWER", "HANDLING", "ACCELERATION" };

        public CarDragArea dragArea;
        public UIButton backButton, plusButton, buyButton, selectButton;
        public Image portrait;
        public TextMeshProUGUI titleText, nameText, levelText, coinsText, priceText, selectLabel, carText;
        public Image[] bars = new Image[4];
        public ToastView toast;
        public DesignFit fit;
        public ScrollRect strip;
        public RectTransform stripContent, specPanel, actionsGroup;
        public List<GarageCardView> cards = new List<GarageCardView>();
        public GarageCarViewer viewer;

        [Tooltip("FREE COINS: opened by +. Set by Real Drive > UI > Build Garage Screen.")] public GetCoinsScreen getCoinsPrefab;
        GetCoinsScreen _coins; UIScreenManager _screens;
        [SerializeField] UITheme _theme;
        CarService _cars; ProfileService _profiles; ISceneLoader _loader;
        readonly float[] _from = new float[4], _to = new float[4];
        float _barTime = BarSeconds;
        string _preview = "";
        bool _bound, _wired;

        static readonly Vector2 TL = new Vector2(0f, 1f), TR = new Vector2(1f, 1f), TC = new Vector2(0.5f, 1f), BC = new Vector2(0.5f, 0f), MID = new Vector2(0.5f, 0.5f);

        public CarService Cars => _cars;
        public string PreviewId => _preview;
        public bool IsBound => _bound;
        public bool CoinsOpen => _coins != null && _screens != null && _screens.Top == _coins;
        public float BarTarget(int i) => _to[i];

        // ------------------------------------------------------------------ build helpers
        /// <summary>A block hung from a corner or an edge; DesignFit scales it around that point.</summary>
        static RectTransform Group(string name, Transform parent, Vector2 anchor, Vector2 size)
        {
            var r = UiFactory.CreateRect(name, parent); UiFactory.Place(r, anchor, anchor, Vector2.zero, size);
            return r;
        }

        // ------------------------------------------------------------------ build
        public static GarageScreen Build(UITheme t, Transform parent, CarCatalog catalog)
        {
            var art = SlantArt.Need();
            var root = UiFactory.CreateRect("GarageScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<GarageScreen>(); s._theme = t;
            var fx = root.gameObject.AddComponent<SlantFx>();

            // ---- the drag area is the FIRST child: everything else is drawn above it and takes its own taps
            var drag = UiFactory.CreateImage("CarDragArea", root, new Color(0f, 0f, 0f, 0f)); UiFactory.Stretch(drag.rectTransform); drag.raycastTarget = true;
            s.dragArea = drag.gameObject.AddComponent<CarDragArea>();

            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>();
            const float Drop = 100f * SlantKit.U;

            // ---- top left: BACK, portrait, name, level
            var topLeft = Group("TopLeft", layout, TL, new Vector2(520f, 110f) * SlantKit.U);
            s.backButton = SlantKit.BackChip(t, art, topLeft, 28f, 24f, 84f, 66f);
            var frame = SlantKit.Pic("PortraitFrame", topLeft, null, SlantKit.Gold); SlantKit.Put(frame.rectTransform, 128f, 22f, 66f, 66f);
            var clip = SlantKit.Pic("PortraitClip", frame.transform, null, SlantKit.Hex(0x111826)); SlantKit.Put(clip.rectTransform, 3f, 3f, 60f, 60f); clip.gameObject.AddComponent<RectMask2D>();
            s.portrait = SlantKit.Pic("Portrait", clip.transform, null); s.portrait.preserveAspect = true; SlantKit.Put(s.portrait.rectTransform, 0f, 0f, 60f, 75f);
            s.nameText = SlantKit.Text(art, "Name", topLeft, "DRIVER", SlantWeight.Black, 34f, Color.white); SlantKit.Put(s.nameText.rectTransform, 214f, 20f, 290f, 42f);
            s.levelText = SlantKit.Text(art, "Level", topLeft, "LEVEL 1 | GEN: MALE", SlantWeight.Bold, 18f, SlantKit.Soft, TextAlignmentOptions.Left, 1f); SlantKit.Put(s.levelText.rectTransform, 214f, 64f, 290f, 24f);
            fx.Slide(topLeft, 0.1f, 0f, Drop);

            // ---- title
            var top = Group("TopCentre", layout, TC, new Vector2(464f, 110f) * SlantKit.U);
            s.titleText = SlantKit.MetalTitle(art, "Title", top, "CAR SELECTION", 56f, 1f); s.titleText.alignment = TextAlignmentOptions.Center; SlantKit.Put(s.titleText.rectTransform, 0f, 20f, 464f, 66f);
            fx.Slide(top, 0.15f, 0f, Drop);

            // ---- top right: coins and "+"
            var topRight = Group("TopRight", layout, TR, new Vector2(344f, 110f) * SlantKit.U);
            var coins = SlantKit.ValueChip(t, art, topRight, "CoinsPill", 118f, 24f, 226f, 66f, art.iconCoin, 36f, 3.35f, out s.coinsText);
            var plus = SlantKit.Pic("Plus", topRight, art.greenButton); SlantKit.PutCentred(plus.rectTransform, TR, 28f, 24f, 84f, 66f); s.plusButton = SlantKit.MakeButton(plus, SlantKit.Slant);
            SlantKit.Icon("Glyph", plus.transform, art.iconPlus, 27f, 18f, 30f, 30f).color = Color.white;
            fx.Slide(topRight, 0.2f, 0f, Drop);

            // ---- the car's name, left
            var nameBlock = Group("CarName", layout, TL, new Vector2(360f, 260f) * SlantKit.U);
            s.carText = SlantKit.Text(art, "Text", nameBlock, "", SlantWeight.Black, 58f, Color.white); SlantKit.Put(s.carText.rectTransform, 44f, 168f, 310f, 66f);
            var line = SlantKit.Pic("Underline", nameBlock, null, SlantKit.Gold); SlantKit.Put(line.rectTransform, 44f, 238f, 190f, 5f); line.gameObject.AddComponent<SlantSkew>();
            fx.Slide(nameBlock, 0.3f, -400f * SlantKit.U, 0f);

            // ---- SPECIFICATION panel (reaches the right edge) and BUY / SELECT under it
            var right = Group("Right", layout, TR, new Vector2(340f, 664f) * SlantKit.U); s.actionsGroup = right;
            var specBlock = SlantPage.Layer("SpecBlock", right);
            var spec = SlantKit.Glass(art, "Specification", specBlock); spec.raycastTarget = true; SlantKit.Put(spec.rectTransform, TR, 16f, 134f, 308f, 404f); s.specPanel = spec.rectTransform;
            var head = SlantKit.Text(art, "Head", spec.transform, "SPECIFICATION", SlantWeight.Black, 26f, SlantKit.Gold, TextAlignmentOptions.Left, 3f); SlantKit.Put(head.rectTransform, 32f, 14f, 260f, 34f);
            for (int i = 0; i < 4; i++)
            {
                float y = 62f + i * 84f;
                var label = SlantKit.Text(art, "Label" + i, spec.transform, StatLabels[i], SlantWeight.Black, 21f, SlantKit.Hex(0xe3e8f2), TextAlignmentOptions.Left, 2f); SlantKit.Put(label.rectTransform, 32f, y, 250f, 28f);
                var track = SlantKit.Pic("Track" + i, spec.transform, null, new Color(0f, 0f, 0f, 0.65f)); SlantKit.Put(track.rectTransform, 32f, y + 36f, 250f, 14f); track.gameObject.AddComponent<SlantSkew>();
                var fill = SlantKit.Pic("Fill", track.transform, null, SlantKit.Gold);
                var fr = fill.rectTransform; fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(0f, 1f); fr.offsetMin = fr.offsetMax = Vector2.zero; fill.gameObject.AddComponent<SlantSkew>();
                s.bars[i] = fill;
                for (int g = 1; g < 10; g++)   // the dark gaps that cut the bar into ten pieces
                {
                    var gap = SlantKit.Pic("Gap" + g, track.transform, null, SlantKit.Hex(0x0d121d)); SlantKit.Put(gap.rectTransform, g * 25f - 4f, 0f, 4f, 14f); gap.gameObject.AddComponent<SlantSkew>();
                }
            }
            SlantResult.Enter(fx, specBlock, 0.25f, 340f, 0f);

            var actionBlock = SlantPage.Layer("ActionBlock", right);
            UIButton Action(string name)
            {
                var im = SlantKit.Pic(name, actionBlock, art.gold); SlantKit.PutCentred(im.rectTransform, TR, 28f, 572f, 312f, 92f); return SlantKit.MakeButton(im, 20f, art.gold);
            }
            s.buyButton = Action("Buy");
            s.buyButton.gameObject.AddComponent<UiSound>().role = UiSoundRole.Silent;   // Buy() plays confirm or error
            var buy = SlantKit.Text(art, "Label", s.buyButton.transform, "BUY", SlantWeight.Black, 48f, SlantKit.Ink, TextAlignmentOptions.Right); SlantKit.Put(buy.rectTransform, 24f, 14f, 86f, 64f);
            SlantKit.Icon("Coin", s.buyButton.transform, art.iconCoin, 126f, 28f, 36f, 36f);
            s.priceText = SlantKit.Text(art, "Price", s.buyButton.transform, "0", SlantWeight.Black, 40f, SlantKit.Ink); SlantKit.Put(s.priceText.rectTransform, 170f, 16f, 122f, 60f);
            SlantKit.MainSweep(t, s.buyButton, art.gold, 20f, 120f, 3f, 0.9f, 0.55f, 0.6f);

            s.selectButton = Action("Select");
            s.selectButton.icon = SlantKit.Icon("Check", s.selectButton.transform, art.iconCheck, 48f, 28f, 38f, 36f); s.selectButton.icon.color = SlantKit.Ink;
            s.selectLabel = SlantKit.Text(art, "Label", s.selectButton.transform, SelectText, SlantWeight.Black, 48f, SlantKit.Ink, TextAlignmentOptions.Center); SlantKit.Put(s.selectLabel.rectTransform, 66f, 14f, 226f, 64f);
            SlantResult.Enter(fx, actionBlock, 0.4f, 340f, 0f);

            // ---- card strip
            var bottom = Group("Bottom", layout, BC, new Vector2(StripWidth, StripHeight + StripBottom));
            var view = UiFactory.CreateImage("Strip", bottom, new Color(0f, 0f, 0f, 0f)); view.raycastTarget = true; UiFactory.Place(view.rectTransform, TL, TL, Vector2.zero, new Vector2(StripWidth, StripHeight));
            view.gameObject.AddComponent<RectMask2D>();
            s.strip = view.gameObject.AddComponent<ScrollRect>(); s.strip.horizontal = true; s.strip.vertical = false; s.strip.movementType = ScrollRect.MovementType.Elastic;
            var content = UiFactory.CreateRect("Content", view.transform); s.stripContent = content;
            int count = catalog.cars.Count;
            float contentWidth = count * CardPitch - (CardPitch - CardSize.x) + StripPadding * 2f;
            content.anchorMin = TL; content.anchorMax = TL; content.pivot = TL; content.sizeDelta = new Vector2(contentWidth, StripHeight);
            content.anchoredPosition = new Vector2(Mathf.Max(0f, (StripWidth - contentWidth) * 0.5f), 0f);   // few cards sit in the middle
            s.strip.content = content; s.strip.viewport = view.rectTransform;
            s.strip.enabled = contentWidth > StripWidth;
            for (int i = 0; i < count; i++) s.cards.Add(BuildCard(art, content, catalog.cars[i], StripPadding + i * CardPitch));
            SlantResult.Enter(fx, view.rectTransform, 0.35f, 0f, -170f);

            s.toast = ToastView.Build(t, safe); ((RectTransform)s.toast.transform).anchoredPosition = new Vector2(0f, 200f);   // above the cards
            s.fit.targets = new[] { topLeft, top, topRight, nameBlock, right, bottom };
            SlantKit.Finish(fx, 0.35f);
            return s;
        }

        static GarageCardView BuildCard(SlantArt art, RectTransform content, CarInfo car, float x)
        {
            var holder = UiFactory.CreateRect("Card_" + car.id, content); UiFactory.Place(holder, TL, TL, new Vector2(x, -4f * SlantKit.U), CardSize);
            var v = holder.gameObject.AddComponent<GarageCardView>(); v.carId = car.id;
            v.face = SlantKit.Pic("Face", holder, art.glass); UiFactory.Place(v.face.rectTransform, MID, MID, Vector2.zero, CardSize); v.face.raycastTarget = true;
            v.button = SlantKit.MakeButton(v.face, 16f); v.face.type = Image.Type.Sliced; v.face.pixelsPerUnitMultiplier = 1f / SlantKit.U; v.face.gameObject.AddComponent<SlantSkew>().enabled = false;
            v.normalFace = art.glass; v.selectedFace = art.cardBoxOn;
            SlantKit.TopLine(art, v.face.transform, 16f);
            v.glow = SlantKit.Pic("Glow", v.face.transform, art.boxGlow, SlantKit.Hex(0xffc21a, 0.55f)); v.glow.type = Image.Type.Sliced; v.glow.pixelsPerUnitMultiplier = 3f; v.glow.fillCenter = false; v.glow.gameObject.AddComponent<SlantSkew>(); SlantKit.Put(v.glow.rectTransform, -14f, -14f, 268f, 156f);
            v.thumbnail = SlantKit.Pic("Thumbnail", v.face.transform, car.thumbnail); v.thumbnail.preserveAspect = true; v.thumbnail.enabled = car.thumbnail != null; SlantKit.Put(v.thumbnail.rectTransform, 45f, 35f, 160f, 90f);   // must stay clear of the name above: where they overlap, no two cards draw in one batch
            v.title = SlantKit.Text(art, "Name", v.face.transform, car.displayName.ToUpperInvariant(), SlantWeight.Black, 22f, Color.white); SlantKit.Put(v.title.rectTransform, 22f, 1f, 206f, 28f);
            v.padlock = SlantKit.Icon("Padlock", v.face.transform, art.iconLockGrey, 18f, 101f, 16f, 18f);
            v.locked = SlantKit.Text(art, "State", v.face.transform, "LOCKED", SlantWeight.Black, 18f, Color.white); SlantKit.Put(v.locked.rectTransform, 38f, 99f, 130f, 24f);
            return v;
        }

        // ------------------------------------------------------------------ binding
        public void Bind(CarService cars, ProfileService profiles, ISceneLoader loader, GarageCarViewer carViewer)
        {
            _cars = cars; _profiles = profiles; _loader = loader; _bound = true;
            viewer = carViewer;
            if (dragArea != null) dragArea.viewer = carViewer;
            if (_theme == null) _theme = UITheme.Load();
            Wire(); StyleNext();
            Thumbnails(); OneSheet();
            RefreshDriver();
            Preview(_cars.Selected, false);
            for (int i = 0; i < 4; i++) SetBar(i, _to[i]);
            _barTime = BarSeconds;
            Relayout();
            ScrollTo(_preview);
        }

        /// <summary>Applies the screen fit and frames the car in the middle of the safe area, clear of the panels at both sides.</summary>
        public void Relayout()
        {
            if (fit != null) fit.Apply();
            if (viewer == null || viewer.viewCamera == null || fit == null) return;
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;
            var full = (RectTransform)canvas.transform;
            if (full.rect.width <= 1f) return;
            var corners = new Vector3[4];
            ((RectTransform)fit.transform).GetWorldCorners(corners);
            float left = full.InverseTransformPoint(corners[0]).x, right = full.InverseTransformPoint(corners[2]).x, middle = (left + right) * 0.5f;
            float half = right - RightColumn * SlantKit.U * fit.Scale - middle;
            viewer.Frame((middle - full.rect.xMin) / full.rect.width, half / full.rect.width);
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

        const int ThumbW = 256, ThumbH = 160, ThumbColumns = 6;
        Texture2D _sheet;

        /// <summary>All card pictures in ONE texture. The project packs no sprite atlases, so 35 separate pictures cost a SetPass each and the screen went over its limit of 40.</summary>
        void OneSheet()
        {
            var shown = cards.FindAll(c => c.thumbnail.sprite != null);
            if (shown.Count < 2) return;
            int rows = (shown.Count + ThumbColumns - 1) / ThumbColumns;
            var rt = RenderTexture.GetTemporary(ThumbW * ThumbColumns, ThumbH * rows, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active; RenderTexture.active = rt;
            GL.Clear(false, true, Color.clear);
            GL.PushMatrix(); GL.LoadPixelMatrix(0f, rt.width, rt.height, 0f);
            for (int i = 0; i < shown.Count; i++)   // row 0 is drawn at the bottom of the picture (sprite rects count from there)
                Graphics.DrawTexture(new Rect(i % ThumbColumns * ThumbW, rt.height - (i / ThumbColumns + 1) * ThumbH, ThumbW, ThumbH), shown[i].thumbnail.sprite.texture);
            GL.PopMatrix();
            _sheet = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false) { name = "CarCardSheet", wrapMode = TextureWrapMode.Clamp };
            _sheet.ReadPixels(new Rect(0f, 0f, rt.width, rt.height), 0, 0); _sheet.Apply(false, true);
            RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt);
            for (int i = 0; i < shown.Count; i++)
                shown[i].thumbnail.sprite = Sprite.Create(_sheet, new Rect(i % ThumbColumns * ThumbW, i / ThumbColumns * ThumbH, ThumbW, ThumbH), MID, 100f, 0, SpriteMeshType.FullRect);
        }

        void OnDestroy() { if (_sheet != null) { if (Application.isPlaying) Destroy(_sheet); else DestroyImmediate(_sheet); } }

        void Wire()
        {
            if (_wired) return; _wired = true;
            backButton.Clicked += () => GoBack();
            plusButton.Clicked += () => OpenCoins();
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
            carText.text = car.displayName.ToUpperInvariant();
            if (viewer != null) viewer.Show(car, animate);
            for (int i = 0; i < 4; i++) _from[i] = bars[i].rectTransform.anchorMax.x;
            _to[0] = car.speed; _to[1] = car.power; _to[2] = car.handling; _to[3] = car.acceleration;
            _barTime = 0f;
            Refresh();
        }

        /// <summary>+: the Free Coins screen on top of the Garage, the same screen the Main Menu opens. BACK returns here.</summary>
        public void OpenCoins()
        {
            if (CoinsOpen) return;
            var gs = GameServices.Instance; ISaveService save = null;
            if (gs != null) gs.TryGet(out save);
            if (_screens == null) _screens = FindAnyObjectByType<UIScreenManager>();
            if (getCoinsPrefab == null || _screens == null || save == null) { Debug.LogError("[Garage] Free Coins cannot open: run Real Drive > UI > Build Garage Screen."); return; }
            if (_coins == null) { _coins = Instantiate(getCoinsPrefab, transform.parent, false); _coins.name = "GetCoinsScreen"; UiFactory.Stretch((RectTransform)_coins.transform); }
            _coins.transform.SetAsLastSibling(); Sfx.Play(SfxId.UiOpen, 0.7f);
            _coins.Bind(_profiles, save, _loader, CloseCoins); _screens.Push(_coins);
        }

        /// <summary>Back from Free Coins: the coins (and a Day 7 car) are read again from the saved data.</summary>
        void CloseCoins()
        {
            if (!CoinsOpen) return;
            var gs = GameServices.Instance;
            if (gs != null && gs.TryGet(out ISaveService save)) _cars = new CarService(_cars.Catalog, save, _profiles);
            _screens.Pop(); Refresh();
        }

        /// <summary>Opened by START: the SELECT button becomes a green NEXT.</summary>
        void StyleNext()
        {
            if (!MainMenuFlow.GarageFromStart) return;
            var art = SlantArt.Need(); var face = selectButton.GetComponent<Image>();
            face.sprite = art.greenButton; selectButton.SetupSprites(art.greenButton, null, art.greenButton); SlantKit.Plate(face, 20f);
            selectLabel.color = Color.white; SlantKit.Put(selectLabel.rectTransform, 24f, 14f, 264f, 64f);
            SlantKit.MainSweep(_theme, selectButton, art.greenButton, 20f, 120f, 3f, 0.9f, 0.55f, 0.6f);
        }

        public void Select()
        {
            if (!MainMenuFlow.GarageFromStart) { if (_cars.Select(_preview)) Refresh(); return; }
            if (!_cars.IsOwned(_preview)) return;
            _cars.Select(_preview); Refresh();
            LoadingFlow.Go(_loader, SceneNames.ModeSelection);
        }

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
            bool next = MainMenuFlow.GarageFromStart;
            selectButton.Interactable = next || !isSelected;
            selectLabel.text = next ? NextText : isSelected ? SelectedText : SelectText;
            selectButton.icon.enabled = !next && isSelected;
            foreach (var card in cards)
                card.SetState(!_cars.IsOwned(card.carId) ? CarCardState.Locked : card.carId == selected ? CarCardState.Selected : CarCardState.Owned);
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

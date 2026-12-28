using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Builds the GameplayHud hierarchy (used by the editor builder to save the prefab, by the stills and by the tests). Positions come from <see cref="HudLayout"/>.
    /// Draw order is what keeps the HUD cheap: first every picture (still ones on the root canvas, then the "Moving" canvas, then the wheel), last every text ("Texts", "MovingTexts"). Pictures share one material and three atlas pages, texts share the
    /// font material, so the material changes once per frame. Do not put a text under a picture, a picture under a text canvas, or a Mask in here: each one adds 2 or 3 SetPass calls.
    /// </summary>
    public static class GameplayHudFactory
    {
        static readonly Color Cyan = new Color(0.62f, 0.92f, 1f), Gold = new Color(1f, 0.82f, 0.22f), DarkOutline = new Color(0.02f, 0.05f, 0.12f), PadGlowYellow = new Color(1f, 0.85f, 0.2f, 1f), PadGlowOrange = new Color(1f, 0.6f, 0.1f, 1f);

        // ------------------------------------------------------------------ small helpers
        static RectTransform Node(string name, Transform parent) => UiFactory.CreateRect(name, parent);

        /// <summary>Places `rt` at a reference rectangle (top-left origin of a 1920x1080 design) inside a corner cluster whose anchor is (ax, ay): ax 0 / 0.5 / 1, ay 0 (bottom) / 1 (top).</summary>
        public static void Slot(RectTransform rt, float ax, float ay, Rect r)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(ax, ay);
            rt.pivot = new Vector2(0f, ay);
            rt.sizeDelta = r.size;
            rt.anchoredPosition = new Vector2(r.x - ax * HudLayout.W, ay > 0.5f ? -r.y : HudLayout.H - (r.y + r.height));
        }

        static void SlotTL(RectTransform rt, Rect r) { rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f); rt.sizeDelta = r.size; rt.anchoredPosition = new Vector2(r.x, -r.y); }

        static void Centre(RectTransform rt, Vector2 size, Vector2 offset) { rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.sizeDelta = size; rt.anchoredPosition = offset; }

        static RectTransform Cluster(Transform parent, string name, float ax, float ay)
        {
            var rt = Node(name, parent);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(ax, ay);
            rt.sizeDelta = new Vector2(HudLayout.W, HudLayout.H); rt.anchoredPosition = Vector2.zero;
            return rt;
        }

        /// <summary>A stretched child that owns a nested Canvas: its graphics rebuild on their own, so a changing speed text never dirties the pads.</summary>
        static RectTransform NestedCanvas(Transform parent, string name)
        {
            var rt = Node(name, parent); UiFactory.Stretch(rt);
            var c = rt.gameObject.AddComponent<Canvas>(); c.overrideSorting = false;
            return rt;
        }

        /// <summary>An empty rectangle at a reference position, the parent of the texts that belong to the picture at the same place.</summary>
        static RectTransform Holder(Transform cluster, string name, float ax, float ay, Rect r) { var rt = Node(name, cluster); Slot(rt, ax, ay, r); return rt; }

        static Image Img(Transform parent, string name, Sprite sprite, bool raycast = false, bool sliced = false, Color? colour = null)
        {
            var img = UiFactory.CreateImage(name, parent, colour ?? Color.white);
            img.sprite = sprite; img.raycastTarget = raycast; img.preserveAspect = !sliced;
            if (sliced) img.type = Image.Type.Sliced;
            return img;
        }

        static TextMeshProUGUI Label(UITheme t, string name, Transform parent, string text, int size, TextAlignmentOptions align, Color color, bool outline = true, bool bold = true)
        {
            var tx = KitFactory.Text(t, name, parent, text, size, align, outline, color);
            if (bold) tx.fontStyle |= FontStyles.Bold;
            if (outline) tx.outlineColor = DarkOutline;
            return tx;
        }

        // ------------------------------------------------------------------ pads (PROMPT_78: round base + symbol, pedals without a box)
        static HudPad Pad(GameplayHudArt art, Transform cluster, float ax, float ay, string name, Rect r, Sprite symbol, bool tap)
        {
            var root = Node(name, cluster); Slot(root, ax, ay, r);
            var glow = Img(root, "Glow", art.Packed(art.buttonGlow), false, false, PadGlowYellow); Centre(glow.rectTransform, r.size * 1.4f, Vector2.zero); glow.gameObject.SetActive(false);
            var f = Img(root, "Face", art.Packed(art.roundButton), true, false); Centre(f.rectTransform, r.size * HudLayout.ButtonArt, Vector2.zero); f.color = HudPad.NormalTint;
            var ic = Img(root, "Icon", symbol); Centre(ic.rectTransform, r.size * HudLayout.SymbolSize, Vector2.zero);
            var pad = root.gameObject.AddComponent<HudPad>();
            pad.face = f; pad.glow = glow; pad.visual = root; pad.tap = tap; pad.symbol = ic;
            return pad;
        }

        static HudPad Pedal(GameplayHudArt art, Transform cluster, string name, Rect r, Sprite picture, float extraTouch)
        {
            var root = Node(name, cluster); Slot(root, 1f, 0f, r);
            var f = Img(root, "Face", art.Packed(picture), true, false); UiFactory.Stretch(f.rectTransform); f.color = HudPad.NormalTint;
            f.raycastPadding = new Vector4(-extraTouch, -10f, -extraTouch, -10f);
            var pad = root.gameObject.AddComponent<HudPad>();
            pad.face = f; pad.visual = root;
            return pad;
        }

        // ------------------------------------------------------------------ build
        /// <summary>Builds the HUD under `parent`. withCanvas = its own root canvas (sorting order 20, prefab / game scene); false = a plain child of an existing canvas (tests, stills).</summary>
        public static GameplayHud Build(UITheme t, Transform parent, bool withCanvas)
        {
            var art = GameplayHudArt.Load();
            if (art == null || !art.Complete) throw new System.InvalidOperationException("Gameplay HUD art missing: run Real Drive > UI > Build Gameplay HUD first.");
            var lib = IconLibrary.Load();
            if (lib == null) throw new System.InvalidOperationException("IconLibrary missing: run Real Drive > UI > Build Menu Art and Build Gameplay HUD first.");
            Sprite I(IconId id) { var s = lib.Sprite(id); if (s == null) throw new System.InvalidOperationException("Gameplay icon missing: " + id + " (run Real Drive > UI > Build Gameplay HUD)."); return art.Packed(s); }
            Sprite pill = art.Packed(t.coinPill), circle = art.Packed(t.circle), pillDark = art.Packed(art.pillDark);

            var go = new GameObject("GameplayHud", typeof(RectTransform));
            if (parent != null) go.transform.SetParent(parent, false);
            var hud = go.AddComponent<GameplayHud>();
            var root = (RectTransform)go.transform; UiFactory.Stretch(root);
            if (withCanvas)
            {
                var c = go.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = GameplayHud.SortingOrder; hud.rootCanvas = c;
                var sc = go.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
                go.AddComponent<GraphicRaycaster>();
            }
            var safe = Node("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>(); hud.safe = safe;
            hud.fit = safe.gameObject.AddComponent<DesignFit>();

            var tl = hud.clusterTL = Cluster(safe, "TopLeft", 0f, 1f);
            var tc = hud.clusterTC = Cluster(safe, "TopCentre", 0.5f, 1f);
            var tr = hud.clusterTR = Cluster(safe, "TopRight", 1f, 1f);
            var bl = hud.clusterBL = Cluster(safe, "BottomLeft", 0f, 0f);
            var bc = hud.clusterBC = Cluster(safe, "BottomCentre", 0.5f, 0f);
            var br = hud.clusterBR = Cluster(safe, "BottomRight", 1f, 0f);
            // pictures that move or change often, the wheel, and the texts, in draw order; each has its own corner clusters
            var moving = NestedCanvas(safe, "Moving"); RectTransform mtc = Cluster(moving, "TopCentre", 0.5f, 1f), mtr = Cluster(moving, "TopRight", 1f, 1f), mbc = Cluster(moving, "BottomCentre", 0.5f, 0f);
            var wg = NestedCanvas(safe, "Wheel"); var wbl = Cluster(wg, "BottomLeft", 0f, 0f);
            var texts = NestedCanvas(safe, "Texts"); RectTransform xtl = Cluster(texts, "TopLeft", 0f, 1f), xtc = Cluster(texts, "TopCentre", 0.5f, 1f);
            var movingTexts = NestedCanvas(safe, "MovingTexts"); RectTransform ytl = Cluster(movingTexts, "TopLeft", 0f, 1f), ytc = Cluster(movingTexts, "TopCentre", 0.5f, 1f), ytr = Cluster(movingTexts, "TopRight", 1f, 1f), ybc = Cluster(movingTexts, "BottomCentre", 0.5f, 0f);
            hud.fit.targets = new[] { tl, tc, tr, bl, bc, br, mtc, mtr, mbc, wbl, xtl, xtc, ytl, ytc, ytr, ybc };

            // ---------------------------------------------------------------- top-left
            var pause = Node("Pause", tl); Slot(pause, 0f, 1f, HudLayout.Pause);
            var pauseImg = Img(pause, "Face", art.Packed(art.roundButton), true); Centre(pauseImg.rectTransform, HudLayout.Pause.size * HudLayout.ButtonArt, Vector2.zero); pauseImg.color = HudPad.NormalTint;
            var pauseSym = Img(pause, "Icon", art.Packed(art.symPause)); Centre(pauseSym.rectTransform, HudLayout.Pause.size * HudLayout.SymbolSize, Vector2.zero);
            hud.pausePad = pause.gameObject.AddComponent<HudPad>(); hud.pausePad.face = pauseImg; hud.pausePad.visual = pause; hud.pausePad.tap = true;

            var coins = Img(tl, "CoinsPill", art.Packed(art.panelCoins), false, false); coins.preserveAspect = false; Slot(coins.rectTransform, 0f, 1f, HudLayout.Coins);
            var coinIcon = Img(coins.transform, "Icon", I(IconId.Coin)); Centre(coinIcon.rectTransform, new Vector2(48, 48), new Vector2(-HudLayout.Coins.width * 0.5f + 40f, 0f));
            hud.coinsText = Label(t, "Coins", Holder(xtl, "CoinsPill", 0f, 1f, HudLayout.Coins), "0", 40, TextAlignmentOptions.Center, Gold); Centre(hud.coinsText.rectTransform, new Vector2(150, 56), new Vector2(26f, 0f));

            var timer = Img(tl, "TimerPill", art.Packed(art.panelTimer), false, false); timer.preserveAspect = false; Slot(timer.rectTransform, 0f, 1f, HudLayout.Timer); hud.timerObject = timer.gameObject;
            var stop = Img(timer.transform, "Icon", I(IconId.Stopwatch)); Centre(stop.rectTransform, new Vector2(48, 48), new Vector2(-HudLayout.Timer.width * 0.5f + 38f, 0f));
            var timerHolder = Holder(ytl, "TimerPill", 0f, 1f, HudLayout.Timer);
            hud.timerText = Label(t, "Time", timerHolder, "00:00", 40, TextAlignmentOptions.Center, Color.white); Centre(hud.timerText.rectTransform, new Vector2(140, 56), new Vector2(26f, 0f));

            // passenger card
            var card = Img(tl, "PassengerCard", art.Packed(art.panelCard), false, false); card.preserveAspect = false; Slot(card.rectTransform, 0f, 1f, HudLayout.Passenger); hud.passengerObject = card.gameObject;
            var cardTexts = Holder(xtl, "PassengerCard", 0f, 1f, HudLayout.Passenger);
            var ring = Img(card.transform, "FaceRing", circle, false, false, new Color(0.2f, 0.78f, 0.95f)); SlotTL(ring.rectTransform, HudLayout.FaceRing);
            hud.moodFace = Img(ring.transform, "Face", I(IconId.MoodHappy)); Centre(hud.moodFace.rectTransform, new Vector2(94, 94), Vector2.zero);
            hud.SetFaceSprites(I(IconId.MoodHappy), I(IconId.MoodNeutral), I(IconId.MoodAngry));
            var lab = Label(t, "Label", cardTexts, "PASSENGER", 24, TextAlignmentOptions.Left, Gold, false); SlotTL(lab.rectTransform, HudLayout.PassengerLabel);
            var track = Img(card.transform, "MoodTrack", art.Packed(art.moodTrack), false, true); SlotTL(track.rectTransform, HudLayout.MoodBar);
            var fill = Img(track.transform, "Fill", art.Packed(art.moodFill), false, true); var mr = fill.rectTransform;
            mr.anchorMin = new Vector2(0f, 0f); mr.anchorMax = new Vector2(0f, 1f); mr.pivot = new Vector2(0f, 0.5f);
            mr.offsetMin = new Vector2(GameplayHud.MoodInset, GameplayHud.MoodInset); mr.offsetMax = new Vector2(HudLayout.MoodBar.width - GameplayHud.MoodInset, -GameplayHud.MoodInset);
            hud.moodFill = fill; hud.moodGradient = fill.gameObject.AddComponent<UiGradient>();
            var gloss = Img(fill.transform, "Gloss", art.Packed(art.moodGloss), false, true); UiFactory.Stretch(gloss.rectTransform);   // soft top light and the thin bottom edge
            var trackText = Node("MoodTrack", cardTexts); SlotTL(trackText, HudLayout.MoodBar);
            hud.moodPercent = Label(t, "Percent", trackText, "100%", 26, TextAlignmentOptions.Center, Color.white); UiFactory.Stretch(hud.moodPercent.rectTransform);
            hud.moodPercent.fontStyle |= FontStyles.Italic; hud.moodPercent.outlineWidth = 0.25f;
            hud.PaintMood(100);
            var star = I(IconId.Star);
            for (int i = 0; i < 3; i++)
            {
                var s = Img(card.transform, "Star" + i, star); SlotTL(s.rectTransform, new Rect(HudLayout.StarX + i * HudLayout.StarPitch, HudLayout.StarY, HudLayout.StarSize, HudLayout.StarSize)); hud.stars[i] = s;
            }
            hud.dropText = Label(t, "Drop", cardTexts, "-0%", 34, TextAlignmentOptions.Center, GameplayHud.MoodRed); SlotTL(hud.dropText.rectTransform, new Rect(228, 96, 130, 44)); hud.dropText.gameObject.SetActive(false);

            // ---------------------------------------------------------------- top-centre
            var banner = KitFactory.Banner(t, "MissionBanner", tc, HudLayout.Mission.size); Slot(banner.rectTransform, 0.5f, 1f, HudLayout.Mission); hud.bannerObject = banner.gameObject; banner.sprite = art.Packed(art.panelBanner); banner.type = Image.Type.Simple; banner.color = Color.white; banner.preserveAspect = false;
            var bannerText = Holder(xtc, "MissionBanner", 0.5f, 1f, HudLayout.Mission);
            hud.missionText = Label(t, "Text", bannerText, "PICK UP THE PASSENGER", 43, TextAlignmentOptions.Center, Color.white, true, false); UiFactory.Stretch(hud.missionText.rectTransform);
            hud.missionText.rectTransform.offsetMin = new Vector2(36f, 0f); hud.missionText.rectTransform.offsetMax = new Vector2(-36f, 0f);
            hud.missionText.enableAutoSizing = true; hud.missionText.fontSizeMax = 43; hud.missionText.fontSizeMin = 20;

            var route = Node("Route", mtc); UiFactory.Stretch(route); hud.routeObject = route.gameObject;
            // PROMPT_56: a dark plate under the distance. An outline set here lives in a temporary font material that no prefab saves, and a stored outline material would cost a third SetPass call; the plate is on the atlas like the other pictures.
            // PROMPT_63: solid dark blue, with a border in the colour of the target
            var plate = Img(route, "DistancePlate", art.Packed(art.distPlate)); plate.preserveAspect = false; Slot(plate.rectTransform, 0.5f, 1f, HudLayout.DistancePlate);
            hud.distanceBorder = Img(plate.transform, "Border", art.Packed(art.distRing), false, false, GameplayHud.ZoneYellow); UiFactory.Stretch(hud.distanceBorder.rectTransform); hud.distanceBorder.preserveAspect = false;
            hud.routeArrow = Img(route, "Arrow", I(IconId.RouteArrow), false, false, Gold); Slot(hud.routeArrow.rectTransform, 0.5f, 1f, HudLayout.RouteArrow);
            hud.routeArrow.rectTransform.pivot = new Vector2(0.5f, 0.5f); hud.routeArrow.rectTransform.anchoredPosition += new Vector2(HudLayout.RouteArrow.width * 0.5f, -HudLayout.RouteArrow.height * 0.5f);
            hud.distanceText = Label(t, "Distance", ytc, "350 FT", 36, TextAlignmentOptions.Center, Color.white, true, false); Slot(hud.distanceText.rectTransform, 0.5f, 1f, HudLayout.Distance);
            route.gameObject.SetActive(false); hud.distanceText.gameObject.SetActive(false);

            // PROMPT_63: progress ring with person or flag, and the slanted plate below it
            var zone = Node("Zone", mtc); UiFactory.Stretch(zone); hud.zoneObject = zone.gameObject;
            var disc = Img(zone, "Disc", art.Packed(art.zoneDisc)); Slot(disc.rectTransform, 0.5f, 1f, HudLayout.ZoneRing);
            hud.zoneRing = Img(disc.transform, "Progress", art.Packed(art.zoneRing), false, false, GameplayHud.ZoneYellow); UiFactory.Stretch(hud.zoneRing.rectTransform);
            hud.zoneRing.type = Image.Type.Filled; hud.zoneRing.fillMethod = Image.FillMethod.Radial360; hud.zoneRing.fillOrigin = (int)Image.Origin360.Top; hud.zoneRing.fillClockwise = true; hud.zoneRing.fillAmount = 0f;
            hud.SetZoneSprites(art.Packed(art.zonePerson), art.Packed(art.zoneFlag)); hud.zoneIcon = Img(disc.transform, "Icon", art.Packed(art.zonePerson)); Centre(hud.zoneIcon.rectTransform, Vector2.one * HudLayout.ZoneIcon, Vector2.zero);
            var zonePlate = Img(zone, "ZonePlate", art.Packed(art.zonePlate)); Slot(zonePlate.rectTransform, 0.5f, 1f, HudLayout.ZonePlate); zonePlate.preserveAspect = false;
            hud.zoneBorder = Img(zonePlate.transform, "Border", art.Packed(art.zonePlateRing), false, false, GameplayHud.ZoneYellow); UiFactory.Stretch(hud.zoneBorder.rectTransform); hud.zoneBorder.preserveAspect = false;
            var zoneTexts = Holder(ytc, "ZonePlate", 0.5f, 1f, HudLayout.ZonePlate); hud.zoneText = Label(t, "Zone", zoneTexts, GameplayHud.StayText, 31, TextAlignmentOptions.Center, Color.white, true, false); UiFactory.Stretch(hud.zoneText.rectTransform);
            hud.zoneText.rectTransform.offsetMin = new Vector2(26f, 0f); hud.zoneText.rectTransform.offsetMax = new Vector2(-26f, 0f); hud.zoneText.enableAutoSizing = true; hud.zoneText.fontSizeMax = 31; hud.zoneText.fontSizeMin = 20;
            zone.gameObject.SetActive(false); hud.zoneText.gameObject.SetActive(false);
            hud.missionTexts = new[] { timerHolder.gameObject, cardTexts.gameObject, bannerText.gameObject };
            hud.countdownText = Label(t, "Countdown", ytc, "3", 200, TextAlignmentOptions.Center, Gold); Slot(hud.countdownText.rectTransform, 0.5f, 1f, new Rect(710, 330, 500, 260)); hud.countdownText.outlineWidth = 0.3f; hud.countdownText.gameObject.SetActive(false);
            hud.toast = ToastView.Build(t, safe);
            var tr2 = hud.toast.GetComponent<RectTransform>(); tr2.anchorMin = tr2.anchorMax = new Vector2(0.5f, 1f); tr2.pivot = new Vector2(0.5f, 1f); tr2.anchoredPosition = new Vector2(0f, -300f);

            // ---------------------------------------------------------------- top-right
            // PROMPT_64: map box. Order: picture, place icons, car, pins, frame, plate, compass; all but the picture itself are on one atlas page
            var box = Node("MapBox", mtr); Slot(box, 1f, 1f, HudLayout.Minimap); var mv = box.gameObject.AddComponent<HudMinimapView>(); hud.minimap = mv;
            Rect InBox(Rect r) => new Rect(r.x - HudLayout.Minimap.x, r.y - HudLayout.Minimap.y, r.width, r.height);
            var raw = UiFactory.CreateRect("Map", box); SlotTL(raw, InBox(HudLayout.MapPicture)); var ri = raw.gameObject.AddComponent<CutRawImage>(); ri.raycastTarget = false; ri.color = new Color32(86, 128, 68, 255); mv.map = ri;
            for (int i = 0; i < HudMinimapView.MaxPlaces; i++) { mv.placeIcons[i] = Img(raw, "Place" + i, art.Packed(art.mapPlaces[i])); Centre(mv.placeIcons[i].rectTransform, Vector2.one * HudLayout.MapIcon, Vector2.zero); mv.placeIcons[i].gameObject.SetActive(false); }
            mv.playerArrow = Img(box, "Player", art.Packed(art.mapCar)); SlotTL(mv.playerArrow.rectTransform, InBox(HudLayout.MapArrow));
            for (int i = 0; i < 2; i++)
            {
                mv.pins[i] = Img(raw, i == 0 ? "PinPickup" : "PinDropoff", art.Packed(i == 0 ? art.mapPinPickup : art.mapPinDropoff)); var pr = mv.pins[i].rectTransform; Centre(pr, new Vector2(HudLayout.MapPinHeight * 0.675f, HudLayout.MapPinHeight), Vector2.zero); pr.pivot = new Vector2(0.5f, 0.12f); mv.pins[i].gameObject.SetActive(false);
            }
            mv.frame = Img(box, "Frame", art.Packed(art.mapFrame)); UiFactory.Stretch(mv.frame.rectTransform);
            mv.plate = Img(box, "Plate", art.Packed(art.mapPlate)); SlotTL(mv.plate.rectTransform, InBox(HudLayout.MapPlate));
            mv.turnIcon = Img(box, "Turn", art.Packed(art.turnStraight)); SlotTL(mv.turnIcon.rectTransform, InBox(HudLayout.MapTurnIcon)); mv.turnIcon.rectTransform.pivot = new Vector2(0.5f, 0.5f); mv.turnIcon.rectTransform.anchoredPosition += new Vector2(HudLayout.MapTurnIcon.width * 0.5f, -HudLayout.MapTurnIcon.height * 0.5f);
            mv.compass = Img(box, "Compass", art.Packed(art.compassDisc)); SlotTL(mv.compass.rectTransform, InBox(HudLayout.MapCompass)); mv.compassNeedle = Img(mv.compass.transform, "Needle", art.Packed(art.compassNeedle)); Centre(mv.compassNeedle.rectTransform, HudLayout.MapCompass.size, Vector2.zero);
            mv.SetSprites(art.Packed(art.turnRight), art.Packed(art.turnStraight), System.Array.ConvertAll(art.mapPlaces, art.Packed));
            var plateTexts = Holder(ytr, "MapPlate", 1f, 1f, HudLayout.MapPlate); mv.plateTexts = plateTexts.gameObject; Rect InPlate(Rect r) => new Rect(r.x - HudLayout.MapPlate.x, r.y - HudLayout.MapPlate.y, r.width, r.height);
            mv.turnText = Label(t, "Distance", plateTexts, "550 FT", 27, TextAlignmentOptions.Center, Color.white, true, false); SlotTL(mv.turnText.rectTransform, InPlate(HudLayout.MapTurnText)); mv.turnText.enableAutoSizing = true; mv.turnText.fontSizeMax = 27; mv.turnText.fontSizeMin = 16;
            mv.placeText = Label(t, "Place", plateTexts, "FREE ROAM", 24, TextAlignmentOptions.Center, Color.white, true, false); SlotTL(mv.placeText.rectTransform, InPlate(HudLayout.MapPlaceText)); mv.placeText.enableAutoSizing = true; mv.placeText.fontSizeMax = 24; mv.placeText.fontSizeMin = 12; mv.placeText.textWrappingMode = TextWrappingModes.NoWrap;
            mv.ShowPlace("FREE ROAM");
            // left column: camera, lights, horn, hand brake (PROMPT_57)
            hud.cameraPad = Pad(art, tl, 0f, 1f, "Camera", HudLayout.Camera, art.Packed(art.symCam), true);
            hud.lightsPad = Pad(art, tl, 0f, 1f, "Headlights", HudLayout.Lights, art.Packed(art.symLight), true); hud.lightsPad.SetOn(false);
            hud.hornPad = Pad(art, tl, 0f, 1f, "Horn", HudLayout.Horn, art.Packed(art.symHorn), false);
            hud.handbrakePad = Pad(art, tl, 0f, 1f, "Handbrake", HudLayout.Handbrake, art.Packed(art.symBrk), false); hud.handbrakePad.glowWhileHeld = true; hud.handbrakePad.SetOn(false);

            // ---------------------------------------------------------------- bottom-left: steering
            var sg = Node("Steering", bl); UiFactory.Stretch(sg); hud.steerGroup = sg.gameObject;
            hud.steerLeftPad = Pad(art, sg, 0f, 0f, "SteerLeft", HudLayout.SteerLeft, art.Packed(art.symLeft), false);
            hud.steerRightPad = Pad(art, sg, 0f, 0f, "SteerRight", HudLayout.SteerRight, art.Packed(art.symRight), false);

            // WHEEL: the wheel on its own nested canvas (it turns every frame), the touch circle is an invisible parent that never turns
            hud.wheelGroup = wg.gameObject; wg.gameObject.AddComponent<GraphicRaycaster>();
            var touch = Img(wbl, "Touch", null, true, false, Color.clear); Slot(touch.rectTransform, 0f, 0f, HudLayout.WheelTouch);
            var wheel = Img(touch.transform, "Picture", art.wheel); Centre(wheel.rectTransform, Vector2.one * HudLayout.WheelSize, Vector2.zero);
            var rim = Img(touch.transform, "Rim", art.wheelRim); Centre(rim.rectTransform, Vector2.one * HudLayout.WheelSize, Vector2.zero); rim.color = new Color(0.55f, 0.95f, 1f, 0f); rim.enabled = false;
            hud.wheelPad = touch.gameObject.AddComponent<WheelPad>(); hud.wheelPad.wheel = wheel.rectTransform; hud.wheelPad.rim = rim;
            wg.gameObject.SetActive(false);

            // TILT: recalibrate button, and the indicator bar on the moving canvas (between the still pads it would split their draw calls)
            var tg = Node("Tilt", bc); UiFactory.Stretch(tg); hud.tiltGroup = tg.gameObject;
            hud.recalibratePad = Pad(art, tg, 0.5f, 0f, "Recalibrate", HudLayout.Recalibrate, art.Packed(art.tiltIcon), true);
            var tdyn = Node("Tilt", mbc); UiFactory.Stretch(tdyn); hud.tiltBarGroup = tdyn.gameObject;
            var bar = Img(tdyn, "Bar", pillDark, false, true); Slot(bar.rectTransform, 0.5f, 0f, HudLayout.TiltBar); hud.tiltBar = bar.rectTransform;
            var mid = Img(bar.transform, "Middle", pillDark, false, true, new Color(1f, 1f, 1f, 0.5f)); Centre(mid.rectTransform, new Vector2(6f, HudLayout.TiltBar.height + 8f), Vector2.zero);
            var mark = Img(bar.transform, "Marker", circle, false, false, Cyan); Centre(mark.rectTransform, Vector2.one * HudLayout.TiltMarker, Vector2.zero); hud.tiltMarker = mark.rectTransform;
            tg.gameObject.SetActive(false); tdyn.gameObject.SetActive(false);

            // ---------------------------------------------------------------- bottom-centre
            // the dome is drawn before the indicators, so the two buttons lie on top of it
            hud.speedShade = Img(bc, "SpeedShade", art.Packed(art.speedShade)); Slot(hud.speedShade.rectTransform, 0.5f, 0f, HudLayout.SpeedShade); hud.speedShade.preserveAspect = false;
            hud.indicatorLeftPad = Pad(art, bc, 0.5f, 0f, "IndicatorLeft", HudLayout.IndicatorLeft, art.Packed(art.symLeft), true);
            hud.indicatorRightPad = Pad(art, bc, 0.5f, 0f, "IndicatorRight", HudLayout.IndicatorRight, art.Packed(art.symRight), true);
            hud.indicatorLeftPad.glow.color = hud.indicatorRightPad.glow.color = PadGlowOrange;
            // PROMPT_64: digital speedometer: shade, arc, digits and gear box from the atlas page of the map box, the letters on the text canvas
                        T Quads<T>(string name, Sprite sprite, Rect r) where T : HudQuads { var n = Node(name, mbc); Slot(n, 0.5f, 0f, r); var g = n.gameObject.AddComponent<T>(); g.sprite = art.Packed(sprite); g.raycastTarget = false; return g; }
            hud.speedArc = Quads<SpeedArc>("SpeedArc", art.speedBlock, HudLayout.SpeedArc); hud.speedDigits = Quads<SpeedDigits>("SpeedDigits", art.speedDigits, HudLayout.SpeedDigits);
            hud.gearBox = Img(mbc, "GearBox", art.Packed(art.gearBox), false, false, GameplayHud.GearGreen); Slot(hud.gearBox.rectTransform, 0.5f, 0f, HudLayout.GearBox); hud.gearBox.preserveAspect = false;
            hud.gearText = Label(t, "Gear", ybc, "D", 25, TextAlignmentOptions.Center, Color.white, false); Slot(hud.gearText.rectTransform, 0.5f, 0f, HudLayout.GearBox);
            hud.unitText = Label(t, "Unit", ybc, "MPH", 29, TextAlignmentOptions.Center, Gold, true, false); Slot(hud.unitText.rectTransform, 0.5f, 0f, HudLayout.SpeedUnit); hud.SnapSpeed();
            // ---------------------------------------------------------------- bottom-right
            hud.brakePad = Pedal(art, br, "Brake", HudLayout.Brake, art.pedalBrake, 0f);
            hud.acceleratorPad = Pedal(art, br, "Accelerator", HudLayout.Accelerator, art.pedalGas, 40f);

            var hc = go.AddComponent<HudControls>(); hc.hud = hud;   // input: Bind() at runtime
            hud.SetMissionMode(false);
            return hud;
        }
    }
}

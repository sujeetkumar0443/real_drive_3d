using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>Builds the kit components (TopBar, TitleBanner, Panel, ProgressBar, PopupDialog, Card, Slider, Selector, UIButton) from a <see cref="UITheme"/>. The editor tool saves them as prefabs; screens call these directly. Nothing here runs per frame.</summary>
    public static class KitFactory
    {
        public static TextMeshProUGUI Text(UITheme t, string name, Transform parent, string text, int size, TextAlignmentOptions align, bool outline = false, Color? color = null)
        {
            var rt = UiFactory.CreateRect(name, parent);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = t.font; tmp.text = text; tmp.fontSize = size; tmp.alignment = align;
            tmp.fontStyle = FontStyles.Italic | FontStyles.UpperCase;
            tmp.color = color ?? t.text; tmp.raycastTarget = false; tmp.textWrappingMode = TextWrappingModes.NoWrap; tmp.overflowMode = TextOverflowModes.Overflow;
            if (outline) { tmp.outlineWidth = 0.22f; tmp.outlineColor = t.textOutline; }
            return tmp;
        }

        /// <summary>Buttons at least this high are "large": they get the shimmer and the big label.</summary>
        public const float LargeButtonHeight = 80f;

        /// <param name="shimmer">Ask for the light sweep. It is only added to large, non-square buttons and only when the theme allows it (small buttons never shimmer).</param>
        public static UIButton Button(UITheme t, string name, Transform parent, string label, ButtonVariant variant, Vector2 size, UiIcon icon = UiIcon.None, Action onClick = null, bool shimmer = true)
        {
            var img = UiFactory.CreateImage(name, parent, Color.white);
            img.rectTransform.sizeDelta = size;
            var b = img.gameObject.AddComponent<UIButton>();
            b.Setup(t, variant, label, icon);
            if (onClick != null) b.Clicked += onClick;
            if (shimmer && t.shimmerEnabled && t.shimmerStreak != null && size.y >= LargeButtonHeight && variant != ButtonVariant.SquareRed) AddShimmer(t, b, img);
            return b;
        }

        /// <summary>Smallest touch area of a picture button, in reference pixels.</summary>
        public const float MinHit = 96f;

        /// <summary>A button that is just a picture (no label or icon). A plate lower or narrower than <see cref="MinHit"/> keeps its size and gets a larger touch area.</summary>
        public static UIButton ArtButton(string name, Transform parent, Sprite sprite, Vector2 size)
        {
            var img = UiFactory.CreateImage(name, parent, Color.white);
            img.rectTransform.sizeDelta = size;
            var b = img.gameObject.AddComponent<UIButton>();
            b.SetupSprites(sprite);
            float x = Mathf.Max(0f, (MinHit - size.x) * 0.5f), y = Mathf.Max(0f, (MinHit - size.y) * 0.5f);
            img.raycastPadding = new Vector4(-x, -y, -x, -y);   // negative padding grows the hit area
            return b;
        }

        static void AddShimmer(UITheme t, UIButton b, Image face)
        {
            var mask = face.gameObject.AddComponent<Mask>(); mask.showMaskGraphic = true;   // clips the streak to the button shape
            var streak = UiFactory.CreateImage("Shimmer", face.transform, Color.white); streak.sprite = t.shimmerStreak; streak.raycastTarget = false;
            var r = streak.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0f, 0.5f); r.pivot = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(UIShimmer.StreakWidth, ((RectTransform)face.transform).sizeDelta.y);
            streak.transform.SetAsFirstSibling();   // under the label and icon
            streak.gameObject.SetActive(false);
            var sh = face.gameObject.AddComponent<UIShimmer>(); sh.streak = streak; b.shimmer = sh;
        }

        /// <summary>Blue slanted banner (button style) for titles; sits centred on a frame's top edge or at the top of a screen.</summary>
        public static Image Banner(UITheme t, string name, Transform parent, Vector2 size)
        {
            var img = UiFactory.CreateImage(name, parent, Color.white); img.sprite = t.blue_.normal; img.type = Image.Type.Sliced; img.raycastTarget = false;
            img.rectTransform.sizeDelta = size;
            return img;
        }

        public static Image Panel(UITheme t, string name, Transform parent, Vector2 size)
        {
            var img = UiFactory.CreateImage(name, parent, Color.white);
            img.sprite = t.panel; img.type = Image.Type.Sliced; img.raycastTarget = true;
            img.rectTransform.sizeDelta = size;
            return img;
        }

        /// <summary>Screen title: a blue slanted banner (76 high) with the title, and a small green tag with the subtitle under it.</summary>
        public static RectTransform TitleBanner(UITheme t, Transform parent, string title, string subtitle)
        {
            var root = UiFactory.CreateRect("TitleBanner", parent); root.sizeDelta = new Vector2(1000, 190);
            var ban = Banner(t, "Banner", root, new Vector2(820, 100));
            var br = ban.rectTransform; br.anchorMin = br.anchorMax = new Vector2(0.5f, 1f); br.pivot = new Vector2(0.5f, 1f); br.anchoredPosition = new Vector2(0, -6);
            var tt = Text(t, "Title", ban.transform, title, 50, TextAlignmentOptions.Center, true);
            var r = tt.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(30, 10); r.offsetMax = new Vector2(-30, -2);
            var tag = UiFactory.CreateImage("Tag", root, Color.white); tag.sprite = t.tag; tag.type = Image.Type.Sliced; tag.raycastTarget = false;
            var tr = tag.rectTransform; tr.anchorMin = tr.anchorMax = new Vector2(0.5f, 0f); tr.pivot = new Vector2(0.5f, 0f); tr.anchoredPosition = new Vector2(0, 8); tr.sizeDelta = new Vector2(320, 64);
            var st = Text(t, "Subtitle", tag.transform, subtitle, t.smallSize, TextAlignmentOptions.Center, true);
            UiFactory.Stretch(st.rectTransform); st.rectTransform.offsetMin = new Vector2(24, 0); st.rectTransform.offsetMax = new Vector2(-24, 0);
            st.enableAutoSizing = true; st.fontSizeMax = t.smallSize; st.fontSizeMin = t.smallSize * 0.6f;
            return root;
        }


        /// <summary>Thin green progress bar.</summary>
        public static ProgressBar Progress(UITheme t, string name, Transform parent, Vector2 size)
        {
            var track = UiFactory.CreateImage(name, parent, Color.white); track.sprite = t.progressTrack; track.type = Image.Type.Sliced; track.raycastTarget = false;
            track.rectTransform.sizeDelta = size;
            var fill = UiFactory.CreateImage("Fill", track.transform, Color.white); fill.sprite = t.progressFill; fill.type = Image.Type.Sliced; fill.raycastTarget = false;
            var fr = fill.rectTransform; fr.anchorMin = Vector2.zero; fr.anchorMax = new Vector2(0f, 1f); fr.offsetMin = fr.offsetMax = Vector2.zero;
            var pb = track.gameObject.AddComponent<ProgressBar>(); pb.Init(fill);
            return pb;
        }


        public static TopBar CreateTopBar(UITheme t, Transform parent)
        {
            var band = UiFactory.CreateImage("TopBar", parent, Color.white); band.sprite = t.topBarBand; band.type = Image.Type.Sliced; band.raycastTarget = true;
            var br = band.rectTransform; br.anchorMin = new Vector2(0f, 1f); br.anchorMax = Vector2.one; br.pivot = new Vector2(0.5f, 1f); br.anchoredPosition = Vector2.zero; br.sizeDelta = new Vector2(0f, t.topBarHeight);
            var bar = band.gameObject.AddComponent<TopBar>();
            bar.back = Button(t, "Back", band.transform, "", ButtonVariant.SquareRed, new Vector2(82, 82), UiIcon.Back);
            var bk = bar.back.GetComponent<RectTransform>(); bk.anchorMin = bk.anchorMax = new Vector2(0f, 0.5f); bk.pivot = new Vector2(0f, 0.5f); bk.anchoredPosition = new Vector2(24, 4);

            var av = UiFactory.CreateImage("Avatar", band.transform, Color.white); av.sprite = t.avatarFrame; av.raycastTarget = false;
            var ar = av.rectTransform; ar.anchorMin = ar.anchorMax = new Vector2(0f, 0.5f); ar.pivot = new Vector2(0f, 0.5f); ar.anchoredPosition = new Vector2(140, 4); ar.sizeDelta = new Vector2(76, 76);
            bar.playerName = Text(t, "Name", band.transform, "PLAYER", t.bodySize, TextAlignmentOptions.Left, true);
            Place(bar.playerName.rectTransform, new Vector2(0f, 0.5f), new Vector2(236, 20), new Vector2(380, 44));
            bar.level = Text(t, "Level", band.transform, "LEVEL 1", t.smallSize, TextAlignmentOptions.Left, false, t.cyan);
            Place(bar.level.rectTransform, new Vector2(0f, 0.5f), new Vector2(236, -22), new Vector2(380, 34));

            var pill = UiFactory.CreateImage("CoinPill", band.transform, Color.white); pill.sprite = t.coinPill; pill.type = Image.Type.Sliced; pill.raycastTarget = false;
            var pr = pill.rectTransform; pr.anchorMin = pr.anchorMax = new Vector2(1f, 0.5f); pr.pivot = new Vector2(1f, 0.5f); pr.anchoredPosition = new Vector2(-24, 4); pr.sizeDelta = new Vector2(360, 66);
            var coin = UiFactory.CreateImage("Coin", pill.transform, Color.white); coin.sprite = t.Icon(UiIcon.Coin); coin.raycastTarget = false;
            Place(coin.rectTransform, new Vector2(0f, 0.5f), new Vector2(38, 0), new Vector2(48, 48));
            bar.coins = Text(t, "Coins", pill.transform, "0", t.bodySize, TextAlignmentOptions.Center, true);
            Place(bar.coins.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-10, 0), new Vector2(190, 50));
            var plus = UiFactory.CreateImage("Plus", pill.transform, Color.white); plus.sprite = t.plusButton;
            Place(plus.rectTransform, new Vector2(1f, 0.5f), new Vector2(-36, 0), new Vector2(52, 52));
            bar.plus = plus.gameObject.AddComponent<Button>(); bar.plus.targetGraphic = plus;
            return bar;
        }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(anchor.x == 0f ? 0f : anchor.x == 1f ? 1f : 0.5f, 0.5f);
            rt.anchoredPosition = pos; rt.sizeDelta = size;
        }


        public static PopupDialog CreatePopup(UITheme t, Transform parent)
        {
            var dim = UiFactory.CreateImage("Popup", parent, new Color(0f, 0.02f, 0.06f, 0.78f)); UiFactory.Stretch(dim.rectTransform);
            var panel = Panel(t, "Panel", dim.transform, new Vector2(900, 520));
            var d = dim.gameObject.AddComponent<PopupDialog>();
            var ban = Banner(t, "TitleBanner", panel.transform, new Vector2(640, 92));
            Place(ban.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, 0), new Vector2(640, 92));
            d.titleText = Text(t, "Title", ban.transform, "TITLE", 40, TextAlignmentOptions.Center, true);
            UiFactory.Stretch(d.titleText.rectTransform); d.titleText.rectTransform.offsetMin = new Vector2(20, 8); d.titleText.rectTransform.offsetMax = new Vector2(-20, 0);
            d.message = Text(t, "Message", panel.transform, "", t.bodySize, TextAlignmentOptions.Center, false);
            d.message.textWrappingMode = TextWrappingModes.Normal; Place(d.message.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 20), new Vector2(780, 180));
            d.yes = Button(t, "Yes", panel.transform, "YES", ButtonVariant.Green, new Vector2(300, t.buttonHeight)); Place((RectTransform)d.yes.transform, new Vector2(0.5f, 0f), new Vector2(-180, 80), new Vector2(300, t.buttonHeight));
            d.no = Button(t, "No", panel.transform, "NO", ButtonVariant.Red, new Vector2(300, t.buttonHeight), UiIcon.None, null, false); Place((RectTransform)d.no.transform, new Vector2(0.5f, 0f), new Vector2(180, 80), new Vector2(300, t.buttonHeight));
            dim.gameObject.SetActive(false);
            return d;
        }


        public static Card CreateCard(UITheme t, Transform parent, string tagText, string title, Vector2 size)
        {
            var frame = UiFactory.CreateImage("Card", parent, Color.white); frame.sprite = t.cardFrame; frame.type = Image.Type.Sliced; frame.rectTransform.sizeDelta = size;
            var tag = UiFactory.CreateImage("Tag", frame.transform, Color.white); tag.sprite = t.tag; tag.type = Image.Type.Sliced; tag.raycastTarget = false;
            Place(tag.rectTransform, new Vector2(0f, 1f), new Vector2(110, -26), new Vector2(190, 48));
            var tt = Text(t, "TagText", tag.transform, tagText, t.smallSize, TextAlignmentOptions.Center, true); UiFactory.Stretch(tt.rectTransform);
            var title2 = Text(t, "Title", frame.transform, title, t.bodySize, TextAlignmentOptions.Center, true);
            Place(title2.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, 50), new Vector2(size.x - 30, 60));
            var dim = UiFactory.CreateImage("Dim", frame.transform, new Color(0.02f, 0.03f, 0.08f, 0.72f)); dim.sprite = t.roundedRect; dim.type = Image.Type.Sliced; dim.raycastTarget = false; UiFactory.Stretch(dim.rectTransform);
            var lk = UiFactory.CreateImage("Lock", frame.transform, Color.white); lk.sprite = t.Icon(UiIcon.Lock); lk.raycastTarget = false;
            Place(lk.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(96, 96));
            var c = frame.gameObject.AddComponent<Card>(); c.Init(t, frame, dim, lk); c.SetLocked(false);
            return c;
        }

        /// <summary>Yellow-fill slider on a dark track.</summary>
        public static Slider CreateSlider(UITheme t, Transform parent, Vector2 size, float value, UnityEngine.Events.UnityAction<float> onChanged)
        {
            var root = UiFactory.CreateRect("Slider", parent); root.sizeDelta = size;
            var slider = root.gameObject.AddComponent<Slider>();
            var track = UiFactory.CreateImage("Track", root, Color.white); track.sprite = t.sliderTrack; track.type = Image.Type.Sliced; track.raycastTarget = false;
            var tr = track.rectTransform; tr.anchorMin = new Vector2(0f, 0.3f); tr.anchorMax = new Vector2(1f, 0.7f); tr.offsetMin = tr.offsetMax = Vector2.zero;
            var area = UiFactory.CreateRect("FillArea", root); area.anchorMin = new Vector2(0f, 0.3f); area.anchorMax = new Vector2(1f, 0.7f); area.offsetMin = new Vector2(8, 0); area.offsetMax = new Vector2(-8, 0);
            var fill = UiFactory.CreateImage("Fill", area, Color.white); fill.sprite = t.sliderFill; fill.type = Image.Type.Sliced; fill.raycastTarget = false; fill.rectTransform.sizeDelta = new Vector2(10, 0);
            var ha = UiFactory.CreateRect("HandleArea", root); UiFactory.Stretch(ha); ha.offsetMin = new Vector2(20, 0); ha.offsetMax = new Vector2(-20, 0);
            var handle = UiFactory.CreateImage("Handle", ha, Color.white); handle.sprite = t.sliderHandle; handle.rectTransform.sizeDelta = new Vector2(46, 46);
            slider.fillRect = fill.rectTransform; slider.handleRect = handle.rectTransform; slider.targetGraphic = handle; slider.minValue = 0f; slider.maxValue = 1f;
            slider.SetValueWithoutNotify(value); if (onChanged != null) slider.onValueChanged.AddListener(onChanged);
            return slider;
        }


        public static Selector CreateSelector(UITheme t, Transform parent, string[] labels, int active)
        {
            var root = UiFactory.CreateRect("Selector", parent); root.sizeDelta = new Vector2(labels.Length * 150f, 64f);
            var items = new Image[labels.Length]; var sel = root.gameObject.AddComponent<Selector>();
            for (int i = 0; i < labels.Length; i++)
            {
                var im = UiFactory.CreateImage("Item" + i, root, Color.white); im.type = Image.Type.Sliced;
                Place(im.rectTransform, new Vector2(0f, 0.5f), new Vector2(75 + i * 150, 0), new Vector2(142, 64));
                var tx = Text(t, "Label", im.transform, labels[i], t.smallSize, TextAlignmentOptions.Center, true); UiFactory.Stretch(tx.rectTransform);
                int idx = i; var btn = im.gameObject.AddComponent<Button>(); btn.targetGraphic = im; btn.transition = Selectable.Transition.None; btn.onClick.AddListener(() => sel.Select(idx));
                items[i] = im;
            }
            sel.Init(t, items); sel.Select(active, false);
            return sel;
        }
    }
}

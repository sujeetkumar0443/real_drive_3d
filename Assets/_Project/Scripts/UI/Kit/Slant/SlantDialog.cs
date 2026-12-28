using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// PROMPT_76: the parts of the first-start screens and the pop-ups: the dark box with a gold line on top, its gold / dark / red buttons, the OPEN CITY TAXI logo.
    /// Places are the pixels of layout_10 (1536x864), measured from the top left of the parent (see <see cref="SlantKit"/>).
    /// </summary>
    public static class SlantDialog
    {
        static readonly Vector2 TL = new Vector2(0f, 1f), MID = new Vector2(0.5f, 0.5f);
        /// <summary>Darkens a background picture behind a box (on top of the picture's own dimming).</summary>
        public static readonly Color Shade = new Color(0.008f, 0.016f, 0.035f, 0.62f);
        public static readonly Color Pale = SlantKit.Hex(0xc9d2e0);

        /// <summary>A full-size black layer that darkens what is behind it.</summary>
        public static Image Dim(Transform parent, Color color)
        {
            var im = SlantKit.Pic("Dim", parent, null, color); UiFactory.Stretch(im.rectTransform); return im;
        }

        /// <summary>The dark box; `size` in canvas units, centred on `position` from the middle of the parent.</summary>
        public static Image Box(SlantArt art, string name, Transform parent, Vector2 position, Vector2 size)
        {
            var im = SlantKit.Pic(name, parent, art.dialogBox); im.type = Image.Type.Sliced; UiFactory.Place(im.rectTransform, MID, MID, position, size); return im;
        }

        public static TextMeshProUGUI Title(SlantArt art, Transform box, string text, float x, float y, float w, float h, float size)
        {
            var t = SlantKit.MetalTitle(art, "Title", box, text, size, 0.6f); t.alignment = TextAlignmentOptions.Center; SlantKit.Put(t.rectTransform, x, y, w, h); return t;
        }

        public static TextMeshProUGUI Line(SlantArt art, string name, Transform parent, string text, float x, float y, float w, float h, float size, Color color, float spacing = 0f, SlantWeight weight = SlantWeight.Bold)
        {
            var t = SlantKit.Text(art, name, parent, text, weight, size, color, TextAlignmentOptions.Center, spacing); SlantKit.Put(t.rectTransform, x, y, w, h); return t;
        }

        public enum Look { Gold, Dark, Red }

        /// <summary>A slanted button. With an icon, icon and label sit side by side around the middle, as in the layout.</summary>
        public static UIButton Button(SlantArt art, string name, Transform parent, string label, Look look, float x, float y, float w, float h, float fontSize, Sprite icon = null, bool iconRight = false)
        {
            var plate = look == Look.Gold ? art.gold : look == Look.Red ? art.redButton : art.darkButton;
            var color = look == Look.Gold ? SlantKit.Ink : Color.white;
            var im = SlantKit.Pic(name, parent, plate); SlantKit.PutCentred(im.rectTransform, TL, x, y, w, h); var b = SlantKit.MakeButton(im, SlantKit.Slant, look == Look.Gold ? art.goldDisabled : null);
            b.Mark(look == Look.Gold ? ButtonVariant.Green : look == Look.Red ? ButtonVariant.Red : ButtonVariant.Blue);
            b.label = SlantKit.Text(art, "Label", im.transform, label, SlantWeight.Black, fontSize, color, TextAlignmentOptions.Center);
            var r = b.label.rectTransform; UiFactory.Stretch(r);
            float side = SlantKit.Slant * 0.6f * SlantKit.U; r.offsetMin = new Vector2(side, 0f); r.offsetMax = new Vector2(-side, 0f);
            if (icon != null)
            {
                float size = fontSize * 0.72f * SlantKit.U, gap = 10f * SlantKit.U, half = (size + gap) * 0.5f;
                r.offsetMin = new Vector2(side + (iconRight ? 0f : size + gap), 0f); r.offsetMax = new Vector2(-side - (iconRight ? size + gap : 0f), 0f);
                float text = Mathf.Min(b.label.GetPreferredValues(label).x, w * SlantKit.U - 2f * side - size - gap);
                b.icon = SlantKit.Pic("Icon", im.transform, icon, color); b.icon.preserveAspect = true;
                UiFactory.Place(b.icon.rectTransform, MID, MID, new Vector2((iconRight ? 1f : -1f) * (text * 0.5f + half - size * 0.5f), 0f), new Vector2(size, size));
            }
            return b;
        }

        /// <summary>The light sweep of a main button.</summary>
        public static void Shine(UITheme t, SlantArt art, UIButton button, float offset = 0f) => SlantKit.MainSweep(t, button, art.gold, SlantKit.Slant, 110f, 3f, 0.7f, 0.55f, offset);

        /// <summary>OPEN CITY over the gold TAXI plate with a checker flag on each side. 800 x 240 layout pixels at scale 1, hanging from the top middle of the parent at `y`.</summary>
        public static RectTransform Logo(SlantArt art, Transform parent, float y, float scale)
        {
            var root = UiFactory.CreateRect("Logo", parent); var top = new Vector2(0.5f, 1f);
            UiFactory.Place(root, top, top, new Vector2(0f, -y * SlantKit.U), new Vector2(800f, 240f) * SlantKit.U); root.localScale = new Vector3(scale, scale, 1f);
            var name = SlantKit.MetalTitle(art, "Name", root, "OPEN CITY", 142f, 1.0f); name.alignment = TextAlignmentOptions.Center; name.enableAutoSizing = false; SlantKit.Put(name.rectTransform, 0f, 0f, 800f, 150f);
            var plate = SlantKit.Pic("Plate", root, art.plate); SlantKit.Plate(plate, 24f); SlantKit.Put(plate.rectTransform, 215f, 148f, 370f, 84f);
            var taxi = SlantKit.Text(art, "Taxi", plate.transform, "TAXI", SlantWeight.Black, 74f, SlantKit.Ink, TextAlignmentOptions.Center, 26f); taxi.enableAutoSizing = false; UiFactory.Stretch(taxi.rectTransform);
            foreach (var x in new[] { 80f, 604f })
            {
                var flag = SlantKit.Pic("Checker", root, art.checker); SlantKit.Put(flag.rectTransform, x, 160f, 108f, 60f); flag.gameObject.AddComponent<SlantSkew>().skew = 17f;
            }
            return root;
        }

        /// <summary>A thin bar with a gold fill; <see cref="ProgressBar.SetValue"/> moves the fill.</summary>
        public static ProgressBar Bar(SlantArt art, string name, Transform parent)
        {
            var edge = SlantKit.Pic(name, parent, null, SlantKit.Hex(0x59637a));
            var track = SlantKit.Pic("Track", edge.transform, null, SlantKit.Hex(0x05070b)); UiFactory.Stretch(track.rectTransform); track.rectTransform.offsetMin = new Vector2(1.5f, 1.5f); track.rectTransform.offsetMax = new Vector2(-1.5f, -1.5f);
            var fill = SlantKit.Pic("Fill", track.transform, art.sliderFill); var r = fill.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = new Vector2(0f, 1f); r.pivot = new Vector2(0f, 0.5f); r.offsetMin = r.offsetMax = Vector2.zero;
            var glow = SlantKit.Pic("Glow", fill.transform, art.boxGlow, new Color(1f, 0.69f, 0f, 0.45f)); glow.type = Image.Type.Sliced; glow.pixelsPerUnitMultiplier = 4f;
            UiFactory.Stretch(glow.rectTransform); glow.rectTransform.offsetMin = new Vector2(-14f, -14f); glow.rectTransform.offsetMax = new Vector2(14f, 14f);
            var bar = edge.gameObject.AddComponent<ProgressBar>(); bar.Init(fill); bar.SetValue(0f); return bar;
        }
    }
}

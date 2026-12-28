using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>PROMPT_75: the pieces that Pause, Level Complete and Level Failed share. Places and sizes are layout pixels (see <see cref="SlantKit"/>).</summary>
    public static class SlantResult
    {
        static readonly Vector2 TL = new Vector2(0f, 1f);
        public static readonly Color Dim = SlantKit.Hex(0xdfe5ef);

        /// <summary>The dark gradient at the left edge of the screen; `part` of the screen width.</summary>
        public static Image SideShade(Transform parent, Sprite sprite, float part)
        {
            var im = SlantKit.Pic("SideShade", parent, sprite); var r = im.rectTransform; r.anchorMin = Vector2.zero; r.anchorMax = new Vector2(part, 1f); r.offsetMin = r.offsetMax = Vector2.zero; return im;
        }

        /// <summary>A big metal title in gold or red (the white one is <see cref="SlantKit.MetalTitle"/>).</summary>
        public static TextMeshProUGUI Title(SlantArt art, string name, Transform parent, string text, float size, Material material, float sweepStart)
        {
            var tmp = SlantKit.MetalTitle(art, name, parent, text, size, sweepStart); tmp.fontSharedMaterial = material; return tmp;
        }

        /// <summary>A button on a slanted plate with its icon (and label). `iconX` is the middle of the icon from the left edge; a label starts at `textX`, without one the icon sits in the middle.</summary>
        public static UIButton Button(SlantArt art, string name, Transform parent, Sprite plate, float x, float y, float w, float h, float slant, Sprite icon, Color iconColor, float iconSize, float iconX, string label, float fontSize, Color textColor)
        {
            var im = SlantKit.Pic(name, parent, plate); SlantKit.PutCentred(im.rectTransform, TL, x, y, w, h); var b = SlantKit.MakeButton(im, slant, plate == art.gold ? art.goldDisabled : null);
            if (label != null)
            {
                b.label = SlantKit.Text(art, "Label", im.transform, label, SlantWeight.Black, fontSize, textColor, TextAlignmentOptions.Center);
                var r = b.label.rectTransform; UiFactory.Stretch(r); float left = icon != null && iconX < w * 0.5f ? iconX + iconSize * 0.5f + 8f : slant, right = icon != null && iconX >= w * 0.5f ? w - iconX + iconSize * 0.5f + 8f : slant;
                r.offsetMin = new Vector2(left * SlantKit.U, 0f); r.offsetMax = new Vector2(-right * SlantKit.U, 0f);
            }
            if (icon != null)
            {
                var ic = SlantKit.Icon("Icon", im.transform, icon, iconX - iconSize * 0.5f, (h - iconSize) * 0.5f, iconSize, iconSize); ic.color = iconColor; b.icon = ic;
            }
            return b;
        }

        /// <summary>The thin gold line on the top edge of a dark button.</summary>
        public static void GoldEdge(Transform plate, float slant, Color color)
        {
            var im = SlantKit.Pic("TopLine", plate, null, color); var r = im.rectTransform; r.anchorMin = TL; r.anchorMax = Vector2.one; r.pivot = TL; r.offsetMin = new Vector2(slant * SlantKit.U, -2.5f); r.offsetMax = Vector2.zero;
        }

        /// <summary>One statistic of a level: dark slanted row with "Label" and "Value". The row is a child of `parent` named "Row{index}".</summary>
        public static TextMeshProUGUI StatRow(SlantArt art, Transform parent, int index, float y, string label, Color valueColor)
        {
            const float X = 120f, W = 520f, H = 60f, Slant = 16f;
            var row = SlantKit.Pic("Row" + index, parent, art.statRow); SlantKit.Plate(row, Slant); SlantKit.Put(row.rectTransform, X, y, W, H);
            GoldEdge(row.transform, Slant, new Color(1f, 1f, 1f, 0.2f));
            var l = SlantKit.Text(art, "Label", row.transform, label, SlantWeight.Bold, 26f, Dim, TextAlignmentOptions.Left, 2f); SlantKit.Put(l.rectTransform, 46f, 9f, 310f, 42f);
            var v = SlantKit.Text(art, "Value", row.transform, "", SlantWeight.Black, 40f, valueColor, TextAlignmentOptions.Right); SlantKit.Put(v.rectTransform, W - 40f - 120f, 5f, 120f, 50f);
            return v;
        }

        /// <summary>The square ad in a silver frame. Size and place of the slot stay; the frame shows only when the ad does.</summary>
        public static void FrameAd(SlantArt art, AdSlot slot)
        {
            var edge = slot.Plate.GetComponent<Image>(); edge.sprite = art.adFrame; edge.type = Image.Type.Simple; edge.color = Color.white;
            var fill = slot.Plate.Find("Fill"); if (fill != null) fill.gameObject.SetActive(false);
        }

        /// <summary>This button slides in from `dx`, `dy` layout pixels after `delay` seconds and takes no taps before that.</summary>
        public static void Enter(SlantFx fx, RectTransform rect, float delay, float dx, float dy)
        {
            fx.Slide(rect, delay, dx * SlantKit.U, dy * SlantKit.U);
            var gate = rect.gameObject.AddComponent<SlantGate>(); gate.group = rect.GetComponent<CanvasGroup>(); gate.at = delay + 0.15f;
        }
    }
}

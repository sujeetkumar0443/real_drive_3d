using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// PROMPT_74: the parts Daily Reward, Free Coins and Settings share. Places are the pixels of layout_04..06 (1536x864); <see cref="Block"/> is that page as one 1920x1080 block that shrinks on other screen shapes.
    /// </summary>
    public static class SlantPage
    {
        static readonly Vector2 TL = new Vector2(0f, 1f), TC = new Vector2(0.5f, 1f), MID = new Vector2(0.5f, 0.5f);

        /// <summary>A full-size block over its parent, for things that slide in together but keep their own places.</summary>
        public static RectTransform Layer(string name, Transform parent) { var rt = UiFactory.CreateRect(name, parent); UiFactory.Stretch(rt); return rt; }

        public static RectTransform Block(string name, Transform parent) { var rt = UiFactory.CreateRect(name, parent); UiFactory.Place(rt, TC, TC, Vector2.zero, new Vector2(1920f, 1080f)); return rt; }

        /// <summary>Metal page title, centred on the page.</summary>
        public static TextMeshProUGUI Title(SlantArt art, SlantFx fx, Transform page, string text, float y)
        {
            var t = SlantKit.MetalTitle(art, "Title", page, text, 76f, 1f); t.alignment = TextAlignmentOptions.Center; SlantKit.Put(t.rectTransform, 468f, y, 600f, 84f); fx.Slide(t.rectTransform, 0.15f, 0f, 125f); return t;
        }

        /// <summary>A sprite at a layout place, its shape kept.</summary>
        public static Image Picture(string name, Transform parent, Sprite sprite, float x, float y, float w, float h)
        {
            var im = SlantKit.Icon(name, parent, sprite, x, y, w, h); var r = im.rectTransform; r.anchoredPosition += new Vector2(w, -h) * 0.5f * SlantKit.U; r.pivot = MID; return im;
        }

        /// <summary>The picture floats up and down.</summary>
        public static void Bob(Image im, float phase) { var b = im.gameObject.AddComponent<SlantBob>(); b.phase = phase; b.rest = im.rectTransform.anchoredPosition; }

        public static TextMeshProUGUI Line(SlantArt art, string name, Transform parent, string text, float x, float y, float w, float h, float size, Color color, float spacing = 0f)
        {
            var t = SlantKit.Text(art, name, parent, text, SlantWeight.Black, size, color, TextAlignmentOptions.Center, spacing); SlantKit.Put(t.rectTransform, x, y, w, h); return t;
        }

        /// <summary>Dark slanted button with a gold line on top (the four links of Settings, the close chip).</summary>
        public static UIButton Tile(UITheme t, SlantArt art, string name, Transform parent, Vector2 corner, float x, float y, float w, float h)
        {
            var im = SlantKit.Pic(name, parent, art.tile); SlantKit.PutCentred(im.rectTransform, corner, x, y, w, h); var b = SlantKit.MakeButton(im, SlantKit.Slant);
            GoldLine(im.transform); SlantKit.Sweep(t, im.transform, SlantKit.Slant, 2f, 0.7f); return b;
        }

        public static void GoldLine(Transform plate)
        {
            var im = SlantKit.Pic("TopLine", plate, null, SlantKit.Gold); var r = im.rectTransform; r.anchorMin = TL; r.anchorMax = Vector2.one; r.pivot = TL; r.offsetMin = new Vector2(SlantKit.Slant * SlantKit.U, -2.5f); r.offsetMax = Vector2.zero;
        }

        /// <summary>The short message pill in the new look. `x`, `y`: its centre on the page.</summary>
        public static ToastView Toast(SlantArt art, Transform page, float x, float y)
        {
            var im = SlantKit.Pic("Toast", page, art.tile); SlantKit.Plate(im, SlantKit.Slant); UiFactory.Place(im.rectTransform, TL, MID, new Vector2(x, -y) * SlantKit.U, new Vector2(700f, 58f) * SlantKit.U); GoldLine(im.transform);
            var v = im.gameObject.AddComponent<ToastView>(); v.text = SlantKit.Text(art, "Text", im.transform, "", SlantWeight.Black, 26f, Color.white, TextAlignmentOptions.Center, 2f); UiFactory.Stretch(v.text.rectTransform);
            v.text.margin = new Vector4(30f, 0f, 30f, 0f); im.gameObject.SetActive(false); return v;
        }
    }
}

using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>Dev only: shows every kit component once (scene UI_KitPreview, not in the build). Also used by the editor still renderer.</summary>
    public sealed class KitPreview : MonoBehaviour
    {
        [SerializeField] UITheme theme;
        void Start() { if (theme == null) theme = UITheme.Load(); var c = UiFactory.CreateCanvas("KitCanvas", 0, transform); Build(theme, UiFactory.CreateSafeArea(c)); UiFactory.EnsureEventSystem(); }

        public static void Build(UITheme t, Transform parent)
        {
            var bg = UiFactory.CreateImage("Bg", parent, t.navy); UiFactory.Stretch(bg.rectTransform); bg.raycastTarget = false;
            var glow = UiFactory.CreateImage("BgGlow", parent, new Color(t.electricBlue.r, t.electricBlue.g, t.electricBlue.b, 0.35f)); glow.sprite = t.glow; glow.raycastTarget = false;
            glow.rectTransform.sizeDelta = new Vector2(1900, 1100);

            var bar = KitFactory.CreateTopBar(t, parent); bar.SetCoins(12450); bar.SetProfile("Driver One", "Level 7");

            // six colours with icons (the first four shimmer: the component allows 4 at a time)
            string[] names = { "START", "HOME", "RETRY", "NEXT", "BACK", "LOCKED" };
            ButtonVariant[] vars = { ButtonVariant.Green, ButtonVariant.Orange, ButtonVariant.Yellow, ButtonVariant.Blue, ButtonVariant.Red, ButtonVariant.Green };
            UiIcon[] icons = { UiIcon.Play, UiIcon.Home, UiIcon.Retry, UiIcon.Next, UiIcon.Back, UiIcon.Lock };
            for (int i = 0; i < names.Length; i++)
            {
                var b = KitFactory.Button(t, names[i], parent, names[i], vars[i], new Vector2(280, t.buttonHeight), icons[i], null, i < 4);
                if (i == 5) b.Interactable = false;
                Place(b.transform, new Vector2(0.5f, 0.5f), new Vector2(-700 + i * 280, 330), new Vector2(280, t.buttonHeight));
            }

            // small buttons (62 high) and square icon buttons
            string[] small = { "OK", "SHOP", "CLAIM", "CANCEL" };
            ButtonVariant[] sv = { ButtonVariant.Green, ButtonVariant.Blue, ButtonVariant.Yellow, ButtonVariant.Red };
            for (int i = 0; i < small.Length; i++)
            {
                var b = KitFactory.Button(t, "Small" + small[i], parent, small[i], sv[i], new Vector2(210, 62));
                Place(b.transform, new Vector2(0.5f, 0.5f), new Vector2(-760 + i * 230, 215), new Vector2(210, 62));
            }
            var sq = KitFactory.Button(t, "SquareClose", parent, "", ButtonVariant.SquareRed, new Vector2(82, 82), UiIcon.Close);
            Place(sq.transform, new Vector2(0.5f, 0.5f), new Vector2(240, 215), new Vector2(82, 82));
            var sq2 = KitFactory.Button(t, "SquareTrash", parent, "", ButtonVariant.SquareRed, new Vector2(82, 82), UiIcon.Trash);
            Place(sq2.transform, new Vector2(0.5f, 0.5f), new Vector2(340, 215), new Vector2(82, 82));

            // frame with a title banner overlapping its top edge, slider, selector, progress
            var panel = KitFactory.Panel(t, "Panel", parent, new Vector2(780, 440)); Place(panel.transform, new Vector2(0.5f, 0.5f), new Vector2(-480, -130), new Vector2(780, 440));
            var ban = KitFactory.Banner(t, "FrameBanner", panel.transform, new Vector2(460, 92));
            var br = ban.rectTransform; br.anchorMin = br.anchorMax = new Vector2(0.5f, 1f); br.pivot = new Vector2(0.5f, 0.5f); br.anchoredPosition = Vector2.zero;
            var pt = KitFactory.Text(t, "BannerText", ban.transform, "SETTINGS", 40, TextAlignmentOptions.Center, true); UiFactory.Stretch(pt.rectTransform); pt.rectTransform.offsetMin = new Vector2(20, 8);
            var sl = KitFactory.CreateSlider(t, panel.transform, new Vector2(640, 60), 0.6f, null); Place(sl.transform, new Vector2(0.5f, 0.5f), new Vector2(0, 50), new Vector2(640, 60));
            var sel = KitFactory.CreateSelector(t, panel.transform, new[] { "LOW", "MED", "HIGH" }, 1); Place(sel.transform, new Vector2(0.5f, 0.5f), new Vector2(0, -50), new Vector2(450, 64));
            var pb = KitFactory.Progress(t, "Progress", panel.transform, new Vector2(640, 24)); Place(pb.transform, new Vector2(0.5f, 0.5f), new Vector2(0, -135), new Vector2(640, 24)); pb.SetValue(0.65f);

            // cards: normal, selected, locked
            string[] tags = { "MODE 01", "MODE 02", "MODE 03" };
            for (int i = 0; i < 3; i++)
            {
                var c = KitFactory.CreateCard(t, parent, tags[i], i == 2 ? "Locked" : "Free roam", new Vector2(300, 380));
                Place(c.transform, new Vector2(0.5f, 0.5f), new Vector2(120 + i * 320, -130), new Vector2(300, 380));
                c.SetSelected(i == 0 ? false : i == 1); c.SetLocked(i == 2);
            }
            KitFactory.CreatePopup(t, parent);   // created hidden
        }

        static void Place(Transform tr, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var rt = (RectTransform)tr; rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(0.5f, anchor.y == 1f ? 1f : 0.5f); rt.anchoredPosition = pos; rt.sizeDelta = size;
        }
    }
}

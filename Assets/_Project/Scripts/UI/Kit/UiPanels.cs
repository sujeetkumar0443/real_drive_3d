using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>Title block shared by the glass-panel screens (title with a white-to-blue gradient, subtitle, cyan divider).</summary>
    public static class UiPanels
    {
        public static void TitleBlock(UITheme t, Transform panel, float width, string title, string subtitle, out TextMeshProUGUI titleText, out TextMeshProUGUI subtitleText)
        {
            var top = new Vector2(0.5f, 1f);
            titleText = KitFactory.Text(t, "Title", panel, title, 66, TextAlignmentOptions.Center, true);
            titleText.enableVertexGradient = true;
            titleText.colorGradient = new VertexGradient(Color.white, Color.white, new Color(0.35f, 0.72f, 1f), new Color(0.35f, 0.72f, 1f));
            titleText.outlineWidth = 0.28f; titleText.enableAutoSizing = true; titleText.fontSizeMax = 66; titleText.fontSizeMin = 40;
            UiFactory.Place(titleText.rectTransform, top, top, new Vector2(0f, -22f), new Vector2(width - 80f, 86f));
            if (!string.IsNullOrEmpty(subtitle))
            {
                subtitleText = KitFactory.Text(t, "Subtitle", panel, subtitle, t.smallSize + 2, TextAlignmentOptions.Center, true, new Color(0.72f, 0.88f, 1f));
                UiFactory.Place(subtitleText.rectTransform, top, top, new Vector2(0f, -102f), new Vector2(width - 80f, 42f));
                subtitleText.enableAutoSizing = true; subtitleText.fontSizeMax = t.smallSize + 2; subtitleText.fontSizeMin = t.smallSize - 6;
                var line = UiFactory.CreateImage("Divider", panel, new Color(t.cyan.r, t.cyan.g, t.cyan.b, 0.9f)); line.raycastTarget = false;
                UiFactory.Place(line.rectTransform, top, top, new Vector2(0f, -150f), new Vector2(620f, 3f));
            }
            else subtitleText = null;
        }
    }
}

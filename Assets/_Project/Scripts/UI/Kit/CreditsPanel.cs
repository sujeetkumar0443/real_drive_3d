using System.Text;
using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// The Credits panel over Settings (PROMPT_45): dark overlay, navy panel with a teal border, "CREDITS" banner, scrollable headings and lines
    /// (<see cref="GameCredits.Sections"/>), green OK and red X. Built inside the Settings prefab, inactive until opened. One text, no layout groups, nothing per frame.
    /// </summary>
    public sealed class CreditsPanel : MonoBehaviour
    {
        // reference layout (1920x1080, top-left origin); the X sits where the Settings X is, so it keeps the same gap to the ad slots
        public static readonly Vector2 PanelPosition = new Vector2(460f, 230f), PanelSize = new Vector2(1000f, 800f);   // exactly the Settings panel: nothing of it peeks out
        public static readonly Vector2 ViewSize = new Vector2(880f, 540f);   // ends 44 px above the OK button
        public const float ViewTop = 90f, BarWidth = 10f, BarGap = 18f;
        const float Border = 5f;
        static readonly Color Teal = new Color(0.27f, 0.83f, 0.80f), Navy = new Color(0.04f, 0.11f, 0.25f, 1f);
        const string Cyan = "#00E5FF";
        static readonly Vector2 TL = new Vector2(0f, 1f);

        public TextMeshProUGUI body;
        public RectTransform panel, viewport;
        public ScrollRect scroll;
        public UIButton okButton, closeButton;
        public GameObject hiddenWhileOpen;   // the Settings CREDITS button, which sticks out above the panel
        public bool IsOpen => gameObject.activeSelf;
        bool _wired;

        public static CreditsPanel Build(UITheme t, Transform parent, PauseArt pause)
        {
            var dim = UiFactory.CreateImage("CreditsPanel", parent, new Color(0f, 0.01f, 0.04f, 0.75f)); dim.raycastTarget = true;   // blocks the settings under it
            UiFactory.Place(dim.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(4000f, 2400f));
            var c = dim.gameObject.AddComponent<CreditsPanel>();
            var frame = UiFactory.CreateRect("Frame", dim.transform); UiFactory.Place(frame, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1920f, 1080f));

            var edge = UiFactory.CreateImage("Border", frame, Teal); edge.sprite = t.panel; edge.type = Image.Type.Sliced; edge.raycastTarget = false;
            UiFactory.Place(edge.rectTransform, TL, TL, new Vector2(PanelPosition.x, -PanelPosition.y), PanelSize); c.panel = edge.rectTransform;
            var fill = UiFactory.CreateImage("Fill", edge.transform, Navy); fill.raycastTarget = false;
            UiFactory.Stretch(fill.rectTransform); fill.rectTransform.offsetMin = new Vector2(22f, 22f); fill.rectTransform.offsetMax = new Vector2(-22f, -22f);

            var view = UiFactory.CreateImage("Viewport", edge.transform, new Color(0f, 0f, 0f, 0f)); view.raycastTarget = true;   // the drag area
            UiFactory.Place(view.rectTransform, TL, TL, new Vector2((PanelSize.x - ViewSize.x) / 2f, -ViewTop), ViewSize);
            view.gameObject.AddComponent<RectMask2D>(); c.viewport = view.rectTransform;
            c.body = KitFactory.Text(t, "Body", view.transform, "", 25, TextAlignmentOptions.TopLeft, false, Color.white);
            c.body.fontStyle = FontStyles.Normal; c.body.textWrappingMode = TextWrappingModes.Normal; c.body.richText = true;
            var br = c.body.rectTransform; br.anchorMin = new Vector2(0f, 1f); br.anchorMax = new Vector2(1f, 1f); br.pivot = new Vector2(0.5f, 1f); br.anchoredPosition = new Vector2(-(BarWidth + BarGap) * 0.5f, 0f); br.sizeDelta = new Vector2(-(BarWidth + BarGap), ViewSize.y);
            c.scroll = view.gameObject.AddComponent<ScrollRect>(); c.scroll.content = br; c.scroll.viewport = view.rectTransform; c.scroll.horizontal = false; c.scroll.movementType = ScrollRect.MovementType.Clamped; c.scroll.scrollSensitivity = 30f;

            // slim scrollbar on the right, beside the viewport (not inside: the mask would not matter, but the drag areas stay separate)
            var track = UiFactory.CreateImage("Scrollbar", edge.transform, new Color(1f, 1f, 1f, 0.04f));
            UiFactory.Place(track.rectTransform, TL, TL, new Vector2((PanelSize.x + ViewSize.x) / 2f - BarWidth, -ViewTop), new Vector2(BarWidth, ViewSize.y));
            var area = UiFactory.CreateRect("SlidingArea", track.transform); UiFactory.Stretch(area);
            var handle = UiFactory.CreateImage("Handle", area, Teal); handle.rectTransform.sizeDelta = Vector2.zero;
            var bar = track.gameObject.AddComponent<Scrollbar>(); bar.handleRect = handle.rectTransform; bar.targetGraphic = handle; bar.direction = Scrollbar.Direction.BottomToTop;
            c.scroll.verticalScrollbar = bar; c.scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

            c.okButton = KitFactory.Button(t, "CreditsOk", edge.transform, "OK", ButtonVariant.Green, new Vector2(300f, 90f), UiIcon.None, null, false);
            UiFactory.Place((RectTransform)c.okButton.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 36f), new Vector2(300f, 90f));
            var dark = new Color(0.02f, 0.10f, 0.07f); c.okButton.label.color = dark; c.okButton.label.outlineWidth = 0f; c.okButton.label.fontStyle = FontStyles.Bold | FontStyles.Italic;

            var banner = UiFactory.CreateImage("CreditsBanner", frame, Color.white); banner.sprite = pause.banner; banner.raycastTarget = false;
            UiFactory.Place(banner.rectTransform, TL, TL, new Vector2(SettingsScreen.BannerPosition.x, -SettingsScreen.BannerPosition.y), SettingsScreen.BannerSize);
            var title = KitFactory.Text(t, "Title", banner.transform, "CREDITS", 58, TextAlignmentOptions.Center, false, Color.white);
            title.fontStyle = FontStyles.Italic | FontStyles.UpperCase | FontStyles.Bold; title.outlineWidth = 0.3f; title.outlineColor = new Color(0.02f, 0.06f, 0.2f);
            UiFactory.Stretch(title.rectTransform);

            c.closeButton = KitFactory.Button(t, "CreditsClose", frame, "", ButtonVariant.Red, SettingsScreen.CloseSize, UiIcon.Close, null, false);
            UiFactory.Place((RectTransform)c.closeButton.transform, TL, TL, new Vector2(SettingsScreen.ClosePosition.x, -SettingsScreen.ClosePosition.y), SettingsScreen.CloseSize);

            c.body.text = Compose(Application.version);
            dim.gameObject.SetActive(false);
            return c;
        }

        /// <summary>The panel's rich text: cyan headings, white lines.</summary>
        public static string Compose(string version)
        {
            var sb = new StringBuilder();
            foreach (var s in GameCredits.Sections(version))
                sb.Append("<b><size=29><color=").Append(Cyan).Append('>').Append(s.heading).Append("</color></size></b>\n").Append(s.body).Append("\n<size=16>\n</size>");
            return sb.ToString();
        }

        /// <summary>Listeners added with code are not saved in the prefab, so they are connected here at runtime.</summary>
        void Wire() { if (_wired) return; _wired = true; okButton.Clicked += Close; closeButton.Clicked += Close; }

        public void Open()
        {
            Wire();
            gameObject.SetActive(true);
            Sfx.Play(SfxId.UiOpen, 0.7f);
            if (hiddenWhileOpen != null) hiddenWhileOpen.SetActive(false);
            body.text = Compose(Application.version);
            body.ForceMeshUpdate();
            var br = body.rectTransform;
            br.sizeDelta = new Vector2(br.sizeDelta.x, Mathf.Max(ViewSize.y, body.preferredHeight));
            br.anchoredPosition = new Vector2(br.anchoredPosition.x, 0f);   // always from the top
            scroll.velocity = Vector2.zero; scroll.verticalNormalizedPosition = 1f;
            // the handle is right from the first frame
            var bar = scroll.verticalScrollbar;
            if (bar != null) { bar.size = Mathf.Clamp01(ViewSize.y / br.sizeDelta.y); bar.SetValueWithoutNotify(1f); }
        }

        public void Close()
        {
            if (gameObject.activeSelf) Sfx.Play(SfxId.UiClose, 0.7f);
            gameObject.SetActive(false);
            if (hiddenWhileOpen != null) hiddenWhileOpen.SetActive(true);
        }
    }
}

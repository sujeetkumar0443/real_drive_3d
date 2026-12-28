using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>Small message pill (kit panel + text) that shows for <see cref="Seconds"/> and hides itself. Only ticks while visible (the object is inactive otherwise).</summary>
    public sealed class ToastView : MonoBehaviour
    {
        public const float Seconds = 2f, SidePadding = 44f;
        public TextMeshProUGUI text;
        float _until, _width;

        public bool IsShowing => gameObject.activeSelf;
        /// <summary>Shows the message; the pill grows for a text that is wider than its normal size.</summary>
        public void Show(string message)
        {
            text.text = message; var rt = (RectTransform)transform; if (_width <= 0f) _width = rt.sizeDelta.x;
            rt.sizeDelta = new Vector2(Mathf.Max(_width, Mathf.Ceil(text.GetPreferredValues(message).x) + 2f * SidePadding), rt.sizeDelta.y);
            _until = Time.unscaledTime + Seconds; gameObject.SetActive(true);
        }
        public void Hide() { gameObject.SetActive(false); }
        void Update() { if (Time.unscaledTime >= _until) Hide(); }

        /// <summary>The message pill of the slanted look: a dark box with a gold line on top.</summary>
        public static ToastView Build(UITheme t, Transform parent)
        {
            var art = SlantArt.Need();
            var panel = SlantKit.Pic("Toast", parent, art.dialogBox); panel.type = UnityEngine.UI.Image.Type.Sliced;
            var v = panel.gameObject.AddComponent<ToastView>();
            v.text = SlantKit.Text(art, "Text", panel.transform, "COMING SOON", SlantWeight.Black, 28f, Color.white, TextAlignmentOptions.Center, 2f);
            UiFactory.Stretch(v.text.rectTransform); v.text.margin = new Vector4(24f, 0f, 24f, 0f);
            Seat(panel.rectTransform); return v;
        }

        static void Seat(RectTransform rt)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f); rt.pivot = new Vector2(0.5f, 0f); rt.anchoredPosition = new Vector2(0f, 130f); rt.sizeDelta = new Vector2(620f, 96f);
            rt.gameObject.SetActive(false);
        }

    }
}

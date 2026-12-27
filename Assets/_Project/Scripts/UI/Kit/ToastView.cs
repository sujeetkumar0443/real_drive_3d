using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>Small message pill (kit panel + text) that shows for <see cref="Seconds"/> and hides itself. Only ticks while visible (the object is inactive otherwise).</summary>
    public sealed class ToastView : MonoBehaviour
    {
        public const float Seconds = 2f;
        public TextMeshProUGUI text;
        float _until;

        public bool IsShowing => gameObject.activeSelf;
        public void Show(string message) { text.text = message; _until = Time.unscaledTime + Seconds; gameObject.SetActive(true); }
        public void Hide() { gameObject.SetActive(false); }
        void Update() { if (Time.unscaledTime >= _until) Hide(); }

        public static ToastView Build(UITheme t, Transform parent)
        {
            var panel = KitFactory.Panel(t, "Toast", parent, new Vector2(620, 96));
            var v = panel.gameObject.AddComponent<ToastView>(); panel.raycastTarget = false;
            v.text = KitFactory.Text(t, "Text", panel.transform, "COMING SOON", t.bodySize, TextAlignmentOptions.Center, true);
            UiFactory.Stretch(v.text.rectTransform);
            var rt = panel.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f); rt.pivot = new Vector2(0.5f, 0f); rt.anchoredPosition = new Vector2(0f, 130f);
            panel.gameObject.SetActive(false);
            return v;
        }
    }
}

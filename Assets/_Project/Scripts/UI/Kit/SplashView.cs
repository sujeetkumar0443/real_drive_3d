using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// The splash picture: sunset road background (UIBackground, aspect fill) with a slow zoom, the "REAL DRIVE 3D" text logo (white italic with a cyan glow, slanted underline with a light sweep, green "3D" badge),
    /// a headlight light streak that crosses the logo, the version line and a thin loading bar. Everything is a pure function of time (<see cref="Evaluate"/>), so the editor tool can render any moment.
    /// Animation only moves a few rects and one alpha: no particles, no allocation.
    /// </summary>
    public sealed class SplashView : MonoBehaviour
    {
        CanvasGroup _group;
        RectTransform _bg, _headlight, _underlineSweep;
        ProgressBar _progress;
        TextMeshProUGUI _hint;

        public static SplashView Build(UITheme t, Transform parent)
        {
            var root = UiFactory.CreateRect("SplashView", parent); UiFactory.Stretch(root);
            var v = root.gameObject.AddComponent<SplashView>();
            v._group = root.gameObject.AddComponent<CanvasGroup>(); v._group.blocksRaycasts = true;

            var back = UIBackground.Build(root, BackgroundId.SharedRoad, t.backgroundGradient);
            v._bg = back.PictureRect;   // the slow zoom scales only the picture; overlay and vignette stay put

            // logo (clipped so the light streak only shows over it)
            var logo = UiFactory.CreateRect("Logo", root); logo.anchorMin = logo.anchorMax = new Vector2(0.5f, 0.5f); logo.anchoredPosition = new Vector2(0, 50); logo.sizeDelta = new Vector2(1500, 420);
            logo.gameObject.AddComponent<RectMask2D>();
            // cyan outer glow: a wide soft glow sprite behind the text (the text itself keeps the kit's single outline style)
            var halo = UiFactory.CreateImage("Halo", logo, new Color(t.cyan.r, t.cyan.g, t.cyan.b, 0.5f)); halo.sprite = t.glow; halo.raycastTarget = false;
            halo.rectTransform.anchoredPosition = new Vector2(0, 30); halo.rectTransform.sizeDelta = new Vector2(1480, 400);
            var main = KitFactory.Text(t, "Main", logo, "REAL DRIVE", 210, TextAlignmentOptions.Center, true, Color.white);
            main.rectTransform.sizeDelta = new Vector2(1500, 260); main.rectTransform.anchoredPosition = new Vector2(0, 40);

            var line = UiFactory.CreateImage("Underline", logo, new Color(t.cyan.r, t.cyan.g, t.cyan.b, 0.9f)); line.sprite = t.lightStreak; line.raycastTarget = false;
            line.rectTransform.anchoredPosition = new Vector2(-120, -105); line.rectTransform.sizeDelta = new Vector2(1000, 26);
            var sweep = UiFactory.CreateImage("UnderlineSweep", logo, Color.white); sweep.sprite = t.lightStreak; sweep.raycastTarget = false;
            sweep.rectTransform.anchoredPosition = new Vector2(-600, -105); sweep.rectTransform.sizeDelta = new Vector2(260, 34); v._underlineSweep = sweep.rectTransform;

            var badge = UiFactory.CreateImage("Badge3D", logo, Color.white); badge.sprite = t.green_.normal; badge.type = Image.Type.Sliced; badge.raycastTarget = false;
            badge.rectTransform.anchoredPosition = new Vector2(500, -100); badge.rectTransform.sizeDelta = new Vector2(250, 120);
            var b3 = KitFactory.Text(t, "Text", badge.transform, "3D", 84, TextAlignmentOptions.Center, true); UiFactory.Stretch(b3.rectTransform);

            var head = UiFactory.CreateImage("Headlight", logo, new Color(1f, 1f, 1f, 0.75f)); head.sprite = t.lightStreak; head.raycastTarget = false;
            head.rectTransform.sizeDelta = new Vector2(620, 150); head.rectTransform.localRotation = Quaternion.Euler(0, 0, -18f); v._headlight = head.rectTransform;

            // bottom: version + loading hint with a thin green bar
            var ver = KitFactory.Text(t, "Version", root, "V" + Application.version, t.smallSize, TextAlignmentOptions.Center, false, t.mutedText);
            Anchor(ver.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, 30), new Vector2(500, 40));
            v._hint = KitFactory.Text(t, "Hint", root, "LOADING...", t.smallSize, TextAlignmentOptions.Center, false, t.cyan);
            Anchor(v._hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, 96), new Vector2(500, 40));
            v._progress = KitFactory.Progress(t, "Progress", root, new Vector2(560, 12));
            Anchor(v._progress.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0, 76), new Vector2(560, 12));
            v.Evaluate(0f);
            return v;
        }

        static void Anchor(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size) { rt.anchorMin = rt.anchorMax = anchor; rt.pivot = new Vector2(0.5f, 0f); rt.anchoredPosition = pos; rt.sizeDelta = size; }

        /// <summary>Sets the whole splash for a time (seconds since it started).</summary>
        public void Evaluate(float t)
        {
            _group.alpha = SplashFlow.Alpha(t);
            float k = Mathf.Clamp01(t / SplashFlow.TotalSeconds);
            float zoom = 1f + 0.05f * k; _bg.localScale = new Vector3(zoom, zoom, 1f);
            float s = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.6f) / 1.5f));
            _headlight.anchoredPosition = new Vector2(Mathf.Lerp(-1100f, 1100f, s), 10f);
            _headlight.gameObject.SetActive(t > 0.55f && t < 2.2f);
            float u = Mathf.Clamp01((t - 0.9f) / 1.3f);
            _underlineSweep.anchoredPosition = new Vector2(Mathf.Lerp(-640f, 400f, u), -105f);
            _progress.SetValue(k);
        }
    }
}

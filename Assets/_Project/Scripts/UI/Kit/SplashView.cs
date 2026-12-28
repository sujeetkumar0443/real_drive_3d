using RealDrive.Core;
using TMPro;
using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>
    /// The splash picture (layout_10): the menu background with a slow zoom, the OPEN CITY TAXI logo sliding in from above, "LOADING...", a gold bar and the version line.
    /// Everything is a pure function of time (<see cref="Evaluate"/>), so the editor tool can render any moment.
    /// </summary>
    public sealed class SplashView : MonoBehaviour
    {
        CanvasGroup _group;
        ProgressBar _progress;
        SlantFx _fx;

        public static SplashView Build(UITheme t, Transform parent)
        {
            var art = SlantArt.Need();
            var root = UiFactory.CreateRect("SplashView", parent); UiFactory.Stretch(root);
            var v = root.gameObject.AddComponent<SplashView>();
            v._group = root.gameObject.AddComponent<CanvasGroup>(); v._group.blocksRaycasts = true;
            v._fx = root.gameObject.AddComponent<SlantFx>(); v._fx.enabled = false;   // the splash has its own clock

            SlantKit.Background(t, root, BackgroundId.SharedRoad, art.menuBackground, true);
            SlantKit.Shade(root, art.levelShade);

            v._fx.Slide(SlantDialog.Logo(art, root, 8f, 0.95f), 0.2f, 0f, 75f);

            var low = SlantPage.Layer("Bottom", root);
            var bottom = new Vector2(0.5f, 0f);
            void At(RectTransform r, float y, float w, float h) => UiFactory.Place(r, bottom, new Vector2(0.5f, 0.5f), new Vector2(0f, (864f - y - h * 0.5f) * SlantKit.U), new Vector2(w, h) * SlantKit.U);
            var hint = SlantKit.Text(art, "Hint", low, "LOADING...", SlantWeight.Bold, 24f, SlantKit.Gold, TextAlignmentOptions.Center, 8f); At(hint.rectTransform, 744f, 500f, 32f);
            v._progress = SlantDialog.Bar(art, "Progress", low); At((RectTransform)v._progress.transform, 786f, 500f, 14f);
            var ver = SlantKit.Text(art, "Version", low, "V" + Application.version, SlantWeight.Bold, 18f, SlantKit.Hex(0x8f9ab0), TextAlignmentOptions.Center, 3f); At(ver.rectTransform, 814f, 400f, 26f);
            v._fx.Slide(low, 0.5f, 0f, -50f);
            v.Evaluate(0f);
            return v;
        }

        /// <summary>Sets the whole splash for a time (seconds since it started).</summary>
        public void Evaluate(float t)
        {
            _group.alpha = SplashFlow.Alpha(t);
            _progress.SetValue(Mathf.Clamp01(t / SplashFlow.TotalSeconds));
            if (_fx == null) _fx = GetComponent<SlantFx>();
            _fx.Show(t);
        }
    }
}

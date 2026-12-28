using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Loading screen (foreground only: logo, progress bar, "LOADING...", percent, rotating tips, version; the background is a replaceable sprite). Loads <see cref="LoadingFlow.Target"/> asynchronously,
    /// shows the real progress (0..0.9 maps to 0..100%), stays at least 1.5 s so it never flashes, then activates the scene. Android back is ignored while loading.
    /// </summary>
    public sealed class LoadingScreen : UIScreen
    {
        public const float MinSeconds = 1.5f, TipSeconds = 3f, LogoScale = 0.55f;

        public static readonly string[] Tips =
        {
            "Pick up the passenger, then follow the arrow.",
            "Keep your mood high for 3 stars.",
            "Crashing lowers passenger mood.",
            "Use the minimap to find the route.",
            "Stop inside the zone to pick up and drop off.",
            "Hard braking at speed upsets your passenger.",
            "Stay on the road: driving on grass costs mood.",
            "Finish fast and happy to earn bonus coins.",
        };

        // ---- pure rules (tested)
        /// <summary>Unity's async progress stops at 0.9 until the scene may activate: map 0..0.9 to 0..1.</summary>
        public static float MapProgress(float asyncProgress) => Mathf.Clamp01(asyncProgress / 0.9f);
        /// <summary>The bar never runs ahead of the minimum time, so a fast load still fills over 1.5 s.</summary>
        public static float DisplayProgress(float asyncProgress, float elapsed) => Mathf.Min(MapProgress(asyncProgress), Mathf.Clamp01(elapsed / MinSeconds));
        public static bool ShouldActivate(float elapsed, float asyncProgress) => elapsed >= MinSeconds && asyncProgress >= 0.9f;
        public static int Percent(float value01) => Mathf.RoundToInt(Mathf.Clamp01(value01) * 100f);
        public static int TipIndex(float elapsed) => Mathf.FloorToInt(Mathf.Max(0f, elapsed) / TipSeconds) % Tips.Length;

        // ---- fields (assigned by Build, saved in the prefab)
        public ProgressBar progress;
        public RectTransform logo;
        public TextMeshProUGUI loadingText, percentText, tipText, versionText;

        AsyncOperation _op;
        float _elapsed;
        bool _loading;
        int _shownPercent = -1, _shownTip = -1;

        /// <summary>Builds the layout under `parent` (a full-screen canvas rect): replaceable background, then the safe-area foreground (layout_10, second page).</summary>
        public static LoadingScreen Build(UITheme t, Transform parent)
        {
            var art = SlantArt.Need();
            var root = UiFactory.CreateRect("LoadingScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var screen = root.gameObject.AddComponent<LoadingScreen>();
            var fx = root.gameObject.AddComponent<SlantFx>();

            var back = UIBackground.Build(root, BackgroundId.SharedRoad, t.backgroundGradient); screen.BindBackground(back);
            back.gameObject.AddComponent<SlantZoom>().background = back;
            SlantKit.Shade(root, art.levelShade);

            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();

            screen.logo = SlantDialog.Logo(art, safe, 30f, LogoScale);
            fx.Slide(screen.logo, 0.1f, 0f, 75f);

            var low = SlantPage.Layer("Bottom", safe);
            var bottom = new Vector2(0.5f, 0f);
            // layout pixels of the 1536x864 page, hung from the bottom middle
            void At(RectTransform r, float x, float y, float w, float h) => UiFactory.Place(r, bottom, new Vector2(0.5f, 0.5f), new Vector2(x + w * 0.5f - 768f, 864f - y - h * 0.5f) * SlantKit.U, new Vector2(w, h) * SlantKit.U);

            screen.loadingText = SlantKit.MetalTitle(art, "LoadingText", low, "LOADING", 52f, 1.0f); At(screen.loadingText.rectTransform, 218f, 652f, 420f, 60f);
            screen.percentText = SlantKit.Text(art, "Percent", low, "0%", SlantWeight.Black, 52f, SlantKit.Gold, TextAlignmentOptions.Right); At(screen.percentText.rectTransform, 1118f, 652f, 200f, 60f);
            screen.progress = SlantDialog.Bar(art, "Progress", low); At((RectTransform)screen.progress.transform, 218f, 724f, 1100f, 14f);
            screen.tipText = SlantKit.Text(art, "Tip", low, "TIP: " + Tips[0], SlantWeight.Bold, 28f, SlantKit.Hex(0xdfe5ef), TextAlignmentOptions.Center, 3f); At(screen.tipText.rectTransform, 168f, 764f, 1200f, 40f);
            fx.Slide(low, 0.25f, 0f, -75f);

            screen.versionText = SlantKit.Text(art, "Version", safe, "V" + Application.version, SlantWeight.Bold, 18f, SlantKit.Hex(0x8f9ab0), TextAlignmentOptions.Right, 3f);
            var corner = new Vector2(1f, 0f); UiFactory.Place(screen.versionText.rectTransform, corner, corner, new Vector2(-30f, 20f), new Vector2(300f, 36f));
            return screen;
        }

        /// <summary>Editor still / preview: shows the screen as it looks at a given real progress and time.</summary>
        public void Preview(float asyncProgress, float elapsed)
        {
            float v = DisplayProgress(asyncProgress, elapsed);
            progress.SetValue(v); SetPercent(Percent(v)); SetTip(TipIndex(elapsed));
            versionText.text = "V" + Application.version;
        }

        void Start() { if (!_loading) Show(string.IsNullOrEmpty(LoadingFlow.Target) ? RealDrive.Core.SceneNames.MainMenu : LoadingFlow.Target); }

        /// <summary>Starts loading a scene asynchronously behind this screen.</summary>
        public void Show(string sceneName)
        {
            gameObject.SetActive(true);
            _elapsed = 0f; _shownPercent = _shownTip = -1;
            _op = SceneManager.LoadSceneAsync(sceneName); _op.allowSceneActivation = false; _loading = true;
            Preview(0f, 0f);
        }

        public bool IsLoading => _loading;
        public override bool OnBack() => _loading;   // Android back is ignored while loading

        void SetPercent(int p) { if (p == _shownPercent) return; _shownPercent = p; percentText.text = p + "%"; }
        void SetTip(int i) { if (i == _shownTip) return; _shownTip = i; tipText.text = "TIP: " + Tips[i]; }

        void Update()
        {
            if (!_loading) return;
            _elapsed += Time.unscaledDeltaTime;
            float v = DisplayProgress(_op.progress, _elapsed);
            progress.SetValue(v); SetPercent(Percent(v)); SetTip(TipIndex(_elapsed));
            if (ShouldActivate(_elapsed, _op.progress)) { _loading = false; progress.SetValue(1f); SetPercent(100); _op.allowSceneActivation = true; }
        }
    }
}

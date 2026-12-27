using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RealDrive.UI
{
    /// <summary>
    /// Loading screen (foreground only: logo, progress bar, "LOADING...", percent, rotating tips, version; the background is a replaceable sprite). Loads <see cref="LoadingFlow.Target"/> asynchronously,
    /// shows the real progress (0..0.9 maps to 0..100%), stays at least 1.5 s so it never flashes, then activates the scene. Android back is ignored while loading.
    /// </summary>
    public sealed class LoadingScreen : UIScreen
    {
        public const float MinSeconds = 1.5f, TipSeconds = 3f;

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
        public TextMeshProUGUI titleText, loadingText, percentText, tipText, versionText;

        AsyncOperation _op;
        float _elapsed;
        bool _loading;
        int _shownPercent = -1, _shownTip = -1;

        /// <summary>Builds the layout under `parent` (a full-screen canvas rect): replaceable background, then the safe-area foreground.</summary>
        public static LoadingScreen Build(UITheme t, Transform parent)
        {
            var root = UiFactory.CreateRect("LoadingScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var screen = root.gameObject.AddComponent<LoadingScreen>();

            screen.BindBackground(UIBackground.Build(root, BackgroundId.SharedRoad, t.backgroundGradient));

            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();

            screen.titleText = KitFactory.Text(t, "Logo", safe, "REAL DRIVE <color=#4DEBB0>3D</color>", 64, TextAlignmentOptions.Center, true);
            screen.titleText.richText = true;
            Anchor(screen.titleText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -50), new Vector2(900, 90), new Vector2(0.5f, 1f));

            screen.loadingText = KitFactory.Text(t, "LoadingText", safe, "LOADING...", t.bodySize, TextAlignmentOptions.Left, true, t.cyan);
            Anchor(screen.loadingText.rectTransform, new Vector2(0.5f, 0f), new Vector2(-560, 232), new Vector2(500, 56), new Vector2(0f, 0f));

            screen.progress = KitFactory.Progress(t, "Progress", safe, new Vector2(1120, 20));
            Anchor((RectTransform)screen.progress.transform, new Vector2(0.5f, 0f), new Vector2(-70, 190), new Vector2(1120, 20), new Vector2(0.5f, 0f));

            screen.percentText = KitFactory.Text(t, "Percent", safe, "0%", t.bodySize, TextAlignmentOptions.Left, true);
            Anchor(screen.percentText.rectTransform, new Vector2(0.5f, 0f), new Vector2(510, 178), new Vector2(150, 56), new Vector2(0f, 0f));

            screen.tipText = KitFactory.Text(t, "Tip", safe, Tips[0], t.smallSize + 4, TextAlignmentOptions.Center, false, t.mutedText);
            Anchor(screen.tipText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0, 110), new Vector2(1400, 50), new Vector2(0.5f, 0f));

            screen.versionText = KitFactory.Text(t, "Version", safe, "V" + Application.version, t.smallSize, TextAlignmentOptions.Right, false, t.mutedText);
            Anchor(screen.versionText.rectTransform, new Vector2(1f, 0f), new Vector2(-30, 24), new Vector2(300, 40), new Vector2(1f, 0f));
            return screen;
        }

        static void Anchor(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size, Vector2 pivot) { rt.anchorMin = rt.anchorMax = anchor; rt.pivot = pivot; rt.anchoredPosition = pos; rt.sizeDelta = size; }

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
        void SetTip(int i) { if (i == _shownTip) return; _shownTip = i; tipText.text = Tips[i]; }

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

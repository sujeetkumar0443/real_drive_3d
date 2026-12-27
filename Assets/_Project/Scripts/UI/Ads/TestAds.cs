#if UNITY_EDITOR
using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>The picture of a test ad: clearly marked "TEST AD", drawn by the game itself. It fills its parent, so the parent has the real size of the ad. Only in the Unity Editor, never in an APK.</summary>
    public static class TestAdArt
    {
        static Sprite _circle, _triangle, _gradient;

        static Sprite Draw(int w, int h, System.Func<float, float, Color> pixel)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) t.SetPixel(x, y, pixel((x + 0.5f) / w, (y + 0.5f) / h));
            t.Apply(); var s = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f)); s.hideFlags = HideFlags.HideAndDontSave; return s;
        }

        internal static Sprite Circle => _circle != null ? _circle : _circle = Draw(128, 128, (x, y) => new Color(1f, 1f, 1f, Mathf.Clamp01((0.5f - Mathf.Sqrt((x - 0.5f) * (x - 0.5f) + (y - 0.5f) * (y - 0.5f))) * 128f)));

        static Image Box(string name, Transform parent, Color color, Sprite sprite, Vector2 min, Vector2 max)
        {
            var im = UiFactory.CreateImage(name, parent, color); im.sprite = sprite; im.raycastTarget = false; var r = im.rectTransform; r.anchorMin = min; r.anchorMax = max; r.offsetMin = r.offsetMax = Vector2.zero; return im;
        }

        static TextMeshProUGUI Label(UITheme t, Transform parent, string text, Color color, TextAlignmentOptions align, Vector2 min, Vector2 max)
        {
            var tx = KitFactory.Text(t, "Text", parent, text, 40, align, false, color); tx.fontStyle = FontStyles.Bold; tx.enableAutoSizing = true; tx.fontSizeMin = 4f; tx.fontSizeMax = 200f; tx.textWrappingMode = TextWrappingModes.NoWrap; tx.raycastTarget = false;
            var r = tx.rectTransform; r.anchorMin = min; r.anchorMax = max; r.offsetMin = r.offsetMax = Vector2.zero; return tx;
        }

        public static RectTransform Build(Transform parent, AdFormat format)
        {
            _ = Circle;
            if (_triangle == null) _triangle = Draw(96, 96, (x, y) => new Color(1f, 1f, 1f, Mathf.Clamp01(((1f - x) * 0.5f - Mathf.Abs(y - 0.5f)) * 86f)));
            if (_gradient == null) _gradient = Draw(1, 64, (x, y) => Color.Lerp(new Color(0.925f, 0.45f, 0.39f), new Color(1f, 0.70f, 0.28f), y));
            var t = UITheme.Load(); bool banner = format == AdFormat.Banner, full = format >= AdFormat.Interstitial;
            var root = UiFactory.CreateRect("TestAd_" + format, parent); UiFactory.Stretch(root);
            var back = Box("Back", root, new Color(0.925f, 0.937f, 0.953f), null, Vector2.zero, Vector2.one); back.raycastTarget = true;   // like a real ad: taps on it do not reach the game
            var picture = Box("Picture", root, Color.white, _gradient, banner ? Vector2.zero : new Vector2(0f, 0.42f), banner ? new Vector2(0.18f, 1f) : Vector2.one);
            var round = Box("Round", picture.transform, banner ? Color.clear : Color.white, _circle, new Vector2(0.1f, 0.22f), new Vector2(0.9f, 0.78f)); round.preserveAspect = true;
            var play = Box("Play", round.transform, banner ? Color.white : new Color(0.925f, 0.47f, 0.36f), _triangle, new Vector2(0.24f, 0.25f), new Vector2(0.8f, 0.75f)); play.preserveAspect = true;
            var dark = new Color(0.14f, 0.17f, 0.23f); var grey = new Color(0.42f, 0.46f, 0.54f); var install = new Color(0.145f, 0.44f, 0.91f);
            if (banner)
            {
                Label(t, root, "Banner ad", dark, TextAlignmentOptions.Left, new Vector2(0.21f, 0.48f), new Vector2(0.7f, 0.82f)); Label(t, root, "320 x 50", grey, TextAlignmentOptions.Left, new Vector2(0.21f, 0.2f), new Vector2(0.7f, 0.44f));
                var b = Box("Install", root, install, null, new Vector2(0.76f, 0.24f), new Vector2(0.97f, 0.76f)); Label(t, b.transform, "INSTALL", Color.white, TextAlignmentOptions.Center, new Vector2(0.12f, 0.2f), new Vector2(0.88f, 0.8f));
            }
            else
            {
                Label(t, root, format == AdFormat.Mrec ? "Square ad (MREC)" : format == AdFormat.Rewarded ? "Rewarded video" : "Full-screen ad (interstitial)", dark, TextAlignmentOptions.Left, new Vector2(0.05f, 0.255f), new Vector2(0.8f, 0.355f));
                Label(t, root, format == AdFormat.Mrec ? "300 x 250" : "Test ad drawn by the game", grey, TextAlignmentOptions.Left, new Vector2(0.05f, 0.18f), new Vector2(0.65f, 0.235f));
                var b = Box("Install", root, install, null, new Vector2(0.66f, 0.07f), new Vector2(0.95f, 0.2f)); Label(t, b.transform, "INSTALL", Color.white, TextAlignmentOptions.Center, new Vector2(0.1f, 0.22f), new Vector2(0.9f, 0.78f));
            }
            var tag = Box("Tag", root, new Color(1f, 0.79f, 0.08f), null, new Vector2(0f, banner ? 0.78f : full ? 0.965f : 0.952f), new Vector2(banner ? 0.13f : full ? 0.05f : 0.112f, 1f));
            Label(t, tag.transform, "TEST AD", new Color(0.08f, 0.06f, 0.02f), TextAlignmentOptions.Center, new Vector2(0.08f, 0.1f), new Vector2(0.92f, 0.9f));
            return root;
        }
    }

    /// <summary>
    /// PROMPT_65: the ads of the Unity Editor and of the automatic tests. They behave like the SDK: loading takes a moment, the square ad and the banner have their real size, the full-screen ad has a close button and the rewarded video runs 3 seconds.
    /// The class does not exist in any APK (decision of the owner).
    /// </summary>
    public sealed class MockAdProvider : IAdProvider
    {
        public const float LoadSeconds = 1f, VideoSeconds = 3f;
        /// <summary>For tests: every load fails, like a phone without internet.</summary>
        public static bool FailLoads;
        public static MockAdProvider Current { get; private set; }

        IAdEvents _events; readonly float[] _loading = { -1f, -1f, -1f, -1f }; readonly bool[] _ready = new bool[4];
        GameObject _root; readonly RectTransform[] _views = new RectTransform[2];
        GameObject _full; AdFormat _fullFormat; float _video; bool _paid; int _shownSeconds; TextMeshProUGUI _count;

        public bool IsTest => true;
        public bool FullOpen => _full != null;
        public bool VideoDone => _paid;
        public bool ViewVisible(AdFormat f) => _views[(int)f] != null && _views[(int)f].gameObject.activeSelf;

        public void Initialize(IAdEvents events) { _events = events; Current = this; events.Post(AdEvent.Initialized, AdFormat.Mrec); }
        public void Load(AdFormat f) => _loading[(int)f] = LoadSeconds;
        public bool IsReady(AdFormat f) => _ready[(int)f];

        static Canvas NewCanvas(string name, int order, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)); if (parent != null) go.transform.SetParent(parent, false);
            var c = go.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = order; return c;
        }

        Transform Root() { if (_root == null) { _root = new GameObject("TestAds"); if (Application.isPlaying) Object.DontDestroyOnLoad(_root); } return _root.transform; }

        public void ShowView(AdFormat f, Vector2 centre, Vector2 size)
        {
            int i = (int)f;
            if (_views[i] == null) { var c = NewCanvas("TestAd_" + f, 30000 + i, Root()); var place = UiFactory.CreateRect("Place", c.transform); TestAdArt.Build(place, f); _views[i] = (RectTransform)c.transform; }
            var r = (RectTransform)_views[i].GetChild(0); r.anchorMin = centre - size * 0.5f; r.anchorMax = centre + size * 0.5f; r.offsetMin = r.offsetMax = Vector2.zero;
            _views[i].gameObject.SetActive(true);
        }

        public void HideView(AdFormat f) { if (_views[(int)f] != null) _views[(int)f].gameObject.SetActive(false); }

        public bool Show(AdFormat f)
        {
            if (!_ready[(int)f] || _full != null) return false;
            _ready[(int)f] = false; _fullFormat = f; _paid = false; _video = VideoSeconds; _shownSeconds = -1;
            var c = NewCanvas("TestAd_" + f, 32000, Root()); _full = c.gameObject;
            var scaler = _full.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
            var art = TestAdArt.Build(c.transform, f); var safe = UiFactory.CreateRect("SafeArea", art); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            CloseButton(safe).gameObject.AddComponent<Button>().onClick.AddListener(PressClose);
            if (f == AdFormat.Rewarded) { _count = KitFactory.Text(UITheme.Load(), "Count", safe, "", 44, TextAlignmentOptions.Right, false, Color.white); UiFactory.Place(_count.rectTransform, Vector2.one, Vector2.one, new Vector2(-150f, -44f), new Vector2(700f, 60f)); }
            _events.Post(AdEvent.Displayed, f); return true;
        }

        /// <summary>The round dark X in the top right corner.</summary>
        public static Image CloseButton(Transform parent)
        {
            var x = UiFactory.CreateImage("Close", parent, new Color(0.05f, 0.07f, 0.12f, 0.9f)); x.sprite = TestAdArt.Circle; UiFactory.Place(x.rectTransform, Vector2.one, Vector2.one, new Vector2(-36f, -28f), new Vector2(90f, 90f));
            var label = KitFactory.Text(UITheme.Load(), "X", x.transform, "X", 48, TextAlignmentOptions.Center, false, Color.white); UiFactory.Stretch(label.rectTransform); label.raycastTarget = false; return x;
        }

        /// <summary>The X. On a video before its end: no reward.</summary>
        public void PressClose() { if (_full == null) return; if (Application.isPlaying) Object.Destroy(_full); else Object.DestroyImmediate(_full); _full = null; _count = null; _events.Post(AdEvent.Closed, _fullFormat); }

        public void Tick(float dt)
        {
            for (int i = 0; i < 4; i++)
            {
                if (_loading[i] < 0f || (_loading[i] -= dt) > 0f) continue;
                _loading[i] = -1f; if (FailLoads) _events.Post(AdEvent.LoadFailed, (AdFormat)i, "test: no ad"); else { _ready[i] = true; _events.Post(AdEvent.Loaded, (AdFormat)i); }
            }
            if (_full == null || _fullFormat != AdFormat.Rewarded || _paid) return;
            _video -= dt; int s = Mathf.Max(0, Mathf.CeilToInt(_video));
            if (_video <= 0f) { _paid = true; _count.text = "REWARD EARNED"; _events.Post(AdEvent.Rewarded, AdFormat.Rewarded); }
            else if (s != _shownSeconds) { _shownSeconds = s; _count.text = "REWARD IN " + s; }
        }

        public bool CanOpenTestSuite => false;
        public void OpenTestSuite() { }

        public void Dispose()
        {
            if (Current == this) Current = null;
            foreach (var go in new[] { _full, _root }) if (go != null) { if (Application.isPlaying) Object.Destroy(go); else Object.DestroyImmediate(go); }
        }
    }
}
#endif

#if !RD_RELEASE
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>PROMPT_44: a tiny frame-rate label (with the automatic traffic / crowd level, PROMPT_58) top-centre (inside the safe area) for the owner's phone test. Off by default; 5 quick taps on the version text in Settings switch it on and off. Not compiled into RD_RELEASE builds.</summary>
    public sealed class FpsCounter : MonoBehaviour
    {
        static FpsCounter _instance;
        public static bool Visible => _instance != null;

        TextMeshProUGUI _text;
        float _time;
        int _frames;

        public static void Toggle()
        {
            if (_instance != null) { if (Application.isPlaying) Destroy(_instance.gameObject); else DestroyImmediate(_instance.gameObject); _instance = null; return; }
            var go = new GameObject("FpsCounter", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            if (Application.isPlaying) DontDestroyOnLoad(go);
            var canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 200;
            var scaler = go.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
            _instance = go.AddComponent<FpsCounter>();
            var safe = new GameObject("SafeArea", typeof(RectTransform), typeof(SafeAreaFitter)); safe.transform.SetParent(go.transform, false);
            var label = new GameObject("Label", typeof(RectTransform)); label.transform.SetParent(safe.transform, false);
            var t = label.AddComponent<TextMeshProUGUI>(); t.alignment = TextAlignmentOptions.Top; t.fontSize = 24f; t.color = new Color(0.4f, 1f, 0.4f); t.raycastTarget = false; t.text = "FPS --";
            var rt = t.rectTransform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f); rt.anchoredPosition = new Vector2(0f, -4f); rt.sizeDelta = new Vector2(360f, 34f);
            _instance._text = t;
        }

        void Update()
        {
            _frames++; _time += Time.unscaledDeltaTime;
            if (_time < 0.5f) return;
            _text.SetText("FPS {0:0}   CITY {1:0}%", (float)Mathf.RoundToInt(_frames / _time), RealDrive.Core.CityLevel.Share * 100f);
            _frames = 0; _time = 0f;
        }
    }

    /// <summary>Counts quick taps, each within <see cref="Gap"/> seconds of the last: the fifth toggles the counter; three more (eight in all) put it back and open the Sound Test panel (PROMPT_52).</summary>
    public sealed class FpsTapTarget : MonoBehaviour, IPointerClickHandler
    {
        public const int Taps = 5, SoundTestTaps = 8;
        /// <summary>Set by the game (the panel needs the audio manager, which this assembly does not see).</summary>
        public static System.Action OpenSoundTest;
        public const float Gap = 0.6f;

        int _count;
        float _last = -10f;

        public void OnPointerClick(PointerEventData e) => Tap(Time.unscaledTime);

        /// <summary>True when this tap completed the run.</summary>
        public bool Tap(float now)
        {
            _count = now - _last <= Gap ? _count + 1 : 1;
            _last = now;
            if (_count == Taps) { FpsCounter.Toggle(); return true; }
            if (_count < SoundTestTaps) return false;
            _count = 0;
            FpsCounter.Toggle();   // the run was meant for the Sound Test: undo the fifth tap's toggle
            OpenSoundTest?.Invoke();
            return true;
        }
    }
}
#endif

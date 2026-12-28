using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// PLACEHOLDER taxi bar: title, trip counter, objective, timer, passenger mood (bar, face, percent, "-8%" popup), distance to the target in metres, a screen-edge arrow towards the target and the 3-2-1 countdown.
    /// Text is only rewritten when the displayed value changes (no per-frame allocations).
    /// </summary>
    public sealed class MissionHudView : MonoBehaviour, IMissionHud
    {
        Canvas _canvas;
        RectTransform _safe, _arrow;
        Text _title, _timer, _objective, _distance, _countdown;
        int _shownTimer = int.MinValue, _shownDist = int.MinValue, _shownCount = int.MinValue;
        Camera _cam;

        Image _moodFill, _moodBack;
        RectTransform _moodFillRt, _popup;
        Text _face, _moodPct, _trip, _popupText;
        int _shownMood = int.MinValue, _shownTrip = int.MinValue;
        float _flashUntil, _popupUntil;
        static readonly string[] Faces = { ":)", ":|", ">:(" };

        public void Initialize()
        {
            _canvas = UiFactory.CreateCanvas("MissionHud", 7, transform);
            _safe = UiFactory.CreateSafeArea(_canvas);
            var top = new Vector2(0.5f, 1f);
            var bar = UiFactory.CreateImage("Bar", _safe, UiTheme.Panel);
            UiFactory.Place(bar.rectTransform, top, top, new Vector2(0, -10), new Vector2(1100, 150));
            _title = Label(bar.transform, UiTheme.BodySize, TextAnchor.MiddleLeft, new Vector2(-540, 45), new Vector2(520, 50));
            _trip = Label(bar.transform, UiTheme.SmallSize, TextAnchor.MiddleLeft, new Vector2(-540, 5), new Vector2(300, 40));
            _trip.color = UiTheme.Gold;
            _objective = Label(bar.transform, UiTheme.SmallSize, TextAnchor.MiddleLeft, new Vector2(-540, -35), new Vector2(560, 40));
            _timer = Label(bar.transform, UiTheme.TitleSize, TextAnchor.MiddleCenter, new Vector2(110, 35), new Vector2(240, 80));
            // mood: face + bar + percent
            _face = Label(bar.transform, 56, TextAnchor.MiddleCenter, new Vector2(-20, -25), new Vector2(110, 70));
            _moodBack = UiFactory.CreateImage("MoodBack", bar.transform, new Color(0f, 0f, 0f, 0.6f));
            UiFactory.Place(_moodBack.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(60, -25), new Vector2(330, 30));
            var fill = UiFactory.CreateImage("MoodFill", _moodBack.transform, UiTheme.Good);
            _moodFill = fill; _moodFillRt = fill.rectTransform;
            _moodFillRt.anchorMin = Vector2.zero; _moodFillRt.anchorMax = Vector2.one; _moodFillRt.offsetMin = _moodFillRt.offsetMax = Vector2.zero;
            _moodPct = Label(bar.transform, UiTheme.SmallSize + 4, TextAnchor.MiddleLeft, new Vector2(410, -25), new Vector2(140, 50));
            _popupText = UiFactory.CreateText("MoodPopup", _safe, "", UiTheme.HudSize, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(220, 60));
            _popupText.color = UiTheme.Bad; _popupText.fontStyle = FontStyle.Bold;
            _popup = _popupText.rectTransform;
            UiFactory.Place(_popup, top, top, new Vector2(200, -170), new Vector2(220, 60));
            _distance = UiFactory.CreateText("Distance", _safe, "", UiTheme.HudSize, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(300, 60));
            UiFactory.Place(_distance.rectTransform, top, top, new Vector2(0, -170), new Vector2(300, 60));
            _countdown = UiFactory.CreateText("Countdown", _safe, "", 220, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(500, 300));
            _countdown.color = UiTheme.Gold;
            var arrow = UiFactory.CreateText("Arrow", _safe, ">", 110, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(120, 120));
            arrow.color = UiTheme.MarkerPickup; arrow.fontStyle = FontStyle.Bold;
            _arrow = arrow.rectTransform; _arrowText = arrow;
            Hide();
        }

        Text _arrowText;
        static Text Label(Transform parent, int size, TextAnchor anchor, Vector2 pos, Vector2 box) => UiFactory.CreateText("Label", parent, "", size, anchor, pos, box);

        public void Show(string title)
        {
            _canvas.enabled = true;
            _title.text = title;
            _shownTimer = _shownDist = _shownMood = _shownTrip = int.MinValue; _shownCount = int.MinValue;
            _countdown.text = ""; _popupText.text = ""; _arrow.gameObject.SetActive(false); _flashUntil = _popupUntil = 0f;
        }

        public void Hide() { if (_canvas != null) _canvas.enabled = false; }

        public void SetObjective(string text) { if (_objective.text != text) _objective.text = text; }

        public void SetTrip(int index, int count)
        {
            int key = index * 100 + count;
            if (key == _shownTrip) return;
            _shownTrip = key; _trip.text = "Trip " + (index + 1) + "/" + count;
        }

        /// <summary>Timer shows the seconds left in this trip.</summary>
        public void SetTimer(float secondsLeft)
        {
            int s = Mathf.CeilToInt(Mathf.Max(0f, secondsLeft));
            if (s == _shownTimer) return;
            _shownTimer = s;
            _timer.text = (s / 60) + ":" + (s % 60).ToString("00");
            _timer.color = s <= 10 ? UiTheme.Bad : UiTheme.Text;
        }

        /// <summary>Mood bar, face and percent; text/colour only change when the whole percent changes. active=false greys the bar (before boarding).</summary>
        public void SetMood(float mood, bool active)
        {
            int m = active ? Mathf.CeilToInt(mood) : -1;
            if (m != _shownMood)
            {
                _shownMood = m;
                float f = active ? Mathf.Clamp01(mood / 100f) : 1f;
                _moodFillRt.anchorMax = new Vector2(f, 1f);
                _moodPct.text = active ? m + "%" : "--";
                _face.text = Faces[active ? Levels.PassengerMood.Face(mood) : 0];
                _moodFill.color = !active ? new Color(0.5f, 0.5f, 0.55f) : mood >= 70f ? UiTheme.Good : mood >= 35f ? UiTheme.Gold : UiTheme.Bad;
            }
        }

        /// <summary>Brief red flash of the bar plus a floating "-8%" text.</summary>
        public void ShowDrop(float percent)
        {
            _flashUntil = Time.unscaledTime + 0.35f; _popupUntil = Time.unscaledTime + 1.1f;
            _popupText.text = "-" + Mathf.RoundToInt(percent) + "%";
            _moodBack.color = new Color(0.9f, 0.1f, 0.1f, 0.9f);
        }

        void Update()
        {
            if (_canvas == null || !_canvas.enabled) return;
            float now = Time.unscaledTime;
            if (_flashUntil > 0f && now > _flashUntil) { _flashUntil = 0f; _moodBack.color = new Color(0f, 0f, 0f, 0.6f); }
            if (_popupUntil > 0f)
            {
                if (now > _popupUntil) { _popupUntil = 0f; _popupText.text = ""; }
                else _popup.anchoredPosition = new Vector2(200f, -170f - (1.1f - (_popupUntil - now)) * 40f);
            }
        }

        public void SetCountdown(int n)
        {
            if (n == _shownCount) return;
            _shownCount = n;
            _countdown.text = n > 0 ? n.ToString() : (n == 0 ? "GO" : "");
        }

        /// <summary>Distance (feet or miles, <see cref="HudMath.DistanceText"/>) and the edge arrow towards the target; hasTarget false hides both.</summary>
        /// <summary>The old placeholder bar has no ring: its objective text already says what happens.</summary>
        public void SetZone(bool show, float progress, bool pickup, bool paused) { }

        public void SetTarget(bool hasTarget, Vector3 worldTarget, float metres, bool pickup, Vector3 guide) => SetTarget(hasTarget, worldTarget, metres, pickup);

        public void SetTarget(bool hasTarget, Vector3 worldTarget, float metres, bool pickup = true)
        {
            if (_arrowText != null) _arrowText.color = pickup ? UiTheme.MarkerPickup : UiTheme.MarkerDrop;
            if (!hasTarget) { _distance.text = ""; _shownDist = int.MinValue; _arrow.gameObject.SetActive(false); return; }
            int d = HudMath.DistanceKey(metres);
            if (d != _shownDist) { _shownDist = d; _distance.text = HudMath.DistanceText(metres); }
            if (_cam == null) _cam = Camera.main;
            if (_cam == null) { _arrow.gameObject.SetActive(false); return; }
            Vector3 sp = _cam.WorldToScreenPoint(worldTarget + Vector3.up * 1.5f);
            float w = Screen.width, h = Screen.height;
            bool behind = sp.z < 0f;
            bool onScreen = !behind && sp.x > 0.1f * w && sp.x < 0.9f * w && sp.y > 0.12f * h && sp.y < 0.88f * h;
            if (onScreen) { _arrow.gameObject.SetActive(false); return; }
            Vector2 c = new Vector2(w * 0.5f, h * 0.5f);
            Vector2 dir = new Vector2(sp.x, sp.y) - c;
            if (behind) dir = -dir;
            if (dir.sqrMagnitude < 1f) dir = Vector2.up;
            dir.Normalize();
            // place on an ellipse near the screen edge, converted to canvas units
            float k = 1f / Mathf.Max(0.01f, _canvas.scaleFactor);
            _arrow.gameObject.SetActive(true);
            _arrow.anchoredPosition = new Vector2(dir.x * w * 0.4f * k, dir.y * h * 0.36f * k);
            _arrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
        }
    }
}

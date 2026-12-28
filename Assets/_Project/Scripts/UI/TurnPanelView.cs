using RealDrive.Navigation;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>PLACEHOLDER GPS turn panel under the minimap: a big arrow, "Turn left in 250 FT", then the next instruction in small text. The arrow pulses within 30 m. Text is rewritten only when the shown value changes.</summary>
    public sealed class TurnPanelView : MonoBehaviour
    {
        Canvas _canvas;
        Image _arrow;
        Text _main, _next;
        RectTransform _arrowRt;
        int _shownKey = int.MinValue, _shownNextKey = int.MinValue;
        float _pulseDistance = 999f;

        public void Initialize()
        {
            _canvas = UiFactory.CreateCanvas("TurnPanel", 6, transform);
            var safe = UiFactory.CreateSafeArea(_canvas);
            var panel = UiFactory.CreateImage("Panel", safe, UiTheme.Panel);
            UiFactory.Place(panel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20, -232), new Vector2(380, 130));
            _arrow = UiFactory.CreateImage("Arrow", panel.transform, Color.white);
            _arrow.sprite = UiSprites.Arrow; _arrow.raycastTarget = false;
            _arrowRt = _arrow.rectTransform; _arrowRt.anchorMin = _arrowRt.anchorMax = new Vector2(0f, 0.5f); _arrowRt.pivot = new Vector2(0.5f, 0.5f);
            _arrowRt.anchoredPosition = new Vector2(62, 0); _arrowRt.sizeDelta = new Vector2(96, 96);
            _main = UiFactory.CreateText("Main", panel.transform, "", UiTheme.SmallSize + 2, TextAnchor.MiddleLeft, Vector2.zero, Vector2.zero);
            UiFactory.Place(_main.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(125, 18), new Vector2(250, 60));
            _next = UiFactory.CreateText("Next", panel.transform, "", 22, TextAnchor.MiddleLeft, Vector2.zero, Vector2.zero);
            _next.color = new Color(0.8f, 0.8f, 0.85f);
            UiFactory.Place(_next.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(125, -32), new Vector2(250, 40));
            Hide();
        }

        public void Show() { if (_canvas != null) _canvas.enabled = true; _shownKey = _shownNextKey = int.MinValue; }
        public void Hide() { if (_canvas != null) _canvas.enabled = false; }

        static string Name(TurnType t)
        {
            switch (t)
            {
                case TurnType.Left: return "left"; case TurnType.Right: return "right";
                case TurnType.SlightLeft: return "slight left"; case TurnType.SlightRight: return "slight right";
                case TurnType.UTurn: return "U-turn"; case TurnType.RoundaboutExit: return "roundabout exit"; default: return "straight";
            }
        }

        /// <summary>Arrow rotation (degrees, CCW from up) for a turn.</summary>
        public static float ArrowAngle(TurnType t)
        {
            switch (t)
            {
                case TurnType.Left: return 90f; case TurnType.Right: return -90f;
                case TurnType.SlightLeft: return 45f; case TurnType.SlightRight: return -45f;
                case TurnType.UTurn: return 180f; default: return 0f;
            }
        }

        /// <param name="hasTurn">A turn is coming on the route.</param>
        /// <param name="distance">Metres to that turn; distance to the target is used when there is no turn.</param>
        public void SetState(bool hasTurn, TurnType type, float turnDistance, bool hasNext, TurnType nextType, float nextDistance, float targetDistance)
        {
            bool destination = !hasTurn || targetDistance < NavigationService.DestinationAhead && targetDistance < turnDistance;
            float metres = destination ? targetDistance : turnDistance; int d = HudMath.DistanceKey(metres); bool now = !destination && metres < 15f;
            int key = destination ? 90000000 + (metres <= NavigationService.DestinationAhead ? 999999 : d) : (int)type * 1000000 + (now ? 999999 : d);
            _pulseDistance = destination ? 999f : turnDistance;
            if (key != _shownKey)
            {
                _shownKey = key;
                _arrowRt.localRotation = Quaternion.Euler(0f, 0f, destination ? 0f : ArrowAngle(type));
                _main.text = destination ? (targetDistance <= NavigationService.DestinationAhead ? "Destination ahead" : "Straight on " + HudMath.DistanceText(metres))
                                         : (now ? "Turn " + Name(type) + " now" : "Turn " + Name(type) + " in " + HudMath.DistanceText(metres));
            }
            int nk = hasNext && !destination ? (int)nextType * 1000000 + HudMath.DistanceKey(nextDistance) : -1;
            if (nk != _shownNextKey)
            {
                _shownNextKey = nk;
                _next.text = nk < 0 ? "" : "then " + Name(nextType) + " in " + HudMath.DistanceText(nextDistance);
            }
        }

        void Update()
        {
            if (_canvas == null || !_canvas.enabled) return;
            float s = _pulseDistance < 30f ? 1f + 0.18f * Mathf.Sin(Time.unscaledTime * 12f) : 1f;
            _arrowRt.localScale = new Vector3(s, s, 1f);
        }
    }
}

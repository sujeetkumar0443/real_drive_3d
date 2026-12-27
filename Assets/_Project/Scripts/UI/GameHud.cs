using RealDrive.Core;
using RealDrive.Vehicles;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// In-game HUD: digital speed (mph), gear + drive/reverse tag, RPM bar with redline, and indicator/light/
    /// handbrake/transmission icons. Text only changes (and rebuilds) when the displayed value changes.
    /// </summary>
    public sealed class GameHud : MonoBehaviour
    {
        IGameSettings _settings;
        VehicleController _car;
        Canvas _canvas;
        Text _speed, _gear, _gearTag, _mode;
        Image _rpmFill;
        RectTransform _rpmFillRt;
        Image _left, _right, _lights, _hand;
        int _lastSpeed = -1, _lastGear = int.MinValue;
        bool _lastShift;
        TransmissionMode _lastMode = (TransmissionMode)(-1);

        static readonly Color Off = new Color(0f, 0f, 0f, 0.35f);

        public void Initialize(IGameSettings settings) { _settings = settings; Build(); }
        public void SetCar(VehicleController car) { _car = car; }
        /// <summary>The old developer HUD (RPM bar, gear, lights): hidden while the gameplay HUD is in the scene and shown again with F11 (developer menu).</summary>
        public bool DevVisible = true;

        void Build()
        {
            _canvas = UiFactory.CreateCanvas("Hud", 5, transform);
            var safe = UiFactory.CreateSafeArea(_canvas);
            var bottom = new Vector2(0.5f, 0f);

            // RPM bar
            var track = UiFactory.CreateImage("RpmTrack", safe, new Color(0f, 0f, 0f, 0.5f));
            UiFactory.Place(track.rectTransform, bottom, bottom, new Vector2(0, 190), new Vector2(620, 24));
            _rpmFill = UiFactory.CreateImage("RpmFill", track.transform, Color.white);
            _rpmFillRt = _rpmFill.rectTransform;
            _rpmFillRt.anchorMin = Vector2.zero; _rpmFillRt.anchorMax = new Vector2(0, 1);
            _rpmFillRt.offsetMin = Vector2.zero; _rpmFillRt.offsetMax = Vector2.zero;

            // Speed
            _speed = UiFactory.CreateText("Speed", safe, "0", 120, TextAnchor.LowerRight, Vector2.zero, Vector2.zero);
            UiFactory.Place(_speed.rectTransform, bottom, bottom, new Vector2(60, 40), new Vector2(300, 140));
            var unit = UiFactory.CreateText("Unit", safe, "mph", 36, TextAnchor.LowerLeft, Vector2.zero, Vector2.zero);
            UiFactory.Place(unit.rectTransform, bottom, bottom, new Vector2(275, 48), new Vector2(120, 50));

            // Gear box
            _gear = UiFactory.CreateText("Gear", safe, "1", 120, TextAnchor.LowerCenter, Vector2.zero, Vector2.zero);
            UiFactory.Place(_gear.rectTransform, bottom, bottom, new Vector2(-170, 56), new Vector2(120, 140));
            _gearTag = UiFactory.CreateText("GearTag", safe, "DRIVE", 28, TextAnchor.LowerCenter, Vector2.zero, Vector2.zero);
            UiFactory.Place(_gearTag.rectTransform, bottom, bottom, new Vector2(-170, 20), new Vector2(160, 40));
            _mode = UiFactory.CreateText("Mode", safe, "AUTO", 28, TextAnchor.LowerCenter, Vector2.zero, Vector2.zero);
            UiFactory.Place(_mode.rectTransform, bottom, bottom, new Vector2(-290, 20), new Vector2(120, 40));

            // Indicator row above the RPM bar
            _left = Icon(safe, "<", -150f);
            _lights = Icon(safe, "LIGHT", -50f);
            _hand = Icon(safe, "HB", 50f);
            _right = Icon(safe, ">", 150f);
        }

        Image Icon(Transform parent, string label, float x)
        {
            var img = UiFactory.CreateImage("Icon_" + label, parent, Off);
            UiFactory.Place(img.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(x, 225), new Vector2(90, 46));
            var t = UiFactory.CreateText("Label", img.transform, label, 26, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
            UiFactory.Stretch(t.rectTransform);
            return img;
        }

        void Update()
        {
            if (_canvas == null) return;
            bool show = DevVisible && _settings.HudEnabled && _car != null;
            _canvas.enabled = show;
            if (!show) return;

            var t = _car.Telemetry;

            int speed = Mathf.RoundToInt(HudMath.SpeedMph(t.SpeedKmh / 3.6f));
            if (speed != _lastSpeed) { _lastSpeed = speed; _speed.text = speed.ToString(); }

            if (t.Gear != _lastGear || t.IsShifting != _lastShift)
            {
                _lastGear = t.Gear; _lastShift = t.IsShifting;
                _gear.text = t.Gear == -1 ? "R" : t.Gear.ToString();
                _gearTag.text = t.Gear == -1 ? "REVERSE" : "DRIVE";
            }
            if (t.Mode != _lastMode) { _lastMode = t.Mode; _mode.text = t.Mode == TransmissionMode.Automatic ? "AUTO" : "MANUAL"; }

            float rpm01 = Mathf.Clamp01(t.Rpm01);
            _rpmFillRt.anchorMax = new Vector2(rpm01, 1f);
            _rpmFill.color = rpm01 < 0.8f ? Color.white : Color.Lerp(new Color(1f, 0.7f, 0.1f), Color.red, (rpm01 - 0.8f) / 0.2f);

            bool blink = Mathf.FloorToInt(Time.unscaledTime * 3f) % 2 == 0;
            Set(_left, (_car.LeftIndicator || _car.Hazards) && blink, new Color(0.2f, 0.8f, 0.2f, 0.9f));
            Set(_right, (_car.RightIndicator || _car.Hazards) && blink, new Color(0.2f, 0.8f, 0.2f, 0.9f));
            Set(_lights, _car.HeadlightsOn, new Color(0.2f, 0.5f, 0.95f, 0.9f));
            Set(_hand, t.Handbrake > 0.1f, new Color(0.85f, 0.15f, 0.15f, 0.9f));
        }

        static void Set(Image img, bool on, Color onColor)
        {
            Color c = on ? onColor : Off;
            if (img.color != c) img.color = c;
        }
    }
}

using System;
using RealDrive.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Pause menu: resume, restart, quality, controls, steering sensitivity, camera, HUD, debug toggles, main menu.
    /// Pure view + settings calls; pausing time and scene changes are done by the owner through callbacks.
    /// </summary>
    public sealed class PauseMenu : MonoBehaviour
    {
        IGameSettings _settings;
        Canvas _canvas;
        Text _quality, _controls, _camera, _hud, _touchDebug, _readoutDebug, _navMap, _navRibbon, _navArrows, _navBeeps;
        Slider _sensitivity;
        ITimeOfDay _time;
        GameObject _timeRow;
        Text _timePause, _timeSpeed;
        int _shownMinute = -1;
        float _shownSpeed = -1f;
        bool _shownPaused;

        public bool IsOpen => _canvas != null && _canvas.enabled;

        public void Initialize(IGameSettings settings, Action onResume, Action onRestart, Action onMainMenu)
        {
            _settings = settings;
            _canvas = UiFactory.CreateCanvas("PauseMenu", 50, transform);
            var safe = UiFactory.CreateSafeArea(_canvas);

            var dim = UiFactory.CreateImage("Dim", safe, new Color(0f, 0f, 0f, 0.7f));
            UiFactory.Stretch(dim.rectTransform);
            var title = UiFactory.CreateText("Title", safe, "PAUSED", 80, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
            UiFactory.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -40), new Vector2(800, 110));

            // Left column
            Button(safe, "Resume", -280, 130, "RESUME", () => onResume());
            Button(safe, "Restart", -280, 20, "RESTART", () => onRestart());
            _quality = Label(Button(safe, "Quality", -280, -90, "", CycleQuality));
            Button(safe, "MainMenu", -280, -200, "MAIN MENU", () => onMainMenu());

            // Right column
            _controls = Label(Button(safe, "Controls", 280, 130, "", () =>
                _settings.SetControlScheme(_settings.ControlScheme == ControlScheme.Tilt ? ControlScheme.Buttons : ControlScheme.Tilt)));
            var sl = UiFactory.CreateText("SensLabel", safe, "Steering sensitivity", 28, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
            UiFactory.Place(sl.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(280, 65), new Vector2(480, 40));
            _sensitivity = UiFactory.CreateSlider("Sensitivity", safe, Vector2.zero, Vector2.zero, 0.5f, v => _settings.SetSteeringSensitivity01(v));   // same map as the Settings screen
            UiFactory.Place(_sensitivity.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(280, 20), new Vector2(480, 50));
            _camera = Label(Button(safe, "Camera", 280, -50, "", () => _settings.SetCameraMode(_settings.CameraMode.Next())));
            _hud = Label(Button(safe, "Hud", 280, -150, "", () => _settings.SetHudEnabled(!_settings.HudEnabled)));
            _touchDebug = Label(Button(safe, "TouchDebug", 280, -250, "", () => _settings.SetDebugTouchUi(!_settings.DebugTouchUi)));
            _readoutDebug = Label(Button(safe, "ReadoutDebug", 280, -350, "", () => _settings.SetDebugReadout(!_settings.DebugReadout)));

            // Navigation toggles (taxi levels)
            _navMap = NavToggle(safe, "NavMap", -375, () => _settings.SetMinimapEnabled(!_settings.MinimapEnabled));
            _navRibbon = NavToggle(safe, "NavRibbon", -125, () => _settings.SetRouteRibbonEnabled(!_settings.RouteRibbonEnabled));
            _navArrows = NavToggle(safe, "NavArrows", 125, () => _settings.SetTurnArrowsEnabled(!_settings.TurnArrowsEnabled));
            _navBeeps = NavToggle(safe, "NavBeeps", 375, () => _settings.SetNavBeepsEnabled(!_settings.NavBeepsEnabled));

            // Debug time-of-day row (hidden when the scene has no time system)
            _timeRow = new GameObject("TimeRow", typeof(RectTransform));
            _timeRow.transform.SetParent(safe, false);
            _timePause = TimeButton("TimePause", -375, "", () => { if (_time != null) _time.SetPaused(!_time.Paused); });
            _timeSpeed = TimeButton("TimeSpeed", -225, "", () => _time?.CycleSpeed());
            TimeButton("Dawn", -75, "Dawn", () => _time?.Jump(TimeOfDayPreset.Dawn));
            TimeButton("Noon", 75, "Noon", () => _time?.Jump(TimeOfDayPreset.Noon));
            TimeButton("Sunset", 225, "Sunset", () => _time?.Jump(TimeOfDayPreset.Sunset));
            TimeButton("Night", 375, "Night", () => _time?.Jump(TimeOfDayPreset.Night));

            _settings.Changed += Refresh;
            Refresh();
            _canvas.enabled = false;
        }

        void OnDestroy()
        {
            if (_settings != null) _settings.Changed -= Refresh;
        }

        UnityEngine.UI.Button Button(Transform parent, string name, float x, float y, string label, UnityEngine.Events.UnityAction onClick)
        {
            var b = UiFactory.CreateButton(name, parent, label, Vector2.zero, new Vector2(480, 90), onClick);
            UiFactory.Place(b.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(480, 80));
            b.GetComponentInChildren<Text>().fontSize = 32;
            return b;
        }

        Text NavToggle(Transform parent, string name, float x, UnityEngine.Events.UnityAction onClick)
        {
            var b = UiFactory.CreateButton(name, parent, "", Vector2.zero, new Vector2(240, 70), onClick);
            UiFactory.Place(b.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, 290), new Vector2(240, 70));
            var t = b.GetComponentInChildren<Text>(); t.fontSize = 24;
            return t;
        }

        Text TimeButton(string name, float x, string label, UnityEngine.Events.UnityAction onClick)
        {
            var b = UiFactory.CreateButton(name, _timeRow.transform, label, Vector2.zero, new Vector2(140, 70), onClick);
            UiFactory.Place(b.GetComponent<RectTransform>(), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, -450), new Vector2(140, 70));
            var t = b.GetComponentInChildren<Text>();
            t.fontSize = 24;
            return t;
        }

        static Text Label(UnityEngine.UI.Button b) => b.GetComponentInChildren<Text>();

        void CycleQuality() => _settings.SetQuality((QualityPreset)(((int)_settings.Quality + 1) % 3));

        public void Open()
        {
            if (_time == null && GameServices.Instance != null) GameServices.Instance.TryGet(out _time);
            _timeRow.SetActive(_time != null);
            _shownMinute = -1; _shownSpeed = -1f;
            Refresh(); _canvas.enabled = true;
        }

        void Update()
        {
            if (_canvas == null || !_canvas.enabled || _time == null) return;
            RefreshTime();
        }

        void RefreshTime()
        {
            int minute = (int)(_time.Hours * 60f);
            if (minute != _shownMinute || _time.Paused != _shownPaused || !Mathf.Approximately(_time.SpeedMultiplier, _shownSpeed))
            {
                _shownMinute = minute; _shownPaused = _time.Paused; _shownSpeed = _time.SpeedMultiplier;
                _timePause.text = TimeOfDayFormat.Clock(_time.Hours) + (_time.Paused ? "\nPaused" : "\nRunning");
                _timeSpeed.text = "Speed\nx" + _time.SpeedMultiplier.ToString("0");
            }
        }

        public void Close() { _canvas.enabled = false; }

        void Refresh()
        {
            if (_canvas == null) return;
            _quality.text = "Quality: " + _settings.Quality;
            _controls.text = "Controls: " + _settings.ControlScheme;
            _camera.text = "Camera: " + _settings.CameraMode;
            _hud.text = "HUD: " + (_settings.HudEnabled ? "On" : "Off");
            _touchDebug.text = "Touch UI (debug): " + (_settings.DebugTouchUi ? "On" : "Off");
            _navMap.text = "Minimap: " + (_settings.MinimapEnabled ? "On" : "Off");
            _navRibbon.text = "Route line: " + (_settings.RouteRibbonEnabled ? "On" : "Off");
            _navArrows.text = "3D arrows: " + (_settings.TurnArrowsEnabled ? "On" : "Off");
            _navBeeps.text = "Beeps: " + (_settings.NavBeepsEnabled ? "On" : "Off");
            _readoutDebug.text = "Dev readout: " + (_settings.DebugReadout ? "On" : "Off");
            float norm = _settings.SteeringSensitivity01;
            if (!Mathf.Approximately(_sensitivity.value, norm)) _sensitivity.SetValueWithoutNotify(norm);
        }
    }
}

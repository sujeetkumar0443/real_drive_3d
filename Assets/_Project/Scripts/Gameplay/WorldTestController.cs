using RealDrive.Core;
using RealDrive.Vehicles;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RealDrive.Gameplay
{
    /// <summary>World_Test driver: sends the player through Bootstrap when the scene is opened directly, and draws the
    /// developer text readout when enabled (F2 or pause menu).</summary>
    public sealed class WorldTestController : MonoBehaviour
    {
        [SerializeField] PlayerCarSpawner spawner;
        IGameSettings _settings;
        IInputService _input;
        ITimeOfDay _time;
        GUIStyle _style;

        void Awake()
        {
            if (GameServices.Instance == null)
            {
                SceneManager.LoadScene(SceneNames.Bootstrap); // opened directly: bootstrap first
                enabled = false;
                return;
            }
            if (GetComponent<PerformanceOverlay>() == null) gameObject.AddComponent<PerformanceOverlay>();
            _settings = GameServices.Instance.Get<IGameSettings>();
            _input = GameServices.Instance.Get<IInputService>();
            if (spawner == null) spawner = FindAnyObjectByType<PlayerCarSpawner>();
        }

        void OnGUI()
        {
            if (_settings == null || !_settings.DebugReadout) return;
            if (_style == null) _style = new GUIStyle(GUI.skin.label);
            _style.fontSize = Mathf.Max(14, Screen.height / 45);
            _style.normal.textColor = Color.yellow;

            string text;
            var car = spawner != null ? spawner.Car : null;
            if (car != null)
            {
                var t = car.Telemetry;
                string gear = t.Gear == -1 ? "R" : t.Gear.ToString();
                text = $"[DEV] {t.SpeedKmh * 0.621371f,5:0} mph  {t.Rpm,5:0} rpm  gear {gear}{(t.IsShifting ? " (shifting)" : "")}  {t.Mode}\n" +
                       $"throttle {t.Throttle:0.00} brake {t.Brake:0.00} handbrake {t.Handbrake:0.00} steer {t.SteerAngle:0.0}  slip F {t.MaxForwardSlip:0.00} S {t.MaxSidewaysSlip:0.00}  grounded {t.GroundedWheels}/4\n" +
                       "Keys: W/S gas+brake/reverse  A/D steer  Space handbrake  E/Q shift  T auto/manual  L lights  Z/X/C indicators  V camera  R reset  Esc pause  F1 touch UI  F2 this";
            }
            else
            {
                var d = _input.Drive;
                text = $"[DEV] no car  steer {d.Steering:0.00} throttle {d.Throttle:0.00} brake {d.Brake:0.00}";
            }
            if (_time == null) GameServices.Instance.TryGet(out _time);
            if (_time != null)
                text += $"\nTime {TimeOfDayFormat.Clock(_time.Hours)}  x{_time.SpeedMultiplier:0}{(_time.Paused ? " (time paused)" : "")}  sun {_time.SunElevationDeg:0}°   Time keys: [ ] speed  \\ pause  1 dawn 2 noon 3 sunset 4 night";
            GUI.Label(new Rect(20, 20, Screen.width - 40, Screen.height / 3f), text, _style);
        }
    }
}

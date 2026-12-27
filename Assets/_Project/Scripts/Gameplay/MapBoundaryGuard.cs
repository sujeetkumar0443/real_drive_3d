using RealDrive.Core;
using RealDrive.Vehicles;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>
    /// Keeps the player inside the map. Beyond the soft limit a warning with a countdown is shown; when it runs out (or the car gets
    /// past the hard limit, falls through the world, or sinks into deep water: the river, the lake or the sea) the car is returned to the last safe road position. Invisible walls and the
    /// hill ring around the map are the physical backstop.
    /// </summary>
    public sealed class MapBoundaryGuard : MonoBehaviour
    {
        [SerializeField] PlayerCarSpawner spawner;
        [SerializeField] MapRoot map;
        [SerializeField, Min(1f)] float returnAfterSeconds = 6f;
        [SerializeField] float fallY = -15f;

        Vector3 _safePos; Quaternion _safeRot = Quaternion.identity; bool _haveSafe;
        float _outsideTime, _nextSafeSample, _toastUntil;
        string _toast = "";
        GUIStyle _style;

        public bool IsOutside { get; private set; }
        public float SecondsUntilReturn => IsOutside ? Mathf.Max(0f, returnAfterSeconds - _outsideTime) : returnAfterSeconds;
        public int ReturnCount { get; private set; }

        void Awake()
        {
            if (spawner == null) spawner = FindAnyObjectByType<PlayerCarSpawner>();
            if (map == null) map = FindAnyObjectByType<MapRoot>();
        }

        void Update()
        {
            if (spawner == null || map == null || spawner.Car == null) return;
            var car = spawner.Car;
            Vector3 p = car.transform.position;
            float excess = map.WarnExcess(p);

            bool outside = excess > 0f;
            if (outside != IsOutside) { IsOutside = outside; if (!outside) _outsideTime = 0f; }
            if (IsOutside) _outsideTime += Time.deltaTime;

            if (!IsOutside && Time.time >= _nextSafeSample)
            {
                _nextSafeSample = Time.time + 0.5f;
                if (car.Telemetry.GroundedWheels >= 3 && car.CurrentSurface == SurfaceType.Asphalt && car.transform.up.y > 0.8f && excess < -20f)
                {
                    _safePos = p; _safeRot = car.transform.rotation; _haveSafe = true;
                }
            }

            if (IsOutside && (_outsideTime >= returnAfterSeconds || map.PastHardLimit(p))) ReturnToSafe("You left the map - returned to the road");
            else if (MapTerrain.IsDeepWater(p, map.Seed)) ReturnToSafe("You drove into the water - returned to the road");
            else if (p.y < fallY) ReturnToSafe("Fell out of the world - returned to the road");
        }

        public void NotifyTeleported(Vector3 pos, Quaternion rot)
        {
            _safePos = pos; _safeRot = rot; _haveSafe = true; _outsideTime = 0f; IsOutside = false;
        }

        void ReturnToSafe(string message)
        {
            var car = spawner.Car;
            if (!_haveSafe)
            {
                if (map.Spawns.Count == 0) return;
                var s = map.Spawns[0];
                _safePos = s.transform.position + Vector3.up * 0.6f; _safeRot = s.transform.rotation; _haveSafe = true;
            }
            car.TeleportTo(_safePos + Vector3.up * 0.5f, _safeRot);
            _outsideTime = 0f; IsOutside = false; ReturnCount++;
            _toast = message; _toastUntil = Time.time + 3f;
        }

        void OnGUI()
        {
            bool showWarning = IsOutside;
            bool showToast = Time.time < _toastUntil;
            if (!showWarning && !showToast) return;
            if (_style == null) _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            _style.fontSize = Mathf.Max(18, Screen.height / 24);
            var rect = new Rect(0, Screen.height * 0.18f, Screen.width, Screen.height * 0.12f);
            string text = showWarning ? $"Leaving the map - turn back!  Returning in {SecondsUntilReturn:0}s" : _toast;
            _style.normal.textColor = Color.black;
            GUI.Label(new Rect(rect.x + 2, rect.y + 2, rect.width, rect.height), text, _style);
            _style.normal.textColor = showWarning ? new Color(1f, 0.55f, 0.15f) : Color.white;
            GUI.Label(rect, text, _style);
        }
    }
}

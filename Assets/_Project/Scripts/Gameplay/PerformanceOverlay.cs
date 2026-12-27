using Unity.Profiling;
using UnityEngine;
using RealDrive.Core;
using RealDrive.Traffic;

namespace RealDrive.Gameplay
{
    /// <summary>
    /// Debug performance readout, toggled with F3 (DriveCommands.ToggleProfiler): FPS, frame ms, batches, draw calls, SetPass calls,
    /// triangles, shadow casters, active lights. Uses ProfilerRecorder (no per-frame allocations; the light count is refreshed once a second).
    /// Render counters are only filled in the Editor and development builds.
    /// </summary>
    public sealed class PerformanceOverlay : MonoBehaviour
    {
        bool _visible;
        ProfilerRecorder _batches, _draws, _setPass, _tris, _casters;
        float _smoothDt = 1f / 60f, _nextLights;
        int _lights;
        float _worstMs;
        IInputService _input;
        GUIStyle _style;
        string _text = "";
        float _nextText;
        readonly System.Text.StringBuilder _sb = new System.Text.StringBuilder(256);

        void OnEnable()
        {
            _batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            _draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            _tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            _casters = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
        }

        void OnDisable() { _batches.Dispose(); _draws.Dispose(); _setPass.Dispose(); _tris.Dispose(); _casters.Dispose(); }

        void Update()
        {
            if (_input == null && !(GameServices.Instance != null && GameServices.Instance.TryGet(out _input))) { }
            if (_input != null && (_input.Commands & DriveCommands.ToggleProfiler) != 0) _visible = !_visible;
            float dt = Time.unscaledDeltaTime;
            _smoothDt = Mathf.Lerp(_smoothDt, dt, 0.05f);
            _worstMs = Mathf.Max(_worstMs * 0.98f, dt * 1000f);
            if (!_visible) return;
            if (Time.unscaledTime >= _nextLights)
            {
                _nextLights = Time.unscaledTime + 1f;
                int n = 0;
                foreach (var l in FindObjectsByType<Light>()) if (l.isActiveAndEnabled) n++;
                _lights = n;
            }
            if (Time.unscaledTime >= _nextText)
            {
                _nextText = Time.unscaledTime + 0.25f;
                _sb.Clear();
                _sb.Append("FPS ").Append((1f / _smoothDt).ToString("0")).Append("  frame ").Append((_smoothDt * 1000f).ToString("0.0")).Append(" ms (worst ").Append(_worstMs.ToString("0.0")).Append(")\n");
                _sb.Append("batches ").Append(_batches.Valid ? _batches.LastValue : -1).Append("  draw calls ").Append(_draws.Valid ? _draws.LastValue : -1)
                   .Append("  SetPass ").Append(_setPass.Valid ? _setPass.LastValue : -1).Append('\n');
                _sb.Append("triangles ").Append(_tris.Valid ? _tris.LastValue : -1).Append("  shadow casters ").Append(_casters.Valid ? _casters.LastValue : -1)
                   .Append("  active lights ").Append(_lights);
                var tm = TrafficManager.Instance;
                if (tm != null) _sb.Append("\ntraffic ").Append(tm.ActiveCount).Append(" / ").Append(tm.MaxCars);
                _text = _sb.ToString();
            }
        }

        void OnGUI()
        {
            if (!_visible) return;
            if (_style == null) _style = new GUIStyle(GUI.skin.label);
            _style.fontSize = Mathf.Max(14, Screen.height / 50);
            _style.normal.textColor = Color.black;
            GUI.Label(new Rect(22, Screen.height * 0.5f + 2, Screen.width * 0.6f, 120), _text, _style);
            _style.normal.textColor = Color.green;
            GUI.Label(new Rect(20, Screen.height * 0.5f, Screen.width * 0.6f, 120), _text, _style);
        }
    }
}

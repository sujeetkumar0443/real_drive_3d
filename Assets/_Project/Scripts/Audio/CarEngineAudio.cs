using RealDrive.Core;
using RealDrive.Vehicles;
using UnityEngine;

namespace RealDrive.Audio
{
    /// <summary>The player car's engine: four rev loops playing together, crossfaded and pitched by a smoothed rpm. Added by the car spawner.</summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class CarEngineAudio : MonoBehaviour
    {
        const float Volume = 0.6f, FadeInAfter = 1.2f, FadeInSeconds = 0.8f;
        static readonly SfxId[] Ids = { SfxId.EngineIdle, SfxId.EngineLow, SfxId.EngineMid, SfxId.EngineHigh };

        readonly int[] _loops = new int[EngineRevMap.Layers];
        VehicleController _car;
        IAudioService _audio;
        float _rpm = EngineRevMap.IdleRpm, _load, _age;
        bool _running = true;

        public float Rpm => _rpm;

        void Start()
        {
            _car = GetComponent<VehicleController>();
            _audio = Sfx.Service;
            if (_audio == null) { enabled = false; return; }
            // a car swapped in during a drive does not restart the engine
            _age = _audio.DriveActive ? FadeInAfter : 0f;
            _audio.BeginDrive();
        }

        void Update()
        {
            if (GamePauseState.Paused || !_audio.DriveActive) return;
            long t0 = AudioCpu.Begin();
            float dt = Time.deltaTime;
            var t = _car.Telemetry;
            if (t.EngineRunning != _running)
            {
                _running = t.EngineRunning;
                _audio.PlaySfx(_running ? SfxId.EngineStart : SfxId.EngineStop, 0.8f);
                if (_running) _age = 0f;
            }
            _age += dt;
            float target = _running ? EngineRevMap.TargetRpm(t.Rpm01) : EngineRevMap.IdleRpm;
            float rate = target > _rpm ? 10f : (t.Throttle > 0.1f ? 8f : 3f);   // off throttle the revs fall slowly
            _rpm = Mathf.Lerp(_rpm, target, 1f - Mathf.Exp(-rate * dt));
            _load = Mathf.MoveTowards(_load, t.Throttle, 4f * dt);
            float fade = _running ? Mathf.Clamp01((_age - FadeInAfter) / FadeInSeconds) : 0f;

            for (int i = 0; i < _loops.Length; i++)
            {
                float v = EngineRevMap.Gain(i, _rpm) * EngineRevMap.Load(i, _load) * Volume * fade;
                float p = EngineRevMap.Pitch(i, _rpm);
                if (!_audio.SetLoop(_loops[i], v, p)) _loops[i] = _audio.PlayLoop(Ids[i], v, p);
            }
            AudioCpu.End(t0);
        }

        void OnDisable()
        {
            if (_audio == null) return;
            for (int i = 0; i < _loops.Length; i++) { _audio.StopLoop(_loops[i], 0.1f); _loops[i] = 0; }
        }
    }
}

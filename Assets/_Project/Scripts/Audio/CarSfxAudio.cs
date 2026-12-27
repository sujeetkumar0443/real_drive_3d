using RealDrive.Core;
using RealDrive.Vehicles;
using UnityEngine;

namespace RealDrive.Audio
{
    /// <summary>The player car's other sounds: skid, impacts, indicator tick-tock, and the wind, gear shift and handbrake placeholders. Added by the car spawner.</summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class CarSfxAudio : MonoBehaviour
    {
        const float SkidVolume = 0.7f, SkidFadeOut = 0.2f;

        VehicleController _car;
        VehicleImpactSensor _sensor;
        Rigidbody _body;
        IAudioService _audio;
        int _skid, _wind, _gear = 1;
        bool _lamp, _handbrake;
        float _nextImpact;

        void Start()
        {
            _car = GetComponent<VehicleController>();
            _body = GetComponent<Rigidbody>();
            _audio = Sfx.Service;
            if (_audio == null) { enabled = false; return; }
            _sensor = GetComponent<VehicleImpactSensor>();
            if (_sensor != null) _sensor.Impact += OnImpact;
        }

        void OnDestroy() { if (_sensor != null) _sensor.Impact -= OnImpact; }

        void OnDisable()
        {
            if (_audio == null) return;
            _audio.StopLoop(_skid, SkidFadeOut); _audio.StopLoop(_wind, 0.1f);
            _skid = _wind = 0;
        }

        void Update()
        {
            if (GamePauseState.Paused || !_audio.DriveActive) return;
            long t0 = AudioCpu.Begin();
            var t = _car.Telemetry;

            if (CarSfxRules.Skidding(t.SpeedKmh / 3.6f, t.Brake, t.Handbrake, t.MaxSidewaysSlip, t.GroundedWheels))
            {
                if (!_audio.SetLoop(_skid, SkidVolume, 1f)) _skid = _audio.PlayLoop(SfxId.Skid, SkidVolume);
            }
            else if (_skid != 0) { _audio.StopLoop(_skid, SkidFadeOut); _skid = 0; }

            // tick when the lamps light, tock when they go out, on the same clock as the lamps
            bool indicating = _car.LeftIndicator || _car.RightIndicator || _car.Hazards;
            bool lamp = indicating && VehicleLightLogic.BlinkOn(Time.time, VehicleLights.IndicatorHz);
            if (lamp != _lamp)
            {
                _lamp = lamp;
                if (indicating) _audio.PlaySfx(lamp ? SfxId.IndicatorTick : SfxId.IndicatorTock, 0.6f);
            }

            float wind = AudioParameterMap.WindVolume(t.SpeedKmh) * 0.6f;
            float windPitch = AudioParameterMap.WindPitch(t.SpeedKmh);
            if (wind > 0.03f) { if (!_audio.SetLoop(_wind, wind, windPitch)) _wind = _audio.PlayLoop(SfxId.RoadWind, wind, windPitch); }
            else if (_wind != 0) { _audio.StopLoop(_wind, 0.2f); _wind = 0; }

            if (t.Gear != _gear)
            {
                if (t.Gear >= 1 && _gear >= 1) _audio.PlaySfx(SfxId.GearShift, 0.4f);
                _gear = t.Gear;
            }
            bool hb = t.Handbrake > 0.6f;
            if (hb && !_handbrake) _audio.PlaySfx(SfxId.Handbrake, 0.6f);
            _handbrake = hb;
            AudioCpu.End(t0);
        }

        void OnImpact(ImpactInfo info)
        {
            if (Time.time < _nextImpact) return;
            _nextImpact = Time.time + CarSfxRules.ImpactGapSeconds;
            float speed = info.Impulse / Mathf.Max(1f, _body != null ? _body.mass : 1300f);
            _audio.PlaySfx(speed >= CarSfxRules.HardImpactSpeed ? SfxId.Crash : SfxId.Bump, CarSfxRules.ImpactVolume(speed));
        }
    }
}

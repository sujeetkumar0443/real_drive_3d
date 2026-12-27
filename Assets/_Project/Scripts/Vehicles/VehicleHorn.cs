using RealDrive.Core;
using UnityEngine;

namespace RealDrive.Vehicles
{
    /// <summary>
    /// The horn (HUD horn pad, key G, gamepad stick press): a short toot on the press, the long horn looping while it stays held. The input comes from <see cref="VehicleInputHandler"/>
    /// (zero while the Pause screen is open).
    /// </summary>
    public sealed class VehicleHorn : MonoBehaviour
    {
        public const float HoldSeconds = 0.45f, MinGapSeconds = 0.15f;

        VehicleInputHandler _input;
        int _loop;
        float _held, _nextShort;
        bool _down;

        public bool IsHonking => _down;

        void Awake() => _input = GetComponent<VehicleInputHandler>();

        void Update()
        {
            long t0 = AudioCpu.Begin();
            bool want = _input != null && _input.Current.Horn && !GamePauseState.Paused;
            if (want)
            {
                var audio = Sfx.Service;
                if (!_down)
                {
                    _held = 0f;
                    if (Time.unscaledTime >= _nextShort) { _nextShort = Time.unscaledTime + MinGapSeconds; audio?.PlaySfx(SfxId.HornShort, 0.8f); }
                }
                _held += Time.unscaledDeltaTime;
                if (audio != null && _held >= HoldSeconds && !audio.SetLoop(_loop, 0.8f, 1f)) _loop = audio.PlayLoop(SfxId.HornLong, 0.8f);
            }
            else if (_down) Release();
            _down = want;
            AudioCpu.End(t0);
        }

        void Release()
        {
            if (_loop != 0) Sfx.Service?.StopLoop(_loop, 0.05f);
            _loop = 0;
        }

        void OnDisable() { Release(); _down = false; }
    }
}

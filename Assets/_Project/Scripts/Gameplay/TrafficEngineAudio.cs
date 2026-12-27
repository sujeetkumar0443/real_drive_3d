using RealDrive.Core;
using RealDrive.Traffic;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>Sits on the player car: at most three of the closest traffic cars within 40 m get an idle engine voice in 3D. All other traffic is silent. No allocation per frame.</summary>
    public sealed class TrafficEngineAudio : MonoBehaviour
    {
        public const int Voices = 3;
        public const float Range = 40f;
        const float Volume = 0.35f, PickSeconds = 0.25f;

        readonly TrafficCar[] _cars = new TrafficCar[Voices];
        readonly int[] _loops = new int[Voices];
        readonly TrafficCar[] _best = new TrafficCar[Voices];
        readonly float[] _bestD = new float[Voices];
        IAudioService _audio;
        float _nextPick;

        void Start() { _audio = Sfx.Service; if (_audio == null) enabled = false; }

        void Update()
        {
            if (GamePauseState.Paused || !_audio.DriveActive) return;
            long t0 = AudioCpu.Begin();
            if (Time.time >= _nextPick) { _nextPick = Time.time + PickSeconds; Pick(); }
            for (int i = 0; i < Voices; i++)
            {
                var c = _cars[i];
                if (c == null || !c.active) { Stop(i); continue; }
                float pitch = Mathf.Clamp(0.95f + c.Speed * 0.02f, 0.95f, 1.25f);
                if (!_audio.SetLoop(_loops[i], Volume, pitch)) _loops[i] = _audio.PlayLoop(SfxId.EngineIdle, Volume, pitch, 1f);
                _audio.SetLoopPosition(_loops[i], c.transform.position);
            }
            AudioCpu.End(t0);
        }

        void Pick()
        {
            var tm = TrafficManager.Instance;
            for (int i = 0; i < Voices; i++) { _best[i] = null; _bestD[i] = Range * Range; }
            if (tm != null)
            {
                Vector3 me = transform.position;
                for (int k = 0; k < tm.ActiveCount; k++)
                {
                    var c = tm.ActiveAt(k);
                    float d = (c.transform.position - me).sqrMagnitude;
                    for (int i = 0; i < Voices; i++)
                    {
                        if (d >= _bestD[i]) continue;
                        for (int j = Voices - 1; j > i; j--) { _best[j] = _best[j - 1]; _bestD[j] = _bestD[j - 1]; }
                        _best[i] = c; _bestD[i] = d;
                        break;
                    }
                }
            }
            // a car that stays chosen keeps its voice
            for (int i = 0; i < Voices; i++) if (_cars[i] != null && System.Array.IndexOf(_best, _cars[i]) < 0) { Stop(i); _cars[i] = null; }
            for (int b = 0; b < Voices; b++)
            {
                if (_best[b] == null || System.Array.IndexOf(_cars, _best[b]) >= 0) continue;
                int free = System.Array.IndexOf(_cars, null);
                if (free >= 0) _cars[free] = _best[b];
            }
        }

        void Stop(int i)
        {
            if (_loops[i] == 0) return;
            _audio.StopLoop(_loops[i], 0.3f);
            _loops[i] = 0;
        }

        void OnDisable()
        {
            if (_audio == null) return;
            for (int i = 0; i < Voices; i++) { Stop(i); _cars[i] = null; }
        }
    }
}

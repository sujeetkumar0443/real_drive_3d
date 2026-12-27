using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>PROMPT_58: how busy the city may be on this phone (1, 0.75 or 0.5 of the wanted cars and people). Down one step when the average frame time stays above 22 ms for 5 seconds, up one step after 30 seconds with less than 15 ms
    /// of work per frame. Pure rule (unit tested); <see cref="CityLevelDriver"/> feeds it.</summary>
    public sealed class CityLevelRule
    {
        public const float SlowMs = 22f, FastMs = 15f, SlowSeconds = 5f, FastSeconds = 30f, MostPatience = 240f, Hitch = 0.5f;
        static readonly float[] Shares = { 1f, 0.75f, 0.5f };

        int _step; float _time, _sumFrame, _sumWork, _fast, _slow, _patience = FastSeconds, _sinceRise = 1e9f; int _frames;
        public float Share => Shares[_step];

        /// <summary>One frame: its length and the work in it (ms). The work is what counts for going up: with a 60 FPS cap a frame is never shorter than 16.7 ms.</summary>
        public void Frame(float seconds, float workMs)
        {
            if (seconds <= 0f || seconds > Hitch) return;                       // a loading hitch says nothing about the city
            _time += seconds; _sumFrame += seconds * 1000f; _sumWork += workMs; _frames++; if (_time < 1f) return;
            float frame = _sumFrame / _frames, work = _sumWork / _frames, span = _time; _time = _sumFrame = _sumWork = 0f; _frames = 0; _sinceRise += span;
            _slow = frame > SlowMs ? _slow + span : 0f;                          // one bad second is not a slow phone
            if (_slow >= SlowSeconds - 0.05f)
            {
                if (_sinceRise < 60f) _patience = Mathf.Min(MostPatience, _patience * 2f);      // that rise was too much: wait longer before the next try
                if (_step < Shares.Length - 1) _step++; _slow = 0f; _fast = 0f; return;
            }
            _fast = work < FastMs && frame < SlowMs ? _fast + span : 0f;
            if (_fast >= _patience && _step > 0) { _step--; _fast = 0f; _sinceRise = 0f; }
        }
    }

    /// <summary>The level in use. Traffic and crowd multiply their targets with it and never take anything out of the picture because of it.</summary>
    public static class CityLevel
    {
        public static float Share { get; private set; } = 1f;
        public static void Set(float share) => Share = Mathf.Clamp(share, 0.5f, 1f);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Reset() => Share = 1f;
    }

    /// <summary>Measures the frames while the city runs.</summary>
    public sealed class CityLevelDriver : MonoBehaviour
    {
        readonly CityLevelRule _rule = new CityLevelRule(); readonly FrameTiming[] _timing = new FrameTiming[1];

        void Update()
        {
            if (GamePauseState.Paused || Time.captureDeltaTime > 0f || Application.isBatchMode) return;      // measuring runs of the editor keep the full city
            float dt = Time.unscaledDeltaTime; _rule.Frame(dt, WorkMs(dt)); CityLevel.Set(_rule.Share);
        }

        /// <summary>The longest of main thread, render thread and graphics chip without the waiting. Phones that do not report it: frames that hold the cap count as fast.</summary>
        float WorkMs(float dt)
        {
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timing) == 1 && _timing[0].cpuMainThreadFrameTime > 0.1)
            {
                var t = _timing[0]; return (float)System.Math.Max(System.Math.Max(t.cpuMainThreadFrameTime - t.cpuMainThreadPresentWaitTime, t.cpuRenderThreadFrameTime), t.gpuFrameTime);
            }
            int cap = Application.targetFrameRate; return cap > 0 && dt * 1000f < 1000f / cap + 1f ? 0f : dt * 1000f;
        }
    }
}

using UnityEngine;

namespace RealDrive.Audio
{
    /// <summary>Engine loop mix: per-layer volume (equal-power crossfade) and pitch for idle / mid / high loops.</summary>
    public struct EngineMix
    {
        public float IdleVolume, MidVolume, HighVolume;
        public float IdlePitch, MidPitch, HighPitch;
    }

    /// <summary>
    /// Pure mapping from vehicle state to audio parameters (no Unity audio objects), so it is unit-testable.
    /// All volumes are 0..1 before the SFX bus volume is applied.
    /// </summary>
    public static class AudioParameterMap
    {
        // rpm01 at which each loop was "recorded" (pitch = 1 there).
        public const float IdleRef = 0.14f, MidRef = 0.50f, HighRef = 0.85f;
        const float MinPitch = 0.6f, MaxPitch = 1.8f;

        public static EngineMix Engine(float rpm01, float throttle, bool running)
        {
            var m = new EngineMix();
            if (!running) return m;
            rpm01 = Mathf.Clamp01(rpm01);
            throttle = Mathf.Clamp01(throttle);

            float idleW = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.40f, rpm01));
            float highW = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.85f, rpm01));
            float midW = Mathf.Max(0f, 1f - idleW - highW);

            float loud = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(throttle * 0.7f + rpm01 * 0.3f));
            m.IdleVolume = Mathf.Sqrt(idleW) * loud;
            m.MidVolume = Mathf.Sqrt(midW) * loud;
            m.HighVolume = Mathf.Sqrt(highW) * loud;

            m.IdlePitch = Mathf.Clamp(rpm01 / IdleRef, MinPitch, MaxPitch);
            m.MidPitch = Mathf.Clamp(rpm01 / MidRef, MinPitch, MaxPitch);
            m.HighPitch = Mathf.Clamp(rpm01 / HighRef, MinPitch, MaxPitch);
            return m;
        }

        /// <summary>Tyre squeal volume from the worst wheel slip (silent below ~0.4, full at ~1.0).</summary>
        public static float SquealVolume(float slip)
            => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 1.0f, slip));

        public static float SquealPitch(float slip) => Mathf.Lerp(0.85f, 1.25f, Mathf.Clamp01(slip));

        public static float WindVolume(float speedKmh)
            => Mathf.Pow(Mathf.Clamp01(speedKmh / 220f), 1.3f) * 0.9f;

        public static float WindPitch(float speedKmh) => Mathf.Lerp(0.7f, 1.5f, Mathf.Clamp01(speedKmh / 220f));

        /// <summary>Brake hiss/squeak: needs real brake pressure and some speed.</summary>
        public static float BrakeVolume(float brake, float speedKmh)
            => Mathf.Clamp01((brake - 0.3f) / 0.7f) * Mathf.Clamp01((speedKmh - 10f) / 40f) * 0.6f;

        public static float ImpactVolume(float strength01) => Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(strength01));
        public static float ImpactPitch(float strength01) => Mathf.Lerp(1.2f, 0.8f, Mathf.Clamp01(strength01));
    }
}

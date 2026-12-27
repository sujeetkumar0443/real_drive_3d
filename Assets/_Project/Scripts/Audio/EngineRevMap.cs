using UnityEngine;

namespace RealDrive.Audio
{
    /// <summary>Pure mapping from engine rpm to the four rev layers (idle, low, mid, high): which two are heard, how loud and at what pitch.</summary>
    public static class EngineRevMap
    {
        public const int Layers = 4;
        public const float IdleRpm = 850f, RedlineRpm = 6000f, MinPitch = 0.8f, MaxPitch = 1.25f;
        static readonly float[] LayerRpm = { 850f, 1800f, 3200f, 5200f };

        /// <summary>Share of one layer: the shares of all layers sum to 1 and only the two neighbours of <paramref name="rpm"/> are above 0.</summary>
        public static float Weight(int layer, float rpm)
        {
            rpm = Mathf.Clamp(rpm, LayerRpm[0], LayerRpm[Layers - 1]);
            if (layer > 0 && rpm <= LayerRpm[layer - 1]) return 0f;
            if (layer < Layers - 1 && rpm >= LayerRpm[layer + 1]) return 0f;
            if (rpm < LayerRpm[layer]) return Mathf.InverseLerp(LayerRpm[layer - 1], LayerRpm[layer], rpm);
            return layer == Layers - 1 ? 1f : 1f - Mathf.InverseLerp(LayerRpm[layer], LayerRpm[layer + 1], rpm);
        }

        /// <summary>Equal-power crossfade: the squares of the gains sum to 1.</summary>
        public static float Gain(int layer, float rpm) => Mathf.Sqrt(Weight(layer, rpm));

        public static float Pitch(int layer, float rpm) => Mathf.Clamp(rpm / LayerRpm[layer], MinPitch, MaxPitch);

        /// <summary>Throttle raises mid and high; coasting is about 25% quieter.</summary>
        public static float Load(int layer, float throttle)
        {
            throttle = Mathf.Clamp01(throttle);
            return Mathf.Lerp(0.75f, 1f, throttle) * (layer >= 2 ? Mathf.Lerp(0.85f, 1.15f, throttle) : 1f);
        }

        /// <summary>The rpm the sound aims for, from the simulated engine (which follows speed, gear and throttle).</summary>
        public static float TargetRpm(float rpm01) => Mathf.Clamp(rpm01 * RedlineRpm, IdleRpm, RedlineRpm);
    }

    /// <summary>Pure rules of the other car sounds.</summary>
    public static class CarSfxRules
    {
        public const float ImpactGapSeconds = 0.3f, HardImpactSpeed = 4f, SkidBrakeSpeed = 8f;

        public static bool Skidding(float speed, float brake, float handbrake, float sidewaysSlip, int groundedWheels)
            => groundedWheels > 0 && ((brake > 0.7f || handbrake > 0.6f) && speed > SkidBrakeSpeed || sidewaysSlip > 0.5f && speed > 3f);

        /// <param name="speed">Impact speed, m/s (impulse / mass).</param>
        public static float ImpactVolume(float speed) => Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(0.8f, 10f, speed));
    }
}

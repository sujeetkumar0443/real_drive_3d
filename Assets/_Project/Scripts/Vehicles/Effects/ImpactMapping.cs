using System;
using UnityEngine;

namespace RealDrive.Vehicles
{
    public struct ImpactInfo
    {
        public float Impulse;      // N*s
        public float Strength01;   // 0..1
        public Vector3 Point;
        public Vector3 Normal;
    }

    /// <summary>Maps a collision impulse (N*s) to a 0..1 strength shared by audio and particles.</summary>
    public static class ImpactMapping
    {
        public const float MinImpulse = 1200f;   // ~1 m/s for a 1300 kg car
        public const float MaxImpulse = 14000f;  // ~11 m/s

        public static float Strength01(float impulse)
            => Mathf.Clamp01(Mathf.InverseLerp(MinImpulse, MaxImpulse, impulse));
    }
}

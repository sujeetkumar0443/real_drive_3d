using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>Device-independent driving input for one frame.</summary>
    public readonly struct DriveInput
    {
        /// <summary>-1 (left) .. 1 (right).</summary>
        public readonly float Steering;
        /// <summary>0 .. 1.</summary>
        public readonly float Throttle;
        /// <summary>0 .. 1.</summary>
        public readonly float Brake;
        public readonly bool Handbrake;
        /// <summary>Horn held (HUD horn pad, key G).</summary>
        public readonly bool Horn;

        public DriveInput(float steering, float throttle, float brake, bool handbrake, bool horn = false)
        {
            Horn = horn;
            Steering = Mathf.Clamp(steering, -1f, 1f);
            Throttle = Mathf.Clamp01(throttle);
            Brake = Mathf.Clamp01(brake);
            Handbrake = handbrake;
        }

        /// <summary>Combines two sources: strongest value per axis wins, handbrake if either holds it.</summary>
        public static DriveInput Merge(DriveInput a, DriveInput b)
        {
            float steer = Mathf.Abs(a.Steering) >= Mathf.Abs(b.Steering) ? a.Steering : b.Steering;
            return new DriveInput(steer, Mathf.Max(a.Throttle, b.Throttle), Mathf.Max(a.Brake, b.Brake), a.Handbrake || b.Handbrake, a.Horn || b.Horn);
        }
    }
}

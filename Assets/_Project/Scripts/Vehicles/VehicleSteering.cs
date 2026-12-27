using UnityEngine;

namespace RealDrive.Vehicles
{
    /// <summary>Speed-sensitive, rate-limited steering with Ackermann geometry.</summary>
    public sealed class VehicleSteering
    {
        readonly CarDefinition _d;

        /// <summary>Current centre steering angle in degrees (+ = right).</summary>
        public float Angle { get; private set; }

        public VehicleSteering(CarDefinition definition) { _d = definition; }

        public float MaxAngleAt(float speedMs)
        {
            float t = Mathf.Clamp01(speedMs * 3.6f / _d.highSpeedKmh);
            return Mathf.Lerp(_d.maxSteerAngle, _d.highSpeedSteerAngle, t);
        }

        public float Step(float dt, float input, float speedMs)
        {
            float target = Mathf.Clamp(input, -1f, 1f) * MaxAngleAt(speedMs);
            bool returning = Mathf.Abs(target) < Mathf.Abs(Angle) || (target * Angle < 0f);
            float rate = returning ? _d.steerReturnSpeed : _d.steerSpeed;
            Angle = Mathf.MoveTowards(Angle, target, rate * dt);
            return Angle;
        }

        /// <summary>Splits a centre angle into left/right wheel angles (inner wheel turns more).</summary>
        public static void Ackermann(float centerAngleDeg, float wheelbase, float track, out float leftDeg, out float rightDeg)
        {
            float d = Mathf.Abs(centerAngleDeg) * Mathf.Deg2Rad;
            if (d < 1e-4f || wheelbase <= 0f) { leftDeg = rightDeg = centerAngleDeg; return; }
            float radius = wheelbase / Mathf.Tan(d);
            float inner = Mathf.Atan(wheelbase / Mathf.Max(0.01f, radius - track * 0.5f)) * Mathf.Rad2Deg;
            float outer = Mathf.Atan(wheelbase / (radius + track * 0.5f)) * Mathf.Rad2Deg;
            if (centerAngleDeg > 0f) { rightDeg = inner; leftDeg = outer; }
            else { leftDeg = -inner; rightDeg = -outer; }
        }
    }
}

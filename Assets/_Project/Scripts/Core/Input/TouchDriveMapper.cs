using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>
    /// Turns raw touch-control state (held buttons / tilt value) into smoothed <see cref="DriveInput"/>.
    /// Pure logic, no Unity input access, so it is unit-testable. Time is passed in (unscaled delta time).
    /// </summary>
    public sealed class TouchDriveMapper
    {
        const float SteerRiseRate = 3.5f;   // units/s toward the pressed direction (x sensitivity)
        const float SteerReturnRate = 6f;
        const float PedalPressRate = 6f;
        const float PedalReleaseRate = 10f;

        public float Steering { get; private set; }
        public float Throttle { get; private set; }
        public float Brake { get; private set; }

        public void Reset() { Steering = 0f; Throttle = 0f; Brake = 0f; }

        /// <param name="analogSteer">-1..1 from <see cref="TiltFilter"/> (Tilt, scaled by the sensitivity) or <see cref="WheelSteering"/> (Wheel, as it is: full lock is the wheel's full turn).</param>
        public DriveInput Step(float dt, bool left, bool right, bool gas, bool brake, bool handbrake,
                               float analogSteer, ControlScheme scheme, float sensitivity, bool horn = false)
        {
            sensitivity = Mathf.Clamp(sensitivity, 0.25f, 3f);
            if (scheme == ControlScheme.Tilt)
            {
                Steering = Mathf.Clamp(analogSteer * sensitivity, -1f, 1f);
            }
            else if (scheme == ControlScheme.Wheel)
            {
                Steering = Mathf.Clamp(analogSteer, -1f, 1f);
            }
            else
            {
                float target = (right ? 1f : 0f) - (left ? 1f : 0f);
                float rate = (Mathf.Abs(target) > 0f ? SteerRiseRate * sensitivity : SteerReturnRate) * dt;
                Steering = Mathf.Clamp(Mathf.MoveTowards(Steering, target, rate), -1f, 1f);
            }
            Throttle = Mathf.MoveTowards(Throttle, gas ? 1f : 0f, (gas ? PedalPressRate : PedalReleaseRate) * dt);
            Brake = Mathf.MoveTowards(Brake, brake ? 1f : 0f, (brake ? PedalPressRate : PedalReleaseRate) * dt);
            return new DriveInput(Steering, Throttle, Brake, handbrake, horn);
        }
    }
}

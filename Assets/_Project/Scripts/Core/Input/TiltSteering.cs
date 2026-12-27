using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>
    /// Accelerometer -> steering (-1..1). The angle is how far one end of the screen's long side is lower than the other ("tilt left or right"): 4 degrees dead zone, full lock at 25 degrees from the calibrated neutral.
    /// The reading is the gravity direction (portrait upright = (0,-1,0)); it is normalised, so g or m/s^2 both work. NOT yet verified on a real device.
    /// </summary>
    public static class TiltSteering
    {
        public const float DeadZoneDegrees = 4f, FullLockDegrees = 25f, SmoothSeconds = 0.08f;

        /// <summary>Roll in degrees, positive = the right-hand edge of the screen is lower (steer right).</summary>
        /// <param name="compensated">True when the Input System already rotated the reading to the screen orientation (its default): then x is the screen's right-hand direction in every orientation.</param>
        /// <returns>False when there is no usable reading.</returns>
        public static bool TryRoll(Vector3 acceleration, ScreenOrientation orientation, bool compensated, out float degrees)
        {
            degrees = 0f;
            float mag = acceleration.magnitude;
            if (mag < 0.1f) return false;
            Vector3 g = acceleration / mag;
            float side = g.x;
            if (!compensated)
            {
                switch (orientation)
                {
                    case ScreenOrientation.LandscapeLeft: side = -g.y; break;       // device top points to viewer's left
                    case ScreenOrientation.LandscapeRight: side = g.y; break;       // device top points to viewer's right
                    case ScreenOrientation.PortraitUpsideDown: side = -g.x; break;
                }
            }
            degrees = Mathf.Asin(Mathf.Clamp(side, -1f, 1f)) * Mathf.Rad2Deg;
            return true;
        }

        /// <summary>Steering for a roll angle measured from the neutral angle.</summary>
        public static float FromAngle(float rollDegrees, float neutralDegrees)
        {
            float d = rollDegrees - neutralDegrees;
            float a = Mathf.Abs(d);
            if (a <= DeadZoneDegrees) return 0f;
            return Mathf.Sign(d) * Mathf.Clamp01((a - DeadZoneDegrees) / (FullLockDegrees - DeadZoneDegrees));
        }
    }

    /// <summary>Calibration and low-pass of the tilt input. <see cref="Calibrate"/> takes the next usable reading as neutral.</summary>
    public sealed class TiltFilter
    {
        float _neutral, _value;
        bool _calibrate = true;

        public float Value => _value;
        public float NeutralDegrees => _neutral;
        public bool Calibrating => _calibrate;

        public void Calibrate() { _calibrate = true; _value = 0f; }

        public float Step(float dt, Vector3 acceleration, ScreenOrientation orientation, bool compensated)
        {
            if (!TiltSteering.TryRoll(acceleration, orientation, compensated, out float roll)) { _value = 0f; return 0f; }
            if (_calibrate) { _neutral = roll; _calibrate = false; _value = 0f; return 0f; }
            float target = TiltSteering.FromAngle(roll, _neutral);
            _value = Mathf.Clamp(Mathf.Lerp(_value, target, 1f - Mathf.Exp(-Mathf.Max(0f, dt) / TiltSteering.SmoothSeconds)), -1f, 1f);
            return _value;
        }
    }
}

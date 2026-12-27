using UnityEngine;

namespace RealDrive.Core
{
    /// <summary>
    /// The on-screen steering wheel as pure logic. The finger's angle around the wheel centre turns the wheel (relative to where it went down, so touching never makes the wheel jump),
    /// clamped to <see cref="FullLockDegrees"/> each way. Released, it springs back with ease-out. Angles are clockwise = positive = steer right.
    /// </summary>
    public sealed class WheelSteering
    {
        public const float FullLockDegrees = 120f, DeadZoneDegrees = 3f, ReturnSeconds = 0.2f, MinFingerRadius = 12f;

        float _angle, _finger, _returnFrom, _returnTime;
        bool _held, _hasFinger;

        public float AngleDegrees => _angle;
        public bool Held => _held;
        public float Value => ValueFor(_angle);

        /// <summary>Linear from the edge of the dead zone to full lock.</summary>
        public static float ValueFor(float wheelDegrees)
        {
            float a = Mathf.Abs(wheelDegrees);
            if (a <= DeadZoneDegrees) return 0f;
            return Mathf.Sign(wheelDegrees) * Mathf.Clamp01((a - DeadZoneDegrees) / (FullLockDegrees - DeadZoneDegrees));
        }

        /// <param name="fromCentre">Finger position minus wheel centre, screen axes (y up).</param>
        public void Press(Vector2 fromCentre) { _held = true; _hasFinger = TryAngle(fromCentre, out _finger); }

        public void Drag(Vector2 fromCentre)
        {
            if (!_held) return;
            if (!TryAngle(fromCentre, out float now)) { _hasFinger = false; return; }   // too close to the centre: the angle would jump
            if (_hasFinger) _angle = Mathf.Clamp(_angle - Mathf.DeltaAngle(_finger, now), -FullLockDegrees, FullLockDegrees);
            _finger = now; _hasFinger = true;
        }

        public void Release() { if (!_held) return; _held = false; _returnFrom = _angle; _returnTime = 0f; }

        public void Reset() { _held = false; _hasFinger = false; _angle = 0f; _returnFrom = 0f; }

        /// <summary>Spring back; does nothing while held or centred.</summary>
        public void Step(float dt)
        {
            if (_held || _angle == 0f) return;
            _returnTime += dt;
            float left = 1f - Mathf.Clamp01(_returnTime / ReturnSeconds);
            _angle = _returnFrom * left * left * left;
        }

        static bool TryAngle(Vector2 v, out float degrees)
        {
            degrees = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
            return v.sqrMagnitude >= MinFingerRadius * MinFingerRadius;
        }
    }
}

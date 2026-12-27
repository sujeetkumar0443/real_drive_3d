using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>
    /// The turntable maths (plain class, no scene). Dragging across 60% of the screen width = 360 degrees; positive = drag right. After release the speed decays exponentially and stops below
    /// <see cref="StopSpeed"/>; with no finger for <see cref="IdleDelay"/> seconds (and no inertia left) it turns slowly by itself. The angle is unlimited.
    /// </summary>
    public sealed class TurntableRotator
    {
        public const float ScreenFraction = 0.6f, Decay = 4f, StopSpeed = 2f, IdleDelay = 2.5f, AutoSpeed = 12f, MaxSpeed = 1440f;

        float _frameDegrees, _idle;

        public float ScreenWidth { get; set; } = 1920f;
        public float Angle { get; private set; }
        /// <summary>Degrees per second of the finger / the inertia (the idle turn is not included).</summary>
        public float Velocity { get; private set; }
        public bool Held { get; private set; }
        public bool AutoRotating { get; private set; }
        public float DisplayAngle => Mathf.Repeat(Angle, 360f);

        public float DegreesFor(float deltaPx) => deltaPx * 360f / (Mathf.Max(1f, ScreenWidth) * ScreenFraction);

        public void Reset(float angle)
        {
            Angle = angle; Velocity = 0f; Held = false; AutoRotating = false; _frameDegrees = 0f; _idle = 0f;
        }

        public void OnPress()
        {
            Held = true; Velocity = 0f; AutoRotating = false; _frameDegrees = 0f; _idle = 0f;
        }

        public void OnDrag(float deltaPx)
        {
            if (!Held) OnPress();
            float d = DegreesFor(deltaPx);
            Angle += d; _frameDegrees += d;
        }

        public void OnRelease()
        {
            Held = false; _frameDegrees = 0f; _idle = 0f;
        }

        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            if (Held)
            {
                // smoothed finger speed: a finger that stops before lifting leaves (almost) no inertia
                Velocity = Mathf.Clamp(Mathf.Lerp(Velocity, _frameDegrees / dt, 0.5f), -MaxSpeed, MaxSpeed);
                _frameDegrees = 0f;
                return;
            }
            _idle += dt;
            if (Mathf.Abs(Velocity) >= StopSpeed)
            {
                Angle += Velocity * dt;
                Velocity *= Mathf.Exp(-Decay * dt);
                if (Mathf.Abs(Velocity) < StopSpeed) Velocity = 0f;
                return;
            }
            Velocity = 0f;
            AutoRotating = _idle >= IdleDelay;
            if (AutoRotating) Angle += AutoSpeed * dt;
        }
    }
}

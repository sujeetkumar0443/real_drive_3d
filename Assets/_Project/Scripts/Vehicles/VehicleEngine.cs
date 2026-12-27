using UnityEngine;

namespace RealDrive.Vehicles
{
    /// <summary>Engine model: torque curve, rpm, idle, rev limiter and closed-throttle engine braking.</summary>
    public sealed class VehicleEngine
    {
        readonly CarDefinition _d;
        bool _limiter;

        public float Rpm { get; private set; }
        /// <summary>Smoothed throttle 0..1 (engine response, not the raw pedal).</summary>
        public float Throttle { get; private set; }
        /// <summary>Crank torque in Nm. Negative = engine braking.</summary>
        public float Torque { get; private set; }
        public bool LimiterActive => _limiter;
        /// <summary>False = ignition off: rpm winds down to 0 and no torque is produced.</summary>
        public bool Running { get; private set; } = true;

        public void SetRunning(bool running) => Running = running;
        public float IdleRpm => _d.idleRpm;
        public float RedlineRpm => _d.redlineRpm;

        public VehicleEngine(CarDefinition definition)
        {
            _d = definition;
            Rpm = _d.idleRpm;
        }

        public float MaxTorqueAt(float rpm) => Mathf.Max(0f, _d.torqueCurve.Evaluate(rpm));

        public float BrakingTorqueAt(float rpm)
            => _d.engineBrakingTorque * Mathf.Clamp01(Mathf.InverseLerp(_d.idleRpm, _d.redlineRpm, rpm));

        /// <param name="drivelineRpm">Engine rpm implied by wheel speed and gear (|wheelRpm x ratio|).</param>
        /// <param name="clutch">0 = disengaged (free revving), 1 = fully coupled to the wheels.</param>
        public void Step(float dt, float throttleInput, float drivelineRpm, float clutch)
        {
            if (!Running)
            {
                Rpm = Mathf.MoveTowards(Rpm, 0f, 3500f * dt);
                Throttle = Mathf.MoveTowards(Throttle, 0f, _d.throttleResponse * dt);
                Torque = 0f;
                _limiter = false;
                return;
            }
            if (Rpm < _d.idleRpm - 0.5f)
            {
                Rpm = Mathf.MoveTowards(Rpm, _d.idleRpm, 1800f * dt); // starter cranking
                Torque = 0f;
                return;
            }
            throttleInput = Mathf.Clamp01(throttleInput);
            Throttle = Mathf.MoveTowards(Throttle, throttleInput, _d.throttleResponse * dt);

            float free = Mathf.Lerp(_d.idleRpm, _d.redlineRpm * 0.9f, Throttle);
            float coupled = Mathf.Max(_d.idleRpm, drivelineRpm);
            float target = Mathf.Lerp(free, coupled, Mathf.Clamp01(clutch));

            Rpm = target + (Rpm - target) * Mathf.Exp(-_d.rpmResponse * dt);
            Rpm = Mathf.Clamp(Rpm, _d.idleRpm, _d.limiterRpm);

            if (Rpm >= _d.limiterRpm - 0.5f) _limiter = true;
            else if (Rpm < _d.limiterRpm - 300f) _limiter = false;

            Torque = _limiter ? 0f : MaxTorqueAt(Rpm) * Throttle - BrakingTorqueAt(Rpm) * (1f - Throttle);
        }
    }
}

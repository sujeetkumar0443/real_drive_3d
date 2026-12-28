namespace RealDrive.Vehicles
{
    public readonly struct PedalResult
    {
        public readonly float Throttle;
        public readonly float Brake;
        public readonly bool Reverse;
        public PedalResult(float throttle, float brake, bool reverse) { Throttle = throttle; Brake = brake; Reverse = reverse; }
    }

    /// <summary>
    /// Maps the two driving axes to engine throttle and service brake including reverse.
    /// Forward: Throttle = go, Brake = stop (once stopped, holding Brake selects reverse).
    /// Reverse: Brake = go backwards, Throttle = stop (once stopped, Throttle selects forward).
    /// </summary>
    public static class PedalLogic
    {
        const float Deadzone = 0.05f;
        const float StoppedSpeed = 0.5f;
        const float BrakeWrongWaySpeed = 1f;   // m/s: rolling against the gear, the brake pedal must still brake
        const float GasWrongWaySpeed = 2f;     // m/s: the clutch is open above this, so the gas pedal brakes first

        public static PedalResult Resolve(float throttleIn, float brakeIn, float forwardSpeed, bool reverseEngaged)
        {
            // PROMPT_82: a crash can push the car against the selected gear; the pedals must still stop it
            if (reverseEngaged && forwardSpeed > BrakeWrongWaySpeed && brakeIn > Deadzone)
                return new PedalResult(throttleIn, brakeIn, false);
            if (!reverseEngaged && forwardSpeed < -BrakeWrongWaySpeed && brakeIn > Deadzone)
                return new PedalResult(0f, brakeIn, false);
            if (!reverseEngaged && forwardSpeed < -GasWrongWaySpeed && throttleIn > Deadzone)
                return new PedalResult(0f, throttleIn, false);

            if (reverseEngaged)
            {
                bool wantsForward = throttleIn > Deadzone && brakeIn < Deadzone && forwardSpeed > -StoppedSpeed;
                if (!wantsForward) return new PedalResult(brakeIn, throttleIn, true);
            }
            if (brakeIn > Deadzone && throttleIn < Deadzone && forwardSpeed < StoppedSpeed)
                return new PedalResult(brakeIn, 0f, true);
            return new PedalResult(throttleIn, brakeIn, false);
        }
    }
}

namespace RealDrive.Vehicles
{
    /// <summary>Read-only snapshot of vehicle state for HUD, audio, lights and effects.</summary>
    public struct VehicleTelemetry
    {
        public float SpeedKmh;
        public float ForwardSpeed;
        public float Rpm;
        public float Rpm01;
        public float RpmArc;          // 0 at idle, 1 at the rev limiter (arc of the speedometer)
        public int Gear;              // -1 = R (only while the car really rolls backwards), 1..N
        public bool IsShifting;
        public TransmissionMode Mode;
        public float Throttle;        // after reverse logic
        public float Brake;           // after reverse logic
        public float BrakeInput;      // raw brake pedal/button (what the driver presses), for the brake lights
        public float Handbrake;
        public float SteerAngle;
        public bool LimiterActive;
        public bool EngineRunning;
        public float MaxForwardSlip;
        public float MaxSidewaysSlip;
        public int GroundedWheels;
    }
}

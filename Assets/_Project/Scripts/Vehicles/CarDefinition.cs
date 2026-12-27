using System;
using UnityEngine;

namespace RealDrive.Vehicles
{
    public enum DrivetrainType { RWD, FWD, AWD }
    public enum TransmissionMode { Automatic, Manual }

    /// <summary>Wheel friction curve parameters (maps to Unity's WheelFrictionCurve).</summary>
    [Serializable]
    public struct TyreFrictionSettings
    {
        public float extremumSlip;
        public float extremumValue;
        public float asymptoteSlip;
        public float asymptoteValue;
        public float stiffness;

        public TyreFrictionSettings(float extremumSlip, float extremumValue, float asymptoteSlip, float asymptoteValue, float stiffness)
        {
            this.extremumSlip = extremumSlip; this.extremumValue = extremumValue;
            this.asymptoteSlip = asymptoteSlip; this.asymptoteValue = asymptoteValue; this.stiffness = stiffness;
        }

        public WheelFrictionCurve ToCurve(float stiffnessMultiplier)
        {
            return new WheelFrictionCurve
            {
                extremumSlip = extremumSlip,
                extremumValue = extremumValue,
                asymptoteSlip = asymptoteSlip,
                asymptoteValue = asymptoteValue,
                stiffness = stiffness * stiffnessMultiplier,
            };
        }
    }

    /// <summary>All tuning data for one car. Defaults describe the generic "Sport GT" (RWD, 6-speed, ~220 kW class).</summary>
    [CreateAssetMenu(fileName = "CarDefinition", menuName = "Real Drive/Car Definition")]
    public class CarDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string displayName = "Sport GT";

        [Header("Body")]
        public float mass = 1300f;
        [Tooltip("Centre of mass in the car's local space (root origin is at ground level under the car).")]
        public Vector3 centerOfMass = new Vector3(0f, 0.42f, 0.05f);
        [Tooltip("Cd x frontal area (m^2). Drag force = 0.5 * 1.2 * dragArea * v^2.")]
        public float dragArea = 0.8f;
        [Tooltip("Downforce N per (m/s)^2.")]
        public float downforce = 0.35f;
        public float rollingResistance = 0.012f;
        public float angularDamping = 0.15f;

        [Header("Engine")]
        [Tooltip("X = rpm, Y = engine torque in Nm at full throttle.")]
        public AnimationCurve torqueCurve = BuildCurve(
            new[] { 900f, 1500f, 2500f, 3500f, 4500f, 5500f, 6500f, 7200f },
            new[] { 230f, 285f, 335f, 370f, 385f, 390f, 350f, 300f });
        public float idleRpm = 900f;
        public float redlineRpm = 7000f;
        [Tooltip("Hard rev limiter: fuel cut above this.")]
        public float limiterRpm = 7200f;
        [Tooltip("Closed-throttle engine braking torque at redline (Nm).")]
        public float engineBrakingTorque = 110f;
        [Tooltip("Throttle pedal-to-engine response (1/s).")]
        public float throttleResponse = 8f;
        [Tooltip("How fast engine rpm follows its target (1/s).")]
        public float rpmResponse = 14f;

        [Header("Transmission")]
        public float[] gearRatios = { 3.6f, 2.2f, 1.55f, 1.2f, 0.97f, 0.8f };
        public float reverseRatio = 3.4f;
        public float finalDrive = 3.7f;
        [Range(0.5f, 1f)] public float drivetrainEfficiency = 0.88f;
        public float shiftUpRpm = 6400f;
        public float shiftDownRpm = 2400f;
        [Tooltip("Seconds the clutch is open during a shift.")]
        public float shiftTime = 0.22f;
        [Tooltip("Minimum seconds between automatic shifts.")]
        public float minShiftInterval = 0.8f;
        public TransmissionMode defaultTransmissionMode = TransmissionMode.Automatic;

        [Header("Drivetrain")]
        public DrivetrainType drivetrain = DrivetrainType.RWD;
        [Range(0f, 1f), Tooltip("AWD only: share of torque sent to the front axle.")] public float awdFrontSplit = 0.4f;
        [Range(0f, 1f), Tooltip("Traction control strength (0 = off).")] public float tractionControl = 0.6f;

        [Header("Wheels & tyres")]
        public float wheelRadius = 0.33f;
        public float wheelMass = 18f;
        public float wheelDampingRate = 0.4f;
        public TyreFrictionSettings forwardFriction = new TyreFrictionSettings(0.4f, 1.0f, 0.8f, 0.55f, 1.15f);
        public TyreFrictionSettings sidewaysFriction = new TyreFrictionSettings(0.25f, 1.0f, 0.6f, 0.7f, 1.3f);
        public float frontGrip = 1.05f;
        public float rearGrip = 1.0f;

        [Header("Suspension")]
        [Tooltip("N/m per wheel.")] public float springRate = 38000f;
        [Tooltip("Ns/m per wheel.")] public float damperRate = 4200f;
        [Tooltip("Total wheel travel (m).")] public float suspensionTravel = 0.22f;
        [Range(0f, 1f)] public float suspensionTargetPosition = 0.5f;
        [Tooltip("Anti-roll bar stiffness, force per unit travel difference.")] public float antiRollFront = 6000f;
        public float antiRollRear = 4000f;

        [Header("Brakes")]
        [Tooltip("Total brake torque over all wheels (Nm).")] public float maxBrakeTorque = 5200f;
        [Range(0f, 1f), Tooltip("Share of braking on the front axle.")] public float brakeBias = 0.62f;
        [Tooltip("Total handbrake torque on the rear axle (Nm).")] public float handbrakeTorque = 3200f;
        [Range(0.1f, 1f), Tooltip("Rear sideways grip multiplier at full handbrake (lower = easier slide).")] public float handbrakeSidewaysGrip = 0.45f;
        [Tooltip("Per-wheel torque that keeps the car still at rest with no pedals.")] public float parkingHoldTorque = 400f;

        [Header("Steering")]
        public float maxSteerAngle = 32f;
        public float highSpeedSteerAngle = 7f;
        public float highSpeedKmh = 180f;
        [Tooltip("Degrees per second towards the target angle.")] public float steerSpeed = 140f;
        [Tooltip("Degrees per second when returning to centre.")] public float steerReturnSpeed = 200f;

        /// <summary>Signed overall ratio (gear x final drive). Reverse is negative, neutral 0.</summary>
        public float GetTotalRatio(int gear)
        {
            if (gear == -1) return -reverseRatio * finalDrive;
            if (gear < 1 || gearRatios == null || gear > gearRatios.Length) return 0f;
            return gearRatios[gear - 1] * finalDrive;
        }

        public float GetGearRatio(int gear)
        {
            if (gear == -1) return reverseRatio;
            if (gear < 1 || gearRatios == null || gear > gearRatios.Length) return 0f;
            return gearRatios[gear - 1];
        }

        /// <summary>Returns null if valid, otherwise a description of what is wrong.</summary>
        public string Validate()
        {
            if (mass <= 0f) return "mass must be > 0";
            if (torqueCurve == null || torqueCurve.length == 0) return "torqueCurve is empty";
            if (redlineRpm <= idleRpm) return "redlineRpm must be above idleRpm";
            if (limiterRpm < redlineRpm) return "limiterRpm must be >= redlineRpm";
            if (gearRatios == null || gearRatios.Length == 0) return "needs at least one gear ratio";
            if (wheelRadius <= 0f) return "wheelRadius must be > 0";
            if (suspensionTravel <= 0f) return "suspensionTravel must be > 0";
            return null;
        }

        void OnValidate()
        {
            mass = Mathf.Max(100f, mass);
            idleRpm = Mathf.Max(300f, idleRpm);
            redlineRpm = Mathf.Max(idleRpm + 500f, redlineRpm);
            limiterRpm = Mathf.Max(redlineRpm, limiterRpm);
            wheelRadius = Mathf.Max(0.1f, wheelRadius);
            suspensionTravel = Mathf.Max(0.05f, suspensionTravel);
            maxSteerAngle = Mathf.Clamp(maxSteerAngle, 1f, 60f);
            highSpeedSteerAngle = Mathf.Clamp(highSpeedSteerAngle, 0.5f, maxSteerAngle);
        }

        /// <summary>Smooth torque curve from rpm/Nm sample points.</summary>
        public static AnimationCurve BuildCurve(float[] rpm, float[] value)
        {
            var c = new AnimationCurve();
            for (int i = 0; i < rpm.Length; i++) c.AddKey(rpm[i], value[i]);
            for (int i = 0; i < c.length; i++) c.SmoothTangents(i, 0f);
            return c;
        }
    }
}

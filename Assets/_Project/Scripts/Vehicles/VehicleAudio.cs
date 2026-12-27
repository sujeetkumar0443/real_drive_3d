using UnityEngine;

namespace RealDrive.Vehicles
{
    /// <summary>
    /// HOOK ONLY: exposes the values a future audio system needs (rpm, load, speed, slip). It plays no sound;
    /// real engine/tyre audio is added in a later phase.
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class VehicleAudio : MonoBehaviour
    {
        VehicleController _car;

        public float Rpm { get; private set; }
        public float Rpm01 { get; private set; }
        public float EngineLoad { get; private set; }
        public float SpeedKmh { get; private set; }
        /// <summary>Tyre slip amount (max of longitudinal and lateral slip across wheels).</summary>
        public float TyreSlip { get; private set; }
        public bool IsShifting { get; private set; }
        public bool LimiterActive { get; private set; }

        void Awake() => _car = GetComponent<VehicleController>();

        void Update()
        {
            var t = _car.Telemetry;
            Rpm = t.Rpm; Rpm01 = t.Rpm01; SpeedKmh = t.SpeedKmh;
            EngineLoad = t.Throttle;
            TyreSlip = Mathf.Max(t.MaxForwardSlip, t.MaxSidewaysSlip);
            IsShifting = t.IsShifting; LimiterActive = t.LimiterActive;
        }
    }
}

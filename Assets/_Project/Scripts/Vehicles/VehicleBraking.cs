using UnityEngine;

namespace RealDrive.Vehicles
{
    /// <summary>Service brake with front/rear bias, rear handbrake and a standstill parking hold.</summary>
    public sealed class VehicleBraking
    {
        readonly CarDefinition _d;
        public VehicleBraking(CarDefinition definition) { _d = definition; }

        /// <summary>Brake torque per front wheel and per rear wheel (Nm).</summary>
        public void Compute(float brake, float handbrake, bool parkingHold, out float frontPerWheel, out float rearPerWheel)
        {
            brake = Mathf.Clamp01(brake);
            handbrake = Mathf.Clamp01(handbrake);
            float total = brake * _d.maxBrakeTorque;
            frontPerWheel = total * _d.brakeBias * 0.5f;
            rearPerWheel = total * (1f - _d.brakeBias) * 0.5f + handbrake * _d.handbrakeTorque * 0.5f;
            if (parkingHold)
            {
                frontPerWheel += _d.parkingHoldTorque;
                rearPerWheel += _d.parkingHoldTorque;
            }
        }
    }
}

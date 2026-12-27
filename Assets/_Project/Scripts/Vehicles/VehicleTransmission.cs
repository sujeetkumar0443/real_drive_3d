using UnityEngine;

namespace RealDrive.Vehicles
{
    /// <summary>
    /// Gearbox: gear -1 = reverse, 1..N forward. Automatic mode shifts on rpm (load dependent) with a minimum
    /// interval and hunting protection; manual mode only shifts on request. The clutch is open during a shift.
    /// </summary>
    public sealed class VehicleTransmission
    {
        const float EngageTime = 0.12f;

        readonly CarDefinition _d;
        float _shiftRemaining;
        float _sinceShift = 10f;

        public int Gear { get; private set; } = 1;
        public TransmissionMode Mode { get; set; }
        public bool IsShifting => _shiftRemaining > 0f;
        /// <summary>0 = open, 1 = fully engaged.</summary>
        public float Clutch { get; private set; } = 1f;
        public int GearCount => _d.gearRatios.Length;
        public float TotalRatio => _d.GetTotalRatio(Gear);
        public bool IsReverse => Gear == -1;

        public VehicleTransmission(CarDefinition definition)
        {
            _d = definition;
            Mode = definition.defaultTransmissionMode;
        }

        public void ToggleMode() => Mode = Mode == TransmissionMode.Automatic ? TransmissionMode.Manual : TransmissionMode.Automatic;

        /// <summary>Selects reverse or first gear (used by the pedal logic when the car is stopped).</summary>
        public void SetReverse(bool reverse)
        {
            if (reverse) { if (Gear != -1) BeginShift(-1, _d.shiftTime * 0.5f); }
            else if (Gear < 1) BeginShift(1, _d.shiftTime * 0.5f);
        }

        public bool ShiftUp()
        {
            if (IsShifting || Gear < 1 || Gear >= GearCount) return false;
            BeginShift(Gear + 1, _d.shiftTime);
            return true;
        }

        public bool ShiftDown()
        {
            if (IsShifting || Gear <= 1) return false;
            BeginShift(Gear - 1, _d.shiftTime);
            return true;
        }

        void BeginShift(int gear, float time)
        {
            Gear = gear;
            _shiftRemaining = Mathf.Max(0.01f, time);
            _sinceShift = 0f;
            Clutch = 0f;
        }

        public void Step(float dt, float engineRpm, float throttle)
        {
            _sinceShift += dt;
            if (_shiftRemaining > 0f)
            {
                _shiftRemaining -= dt;
                Clutch = 0f;
                return;
            }
            Clutch = Mathf.MoveTowards(Clutch, 1f, dt / EngageTime);
            if (Mode == TransmissionMode.Automatic && Gear >= 1) AutoShift(engineRpm, Mathf.Clamp01(throttle));
        }

        void AutoShift(float rpm, float throttle)
        {
            float up = Mathf.Lerp(_d.shiftUpRpm * 0.72f, _d.shiftUpRpm, throttle);
            float down = Mathf.Lerp(_d.shiftDownRpm, _d.shiftDownRpm * 1.5f, throttle);

            if (Gear < GearCount && rpm >= up && _sinceShift >= _d.minShiftInterval)
            {
                float predicted = rpm * _d.GetGearRatio(Gear + 1) / _d.GetGearRatio(Gear);
                if (predicted > down + 300f) { BeginShift(Gear + 1, _d.shiftTime); return; }
            }
            if (Gear > 1 && rpm <= down && _sinceShift >= _d.minShiftInterval * 0.5f)
            {
                float predicted = rpm * _d.GetGearRatio(Gear - 1) / _d.GetGearRatio(Gear);
                if (predicted < _d.redlineRpm * 0.95f) BeginShift(Gear - 1, _d.shiftTime);
            }
        }
    }
}

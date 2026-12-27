using UnityEngine;

namespace RealDrive.UI
{
    public enum IndicatorSide { Off = 0, Left = 1, Right = 2 }

    /// <summary>
    /// Indicator rules of the HUD pads (pure logic): a tap toggles that side and cancels the other one; the indicator cancels itself after the car has steered into the turn and then back to straight.
    /// The car (<see cref="RealDrive.Vehicles.VehicleController"/>) stays the owner of the real state; the HUD reads it and sends the same toggle commands as the keyboard.
    /// </summary>
    public sealed class IndicatorLogic
    {
        public const float TurnSteer = 0.35f, StraightSteer = 0.12f, TurnSeconds = 0.4f, StraightSeconds = 0.6f;

        public IndicatorSide Side { get; private set; }
        bool _turned; float _turnTime, _straightTime;

        /// <summary>Tap on a pad. The same side again switches it off, the other side replaces it.</summary>
        public static IndicatorSide Toggle(IndicatorSide current, IndicatorSide tapped) => current == tapped ? IndicatorSide.Off : tapped;

        public void Tap(IndicatorSide tapped) { Set(Toggle(Side, tapped)); }

        /// <summary>Follows the car's real state (keyboard Z / X / H changed it, a retry reset it).</summary>
        public void Set(IndicatorSide side) { if (side == Side) return; Side = side; _turned = false; _turnTime = _straightTime = 0f; }

        /// <summary>Per frame. Steering -1 (left) .. +1 (right). Returns true on the frame the indicator should switch itself off (the logic is then Off).</summary>
        public bool Step(float dt, float steering)
        {
            if (Side == IndicatorSide.Off) return false;
            float towards = Side == IndicatorSide.Left ? -steering : steering;   // positive = steering in the indicated direction
            if (!_turned)
            {
                _turnTime = towards >= TurnSteer ? _turnTime + dt : 0f;
                if (_turnTime >= TurnSeconds) { _turned = true; _straightTime = 0f; }
                return false;
            }
            _straightTime = Mathf.Abs(steering) <= StraightSteer ? _straightTime + dt : 0f;
            if (_straightTime < StraightSeconds) return false;
            Side = IndicatorSide.Off; _turned = false; _turnTime = _straightTime = 0f;
            return true;
        }

        public bool Turned => _turned;
    }
}

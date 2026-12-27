using RealDrive.Vehicles;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>Pure rules for the lamps of traffic and parked cars (unit-tested).</summary>
    public static class TrafficLamps
    {
        public const int BlinkingCars = 10;
        public const float SignalAhead = 35f, TurnAngle = 30f, FarPull = 0.08f;

        /// <summary>-1 left, +1 right, 0 none: on a turning connector, or within SignalAhead metres of one.</summary>
        public static int TurnSignal(Lane lane, Lane next, float toEnd)
        {
            if (lane == null) return 0;
            if (lane.isConnector) return TurnOf(lane);
            if (next == null || !next.isConnector || toEnd > SignalAhead) return 0;
            return TurnOf(next);
        }

        static int TurnOf(Lane connector)
        {
            Vector2 a = connector.DirectionAt(0f), b = connector.DirectionAt(connector.Length);
            float turn = Mathf.DeltaAngle(Mathf.Atan2(a.x, a.y) * Mathf.Rad2Deg, Mathf.Atan2(b.x, b.y) * Mathf.Rad2Deg);
            return Mathf.Abs(turn) < TurnAngle ? 0 : (turn > 0f ? 1 : -1);
        }

        /// <summary>A moving car: headlights and tail lamps at night, brake lamps when braking, its turn indicator, hazards after a hit.</summary>
        public static LampState State(bool dark, bool braking, int turn, bool hazards, bool blinkOn)
            => CarLampLogic.Make(dark, false, braking, false, turn < 0, turn > 0, hazards, blinkOn);

        /// <summary>A parked car: nothing by day, dim parking lamps at night.</summary>
        public static LampState Parked(bool dark) => new LampState { parking = dark };
    }
}

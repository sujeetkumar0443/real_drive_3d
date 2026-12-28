using System;
using RealDrive.Traffic;
using UnityEngine;

namespace RealDrive.Navigation
{
    /// <summary>
    /// GPS: owns the current route to the current target (pickup, then drop-off), tracks progress along it each frame (no allocation), re-routes when the car leaves the route
    /// (more than 25 m away for 2 s, 1.5 s cooldown; at once when the car was moved) and raises beep events 150 m and 40 m before a turn. Pure logic, no scene objects.
    /// </summary>
    public sealed class NavigationService
    {
        public const float OffRouteDistance = 25f, OffRouteSeconds = 2f, RerouteCooldown = 1.5f, FarBeep = 150f, NearBeep = 40f, DestinationAhead = 50f;

        /// <summary>A car that is this far (m) from where it was in the last update did not drive there, it was moved (put back on the road, test tools). At 120 mph and 10 pictures per second it drives 5 m.</summary>
        public const float JumpDistance = 30f;

        /// <summary>A car this far (m) above or below the route is on another road.</summary>
        public const float OffLevelHeight = 4f;

        readonly RoutePlanner _planner;
        public readonly NavRoute Route = new NavRoute();

        Vector2 _target; float _targetY;
        int _idx, _turnIdx, _hint; Vector2 _last; bool _hasLast;
        float _offTime, _lastAttempt = float.NegativeInfinity;
        int _beepTurn = -1, _beepStage;

        public bool HasTarget { get; private set; }
        /// <summary>Increases every time a new route is computed (visuals rebuild on change).</summary>
        public int Version { get; private set; }
        public int Reroutes { get; private set; }
        public int Attempts { get; private set; }
        public float Along { get; private set; }
        public float DistanceToTarget { get; private set; }
        public float OffRoute { get; private set; }
        public int NextTurnIndex { get; private set; } = -1;
        public float DistanceToNextTurn { get; private set; }
        public int ProgressIndex => _idx;
        /// <summary>1 = 150 m beep, 2 = 40 m beep.</summary>
        public event Action<int> Beep;
        public LaneGraphData Graph => _planner.Graph;

        public NavigationService(LaneGraphData graph) { _planner = new RoutePlanner(graph); }

        public RoutePlanner Planner => _planner;

        public TurnInfo? NextTurn => NextTurnIndex >= 0 ? Route.turns[NextTurnIndex] : (TurnInfo?)null;

        public void Clear() { HasTarget = false; Route.Clear(); NextTurnIndex = -1; DistanceToTarget = 0f; Version++; }

        /// <summary>New target (world position) and an immediate route from the car's pose.</summary>
        public bool SetTarget(Vector3 target, Vector3 position, Vector3 forward, float time = 0f)
        {
            _target = new Vector2(target.x, target.z); _targetY = target.y; HasTarget = true; _hasLast = false;
            return Compute(position, forward, time, true);
        }

        bool Compute(Vector3 position, Vector3 forward, float time, bool newTarget)
        {
            _lastAttempt = time; Attempts++;
            bool ok = _planner.Plan(new Vector2(position.x, position.z), new Vector2(forward.x, forward.z), _target, Route, position.y, _targetY);
            _idx = 0; _turnIdx = 0; _hint = 0; _offTime = 0f; Along = 0f; OffRoute = 0f;
            _beepTurn = -1; _beepStage = 0;
            DistanceToTarget = ok ? Route.Length : 0f;
            NextTurnIndex = -1;
            if (!newTarget) Reroutes++;
            Version++;
            if (ok) UpdateTurn();
            return ok;
        }

        /// <summary>Per frame: progress along the route, off-route detection and beeps. `time` is any monotonic clock (seconds).</summary>
        public void Update(Vector3 position, Vector3 forward, float dt, float time)
        {
            if (!HasTarget) return;
            // the progress below only looks near the last point: after a jump it would show the old turn until the off-route time is over
            var here = new Vector2(position.x, position.z); bool jumped = _hasLast && (here - _last).sqrMagnitude > JumpDistance * JumpDistance; _last = here; _hasLast = true;
            if (jumped) { Compute(position, forward, time, false); return; }
            if (!Route.Valid)
            {
                if (time - _lastAttempt >= RerouteCooldown) Compute(position, forward, time, false);
                return;
            }
            var pts = Route.points; int last = pts.Count - 1;
            Vector2 p = new Vector2(position.x, position.z);

            // advance / retreat the nearest point index (bounded steps)
            for (int k = 0; k < 12 && _idx < last && (p - pts[_idx + 1]).sqrMagnitude <= (p - pts[_idx]).sqrMagnitude; k++) _idx++;
            for (int k = 0; k < 12 && _idx > 0 && (p - pts[_idx - 1]).sqrMagnitude < (p - pts[_idx]).sqrMagnitude; k++) _idx--;

            // distance to the route (nearest of the two adjacent segments) and the distance travelled along it
            float best = float.MaxValue, along = Route.cum[_idx];
            for (int s = Mathf.Max(0, _idx - 1); s <= Mathf.Min(last - 1, _idx); s++)
            {
                Vector2 a = pts[s], ab = pts[s + 1] - a; float len2 = ab.sqrMagnitude;
                float t = len2 < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
                float d = (p - (a + ab * t)).magnitude;
                if (d < best) { best = d; along = Route.cum[s] + t * Mathf.Sqrt(len2); }
            }
            if (Route.HasHeights && UnityEngine.Mathf.Abs(position.y - Route.heights[_idx]) > OffLevelHeight) best = Mathf.Max(best, OffRouteDistance + 1f);   // on the road above or below the route
            OffRoute = best; Along = along; DistanceToTarget = Mathf.Max(0f, Route.Length - along);
            UpdateTurn();

            if (best > OffRouteDistance)
            {
                _offTime += dt;
                if (_offTime >= OffRouteSeconds && time - _lastAttempt >= RerouteCooldown) { Compute(position, forward, time, false); return; }
            }
            else _offTime = 0f;

            if (NextTurnIndex >= 0)
            {
                if (_beepTurn != NextTurnIndex) { _beepTurn = NextTurnIndex; _beepStage = DistanceToNextTurn < NearBeep ? 2 : (DistanceToNextTurn < FarBeep ? 1 : 0); }
                if (_beepStage < 1 && DistanceToNextTurn <= FarBeep) { _beepStage = 1; Beep?.Invoke(1); }
                if (_beepStage < 2 && DistanceToNextTurn <= NearBeep) { _beepStage = 2; Beep?.Invoke(2); }
            }
        }

        void UpdateTurn()
        {
            var turns = Route.turns;
            while (_turnIdx > 0 && turns[_turnIdx - 1].distance + 6f > Along) _turnIdx--;
            while (_turnIdx < turns.Count && turns[_turnIdx].distance + 6f < Along) _turnIdx++;
            NextTurnIndex = _turnIdx < turns.Count ? _turnIdx : -1;
            DistanceToNextTurn = NextTurnIndex >= 0 ? Mathf.Max(0f, turns[NextTurnIndex].distance - Along) : 0f;
        }
    }
}

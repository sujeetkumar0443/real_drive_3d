using RealDrive.World;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>Picks where a new traffic car may appear: on a road lane, inside the spawn ring around the player, outside the camera view, clear of the
    /// player and of other cars. Pure (random source and positions are passed in).</summary>
    public static class TrafficSpawnPlanner
    {
        /// <summary>Traffic never appears within this many metres of a water corridor (channel + banks, lake, beach).</summary>
        public const float WaterSpawnMargin = 30f;

        public struct Params
        {
            public float minRadius, maxRadius;       // distance from the player
            public float minCarGap;                  // to other cars
            public float minPlayerGap;
            public float halfFovDeg;                 // camera half field of view (use the horizontal one, plus a margin)
            public float endMargin;                  // keep this far from lane ends (junctions)
            public Vector2 ringA, ringB; public float ringRadius; public bool hasRingA, hasRingB;   // PROMPT_37: pickup / drop-off rings of the active mission stay free of new cars

            public static Params Default => new Params { minRadius = 40f, maxRadius = 220f, minCarGap = 16f, minPlayerGap = 40f, halfFovDeg = 56f, endMargin = 20f, ringRadius = 22f };
        }

        /// <summary>Whether a ground point is inside the camera's view cone (angle test; points close to the camera count as visible).</summary>
        public static bool InView(Vector2 point, Vector2 camPos, Vector2 camForward, float halfFovDeg, float nearDistance = 30f)
        {
            Vector2 d = point - camPos;
            float dist = d.magnitude;
            if (dist < nearDistance) return true;
            float cos = Vector2.Dot(d / dist, camForward.normalized);
            return cos > Mathf.Cos(halfFovDeg * Mathf.Deg2Rad);
        }

        public static bool IsValidSpot(Vector2 point, Vector2 player, Vector2 camPos, Vector2 camForward, Vector2[] others, int otherCount, in Params p)
        {
            float dp = Vector2.Distance(point, player);
            if (dp < p.minRadius || dp > p.maxRadius || dp < p.minPlayerGap) return false;
            if (MapTerrain.IsNearWater(point, WaterSpawnMargin)) return false;   // never on or near the river banks, bridges, lake or beach
            if (InView(point, camPos, camForward, p.halfFovDeg)) return false;
            if (p.hasRingA && Vector2.Distance(point, p.ringA) < p.ringRadius) return false;
            if (p.hasRingB && Vector2.Distance(point, p.ringB) < p.ringRadius) return false;
            return FreeOfCars(point, others, otherCount, p.minCarGap);
        }

        static bool FreeOfCars(Vector2 point, Vector2[] others, int otherCount, float gap)
        {
            for (int i = 0; i < otherCount; i++) if ((point - others[i]).sqrMagnitude < gap * gap) return false;
            return true;
        }

        /// <summary>PROMPT_58: free of other cars, water and the two mission rings, and not on top of the player. Where a car may appear in the picture is decided by <see cref="TrafficViewRules"/>.</summary>
        public static bool IsFree(Vector2 point, Vector2 player, Vector2[] others, int otherCount, bool hasA, Vector2 ringA, bool hasB, Vector2 ringB, in Params p)
        {
            if ((point - player).sqrMagnitude < TrafficViewRules.FillDistance * TrafficViewRules.FillDistance) return false;
            if (hasA && (point - ringA).sqrMagnitude < p.ringRadius * p.ringRadius) return false;
            if (hasB && (point - ringB).sqrMagnitude < p.ringRadius * p.ringRadius) return false;
            return !MapTerrain.IsNearWater(point, WaterSpawnMargin) && FreeOfCars(point, others, otherCount, p.minCarGap);
        }

        /// <summary>Tries random lanes/positions; returns false when none fits within `attempts`.</summary>
        public static bool TryPick(LaneGraphData graph, System.Random rng, Vector2 player, Vector2 camPos, Vector2 camForward,
                                   Vector2[] others, int otherCount, in Params p, out int laneId, out float s, int attempts = 24)
        {
            laneId = -1; s = 0f;
            int roadLanes = graph.lanes.Length;
            for (int a = 0; a < attempts; a++)
            {
                var lane = graph.lanes[rng.Next(roadLanes)];
                if (lane.isConnector) continue;
                float len = lane.Length;
                if (len < 2f * p.endMargin + 5f) continue;
                float pos = Mathf.Lerp(p.endMargin, len - p.endMargin, (float)rng.NextDouble());
                if (!IsValidSpot(lane.PointAt(pos), player, camPos, camForward, others, otherCount, p)) continue;
                laneId = lane.id; s = pos; return true;
            }
            return false;
        }
    }
}

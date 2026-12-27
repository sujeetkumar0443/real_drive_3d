using RealDrive.Traffic;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>PROMPT_63: the numbers of the car-sized box on the road: how wide, which direction, how high the ground is at its corners, and how the pin stays under the HUD. Worked out once per target; only <see cref="PinFit"/> runs per frame.</summary>
    public static class TaxiBox
    {
        public const float FullWidth = 3.8f, Length = 9f, MinWidth = 2.4f, Corner = 0.5f, Margin = 0.4f, Lift = 0.05f;
        /// <summary>How far the ground may differ from the road height before a hit counts as something else (a bridge above, a roof, a car).</summary>
        public const float LevelTolerance = 1.5f;

        /// <summary>3.8 m, or the lane (painted lane, and the space up to the kerb) when that is narrower.</summary>
        public static float WidthFor(RoadNetworkData net, int segment)
        {
            if (net == null || segment < 0 || segment >= net.segments.Count) return FullWidth;
            float w = net.WidthOf(segment), kerb = 2f * (w * 0.5f - net.LaneOffsetOf(segment)), lane = net.segments[segment].width >= RoadNetworkData.TwoLaneWidth ? w * 0.25f : w * 0.5f;
            return Mathf.Clamp(Mathf.Min(lane, kerb), MinWidth, FullWidth);
        }

        /// <summary>Direction of travel (yaw degrees) of the nearest road lane, and its road segment.</summary>
        public static bool Lane(LaneGraphData g, Vector3 p, out float heading, out int segment)
        {
            heading = 0f; segment = -1; if (g == null || !LevelRoadCheck.Locate(g, p, 12f, out int id, out _)) return false;
            var l = g.lanes[id]; var q = new Vector2(p.x, p.z); float at = 0f, best = float.MaxValue; for (float s = 0f; s <= l.Length; s += 0.5f) { float d = (l.PointAt(s) - q).sqrMagnitude; if (d < best) { best = d; at = s; } }
            var dir = l.DirectionAt(at); heading = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg; segment = l.segment; return true;
        }

        static readonly RaycastHit[] s_hits = new RaycastHit[24];

        /// <summary>Ground height under a point: the hit nearest to the expected height that is not a car or a person (no rigidbody), or the expected height.</summary>
        public static float GroundAt(Vector3 p, float expected)
        {
            int n = Physics.RaycastNonAlloc(new Vector3(p.x, expected + 4f, p.z), Vector3.down, s_hits, 8f, ~0, QueryTriggerInteraction.Ignore); float y = expected, best = LevelTolerance;
            for (int i = 0; i < n; i++) { var h = s_hits[i]; if (h.collider.attachedRigidbody != null || h.normal.y < 0.6f || h.collider is CharacterController) continue; float d = Mathf.Abs(h.point.y - expected); if (d < best) { best = d; y = h.point.y; } }
            return y;
        }

        /// <summary>Ground at the four corners and in the middle of both long sides, relative to `centre.y`: x = back, y = middle, z = front. `slope` = rise per metre in the driving direction, for the expected heights.</summary>
        public static void Heights(Vector3 centre, float heading, float width, out Vector3 left, out Vector3 right)
        {
            var turn = Quaternion.Euler(0f, heading, 0f); left = right = default; float inset = width * 0.5f - 0.15f;
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? -inset : inset; float mid = GroundAt(centre + turn * new Vector3(x, 0f, 0f), centre.y); float back = GroundAt(centre + turn * new Vector3(x, 0f, -Length * 0.5f), mid), front = GroundAt(centre + turn * new Vector3(x, 0f, Length * 0.5f), mid);
                var v = new Vector3(back, mid, front) - Vector3.one * centre.y; if (side == 0) left = v; else right = v;
            }
        }

        // ------------------------------------------------------------------ pin
        /// <summary>Share of the screen height: near as in the approved pictures (143 of 1080 pixels), at 150 m still 60 pixels.</summary>
        public const float PinNear = 0.132f, PinFar = 0.056f, PinGap = 0.014f, PinSmallest = 0.045f;
        public static float PinShare(float depth) => Mathf.Lerp(PinNear, PinFar, Mathf.InverseLerp(30f, 150f, depth));

        /// <summary>
        /// Where the pin goes on the screen (0 = bottom, 1 = top). `floor` = the lowest place for its foot (just above the box), `foot` = where it likes to be, `limit` = lower edge of the distance plate.
        /// Too high: it first comes down to the box, then it gets smaller. No room at all (rising road, far away): the smallest pin stands directly under the plate, in front of the box, so it is never missing. False: the box itself is above the screen.
        /// </summary>
        public static bool PinFit(float floor, float foot, float share, float limit, out float bottom, out float height)
        {
            float top = limit - PinGap; height = Mathf.Max(PinSmallest, Mathf.Min(share, top - floor)); bottom = Mathf.Min(Mathf.Max(floor, foot), top - height); return floor < 1f;
        }

        /// <summary>1 far away, 0 when the car stands in the box.</summary>
        public static float PinFade(float carDistance) => Mathf.InverseLerp(6.5f, 11f, carDistance);
        /// <summary>The box comes up softly between 260 m and 180 m, the pin between 450 m and 350 m.</summary>
        public static float BoxFade(float distance) => Mathf.InverseLerp(260f, 180f, distance);
        public static float PinFarFade(float distance) => Mathf.InverseLerp(450f, 350f, distance);
    }
}
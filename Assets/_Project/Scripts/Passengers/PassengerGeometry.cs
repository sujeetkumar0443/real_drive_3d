using RealDrive.World;
using UnityEngine;

namespace RealDrive.Passengers
{
    /// <summary>Where the passenger stands and where the seat and door are (pure maths, no scene access).</summary>
    public static class PassengerGeometry
    {
        public static Vector3 Right(float headingDeg) { float r = headingDeg * Mathf.Deg2Rad; return new Vector3(Mathf.Cos(r), 0f, -Mathf.Sin(r)); }
        public static Vector3 Forward(float headingDeg) { float r = headingDeg * Mathf.Deg2Rad; return new Vector3(Mathf.Sin(r), 0f, Mathf.Cos(r)); }

        /// <summary>Distance from the pickup lane point to the middle of the sidewalk on the kerb side (lane at half the half-width, sidewalk beyond the half-width).</summary>
        public static float KerbOffset(RoadNetworkData net, int segment)
        {
            if (net == null || segment < 0 || segment >= net.segments.Count) return 4f;
            if (net.segments[segment].width > 0f) return net.WidthOf(segment) * 0.5f - net.LaneOffsetOf(segment) + net.sidewalkWidth * 0.5f;   // traced road: from the lane to the middle of the footpath
            var kind = net.segments[segment].kind;
            float half = net.HalfWidth(kind);
            return half * 0.5f + (RoadNetworkData.HasSidewalk(kind) ? net.sidewalkWidth * 0.5f : 1.0f);
        }

        public static Vector3 SidewalkPoint(Vector3 lanePoint, float headingDeg, float kerbOffset) => lanePoint + Right(headingDeg) * kerbOffset;

        /// <summary>Distance of a flat point from the road centre line of a segment (straight or curved), by the dense centre line.</summary>
        public static float DistanceFromCentre(RoadNetworkData net, int segment, Vector3 p)
        {
            var line = net.Centerline(segment, 3f);
            float best = float.MaxValue;
            var pts = line.Points;
            Vector2 q = new Vector2(p.x, p.z);
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                Vector2 a = pts[i], b = pts[i + 1], ab = b - a;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(q - a, ab) / ab.sqrMagnitude) : 0f;
                best = Mathf.Min(best, (a + ab * t - q).magnitude);
            }
            return best;
        }
    }

    /// <summary>The rear passenger seat and the door of a car, fitted from the body bounds in the car's own space (see CrashDrive DriverSeat: uniform fit + lean so the head stays under the roof).</summary>
    public struct CarSeatFit
    {
        public Vector3 seatLocal;    // soles of the seated person, car space
        public Vector3 doorLocal;    // outside the door next to the seat, on the ground, car space
        public float fit;            // uniform scale of the person
        public float leanDeg;        // backward lean about the hips
        public float side;           // +1 = right of the car (kerb side in right-hand traffic)

        // Drive pose measured on the Humanoid models in Unity (metres, model space from the root): hips 0.63, head bone 1.44 (top of the head about 0.13 above), soles 0.11 above the root.
        public const float HipsRoot = 0.63f, HeadTopRoot = 1.57f, SoleRoot = 0.11f;
        public const float HipsUp = HipsRoot - SoleRoot, HeadTop = HeadTopRoot - SoleRoot;   // above the soles
        public const float MinFit = 0.85f, AbsoluteMinFit = 0.7f, RoofGap = 0.05f, MaxLean = 40f, MaxSink = 0.12f;   // very low cars: the soles may sink a hand under the body's underside (legs are hidden)

        /// <summary>The seat of a car: the one fitted to its real roof when it has been baked (<see cref="CarDoors.seatBaked"/>), otherwise the estimate from the body bounds.</summary>
        public static CarSeatFit For(Transform car, float side)
        {
            if (!CarBounds.Compute(car, out Bounds b)) b = new Bounds(new Vector3(0f, 0.75f, 0f), new Vector3(1.9f, 1.5f, 4.4f));
            var s = Compute(b, side); var d = car.GetComponent<CarDoors>(); if (d == null || !d.seatBaked) return s;
            s.seatLocal = new Vector3(Mathf.Sign(side) * d.seat.x, d.seat.y, d.seat.z); s.fit = d.seatFit; s.leanDeg = d.seatLean; return s;
        }

        /// <param name="bounds">Body bounds without the wheels, car space.</param>
        public static CarSeatFit Compute(Bounds bounds, float side = 1f)
        {
            float width = bounds.size.x, length = bounds.size.z, height = bounds.size.y;
            float x = side * width * 0.5f * 0.55f;
            float z = bounds.center.z - length * 0.12f;                   // behind the middle: rear bench
            float roof = bounds.max.y - 0.06f;
            // The lower legs are hidden while seated (bones scaled to zero), so the seat may sink toward the floor pan instead of tipping the person back:
            // soles at the normal floor, or lower when the roof is low, never more than MaxSink below the body's underside.
            float floorNormal = bounds.min.y + Mathf.Clamp(height * 0.12f, 0.1f, 0.3f);
            float floorMin = bounds.min.y - MaxSink;
            // prefer sinking to shrinking: the person is only scaled down (not below MinFit) when even the lowest floor leaves no room, and tips back (not past MaxLean) after that
            float fit = Mathf.Clamp((roof - RoofGap - floorMin) / HeadTop, MinFit, 1f);
            float floor = Mathf.Max(floorMin, Mathf.Min(floorNormal, roof - RoofGap - HeadTop * fit));
            float lean = 0f;
            for (; ; )
            {
                float excess = floor + HeadTop * fit - (roof - RoofGap);
                float arm = (HeadTop - HipsUp) * fit;
                lean = excess <= 0f ? 0f : Mathf.Acos(Mathf.Clamp01(1f - excess / arm)) * Mathf.Rad2Deg;
                if (lean <= MaxLean || fit <= AbsoluteMinFit + 1e-4f) break;
                fit = Mathf.Max(AbsoluteMinFit, fit - 0.02f);      // a very low roof: shrink a little more
                floor = Mathf.Max(floorMin, Mathf.Min(floorNormal, roof - RoofGap - HeadTop * fit));
            }
            if (lean > MaxLean) lean = MaxLean;
            return new CarSeatFit
            {
                seatLocal = new Vector3(x, floor, z), fit = fit, leanDeg = lean, side = side,
                doorLocal = new Vector3(side * (width * 0.5f + 0.7f), bounds.min.y, z + 0.1f),
            };
        }

        /// <summary>The height of the top of the head above the car's origin (for the "head under the roof" test).</summary>
        public float HeadTopY
        {
            get
            {
                float up = HipsUp * fit + (HeadTop - HipsUp) * fit * Mathf.Cos(leanDeg * Mathf.Deg2Rad);
                return seatLocal.y + up;
            }
        }
    }
}

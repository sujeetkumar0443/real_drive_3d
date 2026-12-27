using UnityEngine;

namespace RealDrive.Passengers
{
    /// <summary>The body bounds of a car in its own space (wheels, lamps and shadow proxies left out). Works on prefab assets too (reads mesh bounds, not renderer bounds).</summary>
    public static class CarBounds
    {
        public static bool Compute(Transform car, out Bounds bounds)
        {
            bool any = false; bounds = default;
            var filters = car.GetComponentsInChildren<MeshFilter>(true);
            foreach (var f in filters)
            {
                var r = f.GetComponent<MeshRenderer>();
                if (f.sharedMesh == null || r == null || !Counts(car, r)) continue;
                Add(car, f.transform, f.sharedMesh.bounds, ref bounds, ref any);
            }
            return any;
        }

        /// <summary>Does this renderer belong to the body (not a wheel, lamp, door panel, anchor or a seated passenger)?</summary>
        public static bool Counts(Transform car, Renderer r)
        {
            if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) return false;
            for (var t = r.transform; t != null && t != car; t = t.parent)
            {
                string n = t.name;
                if (n.StartsWith("Wheel") || n.StartsWith("WC_") || n.StartsWith("Anchor") || n.StartsWith("RotationMark") || n.IndexOf("Tyre", System.StringComparison.OrdinalIgnoreCase) >= 0 || n.StartsWith("Lights") || n.StartsWith("PassengerSeat") || n == "Doors") return false;
            }
            return true;
        }

        static void Add(Transform car, Transform t, Bounds local, ref Bounds acc, ref bool any)
        {
            var m = car.worldToLocalMatrix * t.localToWorldMatrix;
            Vector3 c = local.center, e = local.extents;
            for (int i = 0; i < 8; i++)
            {
                var p = m.MultiplyPoint3x4(c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z));
                if (!any) { acc = new Bounds(p, Vector3.zero); any = true; } else acc.Encapsulate(p);
            }
        }
    }
}

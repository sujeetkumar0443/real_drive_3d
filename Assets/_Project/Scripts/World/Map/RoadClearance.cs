using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>Distance field over the road network: how far a ground point is from the nearest road edge (sidewalk included).
    /// Used to keep buildings and props off the roads and to validate spawn points.</summary>
    public sealed class RoadClearance
    {
        struct Strip { public Polyline2D line; public float edge; public RoadKind kind; }
        struct Disc { public Vector2 c; public float r; }

        readonly List<Strip> _strips = new List<Strip>();
        readonly List<Disc> _discs = new List<Disc>();

        public RoadClearance(RoadNetworkData net)
        {
            for (int i = 0; i < net.segments.Count; i++)
            {
                var k = net.segments[i].kind;
                float edge = net.HalfWidth(k) + (RoadNetworkData.HasSidewalk(k) ? net.sidewalkWidth : 1.5f);
                _strips.Add(new Strip { line = net.Centerline(i, 4f), edge = edge, kind = k });
            }
            for (int n = 0; n < net.nodes.Count; n++)
            {
                int deg = net.Degree(n);
                float maxHalf = 0f;
                foreach (var s in net.segments) if (s.a == n || s.b == n) maxHalf = Mathf.Max(maxHalf, net.HalfWidth(s.kind));
                if (net.nodes[n].culDeSac) _discs.Add(new Disc { c = net.nodes[n].pos, r = Mathf.Max(maxHalf + 3.5f, 12f) + net.sidewalkWidth });
                else if (deg >= 3) _discs.Add(new Disc { c = net.nodes[n].pos, r = maxHalf + 7f + net.sidewalkWidth });
            }
        }

        /// <summary>Distance to the nearest road edge including sidewalk (negative when on the road or its sidewalk).</summary>
        public float Clearance(Vector2 p) => Clearance(p, out _, out _);

        public float Clearance(Vector2 p, out Vector2 roadDirection, out RoadKind kind)
        {
            float best = float.MaxValue; roadDirection = Vector2.right; kind = RoadKind.Street;
            foreach (var s in _strips)
            {
                float d = s.line.DistanceTo(p, out Vector2 dir) - s.edge;
                if (d < best) { best = d; roadDirection = dir; kind = s.kind; }
            }
            foreach (var d in _discs)
            {
                float v = Vector2.Distance(p, d.c) - d.r;
                if (v < best) best = v;
            }
            return best;
        }

        /// <summary>Distance from p to the nearest road centre line.</summary>
        public float DistanceToCenterline(Vector2 p)
        {
            float best = float.MaxValue;
            foreach (var s in _strips) best = Mathf.Min(best, s.line.DistanceTo(p));
            return best;
        }

        /// <summary>True when p lies on the asphalt of some road (not its sidewalk).</summary>
        public bool IsOnAsphalt(Vector2 p, RoadNetworkData net)
        {
            foreach (var s in _strips)
                if (s.line.DistanceTo(p) <= net.HalfWidth(s.kind)) return true;
            return false;
        }
    }
}

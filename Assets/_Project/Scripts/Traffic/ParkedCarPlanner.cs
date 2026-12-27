using System;
using System.Collections.Generic;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>One parked car: ground position, heading (degrees, 0 = +Z), which parked-fleet model and which palette colour.</summary>
    [Serializable]
    public struct ParkedCar { public Vector2 pos; public float yaw; public byte model, colour; [Tooltip("Ground height above the field's road height (0 on the flat map).")] public float y; }

    /// <summary>The body box of a parked-fleet model: width, length and the box centre relative to the model origin (right, ahead).</summary>
    [Serializable]
    public struct ParkedModel { public float width, length, side, ahead; }

    /// <summary>
    /// PROMPT_37 / 39: where parked cars stand. Pure and deterministic (road network + layout + model sizes + seed in, list out). Rules: in the parking strip at the kerb of street segments only
    /// (no highway, ring or lane), parallel to it and at least 0.3 m clear of the painted edge line, spaced from their real lengths plus 1.5 m or more, 16 m away from junctions, never within 14 m of
    /// a landmark / pickup / drop-off ring, never on a bridge or near water, no model repeated within 3 places; plus the free bays of the existing parking lots.
    /// </summary>
    public static class ParkedCarPlanner
    {
        public const float KerbGap = 0.02f;            // between the body and the kerb line
        public const float EdgeLineFromKerb = 2.3f;    // the kerb-side edge of the painted street edge line (MapTextureFactory)
        public const float LineClearance = 0.3f;
        public const float MaxWidth = EdgeLineFromKerb - LineClearance - KerbGap - 0.03f;   // wider models are not parked
        public const float MinGap = 1.5f, JunctionMargin = 16f, RingClearance = 14f, BridgeMargin = 8f, WaterMargin = 6f;

        public static List<ParkedCar> Plan(RoadNetworkData net, RoadGeometryResult roads, MapLayout layout, int seed, ParkedModel[] models, int paletteSize)
        {
            var list = new List<ParkedCar>();
            if (models == null || models.Length == 0) return list;
            var rng = new System.Random(seed * 7919 + 37);
            var bridges = MapBridges.Find(net);
            var rings = new List<Vector2>();
            foreach (var d in layout.destinations) rings.Add(new Vector2(d.drop.x, d.drop.z));
            foreach (var d in layout.pickups) rings.Add(new Vector2(d.drop.x, d.drop.z));
            var lines = new List<(Polyline2D line, float half, Vector2 min, Vector2 max)>();
            for (int i = 0; i < roads.centerlines.Count && i < net.segments.Count; i++)
            {
                Vector2 mn = new Vector2(float.MaxValue, float.MaxValue), mx = -mn;
                foreach (var q in roads.centerlines[i].Points) { mn = Vector2.Min(mn, q); mx = Vector2.Max(mx, q); }
                float h = net.HalfWidth(net.segments[i].kind);
                lines.Add((roads.centerlines[i], h, mn - Vector2.one * (h + 8f), mx + Vector2.one * (h + 8f)));
            }
            var grid = new Dictionary<long, List<Footprint>>();
            var near = new List<(Vector2 p, int model)>();

            bool Free(Vector2 p, in Footprint f, float margin)
            {
                foreach (var r in rings) if ((r - p).sqrMagnitude < RingClearance * RingClearance) return false;
                foreach (var b in bridges) if (b.Contains(p, BridgeMargin)) return false;
                if (MapTerrain.IsNearWater(p, WaterMargin)) return false;
                var big = f; big.hw += margin; big.hl += margin;
                int cx = Mathf.FloorToInt(p.x / 8f), cz = Mathf.FloorToInt(p.y / 8f);
                for (int x = cx - 1; x <= cx + 1; x++)
                    for (int z = cz - 1; z <= cz + 1; z++)
                        if (grid.TryGetValue(Key(x, z), out var l)) foreach (var q in l) if (Footprint.Penetration(big, q) > 0f) return false;
                return true;
            }
            // a model none of the 3 nearest parked cars uses
            int Pick(Vector2 p)
            {
                near.Clear();
                foreach (var c in list) if ((c.pos - p).sqrMagnitude < 40f * 40f) near.Add((c.pos, c.model));
                near.Sort((a, b) => (a.p - p).sqrMagnitude.CompareTo((b.p - p).sqrMagnitude));
                int start = rng.Next(models.Length);
                for (int k = 0; k < models.Length; k++)
                {
                    int m = (start + k) % models.Length; bool used = false;
                    for (int i = 0; i < near.Count && i < 3; i++) if (near[i].model == m) used = true;
                    if (!used) return m;
                }
                return start;
            }
            void Add(Vector2 p, float yaw, int model, in Footprint f)
            {
                int cx = Mathf.FloorToInt(f.c.x / 8f), cz = Mathf.FloorToInt(f.c.y / 8f);
                if (!grid.TryGetValue(Key(cx, cz), out var l)) grid[Key(cx, cz)] = l = new List<Footprint>();
                l.Add(f);
                list.Add(new ParkedCar { pos = p, yaw = yaw, model = (byte)model, colour = (byte)rng.Next(paletteSize) });
            }
            // no corner over the edge line's clearance on this road, and on no other road
            bool OffTheLane(in Footprint f)
            {
                var right = new Vector2(f.f.y, -f.f.x);
                for (int k = 0; k < 4; k++)
                {
                    var corner = f.c + f.f * (k < 2 ? f.hl : -f.hl) + right * (k % 2 == 0 ? f.hw : -f.hw);
                    foreach (var r in lines)
                    {
                        if (corner.x < r.min.x || corner.y < r.min.y || corner.x > r.max.x || corner.y > r.max.y) continue;
                        if (r.line.DistanceTo(corner) < r.half - EdgeLineFromKerb + LineClearance) return false;
                    }
                }
                return true;
            }

            // ---- kerbs ----
            for (int i = 0; i < net.segments.Count && i < roads.centerlines.Count; i++)
            {
                var seg = net.segments[i];
                if (seg.kind != RoadKind.Street) continue;
                var line = roads.centerlines[i];
                float s0 = roads.trimStart[i] + JunctionMargin, s1 = line.Length - roads.trimEnd[i] - JunctionMargin;
                if (s1 - s0 < 10f) continue;
                float half = net.HalfWidth(seg.kind);
                for (int side = -1; side <= 1; side += 2)
                {
                    float free = s0 + (float)rng.NextDouble() * 6f;       // first free arc length of this kerb
                    while (free < s1)
                    {
                        Vector2 at = line.PointAt(free);
                        float fill = Occupancy(DistrictMap.Of(at));
                        int m = Pick(at);
                        var size = models[m];
                        float s = free + size.length * 0.5f;
                        float gap = MinGap + (float)rng.NextDouble() * 9f;
                        if (s + size.length * 0.5f <= s1 && fill > 0f && rng.NextDouble() < fill)
                        {
                            Vector2 c = line.PointAt(s), t = line.SmoothTangentAt(s);
                            Vector2 right = new Vector2(t.y, -t.x);
                            Vector2 heading = side > 0 ? t : -t;          // right-hand traffic: the kerb car on the right faces the driving direction
                            float yaw = Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg;
                            Vector2 p = c + right * (side * (half - KerbGap - size.width * 0.5f - Mathf.Abs(size.side))) - heading * size.ahead;
                            var f = Footprint.Of(p, yaw, size.side, size.ahead, size.width, size.length);
                            if (OffTheLane(f) && Free(p, f, MinGap * 0.5f)) Add(p, yaw, m, f);
                        }
                        free += size.length + gap;
                    }
                }
            }

            // ---- the existing parking lots (asphalt lots 14 m deep with two rows of bays); the 1-3 box cars the layout generator already put in a lot are left alone ----
            foreach (var lot in layout.lots)
            {
                if (lot.kind != LotKind.Asphalt || Mathf.Abs(lot.size.y - 14f) > 0.01f) continue;
                float r = lot.yaw * Mathf.Deg2Rad;
                Vector2 n = new Vector2(Mathf.Sin(r), Mathf.Cos(r)), t2 = new Vector2(n.y, -n.x);
                int bays = Mathf.FloorToInt(lot.size.x / 2.7f);
                for (int bay = 0; bay < bays; bay++)
                    foreach (float row in new[] { -4.2f, 4.2f })
                    {
                        if (rng.NextDouble() > 0.6) continue;
                        Vector2 p = lot.center + t2 * ((bay - bays * 0.5f + 0.5f) * 2.7f) + n * row;
                        if (HasBoxCar(layout, p)) continue;
                        float yaw = lot.yaw + (row < 0f ? 0f : 180f);
                        int m = Pick(p);
                        var size = models[m];
                        var f = Footprint.Of(p, yaw, size.side, size.ahead, size.width, size.length);
                        if (Free(p, f, 0.2f)) Add(p, yaw, m, f);
                    }
            }
            return list;
        }

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>Chance that a kerb slot (every 9-18 m) holds a car.</summary>
        public static float Occupancy(District d)
        {
            switch (d)
            {
                case District.Downtown: return 0.60f;
                case District.Commercial: return 0.50f;
                case District.Residential: return 0.35f;
                case District.Industrial: return 0.15f;
                case District.Port: return 0.12f;
                default: return 0f;     // suburb, farm: empty verges
            }
        }

        static bool HasBoxCar(MapLayout layout, Vector2 p)
        {
            foreach (var d in layout.decor)
                if (Mathf.Abs(d.size.x - 1.75f) < 0.01f && Mathf.Abs(d.size.z - 4.1f) < 0.01f && new Vector2(d.pos.x - p.x, d.pos.z - p.y).sqrMagnitude < 9f) return true;
            return false;
        }
    }
}

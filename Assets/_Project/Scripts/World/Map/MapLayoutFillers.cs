using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>
    /// PROMPT_35 city polish: the small things that make empty ground read as a place. Front gardens with hedges and a driveway for houses, parking lots (bay lines and a few
    /// parked boxes) beside shops and offices, fenced yards around warehouses, factories and farm buildings, park paths and benches, plaza benches and planters, and a guarantee
    /// that the port has at least <see cref="MinPortWarehouses"/> warehouses. Everything is plain layout data (lots, decor boxes, fence runs) that the mesh builder merges per chunk,
    /// so it adds no draw calls. All parked cars and benches are simple PLACEHOLDER boxes. Deterministic: only the map seed feeds the random streams.
    /// </summary>
    public static partial class MapLayoutGenerator
    {
        public const int MinPortWarehouses = 3;
        /// <summary>Fillers stay this far (m) from every pickup / destination drop point so the drop zones stay clear.</summary>
        public const float FillerDropClearance = 10f;

        static readonly Color32 HedgeGreen = new Color32(48, 94, 44, 255), BayWhite = new Color32(232, 232, 226, 255), BenchWood = new Color32(126, 88, 54, 255),
            BenchIron = new Color32(58, 60, 66, 255), PlanterStone = new Color32(160, 156, 148, 255), PlanterGreen = new Color32(62, 112, 52, 255);
        static readonly Color32[] ParkedPaints =
        {
            new Color32(176, 40, 36, 255), new Color32(40, 70, 140, 255), new Color32(214, 214, 210, 255), new Color32(40, 42, 46, 255),
            new Color32(196, 160, 40, 255), new Color32(60, 110, 80, 255),
        };

        static void PlaceFillers(MapLayout l, RoadNetworkData net, MapSettings cfg, RoadClearance clr, BuildingGrid grid, int seed)
        {
            var rng = new System.Random(Hash(seed, 701, 3));
            EnsurePortWarehouses(l, cfg, clr, grid, seed);
            PlaceQuaySide(l, clr, grid, seed);
            int parking = 0, yards = 0;
            AddPocketPlazas(l, cfg, clr, grid, seed);
            int count = l.buildings.Count;           // fillers never add buildings after this point (the port guarantee ran before)
            for (int i = 0; i < count; i++)
            {
                var b = l.buildings[i];
                if (b.landmark != LandmarkId.None) continue;
                double r = rng.NextDouble(), r2 = rng.NextDouble();
                switch (b.style)
                {
                    case BuildingStyle.House:
                        if (r < 0.62) AddHouseGarden(l, b, clr, grid);
                        break;
                    case BuildingStyle.Shop:
                    case BuildingStyle.Office:
                        if (b.district == District.Commercial && parking < 26 && r < 0.55 && AddParkingLot(l, b, clr, cfg, grid, rng)) parking++;
                        break;
                    case BuildingStyle.Warehouse:
                    case BuildingStyle.Factory:
                        if ((b.district == District.Industrial || b.district == District.Port) && yards < 24 && r < 0.6 && AddFencedYard(l, i, b, clr, grid, 5f, true)) yards++;
                        break;
                    case BuildingStyle.Barn:
                    case BuildingStyle.Farmhouse:
                        if (yards < 40 && r < 0.7 && AddFencedYard(l, i, b, clr, grid, 9f, false)) yards++;
                        break;
                }
            }
        }

        // ---------------------------------------------------------------- helpers

        static bool NearDrop(MapLayout l, Vector2 p, float r)
        {
            float r2 = r * r;
            foreach (var d in l.destinations) { float dx = p.x - d.drop.x, dz = p.y - d.drop.z; if (dx * dx + dz * dz < r2) return true; }
            foreach (var d in l.pickups) { float dx = p.x - d.drop.x, dz = p.y - d.drop.z; if (dx * dx + dz * dz < r2) return true; }
            return false;
        }

        static Vector2 Dir(float yawDeg) { float r = yawDeg * Mathf.Deg2Rad; return new Vector2(Mathf.Sin(r), Mathf.Cos(r)); }
        static float YawOf(Vector2 d) => Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;

        /// <summary>Unit normal (world) and half extent of one wall of a building: 0 = +Z, 1 = +X(right), 2 = -Z, 3 = -X.</summary>
        static void Face(BuildingPlacement b, int face, out Vector2 n, out float ext, out Vector2 tangent, out float width)
        {
            Vector2 fwd = Dir(b.yaw), right = new Vector2(fwd.y, -fwd.x);
            switch (face & 3)
            {
                case 0: n = fwd; ext = b.size.y * 0.5f; tangent = right; width = b.size.x; break;
                case 1: n = right; ext = b.size.x * 0.5f; tangent = fwd; width = b.size.y; break;
                case 2: n = -fwd; ext = b.size.y * 0.5f; tangent = right; width = b.size.x; break;
                default: n = -right; ext = b.size.x * 0.5f; tangent = fwd; width = b.size.y; break;
            }
        }

        static bool OpenGround(MapLayout l, Vector2 p, RoadClearance clr, float minClear)
        {
            if (Wet(p, 3f) || clr.Clearance(p) < minClear || InDirt(l, p, 1f)) return false;
            return true;
        }

        /// <summary>True when the oriented rectangle overlaps no building except `skip` (-1 = none) and no reserved lot.</summary>
        static bool RectFree(MapLayout l, BuildingGrid grid, Vector2 centre, float yaw, Vector2 size, int skip, float gap)
        {
            var probe = new LotPlacement { center = centre, yaw = yaw, size = size };
            var c = new Vector2[4]; LotCorners(probe, c);
            var o = new Vector2[4];
            foreach (int idx in grid.Near(centre, Mathf.Max(size.x, size.y) + 50f))
            {
                if (idx == skip) continue;
                Corners(l.buildings[idx], o);
                if (Overlap(c, o, gap)) return false;
            }
            foreach (var res in l.reserved)
            {
                if ((res.center - centre).sqrMagnitude > 140f * 140f) continue;
                LotCorners(res, o);
                if (Overlap(c, o, 0.5f)) return false;
            }
            return true;
        }

        // ---------------------------------------------------------------- house gardens

        /// <summary>Hedge along the road side of a house with a driveway gap, short side returns and a concrete drive. The hedge never gets closer than 2.5 m to a road edge.</summary>
        static void AddHouseGarden(MapLayout l, BuildingPlacement b, RoadClearance clr, BuildingGrid grid)
        {
            Face(b, b.front, out Vector2 n, out float ext, out Vector2 t, out float width);
            Vector2 fp = b.center + n * ext;
            float cf = clr.Clearance(fp);
            float d = Mathf.Min(6.5f, cf - 2.6f);
            if (d < 3.2f) return;
            float half = width * 0.5f + 1.5f;
            Vector2 hc = fp + n * d;
            float hy = YawOf(t);
            // the gap (driveway) sits at +/-offset from the middle; the other side keeps a narrow path gap
            float gapC = (b.variant & 1) == 0 ? width * 0.25f : -width * 0.25f, gapW = 3.4f;
            Vector2 a0 = hc - t * half, a1 = hc + t * half;
            foreach (var pt in new[] { a0, a1, hc, fp + n * d * 0.5f })
                if (!OpenGround(l, pt, clr, 2.2f) || NearDrop(l, pt, FillerDropClearance)) return;
            void Seg(float s0, float s1)
            {
                float len = s1 - s0; if (len < 0.8f) return;
                Vector2 mid = hc + t * ((s0 + s1) * 0.5f);
                Box(l, new Vector3(mid.x, 0.05f, mid.y), new Vector3(0.7f, 0.9f, len), hy, HedgeGreen);
            }
            Seg(-half, gapC - gapW * 0.5f); Seg(gapC + gapW * 0.5f, half);
            // side returns from the wall corners to the hedge line
            foreach (float sgn in new[] { -1f, 1f })
            {
                Vector2 mid = fp + t * (sgn * half) + n * (d * 0.5f);
                Box(l, new Vector3(mid.x, 0.05f, mid.y), new Vector3(0.7f, 0.9f, d), YawOf(n), HedgeGreen);
            }
            // driveway from the gap to the wall
            Vector2 dc = fp + t * gapC + n * (d * 0.5f);
            l.lots.Add(new LotPlacement { center = dc, yaw = YawOf(n), size = new Vector2(gapW - 0.4f, d + 0.4f), kind = LotKind.Concrete });
        }

        // ---------------------------------------------------------------- parking lots

        static bool AddParkingLot(MapLayout l, BuildingPlacement b, RoadClearance clr, MapSettings cfg, BuildingGrid grid, System.Random rng)
        {
            // try the two long sides, then the back
            int[] order = { (b.front + 1) & 3, (b.front + 3) & 3, (b.front + 2) & 3 };
            foreach (int face in order)
            {
                Face(b, face, out Vector2 n, out float ext, out Vector2 t, out float width);
                float depth = 14f, len = Mathf.Clamp(width, 14f, 24f);
                Vector2 c = b.center + n * (ext + depth * 0.5f + 1.6f);
                // lot frame: x = along the wall tangent, y = away from the wall
                float yaw = YawOf(n);
                var size = new Vector2(len, depth);
                if (NearDrop(l, c, FillerDropClearance + 6f)) continue;
                if (!LotFits(l, c, yaw, size, clr, cfg, grid, 3f)) continue;
                l.lots.Add(new LotPlacement { center = c, yaw = yaw, size = size, kind = LotKind.Asphalt });
                l.reserved.Add(new LotPlacement { center = c, yaw = yaw, size = size, kind = LotKind.Asphalt });
                // lot-local frame: along = n (away from the wall), across = t. Bay lines run along n every 2.7 m across, in two rows (depth 14 = two bays of 5.2 m + aisle)
                int bays = Mathf.FloorToInt(len / 2.7f);
                for (int i = 0; i <= bays; i++)
                {
                    float off = (i - bays * 0.5f) * 2.7f;
                    foreach (float row in new[] { -4.2f, 4.2f })
                    {
                        Vector2 p = c + t * off + n * row;
                        Box(l, new Vector3(p.x, 0.06f, p.y), new Vector3(0.12f, 0.03f, 4.6f), yaw, BayWhite);
                    }
                }
                int cars = 1 + rng.Next(0, 3);
                for (int k = 0; k < cars; k++)
                {
                    int bay = rng.Next(0, Mathf.Max(1, bays));
                    float row = rng.NextDouble() < 0.5 ? -4.2f : 4.2f;
                    Vector2 p = c + t * ((bay - bays * 0.5f + 0.5f) * 2.7f) + n * row;
                    Color32 paint = ParkedPaints[rng.Next(ParkedPaints.Length)];
                    Box(l, new Vector3(p.x, 0.22f, p.y), new Vector3(1.75f, 0.65f, 4.1f), yaw, paint);                       // PLACEHOLDER parked car body
                    Box(l, new Vector3(p.x, 0.85f, p.y), new Vector3(1.55f, 0.55f, 2.1f), yaw, new Color32(40, 52, 64, 255));  // cabin
                }
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- fenced yards

        /// <summary>A fence around a building with `margin` metres of yard, a gate gap on the road side and (optionally) a gravel apron. Skipped when it would touch another building, a road or water.</summary>
        static bool AddFencedYard(MapLayout l, int index, BuildingPlacement b, RoadClearance clr, BuildingGrid grid, float margin, bool apron)
        {
            var size = b.size + new Vector2(margin * 2f, margin * 2f);
            float hx = size.x * 0.5f, hz = size.y * 0.5f;
            Vector2 fwd = Dir(b.yaw), right = new Vector2(fwd.y, -fwd.x);
            Vector2 C(float x, float z) => b.center + right * x + fwd * z;
            var probes = new[] { C(-hx, -hz), C(hx, -hz), C(hx, hz), C(-hx, hz), C(0f, -hz), C(0f, hz), C(-hx, 0f), C(hx, 0f) };
            foreach (var p in probes) if (!OpenGround(l, p, clr, 3.5f) || NearDrop(l, p, FillerDropClearance)) return false;
            if (!RectFree(l, grid, b.center, b.yaw, size, index, 1f)) return false;
            // gate on the wall that faces the road
            Face(b, b.front, out Vector2 n, out _, out _, out _);
            int gate = b.front & 3;
            void Side(Vector2 a, Vector2 e, bool gap)
            {
                if (!gap) { l.fences.Add(new RunPlacement { a = a, b = e }); return; }
                Vector2 mid = (a + e) * 0.5f, dir = (e - a).normalized;
                float gw = Mathf.Min(10f, (e - a).magnitude * 0.4f);
                l.fences.Add(new RunPlacement { a = a, b = mid - dir * gw * 0.5f });
                l.fences.Add(new RunPlacement { a = mid + dir * gw * 0.5f, b = e });
            }
            Side(C(-hx, hz), C(hx, hz), gate == 0);       // +Z wall
            Side(C(hx, hz), C(hx, -hz), gate == 1);       // +X wall
            Side(C(hx, -hz), C(-hx, -hz), gate == 2);     // -Z wall
            Side(C(-hx, -hz), C(-hx, hz), gate == 3);     // -X wall
            if (apron)
            {
                var lot = new LotPlacement { center = b.center, yaw = b.yaw, size = size - new Vector2(1f, 1f), kind = LotKind.Gravel };
                l.lots.Add(lot); l.reserved.Add(lot);
            }
            return true;
        }

        // ---------------------------------------------------------------- port

        /// <summary>The port must read as a port: at least <see cref="MinPortWarehouses"/> warehouses. If the random pass produced fewer, more are placed on a deterministic scan of the port district.</summary>
        static void EnsurePortWarehouses(MapLayout l, MapSettings cfg, RoadClearance clr, BuildingGrid grid, int seed)
        {
            int have = 0;
            foreach (var b in l.buildings) if (b.district == District.Port && b.style == BuildingStyle.Warehouse) have++;
            if (have >= MinPortWarehouses + 1) return;
            var rng = new System.Random(Hash(seed, 703, 5));
            var cands = new List<Vector2>();
            for (float z = -MapBounds; z <= MapBounds; z += 18f)
                for (float x = -MapBounds; x <= MapBounds; x += 18f)
                    if (DistrictMap.Of(x, z) == District.Port) cands.Add(new Vector2(x, z));
            // deterministic shuffle
            for (int i = cands.Count - 1; i > 0; i--) { int j = rng.Next(0, i + 1); var tmp = cands[i]; cands[i] = cands[j]; cands[j] = tmp; }
            foreach (var c in cands)
            {
                if (have >= MinPortWarehouses + 1) break;
                var b = MakeBuilding(District.Port, c, 0.1, rng.NextDouble(), rng.NextDouble(), rng.NextDouble(), rng.NextDouble(), rng.Next(0, 1000), l, grid);
                clr.Clearance(c, out Vector2 dir, out _);
                b.yaw = YawOf(dir);
                if (!BuildingFits(l, b, clr, cfg, grid)) continue;
                b.front = FrontFace(b, clr);
                AddBuildingTo(l, grid, b);
                have++;
            }
        }


        // ---------------------------------------------------------------- quay side: warehouses and container stacks next to the cranes

        /// <summary>The strip between the quay and the west highway: three to four warehouses with long sides along the quay, and container stacks on the quay itself between the cranes.</summary>
        static void PlaceQuaySide(MapLayout l, RoadClearance clr, BuildingGrid grid, int seed)
        {
            var rng = new System.Random(Hash(seed, 705, 9));
            float[] zs = { -300f, -190f, -60f, 70f, 170f, 270f };
            int placed = 0;
            foreach (float z0 in zs)
            {
                if (placed >= 4) break;
                float length = Mathf.Lerp(30f, 40f, (float)rng.NextDouble()), depth = Mathf.Lerp(15f, 18f, (float)rng.NextDouble());
                var c = new Vector2(-729f, z0);
                var size = new Vector2(depth, length);     // yaw 0: local x = across (towards the quay), local z = along the quay
                var corners = new[] { c + new Vector2(-depth * 0.5f, -length * 0.5f), c + new Vector2(depth * 0.5f, -length * 0.5f), c + new Vector2(depth * 0.5f, length * 0.5f), c + new Vector2(-depth * 0.5f, length * 0.5f), c };
                bool ok = true;
                foreach (var p in corners) if (!OpenGround(l, p, clr, 3.5f) || NearDrop(l, p, FillerDropClearance + 4f)) { ok = false; break; }
                if (!ok || !RectFree(l, grid, c, 0f, size, -1, 2f)) continue;
                var b = new BuildingPlacement
                {
                    center = c, yaw = 90f, size = new Vector2(length, depth), height = Mathf.Lerp(7.5f, 9.5f, (float)rng.NextDouble()), type = BuildingType.Low, district = District.Port,
                    style = BuildingStyle.Warehouse, roof = RoofKind.Shed, wall = MetalWalls[rng.Next(MetalWalls.Length)], accent = MetalRoof, variant = rng.Next(0, 1000),
                };
                b.front = 0;
                // yaw 90: local +Z faces +X (the quay); that wall gets the big doors
                AddBuildingTo(l, grid, b);
                placed++;
            }
            // container stacks on the quay (x -751 and -748.5), between the five cranes (cranes stand at z = -240 + 120 i, +/- 9 m)
            foreach (float z0 in new[] { -180f, -60f, 60f, 180f })
                foreach (float x in new[] { -751.5f, -748.8f })
                    for (int k = 0; k < 3; k++)
                    {
                        float z = z0 + (k - 1) * 12.8f;
                        if (NearDrop(l, new Vector2(x, z), 6f)) continue;
                        int stack = 1 + rng.Next(0, 3);
                        for (int s = 0; s < stack; s++)
                            Box(l, new Vector3(x, 0.05f + s * 2.6f, z), new Vector3(2.44f, 2.6f, 12.2f), 0f, ContainerColours[rng.Next(ContainerColours.Length)]);
                    }
        }

        // ---------------------------------------------------------------- pocket plazas on empty downtown / commercial blocks

        static void AddPocketPlazas(MapLayout l, MapSettings cfg, RoadClearance clr, BuildingGrid grid, int seed)
        {
            float cell = cfg.lotSize;
            int n = Mathf.FloorToInt(MapBounds * 2f / cell);
            float start = -n * cell * 0.5f;
            int made = 0;
            for (int iz = 0; iz < n && made < 14; iz++)
                for (int ix = 0; ix < n && made < 14; ix++)
                {
                    Vector2 c = new Vector2(start + (ix + 0.5f) * cell, start + (iz + 0.5f) * cell);
                    var d = DistrictMap.Of(c);
                    if (d != District.Downtown && d != District.Commercial) continue;
                    if (clr.Clearance(c) < 16f || Wet(c, 20f) || InDirt(l, c, 10f) || NearDrop(l, c, 24f)) continue;
                    var size = new Vector2(24f, 24f);
                    if (!RectFree(l, grid, c, 0f, size + new Vector2(8f, 8f), -1, 1f)) continue;
                    var lot = new LotPlacement { center = c, yaw = 0f, size = size, kind = LotKind.Concrete };
                    l.lots.Add(lot); l.reserved.Add(new LotPlacement { center = c, yaw = 0f, size = size + new Vector2(4f, 4f), kind = LotKind.Concrete });
                    AddPlazaFurniture(l, c, 8.5f, 10.5f);
                    foreach (var o in new[] { new Vector2(-7f, -7f), new Vector2(7f, 7f) }) l.trees.Add(new TreePlacement { pos = new Vector3(c.x + o.x, 0.045f, c.y + o.y), yaw = 0f, scale = 1f, variant = (made + (int)o.x) & 1 });
                    made++;
                }
        }

        // ---------------------------------------------------------------- parks and plazas

        static void Bench(MapLayout l, Vector2 pos, float yaw)
        {
            Vector2 fwd = Dir(yaw), right = new Vector2(fwd.y, -fwd.x);
            Vector2 back = pos - fwd * 0.22f;
            Box(l, new Vector3(pos.x, 0.42f, pos.y), new Vector3(1.8f, 0.1f, 0.5f), yaw, BenchWood);       // seat
            Box(l, new Vector3(back.x, 0.55f, back.y), new Vector3(1.8f, 0.5f, 0.08f), yaw, BenchWood);    // back rest
            foreach (float s in new[] { -0.75f, 0.75f })
            {
                Vector2 lp = pos + right * s;
                Box(l, new Vector3(lp.x, 0.0f, lp.y), new Vector3(0.1f, 0.42f, 0.45f), yaw, BenchIron);
            }
        }

        static void Planter(MapLayout l, Vector2 pos)
        {
            Box(l, new Vector3(pos.x, 0.0f, pos.y), new Vector3(1.8f, 0.6f, 1.8f), 0f, PlanterStone);
            Box(l, new Vector3(pos.x, 0.6f, pos.y), new Vector3(1.5f, 0.55f, 1.5f), 0f, PlanterGreen);
        }

        /// <summary>A park cell (already reserved): two crossing concrete paths, four benches facing the crossing and a small flower bed in the middle.</summary>
        static void AddParkFurniture(MapLayout l, Vector2 c)
        {
            l.lots.Add(new LotPlacement { center = c, yaw = 0f, size = new Vector2(2.4f, 28f), kind = LotKind.Concrete });
            l.lots.Add(new LotPlacement { center = c, yaw = 0f, size = new Vector2(28f, 2.4f), kind = LotKind.Concrete });
            l.lots.Add(new LotPlacement { center = c, yaw = 0f, size = new Vector2(6f, 6f), kind = LotKind.Concrete });
            Bench(l, c + new Vector2(2.6f, 5.5f), 270f); Bench(l, c + new Vector2(-2.6f, -5.5f), 90f);
            Bench(l, c + new Vector2(5.5f, -2.6f), 0f); Bench(l, c + new Vector2(-5.5f, 2.6f), 180f);
            Box(l, new Vector3(c.x, 0.04f, c.y), new Vector3(2.4f, 0.4f, 2.4f), 0f, PlanterGreen);
        }

        /// <summary>Benches and corner planters around a downtown plaza (the plaza itself, trees and fountain exist already).</summary>
        static void AddPlazaFurniture(MapLayout l, Vector2 c, float bench = 11.5f, float planter = 13f)
        {
            Bench(l, c + new Vector2(0f, bench), 180f); Bench(l, c + new Vector2(0f, -bench), 0f);
            Bench(l, c + new Vector2(bench, 0f), 270f); Bench(l, c + new Vector2(-bench, 0f), 90f);
            foreach (var o in new[] { new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(-1f, 1f), new Vector2(1f, 1f) }) Planter(l, c + o * planter);
        }
    }
}

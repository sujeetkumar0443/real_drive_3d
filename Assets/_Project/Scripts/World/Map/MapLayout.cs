using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    public enum BuildingType { Low = 0, Mid = 1, Tall = 2 }
    public enum SignKind
    {
        Stop = 0, NoExit, Bus, Speed30, Speed50, Oak, Pine, Maple, Elm, Cedar, Birch, CityCentre, Highway, Exit1,
        // PROMPT_34: landmark name signs (two lines) and shop signs
        Hotel, Office, Home, Factory, Hospital, Mall, ShopCafe, ShopMarket, ShopBank, ShopPizza, DropRing, Count
    }

    /// <summary>The look of a building (PROMPT_34): decides the facade, the roof and the details the mesh builder adds.</summary>
    public enum BuildingStyle { House = 0, Apartment, Shop, Office, Tower, Warehouse, Factory, Barn, Farmhouse, Landmark }
    public enum RoofKind { Flat = 0, Hip, Gable, Shed }
    public enum LandmarkId { None = 0, Hotel, Office, Home, Factory, Hospital, Mall }

    public struct BuildingPlacement
    {
        public Vector2 center; public float yaw; public Vector2 size; public float height;
        public BuildingType type; public Color32 wall; public int variant;
        public District district; public BuildingStyle style; public RoofKind roof; public Color32 accent; public LandmarkId landmark;
        /// <summary>Which wall faces the nearest road: 0 = +Z (forward), 1 = +X (right), 2 = -Z, 3 = -X (in the building's own frame).</summary>
        public byte front;
        public int Floors(float floorHeight) => Mathf.Max(1, Mathf.RoundToInt(height / floorHeight));
    }

    /// <summary>A flat painted area on the ground: parking lot, driveway, plaza, helipad pad, rail bed. Kind decides the layer / colour.</summary>
    public enum LotKind { Asphalt = 0, Concrete, Gravel }
    public struct LotPlacement { public Vector2 center; public float yaw; public Vector2 size; public LotKind kind; }

    /// <summary>One small decor piece merged into the static props of its chunk (container, crane part, chimney, silo, rail, fence post...).</summary>
    public enum DecorShape { Box = 0, Cylinder = 1 }
    public struct DecorPlacement { public Vector3 pos; public Vector3 size; public float yaw; public Color32 color; public DecorShape shape; }

    /// <summary>A drop-off place of a landmark: a named destination with a clear ring on the ground beside the road.</summary>
    public struct DestinationPlacement
    {
        public string id, displayName; public int mapId; public District district; public LandmarkId landmark;
        public Vector3 drop; public float heading; public Vector2 buildingCenter; public int segment;
    }

    public struct TreePlacement { public Vector3 pos; public float yaw; public float scale; public int variant; }
    public struct LampPlacement { public Vector3 pos; public float yaw; }
    public struct ConePlacement { public Vector3 pos; }
    public struct SignPlacement { public Vector3 pos; public float yaw; public SignKind kind; public bool onBusStop; }
    public struct BusStopPlacement { public Vector3 pos; public float yaw; }
    public struct RunPlacement { public Vector2 a, b; public float y; }
    public struct DirtPatchPlacement { public string name; public Vector2 center; public Vector2 size; }
    public struct SpawnPlacement { public string name; public Vector3 pos; public float yaw; }

    /// <summary>All placed things of the map as plain data (no GameObjects). Produced deterministically from network + settings + seed.</summary>
    public sealed class MapLayout
    {
        public readonly List<BuildingPlacement> buildings = new List<BuildingPlacement>();
        public readonly List<TreePlacement> trees = new List<TreePlacement>();
        public readonly List<LampPlacement> lamps = new List<LampPlacement>();
        public readonly List<ConePlacement> cones = new List<ConePlacement>();
        public readonly List<SignPlacement> signs = new List<SignPlacement>();
        public readonly List<BusStopPlacement> busStops = new List<BusStopPlacement>();
        public readonly List<RunPlacement> fences = new List<RunPlacement>();
        public readonly List<RunPlacement> barriers = new List<RunPlacement>();
        public readonly List<DirtPatchPlacement> dirtPatches = new List<DirtPatchPlacement>();
        public readonly List<SpawnPlacement> spawns = new List<SpawnPlacement>();
        public readonly List<LotPlacement> lots = new List<LotPlacement>();
        public readonly List<DecorPlacement> decor = new List<DecorPlacement>();
        public readonly List<DestinationPlacement> destinations = new List<DestinationPlacement>();
        /// <summary>Named pickup stops (not landmarks): a lane point beside the kerb near a named place.</summary>
        public readonly List<DestinationPlacement> pickups = new List<DestinationPlacement>();
        /// <summary>Oriented rectangles kept free of random buildings and trees (landmark lots, plazas).</summary>
        public readonly List<LotPlacement> reserved = new List<LotPlacement>();

        public int ContentHash()
        {
            unchecked
            {
                int h = 29;
                int R(float v) => Mathf.RoundToInt(v * 100f);
                foreach (var b in buildings) { h = h * 31 + R(b.center.x); h = h * 31 + R(b.center.y); h = h * 31 + R(b.yaw); h = h * 31 + R(b.height); h = h * 31 + R(b.size.x) + (int)b.type + b.wall.r + (int)b.style * 7 + (int)b.roof * 13 + (int)b.landmark * 17; }
                foreach (var d in decor) { h = h * 31 + R(d.pos.x); h = h * 31 + R(d.pos.z); h = h * 31 + R(d.size.y); }
                foreach (var d in destinations) { h = h * 31 + R(d.drop.x); h = h * 31 + R(d.drop.z); h = h * 31 + d.mapId; }
                foreach (var d in pickups) { h = h * 31 + R(d.drop.x); h = h * 31 + R(d.drop.z); h = h * 31 + d.mapId; }
                foreach (var lt in lots) { h = h * 31 + R(lt.center.x); h = h * 31 + R(lt.center.y); }
                foreach (var t in trees) { h = h * 31 + R(t.pos.x); h = h * 31 + R(t.pos.z); h = h * 31 + R(t.scale); }
                foreach (var l in lamps) { h = h * 31 + R(l.pos.x); h = h * 31 + R(l.pos.z); }
                foreach (var c in cones) { h = h * 31 + R(c.pos.x); h = h * 31 + R(c.pos.z); }
                foreach (var s in signs) { h = h * 31 + R(s.pos.x); h = h * 31 + R(s.pos.z); h = h * 31 + (int)s.kind; }
                foreach (var b in busStops) { h = h * 31 + R(b.pos.x); h = h * 31 + R(b.pos.z); }
                foreach (var f in fences) { h = h * 31 + R(f.a.x); h = h * 31 + R(f.b.y); }
                foreach (var f in barriers) { h = h * 31 + R(f.a.x); h = h * 31 + R(f.b.y); }
                foreach (var s in spawns) { h = h * 31 + R(s.pos.x); h = h * 31 + R(s.pos.z); h = h * 31 + R(s.yaw); }
                return h;
            }
        }
    }

    /// <summary>
    /// Deterministic layout of buildings, trees, lamps, cones, barriers, fences, signs, bus stops, dirt patches and
    /// spawn points. All randomness comes from per-cell / per-category System.Random streams seeded from the map seed.
    /// </summary>
    public static partial class MapLayoutGenerator
    {
        static readonly SignKind[] StreetNames = { SignKind.Oak, SignKind.Pine, SignKind.Maple, SignKind.Elm, SignKind.Cedar, SignKind.Birch };

        static readonly Color32[] LowWalls =
        {
            new Color32(214, 196, 168, 255), new Color32(196, 128, 104, 255), new Color32(222, 214, 190, 255),
            new Color32(168, 180, 164, 255), new Color32(208, 168, 120, 255), new Color32(188, 188, 196, 255),
        };
        static readonly Color32[] MidWalls =
        {
            new Color32(176, 168, 160, 255), new Color32(150, 120, 104, 255), new Color32(190, 184, 170, 255),
            new Color32(132, 146, 160, 255), new Color32(168, 150, 124, 255), new Color32(120, 126, 134, 255),
        };
        static readonly Color32[] TallWalls =
        {
            new Color32(120, 140, 160, 255), new Color32(96, 112, 128, 255), new Color32(150, 156, 164, 255),
            new Color32(104, 120, 112, 255), new Color32(172, 164, 148, 255), new Color32(84, 94, 108, 255),
        };

        static int Hash(int a, int b, int c)
        {
            unchecked { int h = a * 73856093 ^ b * 19349663 ^ c * 83492791; h ^= h >> 13; h *= 1274126177; h ^= h >> 16; return h; }
        }

        public static MapLayout Generate(RoadNetworkData net, MapSettings cfg, RoadGeometryResult geo, int seed)
        {
            var layout = new MapLayout();
            var clearance = new RoadClearance(net);
            PlaceDirtPatches(layout);
            PlaceFarmFields(layout, clearance);
            var grid = new BuildingGrid();
            PlaceFixedDecor(layout, seed);
            PlaceLandmarks(layout, net, cfg, clearance, grid, seed);
            PlacePickups(layout, net, cfg);
            PlaceBuildings(layout, net, cfg, clearance, grid, seed);
            PlaceDistrictDecor(layout, net, cfg, clearance, grid, seed);
            PlaceFillers(layout, net, cfg, clearance, grid, seed);      // PROMPT_35: gardens, parking lots, fenced yards, port warehouses
            PlaceLampsAndStreetTrees(layout, net, cfg, geo, seed);
            PlaceFencesBarriersCones(layout, net, cfg);
            PlaceBusStops(layout, net, cfg, geo, seed);
            PlaceSigns(layout, net, cfg, geo, seed);
            PlaceForest(layout, net, cfg, clearance, grid, seed);
            PlaceSpawns(layout, net, cfg);
            ClearDropZones(layout);
            ApplyWaterExclusion(layout);
            return layout;
        }

        // ---------------------------------------------------------------- water exclusion (river corridor, lake, beach / sea)

        /// <summary>Margins (m) kept clear around the water corridors (corridor = channel + banks).</summary>
        public const float BuildingWaterMargin = 8f, TreeWaterMargin = 3f, PropWaterMargin = 2f;

        static bool Wet(Vector2 p, float margin) => MapTerrain.InWaterCorridor(p, margin);

        /// <summary>Removes (or clips) every prop that would stand in the river corridor, the lake or the sea. Buildings are handled while they are placed.</summary>
        static void ApplyWaterExclusion(MapLayout l)
        {
            l.trees.RemoveAll(t => Wet(new Vector2(t.pos.x, t.pos.z), TreeWaterMargin));
            l.lamps.RemoveAll(m => Wet(new Vector2(m.pos.x, m.pos.z), PropWaterMargin));
            l.cones.RemoveAll(m => Wet(new Vector2(m.pos.x, m.pos.z), PropWaterMargin));
            l.signs.RemoveAll(m => Wet(new Vector2(m.pos.x, m.pos.z), PropWaterMargin));
            l.busStops.RemoveAll(m => Wet(new Vector2(m.pos.x, m.pos.z), PropWaterMargin));
            Clip(l.barriers); Clip(l.fences);
        }

        static void Clip(List<RunPlacement> runs)
        {
            var result = new List<RunPlacement>();
            foreach (var r in runs)
            {
                float len = (r.b - r.a).magnitude;
                if (len < 0.01f) continue;
                Vector2 dir = (r.b - r.a) / len;
                const float step = 1f;
                float start = -1f;
                for (float s = 0f; s <= len + 0.001f; s += step)
                {
                    bool wet = Wet(r.a + dir * Mathf.Min(s, len), PropWaterMargin);
                    if (!wet && start < 0f) start = s;
                    if ((wet || s + step > len) && start >= 0f)
                    {
                        float end = wet ? s - step : len;
                        if (end - start > 1f) result.Add(new RunPlacement { a = r.a + dir * start, b = r.a + dir * end, y = r.y });
                        start = -1f;
                    }
                }
            }
            runs.Clear(); runs.AddRange(result);
        }

        // ---------------------------------------------------------------- dirt

        static void PlaceDirtPatches(MapLayout l)
        {
            l.dirtPatches.Add(new DirtPatchPlacement { name = "ConstructionYard", center = new Vector2(-322f, 0f), size = new Vector2(90f, 110f) });
            l.dirtPatches.Add(new DirtPatchPlacement { name = "EastField", center = new Vector2(452f, 0f), size = new Vector2(36f, 300f) });
            l.dirtPatches.Add(new DirtPatchPlacement { name = "SouthPasture", center = new Vector2(0f, -445f), size = new Vector2(240f, 36f) });
        }

        static bool InDirt(MapLayout l, Vector2 p, float margin)
        {
            foreach (var d in l.dirtPatches)
                if (Mathf.Abs(p.x - d.center.x) < d.size.x * 0.5f + margin && Mathf.Abs(p.y - d.center.y) < d.size.y * 0.5f + margin) return true;
            return false;
        }

        // ---------------------------------------------------------------- buildings

        static void Corners(BuildingPlacement b, Vector2[] outC)
        {
            float r = b.yaw * Mathf.Deg2Rad;
            Vector2 fwd = new Vector2(Mathf.Sin(r), Mathf.Cos(r)), right = new Vector2(fwd.y, -fwd.x);
            Vector2 hx = right * (b.size.x * 0.5f), hz = fwd * (b.size.y * 0.5f);
            outC[0] = b.center + hx + hz; outC[1] = b.center - hx + hz; outC[2] = b.center - hx - hz; outC[3] = b.center + hx - hz;
        }

        static bool BuildingFits(MapLayout l, BuildingPlacement b, RoadClearance clr, MapSettings cfg, BuildingGrid grid, float extra = 0f, bool checkReserved = true)
        {
            var c = new Vector2[4]; Corners(b, c);
            float need = cfg.buildingSetback + extra;
            if (Wet(b.center, BuildingWaterMargin)) return false;
            foreach (var p in c)
            {
                if (Mathf.Abs(p.x) > MapBounds || Mathf.Abs(p.y) > MapBounds) return false;
                if (Wet(p, BuildingWaterMargin)) return false;
                if (clr.Clearance(p) < need) return false;
                if (InDirt(l, p, 6f)) return false;
            }
            for (int i = 0; i < 4; i++)
            {
                Vector2 mid = (c[i] + c[(i + 1) % 4]) * 0.5f;
                if (clr.Clearance(mid) < need) return false;
                if (Wet(mid, BuildingWaterMargin)) return false;
            }
            if (clr.Clearance(b.center) < need) return false;
            if (checkReserved)
            {
                var o2 = new Vector2[4];
                foreach (var r in l.reserved)
                {
                    if ((r.center - b.center).sqrMagnitude > 90f * 90f) continue;
                    LotCorners(r, o2);
                    if (Overlap(c, o2, 1f)) return false;
                }
            }
            // overlap with already placed buildings (SAT on oriented boxes, with a 1.5 m gap)
            var o = new Vector2[4];
            foreach (int idx in grid.Near(b.center, 60f))
            {
                var other = l.buildings[idx];
                if ((other.center - b.center).sqrMagnitude > 60f * 60f) continue;
                Corners(other, o);
                if (Overlap(c, o, 1.5f)) return false;
            }
            return true;
        }

        public const float MapBounds = 716f;

        static void LotCorners(LotPlacement lot, Vector2[] outC)
        {
            float r = lot.yaw * Mathf.Deg2Rad;
            Vector2 fwd = new Vector2(Mathf.Sin(r), Mathf.Cos(r)), right = new Vector2(fwd.y, -fwd.x);
            Vector2 hx = right * (lot.size.x * 0.5f), hz = fwd * (lot.size.y * 0.5f);
            outC[0] = lot.center + hx + hz; outC[1] = lot.center - hx + hz; outC[2] = lot.center - hx - hz; outC[3] = lot.center + hx - hz;
        }

        static bool Overlap(Vector2[] a, Vector2[] b, float gap)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                var poly = pass == 0 ? a : b;
                for (int i = 0; i < 2; i++)
                {
                    Vector2 e = poly[i + 1] - poly[i];
                    Vector2 axis = new Vector2(-e.y, e.x).normalized;
                    Project(a, axis, out float amin, out float amax);
                    Project(b, axis, out float bmin, out float bmax);
                    if (amax + gap < bmin || bmax + gap < amin) return false;
                }
            }
            return true;
        }

        static void Project(Vector2[] pts, Vector2 axis, out float min, out float max)
        {
            min = float.MaxValue; max = float.MinValue;
            foreach (var p in pts) { float d = Vector2.Dot(p, axis); min = Mathf.Min(min, d); max = Mathf.Max(max, d); }
        }

        // ---------------------------------------------------------------- lamps + street trees

        static void PlaceLampsAndStreetTrees(MapLayout l, RoadNetworkData net, MapSettings cfg, RoadGeometryResult geo, int seed)
        {
            var rng = new System.Random(Hash(seed, 101, 5));
            for (int i = 0; i < net.segments.Count; i++)
            {
                var seg = net.segments[i];
                var line = geo.centerlines[i];
                float half = net.HalfWidth(seg.kind);
                bool sidewalk = RoadNetworkData.HasSidewalk(seg.kind);
                float spacing = sidewalk ? cfg.lampSpacing : cfg.lampSpacing * 1.7f;
                float margin = geo.trimStart[i] + 6f, marginEnd = geo.trimEnd[i] + 6f;
                float y = sidewalk ? cfg.roadHeight + cfg.curbHeight : 0f;
                int k = 0;
                for (float s = margin + spacing * 0.5f; s < line.Length - marginEnd; s += spacing, k++)
                {
                    Vector2 c = line.PointAt(s), t = line.SmoothTangentAt(s), nrm = new Vector2(-t.y, t.x);
                    float side = (k & 1) == 0 ? 1f : -1f;
                    float off = sidewalk ? half + net.sidewalkWidth * 0.5f + 0.2f : half + 2.0f;
                    Vector2 p = c + nrm * side * off;
                    Vector2 toRoad = -nrm * side;
                    l.lamps.Add(new LampPlacement { pos = new Vector3(p.x, y, p.y), yaw = Mathf.Atan2(toRoad.x, toRoad.y) * Mathf.Rad2Deg });
                }
                if (!sidewalk) continue;
                // street trees on the sidewalk, between the lamps
                k = 0;
                for (float s = margin + cfg.treeSpacing * 0.5f + 7f; s < line.Length - marginEnd; s += cfg.treeSpacing, k++)
                {
                    Vector2 c = line.PointAt(s), t = line.SmoothTangentAt(s), nrm = new Vector2(-t.y, t.x);
                    float side = (k & 1) == 0 ? -1f : 1f;
                    Vector2 p = c + nrm * side * (half + net.sidewalkWidth - 0.9f);
                    if (NearLamp(l, p, 3.0f)) continue;
                    if (rng.NextDouble() < 0.18) continue;
                    l.trees.Add(new TreePlacement
                    {
                        pos = new Vector3(p.x, cfg.roadHeight + cfg.curbHeight, p.y),
                        yaw = (float)rng.NextDouble() * 360f, scale = Mathf.Lerp(0.8f, 1.1f, (float)rng.NextDouble()), variant = rng.Next(0, 3)
                    });
                }
            }
        }

        static bool NearLamp(MapLayout l, Vector2 p, float r)
        {
            foreach (var m in l.lamps)
                if ((new Vector2(m.pos.x, m.pos.z) - p).sqrMagnitude < r * r) return true;
            return false;
        }

        // ---------------------------------------------------------------- fences, barriers, cones

        static void AddFenceRect(MapLayout l, DirtPatchPlacement d, float gapWidth, int gapSide)
        {
            float x0 = d.center.x - d.size.x * 0.5f - 0.6f, x1 = d.center.x + d.size.x * 0.5f + 0.6f;
            float z0 = d.center.y - d.size.y * 0.5f - 0.6f, z1 = d.center.y + d.size.y * 0.5f + 0.6f;
            void Side(Vector2 a, Vector2 b, bool gap)
            {
                if (!gap) { l.fences.Add(new RunPlacement { a = a, b = b }); return; }
                Vector2 mid = (a + b) * 0.5f, dir = (b - a).normalized;
                l.fences.Add(new RunPlacement { a = a, b = mid - dir * gapWidth * 0.5f });
                l.fences.Add(new RunPlacement { a = mid + dir * gapWidth * 0.5f, b = b });
            }
            Side(new Vector2(x0, z0), new Vector2(x1, z0), gapSide == 0);   // south
            Side(new Vector2(x1, z0), new Vector2(x1, z1), gapSide == 1);   // east
            Side(new Vector2(x1, z1), new Vector2(x0, z1), gapSide == 2);   // north
            Side(new Vector2(x0, z1), new Vector2(x0, z0), gapSide == 3);   // west
        }

        static void PlaceFencesBarriersCones(MapLayout l, RoadNetworkData net, MapSettings cfg)
        {
            // fences: gate towards the nearest road
            AddFenceRect(l, l.dirtPatches[0], 14f, 1);   // yard: gate on the east side (towards the city)
            AddFenceRect(l, l.dirtPatches[1], 14f, 3);   // east field: gate on the west side (towards the ring)
            AddFenceRect(l, l.dirtPatches[2], 16f, 2);   // pasture: gate on the north side (towards the highway)

            // highway jersey barriers on both sides, with gaps at the two junctions (x = +-120)
            float hz = -RoadNetworkFactory.RingHalf, off = net.HalfWidth(RoadKind.Highway) + 1.6f;
            float[][] southRuns = { new[] { -240f, -134f }, new[] { -106f, 106f }, new[] { 134f, 240f } };
            foreach (var r in southRuns) l.barriers.Add(new RunPlacement { a = new Vector2(r[0], hz - off), b = new Vector2(r[1], hz - off) });
            foreach (var r in southRuns) l.barriers.Add(new RunPlacement { a = new Vector2(r[0], hz + off), b = new Vector2(r[1], hz + off) });

            // construction yard: barrier line in front of the yard (with the gate gap) and cones along the gate and inside
            var yard = l.dirtPatches[0];
            float bx = yard.center.x + yard.size.x * 0.5f + 4f;
            l.barriers.Add(new RunPlacement { a = new Vector2(bx, -52f), b = new Vector2(bx, -12f), y = 0f });
            l.barriers.Add(new RunPlacement { a = new Vector2(bx, 12f), b = new Vector2(bx, 52f), y = 0f });
            for (float z = -10f; z <= 10f; z += 5f) l.cones.Add(new ConePlacement { pos = new Vector3(bx, 0f, z) });
            var rng = new System.Random(Hash(net.seed, 303, 9));
            for (int i = 0; i < 18; i++)
            {
                float x = yard.center.x + Mathf.Lerp(-32f, 32f, (float)rng.NextDouble()), z = yard.center.y + Mathf.Lerp(-42f, 42f, (float)rng.NextDouble());
                l.cones.Add(new ConePlacement { pos = new Vector3(x, 0.02f, z) });
            }
            // highway lane-shift taper on the shoulder
            for (int i = 0; i < 8; i++)
                l.cones.Add(new ConePlacement { pos = new Vector3(-90f + i * 4f, 0f, hz + net.HalfWidth(RoadKind.Highway) + 0.9f - i * 0.1f) });
        }

        // ---------------------------------------------------------------- bus stops

        static void PlaceBusStops(MapLayout l, RoadNetworkData net, MapSettings cfg, RoadGeometryResult geo, int seed)
        {
            var rng = new System.Random(Hash(seed, 202, 3));
            var candidates = new List<int>();
            for (int i = 0; i < net.segments.Count; i++)
            {
                var s = net.segments[i];
                if (s.kind != RoadKind.Street || s.curved) continue;
                if (Mathf.Abs(net.nodes[s.a].pos.x) > 260f || Mathf.Abs(net.nodes[s.a].pos.y) > 260f) continue;   // city grid only
                if (Mathf.Abs(net.nodes[s.b].pos.x) > 260f || Mathf.Abs(net.nodes[s.b].pos.y) > 260f) continue;
                candidates.Add(i);
            }
            for (int n = 0; n < 7 && candidates.Count > 0; n++)
            {
                int idx = rng.Next(0, candidates.Count);
                int seg = candidates[idx]; candidates.RemoveAt(idx);
                var line = geo.centerlines[seg];
                float s = line.Length * 0.5f + Mathf.Lerp(-10f, 10f, (float)rng.NextDouble());
                Vector2 c = line.PointAt(s), t = line.TangentAt(s), nrm = new Vector2(-t.y, t.x);
                float side = rng.NextDouble() < 0.5 ? 1f : -1f;
                float half = net.HalfWidth(RoadKind.Street);
                Vector2 p = c + nrm * side * (half + net.sidewalkWidth * 0.5f + 0.3f);
                Vector2 faceRoad = -nrm * side;
                if (NearLamp(l, p, 5f)) p += t * 6f;
                float y = cfg.roadHeight + cfg.curbHeight;
                l.busStops.Add(new BusStopPlacement { pos = new Vector3(p.x, y, p.y), yaw = SnapYaw(faceRoad) });
                // BUS sign on a pole just beyond the shelter
                Vector2 sp = p + t * 4.2f;
                l.signs.Add(new SignPlacement { pos = new Vector3(sp.x, y, sp.y), yaw = Mathf.Atan2(-t.x, -t.y) * Mathf.Rad2Deg, kind = SignKind.Bus, onBusStop = true });
            }
        }

        static float SnapYaw(Vector2 dir) => Mathf.Round(Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg / 90f) * 90f;

        // ---------------------------------------------------------------- signs

        static void PlaceSigns(MapLayout l, RoadNetworkData net, MapSettings cfg, RoadGeometryResult geo, int seed)
        {
            float yTop = cfg.roadHeight + cfg.curbHeight;
            int count = 0;
            foreach (var j in geo.junctions)
            {
                if (j.arms.Count < 3 || j.cornerSpots.Count == 0) continue;
                if (Mathf.Abs(j.pos.x) > 260f || Mathf.Abs(j.pos.y) > 260f) continue;
                int h = Mathf.Abs(Hash(seed, j.node, 77));
                var spot = j.cornerSpots[h % j.cornerSpots.Count];
                // the panel faces along the street it names (towards approaching traffic)
                var arm = j.arms[h % j.arms.Count];
                l.signs.Add(new SignPlacement
                {
                    pos = new Vector3(spot.Key.x, yTop, spot.Key.y),
                    yaw = Mathf.Atan2(arm.dir.x, arm.dir.y) * Mathf.Rad2Deg + 90f,
                    kind = StreetNames[(h >> 3) % StreetNames.Length]
                });
                count++;
            }
            // stop signs where spokes meet the ring (approach side, right-hand kerb)
            foreach (var j in geo.junctions)
            {
                if (j.arms.Count != 3) continue;
                foreach (var a in j.arms)
                {
                    if (a.kind != RoadKind.Street) continue;
                    bool ringNode = false;
                    foreach (var o in j.arms) if (o.kind == RoadKind.Ring || o.kind == RoadKind.Highway) ringNode = true;
                    if (!ringNode) continue;
                    Vector2 heading = -a.dir;
                    Vector2 right = new Vector2(heading.y, -heading.x);
                    Vector2 p = a.line.PointAt(a.trim + 5f) + right * (a.half + net.sidewalkWidth * 0.5f);
                    l.signs.Add(new SignPlacement { pos = new Vector3(p.x, yTop, p.y), yaw = Mathf.Atan2(a.dir.x, a.dir.y) * Mathf.Rad2Deg, kind = SignKind.Stop });
                }
            }
            // speed limits on streets, roadside signs on the highway, cul-de-sac warning
            AddRoadside(l, net, geo, new Vector2(0f, 0f), new Vector2(0f, 120f), 25f, +1, SignKind.Speed30, yTop);
            AddRoadside(l, net, geo, new Vector2(-240f, 0f), new Vector2(-240f, 120f), 90f, -1, SignKind.Speed30, yTop);
            AddRoadside(l, net, geo, new Vector2(120f, -240f), new Vector2(240f, -240f), 40f, +1, SignKind.Speed30, yTop);
            AddRoadside(l, net, geo, new Vector2(-250f, -400f), new Vector2(-120f, -400f), 30f, -1, SignKind.Speed50, 0f);
            AddRoadside(l, net, geo, new Vector2(-250f, -400f), new Vector2(-120f, -400f), 100f, -1, SignKind.Exit1, 0f);
            AddRoadside(l, net, geo, new Vector2(120f, -400f), new Vector2(250f, -400f), 60f, -1, SignKind.CityCentre, 0f);
            AddRoadside(l, net, geo, new Vector2(-120f, -400f), new Vector2(120f, -400f), 120f, -1, SignKind.Highway, 0f);
            AddRoadside(l, net, geo, new Vector2(-240f, -240f), new Vector2(-302f, -302f), 22f, +1, SignKind.NoExit, yTop);
        }

        /// <summary>Places a sign on the right-hand side (side = +1 right of travel a->b, -1 left) at distance s along the segment joining the two nodes.</summary>
        static void AddRoadside(MapLayout l, RoadNetworkData net, RoadGeometryResult geo, Vector2 a, Vector2 b, float s, int side, SignKind kind, float y)
        {
            int idx = FindSegment(net, a, b, out bool reversed);
            if (idx < 0) return;
            var line = geo.centerlines[idx];
            float dist = reversed ? line.Length - s : s;
            Vector2 c = line.PointAt(dist), t = (b - a).normalized, right = new Vector2(t.y, -t.x);
            float half = net.HalfWidth(net.segments[idx].kind);
            float off = half + (RoadNetworkData.HasSidewalk(net.segments[idx].kind) ? net.sidewalkWidth * 0.5f : 2.6f);
            Vector2 p = c + right * side * off;
            l.signs.Add(new SignPlacement { pos = new Vector3(p.x, y, p.y), yaw = Mathf.Atan2(-t.x, -t.y) * Mathf.Rad2Deg, kind = kind });
        }

        public static int FindSegment(RoadNetworkData net, Vector2 a, Vector2 b, out bool reversed)
        {
            reversed = false;
            for (int i = 0; i < net.segments.Count; i++)
            {
                var s = net.segments[i];
                Vector2 pa = net.nodes[s.a].pos, pb = net.nodes[s.b].pos;
                if ((pa - a).sqrMagnitude < 4f && (pb - b).sqrMagnitude < 4f) return i;
                if ((pb - a).sqrMagnitude < 4f && (pa - b).sqrMagnitude < 4f) { reversed = true; return i; }
            }
            return -1;
        }

        // ---------------------------------------------------------------- forest

        static void PlaceForest(MapLayout l, RoadNetworkData net, MapSettings cfg, RoadClearance clr, BuildingGrid grid, int seed)
        {
            var rng = new System.Random(Hash(seed, 404, 11));
            var seen = new Dictionary<long, bool>();
            long Key(Vector2 p) => ((long)Mathf.FloorToInt(p.x / 6f) << 32) ^ (uint)Mathf.FloorToInt(p.y / 6f);
            foreach (var t in l.trees) seen[Key(new Vector2(t.pos.x, t.pos.z))] = true;
            var corners = new Vector2[4];
            int accepted = 0, target = cfg.forestTreeCount * 3;
            const float Reach = 900f;
            for (int attempt = 0; attempt < target * 40 && accepted < target; attempt++)
            {
                Vector2 p = new Vector2(Mathf.Lerp(-Reach, Reach, (float)rng.NextDouble()), Mathf.Lerp(-Reach, Reach, (float)rng.NextDouble()));
                float cheb = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y));
                double roll = rng.NextDouble();
                float scale = Mathf.Lerp(0.8f, 1.5f, (float)rng.NextDouble());
                int variant = rng.Next(0, 3);
                float yaw = (float)rng.NextDouble() * 360f;
                double accept;
                if (cheb > MapTerrain.CoreHalf)
                {
                    // the foothills: forest on the lower slopes towards the mountains (north and east), nothing out in the sea
                    if (p.x < 0f && p.y < 0f) continue;
                    if (cheb > 880f) continue;
                    accept = 0.9;
                }
                else
                {
                    switch (DistrictMap.Of(p))
                    {
                        case District.Residential: accept = cheb > 640f ? 0.85 : 0.30; break;
                        case District.Suburb: accept = 0.45; break;
                        case District.Farm: accept = 0.05; break;
                        case District.Commercial: accept = 0.05; break;
                        case District.Industrial: accept = 0.06; break;
                        case District.Port: accept = 0.03; break;
                        default: accept = 0.02; break;
                    }
                    if (cheb > 700f && (p.x > 0f || p.y > 0f)) accept = 1.0;          // forest belt in front of the mountains
                }
                if (roll > accept) continue;
                if (clr.Clearance(p) < 5f) continue;
                if (InDirt(l, p, 3f)) continue;
                if (seen.ContainsKey(Key(p))) continue;
                float y = cheb > MapTerrain.CoreHalf ? MapTerrain.Height(p.x, p.y, net.seed) : 0f;
                if (cheb > MapTerrain.CoreHalf && (y < 0.3f || MapTerrain.Slope(p.x, p.y, net.seed, 3f) > 0.55f)) continue;
                bool blocked = false;
                var tiny = new[] { p + new Vector2(-1.5f, -1.5f), p + new Vector2(1.5f, -1.5f), p + new Vector2(1.5f, 1.5f), p + new Vector2(-1.5f, 1.5f) };
                foreach (int idx in grid.Near(p, 40f))
                {
                    var b = l.buildings[idx];
                    if ((b.center - p).sqrMagnitude > 40f * 40f) continue;
                    Corners(b, corners);
                    if (Overlap(corners, tiny, 1.0f)) { blocked = true; break; }
                }
                if (blocked) continue;
                foreach (var r in l.reserved)
                {
                    if ((r.center - p).sqrMagnitude > 90f * 90f) continue;
                    LotCorners(r, corners);
                    if (Overlap(corners, tiny, 0.5f)) { blocked = true; break; }
                }
                if (blocked) continue;
                seen[Key(p)] = true;
                l.trees.Add(new TreePlacement { pos = new Vector3(p.x, y, p.y), yaw = yaw, scale = scale, variant = variant });
                accepted++;
            }
        }

        // ---------------------------------------------------------------- spawn points

        static void AddRoadSpawn(MapLayout l, RoadNetworkData net, string name, Vector2 a, Vector2 b, float s, float laneOffsetFraction, float y)
        {
            int idx = FindSegment(net, a, b, out bool reversed);
            if (idx < 0) { Debug.LogWarning($"[MapLayout] spawn '{name}': no segment {a}->{b}"); return; }
            var line = net.Centerline(idx, 3f);
            float dist = reversed ? line.Length - s : s;
            Vector2 c = line.PointAt(dist), t = line.SmoothTangentAt(dist);
            if (reversed) t = -t;
            Vector2 right = new Vector2(t.y, -t.x);
            float half = net.HalfWidth(net.segments[idx].kind);
            Vector2 p = c + right * half * laneOffsetFraction;
            l.spawns.Add(new SpawnPlacement { name = name, pos = new Vector3(p.x, y, p.y), yaw = Mathf.Atan2(t.x, t.y) * Mathf.Rad2Deg });
        }

        static void PlaceSpawns(MapLayout l, RoadNetworkData net, MapSettings cfg)
        {
            float y = cfg.roadHeight;
            AddRoadSpawn(l, net, "City Centre", new Vector2(0f, 0f), new Vector2(0f, 120f), 40f, 0.5f, y);
            AddRoadSpawn(l, net, "Downtown West", new Vector2(-120f, 0f), new Vector2(-240f, 0f), 50f, 0.5f, y);
            AddRoadSpawn(l, net, "Suburb East", new Vector2(240f, 120f), new Vector2(400f, 120f), 60f, 0.5f, y);
            AddRoadSpawn(l, net, "Highway Start", new Vector2(-250f, -400f), new Vector2(-120f, -400f), 14f, 0.5f, y);
            AddRoadSpawn(l, net, "Ring North", new Vector2(250f, 400f), new Vector2(120f, 400f), 40f, 0.5f, y);
            AddRoadSpawn(l, net, "Cul-de-sac", new Vector2(-240f, -240f), new Vector2(-302f, -302f), 30f, 0.5f, y);
            var yard = l.dirtPatches[0];
            l.spawns.Add(new SpawnPlacement { name = "Construction Yard (dirt)", pos = new Vector3(yard.center.x - 10f, 0.02f, yard.center.y - 25f), yaw = 90f });
        }
    }
}

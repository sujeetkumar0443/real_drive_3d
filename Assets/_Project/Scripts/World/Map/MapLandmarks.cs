using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>A point beside a straight road: where the road is, which way the building side points and where the kerb-side lane (the drop-off / pickup lane) runs.</summary>
    public struct RoadFrontage
    {
        public int segment;
        public Vector2 roadPoint;      // on the centre line
        public Vector2 along;          // unit direction a -> b
        public Vector2 toBuilding;     // unit normal pointing to the building side
        public float half;             // half road width
        public float edge;             // centre line to the outer edge of the sidewalk
        public Vector2 lanePoint;      // centre of the lane next to the building (the right-hand lane for traffic that passes it)
        public float laneHeading;      // heading (yaw degrees) of the traffic in that lane
    }

    public static partial class MapLayoutGenerator
    {
        /// <summary>Frontage on the straight road a -> b at arc length s (from a), side +1 = right of a -> b, -1 = left. False when there is no such straight segment.</summary>
        public static bool TryFrontage(RoadNetworkData net, Vector2 a, Vector2 b, float s, int side, out RoadFrontage f)
        {
            f = default;
            int idx = FindSegment(net, a, b, out bool reversed);
            if (idx < 0 || net.segments[idx].curved) return false;
            var line = net.Centerline(idx, 3f);
            float dist = reversed ? line.Length - s : s;
            if (dist < 0f || dist > line.Length) return false;
            Vector2 t = (b - a).normalized, right = new Vector2(t.y, -t.x);
            var kind = net.segments[idx].kind;
            f.segment = idx; f.roadPoint = line.PointAt(dist); f.along = t; f.toBuilding = right * side;
            f.half = net.HalfWidth(kind);
            f.edge = f.half + (RoadNetworkData.HasSidewalk(kind) ? net.sidewalkWidth : 1.5f);
            f.lanePoint = f.roadPoint + f.toBuilding * (f.half * 0.5f);
            Vector2 travel = side > 0 ? t : -t;
            f.laneHeading = Mathf.Atan2(travel.x, travel.y) * Mathf.Rad2Deg;
            return true;
        }

        sealed class LandmarkSpec
        {
            public LandmarkId id; public string key, name; public SignKind sign; public District district;
            public Vector2 a, b; public float s; public int side;
            public float width, depth, height;    // main building footprint (width along the road, depth away from it) and height
            public float frontLot;                // open ground between the sidewalk and the building (parking, plaza, driveway)
        }

        // Where the landmarks stand (road, distance from its first node, side) and how big they are. Search shifts s a little when the first choice does not fit.
        static readonly LandmarkSpec[] Landmarks =
        {
            new LandmarkSpec { id = LandmarkId.Hotel, key = "hotel", name = "GRAND HOTEL", sign = SignKind.Hotel, district = District.Downtown,
                a = new Vector2(-120f, 120f), b = new Vector2(0f, 120f), s = 60f, side = -1, width = 46f, depth = 30f, height = 80f, frontLot = 10f },
            new LandmarkSpec { id = LandmarkId.Office, key = "office", name = "SKY OFFICE", sign = SignKind.Office, district = District.Downtown,
                a = new Vector2(120f, -120f), b = new Vector2(120f, 0f), s = 62f, side = 1, width = 30f, depth = 30f, height = 104f, frontLot = 12f },
            new LandmarkSpec { id = LandmarkId.Mall, key = "mall", name = "CITY MALL", sign = SignKind.Mall, district = District.Commercial,
                a = new Vector2(240f, 120f), b = new Vector2(400f, 120f), s = 84f, side = -1, width = 84f, depth = 40f, height = 11f, frontLot = 32f },
            new LandmarkSpec { id = LandmarkId.Hospital, key = "hospital", name = "CITY HOSPITAL", sign = SignKind.Hospital, district = District.Commercial,
                a = new Vector2(-240f, 120f), b = new Vector2(-400f, 120f), s = 80f, side = 1, width = 58f, depth = 30f, height = 25f, frontLot = 14f },
            new LandmarkSpec { id = LandmarkId.Home, key = "home", name = "SWEET HOME", sign = SignKind.Home, district = District.Residential,
                a = new Vector2(-330f, 550f), b = new Vector2(-550f, 550f), s = 110f, side = -1, width = 15f, depth = 12f, height = 6.4f, frontLot = 14f },
            new LandmarkSpec { id = LandmarkId.Factory, key = "factory", name = "IRON WORKS", sign = SignKind.Factory, district = District.Industrial,
                a = new Vector2(330f, -560f), b = new Vector2(550f, -560f), s = 110f, side = 1, width = 58f, depth = 42f, height = 13f, frontLot = 18f },
        };

        public static IReadOnlyList<string> LandmarkNames { get { var l = new List<string>(); foreach (var s in Landmarks) l.Add(s.name); return l; } }

        static void PlaceLandmarks(MapLayout l, RoadNetworkData net, MapSettings cfg, RoadClearance clr, BuildingGrid grid, int seed)
        {
            int mapId = 1;
            foreach (var sp in Landmarks)
            {
                bool placed = false;
                for (int k = 0; k < 25 && !placed; k++)
                {
                    float shift = k == 0 ? 0f : ((k & 1) == 1 ? 1f : -1f) * ((k + 1) / 2) * 6f;
                    if (!TryFrontage(net, sp.a, sp.b, sp.s + shift, sp.side, out var f)) continue;
                    const float Gap = 4.5f;
                    float frontD = f.edge + Gap + sp.frontLot;                     // road centre to the building's front wall
                    Vector2 centre = f.roadPoint + f.toBuilding * (frontD + sp.depth * 0.5f);
                    Vector2 faceRoad = -f.toBuilding;                              // local +Z of the building points at the road
                    float yaw = Mathf.Atan2(faceRoad.x, faceRoad.y) * Mathf.Rad2Deg;
                    var b = new BuildingPlacement
                    {
                        center = centre, yaw = yaw, size = new Vector2(sp.width, sp.depth), height = sp.height, type = sp.id == LandmarkId.Home ? BuildingType.Low : BuildingType.Tall,
                        wall = new Color32(200, 200, 204, 255), variant = (int)sp.id, district = sp.district, style = BuildingStyle.Landmark, roof = RoofKind.Flat, accent = new Color32(110, 112, 118, 255),
                        landmark = sp.id, front = 0,
                    };
                    // the whole lot (front area + building) must be free
                    var lot = new LotPlacement { center = f.roadPoint + f.toBuilding * ((f.edge + 1.2f + frontD + sp.depth) * 0.5f), yaw = yaw, size = new Vector2(sp.width + 6f, frontD + sp.depth - f.edge - 1.2f), kind = LotKind.Asphalt };
                    var probe = b; probe.center = lot.center; probe.size = lot.size;
                    if (!BuildingFits(l, probe, clr, cfg, grid, -cfg.buildingSetback + 0.8f, false)) continue;
                    if (!BuildingFits(l, b, clr, cfg, grid, 0f, true)) continue;
                    AddBuildingTo(l, grid, b);
                    l.reserved.Add(lot);
                    AddFrontLot(l, sp, f, lot, centre, yaw);
                    l.destinations.Add(new DestinationPlacement
                    {
                        id = sp.key, displayName = sp.name, mapId = mapId, district = sp.district, landmark = sp.id,
                        drop = new Vector3(f.lanePoint.x, cfg.roadHeight, f.lanePoint.y), heading = f.laneHeading, buildingCenter = centre, segment = f.segment,
                    });
                    placed = true;
                }
                if (!placed) Debug.LogWarning($"[MapLayout] landmark '{sp.name}' could not be placed");
                mapId++;
            }
        }

        // ---------------------------------------------------------------- named pickup stops

        struct PickupSpec { public string id, name; public float ax, az, bx, bz, s; public int side; }

        static readonly PickupSpec[] PickupSpecs =
        {
            new PickupSpec { id = "pk_west_street", name = "WEST STREET", ax = -120, az = 0, bx = -120, bz = 120, s = 60, side = 1 },
            new PickupSpec { id = "pk_east_avenue", name = "EAST AVENUE", ax = 120, az = 120, bx = 120, bz = 240, s = 60, side = 1 },
            new PickupSpec { id = "pk_central_plaza", name = "CENTRAL PLAZA", ax = -120, az = -120, bx = 0, bz = -120, s = 60, side = -1 },
            new PickupSpec { id = "pk_fountain_square", name = "FOUNTAIN SQUARE", ax = 0, az = 120, bx = 120, bz = 120, s = 60, side = -1 },
            new PickupSpec { id = "pk_market_cross", name = "MARKET CROSS", ax = 240, az = -120, bx = 400, bz = -120, s = 90, side = 1 },
            new PickupSpec { id = "pk_library_row", name = "LIBRARY ROW", ax = -240, az = -120, bx = -400, bz = -120, s = 90, side = 1 },
            new PickupSpec { id = "pk_north_gate", name = "NORTH GATE", ax = -120, az = 240, bx = -120, bz = 400, s = 80, side = 1 },
            new PickupSpec { id = "pk_oak_park", name = "OAK PARK", ax = 120, az = 400, bx = 120, bz = 550, s = 75, side = 1 },
            new PickupSpec { id = "pk_maple_court", name = "MAPLE COURT", ax = -120, az = 400, bx = -120, bz = 550, s = 75, side = -1 },
            new PickupSpec { id = "pk_lake_view", name = "LAKE VIEW", ax = 330, az = 550, bx = 330, bz = 700, s = 70, side = 1 },
            new PickupSpec { id = "pk_hillside_farm", name = "HILLSIDE FARM", ax = -330, az = 550, bx = -330, bz = 700, s = 70, side = -1 },
            new PickupSpec { id = "pk_harbour_gate", name = "HARBOUR GATE", ax = -700, az = 120, bx = -700, bz = -120, s = 120, side = 1 },
            new PickupSpec { id = "pk_ferry_quay", name = "FERRY QUAY", ax = -700, az = 330, bx = -700, bz = 120, s = 100, side = 1 },
            new PickupSpec { id = "pk_rail_yard_gate", name = "RAIL YARD GATE", ax = 550, az = 120, bx = 550, bz = -120, s = 120, side = 1 },
            new PickupSpec { id = "pk_south_bank", name = "SOUTH BANK", ax = -120, az = -560, bx = 120, bz = -560, s = 120, side = 1 },
            new PickupSpec { id = "pk_west_dock", name = "WEST DOCK", ax = -330, az = -560, bx = -120, bz = -560, s = 100, side = 1 },
            new PickupSpec { id = "pk_freight_depot", name = "FREIGHT DEPOT", ax = 120, az = -560, bx = 330, bz = -560, s = 105, side = -1 },
        };

        static void PlacePickups(MapLayout l, RoadNetworkData net, MapSettings cfg)
        {
            int id = 101;
            foreach (var p in PickupSpecs)
            {
                var a = new Vector2(p.ax, p.az); var b = new Vector2(p.bx, p.bz);
                if (!TryFrontage(net, a, b, p.s, p.side, out var f)) { Debug.LogWarning($"[MapLayout] pickup '{p.name}': no straight road {a} -> {b}"); id++; continue; }
                l.pickups.Add(new DestinationPlacement
                {
                    id = p.id, displayName = p.name, mapId = id++, district = DistrictMap.Of(f.roadPoint), landmark = LandmarkId.None,
                    drop = new Vector3(f.lanePoint.x, cfg.roadHeight, f.lanePoint.y), heading = f.laneHeading, buildingCenter = f.roadPoint, segment = f.segment,
                });
            }
        }

        static void AddFrontLot(MapLayout l, LandmarkSpec sp, RoadFrontage f, LotPlacement lot, Vector2 centre, float yaw)
        {
            float r = yaw * Mathf.Deg2Rad; Vector2 fwd = new Vector2(Mathf.Sin(r), Mathf.Cos(r)), right = new Vector2(fwd.y, -fwd.x);
            switch (sp.id)
            {
                case LandmarkId.Mall:
                case LandmarkId.Hospital:
                case LandmarkId.Factory:
                    l.lots.Add(new LotPlacement { center = lot.center, yaw = yaw, size = lot.size, kind = LotKind.Asphalt }); break;
                case LandmarkId.Hotel:
                case LandmarkId.Office:
                    l.lots.Add(new LotPlacement { center = lot.center, yaw = yaw, size = lot.size, kind = LotKind.Concrete }); break;
                case LandmarkId.Home:
                    // driveway (concrete strip from the road to the garage) beside the house; the rest of the front is lawn with trees
                    Vector2 driveC = centre + fwd * (sp.depth * 0.5f + sp.frontLot * 0.5f + 1f) + right * (sp.width * 0.5f - 2.2f);
                    l.lots.Add(new LotPlacement { center = driveC, yaw = yaw, size = new Vector2(4.2f, sp.frontLot + 4f), kind = LotKind.Concrete });
                    // a parked car on the driveway (PLACEHOLDER shapes: body, cabin, four wheels) so the house reads as lived in
                    {
                        Vector2 cp = centre + fwd * (sp.depth * 0.5f + 7.5f) + right * (sp.width * 0.5f - 2.2f);
                        Color32 paint = new Color32(196, 44, 40, 255), glass = new Color32(40, 52, 64, 255), tyre = new Color32(24, 24, 26, 255);
                        Box(l, new Vector3(cp.x, 0.28f, cp.y), new Vector3(1.8f, 0.7f, 4.3f), yaw, paint);
                        Vector2 cab = cp - fwd * 0.2f;
                        Box(l, new Vector3(cab.x, 0.95f, cab.y), new Vector3(1.6f, 0.62f, 2.2f), yaw, glass);
                        foreach (float wz in new[] { -1.4f, 1.4f })
                            foreach (float wx in new[] { -0.85f, 0.85f })
                            {
                                Vector2 wp = cp + fwd * wz + right * wx;
                                Box(l, new Vector3(wp.x, 0.05f, wp.y), new Vector3(0.24f, 0.6f, 0.6f), yaw, tyre);
                            }
                    }
                    l.trees.Add(new TreePlacement { pos = new Vector3(centre.x - right.x * 5f + fwd.x * 12f, 0f, centre.y - right.y * 5f + fwd.y * 12f), yaw = 20f, scale = 1.1f, variant = 0 });
                    l.trees.Add(new TreePlacement { pos = new Vector3(centre.x - right.x * 9.5f - fwd.x * 3f, 0f, centre.y - right.y * 9.5f - fwd.y * 3f), yaw = 70f, scale = 1.3f, variant = 2 });
                    l.trees.Add(new TreePlacement { pos = new Vector3(centre.x + right.x * 11f - fwd.x * 2f, 0f, centre.y + right.y * 11f - fwd.y * 2f), yaw = 140f, scale = 1.2f, variant = 1 });
                    break;
            }
        }

        /// <summary>Removes street trees, lamps, cones, signs and bus stops that would stand inside a drop-off ring (radius 7.5 m) so the zone is clear.</summary>
        public const float DropClearRadius = 7.5f;

        static void ClearDropZones(MapLayout l)
        {
            if (l.destinations.Count == 0) return;
            bool Near(Vector3 p)
            {
                foreach (var d in l.destinations)
                {
                    float dx = p.x - d.drop.x, dz = p.z - d.drop.z;
                    if (dx * dx + dz * dz < DropClearRadius * DropClearRadius) return true;
                }
                return false;
            }
            l.trees.RemoveAll(t => Near(t.pos));
            l.lamps.RemoveAll(m => Near(m.pos));
            l.cones.RemoveAll(m => Near(m.pos));
            l.signs.RemoveAll(m => Near(m.pos));
            l.busStops.RemoveAll(m => Near(m.pos));
        }
    }
}

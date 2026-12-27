using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>Spatial hash of the placed buildings (40 m cells), so overlap, neighbour-colour and tree tests do not scan every building.</summary>
    public sealed class BuildingGrid
    {
        const float Cell = 40f;
        readonly Dictionary<long, List<int>> _map = new Dictionary<long, List<int>>();
        readonly List<int> _tmp = new List<int>();
        static long Key(int x, int z) => ((long)(x + 4096) << 20) ^ (long)(z + 4096);

        public void Add(int index, Vector2 c)
        {
            long k = Key(Mathf.FloorToInt(c.x / Cell), Mathf.FloorToInt(c.y / Cell));
            if (!_map.TryGetValue(k, out var l)) _map[k] = l = new List<int>();
            l.Add(index);
        }

        /// <summary>Indices of buildings whose centre lies in the cells within `radius` of c. The returned list is reused by the next call.</summary>
        public List<int> Near(Vector2 c, float radius)
        {
            _tmp.Clear();
            int x0 = Mathf.FloorToInt((c.x - radius) / Cell), x1 = Mathf.FloorToInt((c.x + radius) / Cell);
            int z0 = Mathf.FloorToInt((c.y - radius) / Cell), z1 = Mathf.FloorToInt((c.y + radius) / Cell);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    if (_map.TryGetValue(Key(x, z), out var l)) _tmp.AddRange(l);
            return _tmp;
        }
    }

    public static partial class MapLayoutGenerator
    {
        // ------------------------------------------------------------ wall palettes (PROMPT_34); every district has its own set, no two neighbours share a colour
        static readonly Color32[] GlassWalls =
        {
            new Color32(104, 128, 152, 255), new Color32(88, 112, 138, 255), new Color32(124, 146, 166, 255),
            new Color32(96, 122, 134, 255), new Color32(74, 98, 124, 255), new Color32(136, 152, 164, 255),
        };
        static readonly Color32[] OfficeWalls =
        {
            new Color32(176, 168, 160, 255), new Color32(150, 128, 112, 255), new Color32(190, 184, 170, 255),
            new Color32(132, 146, 160, 255), new Color32(168, 150, 124, 255), new Color32(120, 126, 134, 255),
        };
        static readonly Color32[] ShopWalls =
        {
            new Color32(214, 196, 168, 255), new Color32(196, 150, 120, 255), new Color32(222, 214, 190, 255), new Color32(168, 180, 164, 255),
            new Color32(208, 168, 120, 255), new Color32(188, 188, 196, 255), new Color32(176, 120, 104, 255),
        };
        static readonly Color32[] HouseWalls =
        {
            new Color32(222, 206, 176, 255), new Color32(204, 142, 112, 255), new Color32(226, 222, 200, 255), new Color32(172, 188, 172, 255),
            new Color32(214, 176, 128, 255), new Color32(196, 200, 210, 255), new Color32(190, 150, 150, 255), new Color32(168, 196, 204, 255),
        };
        static readonly Color32[] ApartmentWalls =
        {
            new Color32(190, 176, 160, 255), new Color32(168, 140, 120, 255), new Color32(200, 196, 180, 255),
            new Color32(152, 164, 176, 255), new Color32(184, 160, 128, 255), new Color32(160, 160, 168, 255),
        };
        static readonly Color32[] MetalWalls =
        {
            new Color32(150, 156, 160, 255), new Color32(118, 130, 142, 255), new Color32(170, 164, 148, 255),
            new Color32(104, 122, 118, 255), new Color32(142, 96, 76, 255), new Color32(172, 152, 102, 255),
        };
        static readonly Color32[] BarnWalls = { new Color32(150, 52, 44, 255), new Color32(138, 60, 48, 255), new Color32(160, 74, 52, 255), new Color32(128, 56, 52, 255) };
        static readonly Color32[] ContainerColours =
        {
            new Color32(176, 52, 44, 255), new Color32(46, 92, 156, 255), new Color32(58, 124, 78, 255), new Color32(214, 140, 40, 255),
            new Color32(150, 154, 158, 255), new Color32(208, 184, 60, 255), new Color32(110, 70, 130, 255),
        };

        static readonly Color32 TileRed = new Color32(150, 78, 58, 255), SlateGrey = new Color32(96, 100, 108, 255), MetalRoof = new Color32(132, 138, 142, 255);

        static float Fill(District d)
        {
            switch (d)
            {
                case District.Downtown: return 0.96f;
                case District.Commercial: return 0.92f;
                case District.Residential: return 0.82f;
                case District.Industrial: return 0.78f;
                case District.Port: return 0.72f;
                case District.Suburb: return 0.42f;
                default: return 0.26f;
            }
        }

        /// <summary>Picks a wall colour from the palette that is not used by a building within 45 m (falls back to the least used colour).</summary>
        static Color32 PickWall(MapLayout l, BuildingGrid grid, Vector2 c, Color32[] palette, int start)
        {
            var near = grid.Near(c, 48f);
            for (int k = 0; k < palette.Length; k++)
            {
                var col = palette[(start + k) % palette.Length];
                bool clash = false;
                foreach (int i in near)
                {
                    var o = l.buildings[i];
                    if ((o.center - c).sqrMagnitude > 45f * 45f) continue;
                    if (o.wall.r == col.r && o.wall.g == col.g && o.wall.b == col.b) { clash = true; break; }
                }
                if (!clash) return col;
            }
            return palette[start % palette.Length];
        }

        static BuildingPlacement MakeBuilding(District d, Vector2 c, double rType, double rA, double rB, double rH, double rCol, int variant, MapLayout l, BuildingGrid grid)
        {
            var b = new BuildingPlacement { center = c, district = d, variant = variant, accent = TileRed };
            int colStart = (int)(rCol * 64);
            float A(float lo, float hi) => Mathf.Lerp(lo, hi, (float)rA);
            float B(float lo, float hi) => Mathf.Lerp(lo, hi, (float)rB);
            float H(float lo, float hi) => Mathf.Lerp(lo, hi, (float)rH);
            switch (d)
            {
                case District.Downtown:
                    if (rType < 0.55) { b.style = BuildingStyle.Tower; b.type = BuildingType.Tall; b.size = new Vector2(A(20f, 29f), B(20f, 29f)); b.height = H(46f, 96f); b.roof = RoofKind.Flat; b.wall = PickWall(l, grid, c, GlassWalls, colStart); }
                    else if (rType < 0.90) { b.style = BuildingStyle.Office; b.type = BuildingType.Mid; b.size = new Vector2(A(18f, 26f), B(18f, 26f)); b.height = H(20f, 36f); b.roof = RoofKind.Flat; b.wall = PickWall(l, grid, c, OfficeWalls, colStart); }
                    else { b.style = BuildingStyle.Shop; b.type = BuildingType.Low; b.size = new Vector2(A(14f, 20f), B(14f, 20f)); b.height = H(6.5f, 10f); b.roof = RoofKind.Flat; b.wall = PickWall(l, grid, c, ShopWalls, colStart); }
                    break;
                case District.Commercial:
                    if (rType < 0.45) { b.style = BuildingStyle.Office; b.type = BuildingType.Mid; b.size = new Vector2(A(18f, 30f), B(18f, 26f)); b.height = H(12f, 26f); b.roof = RoofKind.Flat; b.wall = PickWall(l, grid, c, OfficeWalls, colStart); }
                    else { b.style = BuildingStyle.Shop; b.type = BuildingType.Low; b.size = new Vector2(A(16f, 26f), B(14f, 22f)); b.height = H(5.5f, 10f); b.roof = RoofKind.Flat; b.wall = PickWall(l, grid, c, ShopWalls, colStart); }
                    break;
                case District.Residential:
                    if (rType < 0.62) { b.style = BuildingStyle.House; b.type = BuildingType.Low; b.size = new Vector2(A(9f, 14f), B(9f, 13f)); b.height = H(5.5f, 7.5f); b.roof = rCol < 0.5 ? RoofKind.Hip : RoofKind.Gable; b.wall = PickWall(l, grid, c, HouseWalls, colStart); }
                    else { b.style = BuildingStyle.Apartment; b.size = new Vector2(A(16f, 24f), B(14f, 20f)); b.height = H(9f, 15f); b.type = b.height >= 11f ? BuildingType.Mid : BuildingType.Low; b.roof = RoofKind.Flat; b.wall = PickWall(l, grid, c, ApartmentWalls, colStart); }
                    break;
                case District.Suburb:
                    b.style = BuildingStyle.House; b.type = BuildingType.Low; b.size = new Vector2(A(9f, 13f), B(9f, 12f)); b.height = H(5.2f, 7f); b.roof = rCol < 0.5 ? RoofKind.Hip : RoofKind.Gable; b.wall = PickWall(l, grid, c, HouseWalls, colStart);
                    break;
                case District.Industrial:
                    if (rType < 0.62) { b.style = BuildingStyle.Warehouse; b.type = BuildingType.Low; b.size = new Vector2(A(26f, 46f), B(18f, 28f)); b.height = H(7f, 11f); b.roof = RoofKind.Shed; b.wall = PickWall(l, grid, c, MetalWalls, colStart); }
                    else { b.style = BuildingStyle.Factory; b.type = BuildingType.Mid; b.size = new Vector2(A(22f, 34f), B(20f, 28f)); b.height = H(10f, 15f); b.roof = RoofKind.Flat; b.wall = PickWall(l, grid, c, MetalWalls, colStart); }
                    break;
                case District.Port:
                    if (rType < 0.85) { b.style = BuildingStyle.Warehouse; b.type = BuildingType.Low; b.size = new Vector2(A(28f, 44f), B(16f, 24f)); b.height = H(7f, 10f); b.roof = RoofKind.Shed; b.wall = PickWall(l, grid, c, MetalWalls, colStart); }
                    else { b.style = BuildingStyle.Shop; b.type = BuildingType.Low; b.size = new Vector2(A(12f, 18f), B(10f, 14f)); b.height = H(5.5f, 8f); b.roof = RoofKind.Flat; b.wall = PickWall(l, grid, c, ShopWalls, colStart); }
                    break;
                default: // Farm
                    if (rType < 0.40) { b.style = BuildingStyle.Barn; b.type = BuildingType.Low; b.size = new Vector2(A(12f, 16f), B(20f, 26f)); b.height = H(7f, 9f); b.roof = RoofKind.Gable; b.wall = PickWall(l, grid, c, BarnWalls, colStart); b.accent = SlateGrey; }
                    else if (rType < 0.80) { b.style = BuildingStyle.Farmhouse; b.type = BuildingType.Low; b.size = new Vector2(A(10f, 13f), B(9f, 12f)); b.height = H(5.5f, 6.5f); b.roof = RoofKind.Hip; b.wall = PickWall(l, grid, c, HouseWalls, colStart); }
                    else { b.style = BuildingStyle.Warehouse; b.type = BuildingType.Low; b.size = new Vector2(A(8f, 12f), B(10f, 14f)); b.height = H(3.8f, 4.8f); b.roof = RoofKind.Shed; b.wall = PickWall(l, grid, c, MetalWalls, colStart); }
                    break;
            }
            if (b.roof == RoofKind.Shed || b.style == BuildingStyle.Factory) b.accent = MetalRoof;
            if (b.style == BuildingStyle.Tower || b.style == BuildingStyle.Office || b.style == BuildingStyle.Apartment || b.style == BuildingStyle.Shop) b.accent = new Color32(110, 112, 118, 255);
            return b;
        }

        /// <summary>The wall that faces the nearest road (the one whose outside has the least road clearance).</summary>
        static byte FrontFace(BuildingPlacement b, RoadClearance clr)
        {
            float r = b.yaw * Mathf.Deg2Rad;
            Vector2 fwd = new Vector2(Mathf.Sin(r), Mathf.Cos(r)), right = new Vector2(fwd.y, -fwd.x);
            Vector2[] n = { fwd, right, -fwd, -right };
            float[] ext = { b.size.y * 0.5f, b.size.x * 0.5f, b.size.y * 0.5f, b.size.x * 0.5f };
            byte best = 0; float min = float.MaxValue;
            for (byte i = 0; i < 4; i++)
            {
                float c = clr.Clearance(b.center + n[i] * (ext[i] + 3f));
                if (c < min) { min = c; best = i; }
            }
            return best;
        }

        static void AddBuildingTo(MapLayout l, BuildingGrid grid, BuildingPlacement b) { grid.Add(l.buildings.Count, b.center); l.buildings.Add(b); }

        // ---------------------------------------------------------------- buildings by district

        static void PlaceBuildings(MapLayout l, RoadNetworkData net, MapSettings cfg, RoadClearance clr, BuildingGrid grid, int seed)
        {
            float cell = cfg.lotSize;
            int n = Mathf.FloorToInt(MapBounds * 2f / cell);
            float start = -n * cell * 0.5f;
            for (int iz = 0; iz < n; iz++)
                for (int ix = 0; ix < n; ix++)
                {
                    var rng = new System.Random(Hash(seed, ix, iz));
                    Vector2 cellCentre = new Vector2(start + (ix + 0.5f) * cell, start + (iz + 0.5f) * cell);
                    District dc = DistrictMap.Of(cellCentre);
                    if (rng.NextDouble() > Fill(dc)) continue;

                    // parks: some residential / suburb cells stay open and get a cluster of trees
                    if ((dc == District.Residential || dc == District.Suburb) && Mathf.Abs(Hash(seed, ix * 7 + 3, iz * 13 + 5)) % 100 < 7 && clr.Clearance(cellCentre) > 14f && !Wet(cellCentre, 20f) && !InDirt(l, cellCentre, 20f))
                    {
                        l.reserved.Add(new LotPlacement { center = cellCentre, yaw = 0f, size = new Vector2(cell - 2f, cell - 2f), kind = LotKind.Gravel });
                        int trees = 9 + rng.Next(0, 6);
                        AddParkFurniture(l, cellCentre);
                        for (int t = 0; t < trees; t++)
                        {
                            Vector2 tp = cellCentre + new Vector2(Mathf.Lerp(-12f, 12f, (float)rng.NextDouble()), Mathf.Lerp(-12f, 12f, (float)rng.NextDouble()));
                            if (Mathf.Abs(tp.x - cellCentre.x) < 3.4f || Mathf.Abs(tp.y - cellCentre.y) < 3.4f) continue;   // keep the park paths free
                            l.trees.Add(new TreePlacement { pos = new Vector3(tp.x, 0f, tp.y), yaw = (float)rng.NextDouble() * 360f, scale = Mathf.Lerp(0.9f, 1.4f, (float)rng.NextDouble()), variant = rng.Next(0, 3) });
                        }
                        continue;
                    }

                    for (int attempt = 0; attempt < 10; attempt++)
                    {
                        double rType = rng.NextDouble(), rA = rng.NextDouble(), rB = rng.NextDouble(), rH = rng.NextDouble(),
                               rJx = rng.NextDouble(), rJz = rng.NextDouble(), rCol = rng.NextDouble();
                        int variant = rng.Next(0, 1000);
                        Vector2 c = cellCentre + new Vector2(Mathf.Lerp(-0.62f, 0.62f, (float)rJx) * cell, Mathf.Lerp(-0.62f, 0.62f, (float)rJz) * cell);
                        if (Mathf.Abs(c.x) > MapBounds || Mathf.Abs(c.y) > MapBounds) continue;
                        District d = DistrictMap.Of(c);
                        var b = MakeBuilding(d, c, rType, rA, rB, rH, rCol, variant, l, grid);
                        clr.Clearance(c, out Vector2 dir, out _);
                        b.yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                        if (!BuildingFits(l, b, clr, cfg, grid)) continue;
                        b.front = FrontFace(b, clr);
                        AddBuildingTo(l, grid, b);
                        break;
                    }
                }
        }

        // ---------------------------------------------------------------- decor: containers, port cranes, rail yard, plazas, farm fields

        static void Box(MapLayout l, Vector3 baseCentre, Vector3 size, float yaw, Color32 col) => l.decor.Add(new DecorPlacement { pos = baseCentre, size = size, yaw = yaw, color = col, shape = DecorShape.Box });
        static void Cyl(MapLayout l, Vector3 baseCentre, float diameter, float height, Color32 col) => l.decor.Add(new DecorPlacement { pos = baseCentre, size = new Vector3(diameter, height, diameter), yaw = 0f, color = col, shape = DecorShape.Cylinder });

        /// <summary>Port cranes, rail yard and plazas: fixed places, reserved before any building is placed.</summary>
        static void PlaceFixedDecor(MapLayout l, int seed)
        {
            var rng = new System.Random(Hash(seed, 606, 17));
            PlacePortCranes(l, rng);
            PlaceRailYard(l);
            PlacePlazas(l);
        }

        static void PlaceDistrictDecor(MapLayout l, RoadNetworkData net, MapSettings cfg, RoadClearance clr, BuildingGrid grid, int seed)
        {
            var rng = new System.Random(Hash(seed, 607, 19));
            PlaceContainerYards(l, cfg, clr, grid, rng);
        }

        static bool LotFits(MapLayout l, Vector2 c, float yaw, Vector2 size, RoadClearance clr, MapSettings cfg, BuildingGrid grid, float roadMargin = 3f)
        {
            var probe = new BuildingPlacement { center = c, yaw = yaw, size = size };
            return BuildingFits(l, probe, clr, cfg, grid, roadMargin - cfg.buildingSetback);
        }

        static void PlaceContainerYards(MapLayout l, MapSettings cfg, RoadClearance clr, BuildingGrid grid, System.Random rng)
        {
            int placed = 0;
            for (int attempt = 0; attempt < 900 && placed < 18; attempt++)
            {
                Vector2 c = new Vector2(Mathf.Lerp(-700f, 700f, (float)rng.NextDouble()), Mathf.Lerp(-700f, 700f, (float)rng.NextDouble()));
                District d = DistrictMap.Of(c);
                if (d != District.Industrial && d != District.Port) continue;
                clr.Clearance(c, out Vector2 dir, out _);
                float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                // the yard: 4 containers long (12.2 m each) x 3 rows (2.44 m each, 0.6 m gaps)
                int rows = 3, cols = 3;
                var size = new Vector2(cols * 12.8f + 1f, rows * 3.1f + 1f);
                if (!LotFits(l, c, yaw, size, clr, cfg, grid, 4f)) continue;
                l.reserved.Add(new LotPlacement { center = c, yaw = yaw, size = size, kind = LotKind.Gravel });
                l.lots.Add(new LotPlacement { center = c, yaw = yaw, size = size, kind = LotKind.Gravel });
                float r = yaw * Mathf.Deg2Rad; Vector2 along = new Vector2(Mathf.Sin(r), Mathf.Cos(r)), across = new Vector2(along.y, -along.x);
                for (int i = 0; i < cols; i++)
                    for (int j = 0; j < rows; j++)
                    {
                        int stack = 1 + rng.Next(0, 3);
                        Vector2 p = c + along * ((i - (cols - 1) * 0.5f) * 12.8f) + across * ((j - (rows - 1) * 0.5f) * 3.1f);
                        Color32 col = ContainerColours[rng.Next(ContainerColours.Length)];
                        for (int s = 0; s < stack; s++)
                            Box(l, new Vector3(p.x, 0.05f + s * 2.6f, p.y), new Vector3(2.44f, 2.6f, 12.2f), yaw, s == 0 ? col : ContainerColours[rng.Next(ContainerColours.Length)]);
                    }
                placed++;
            }
        }

        /// <summary>Gantry cranes along the quay of the west coast: two legs, a cross beam and a boom reaching towards the sea. All inside the land (x &gt; -772).</summary>
        static void PlacePortCranes(MapLayout l, System.Random rng)
        {
            float quayX = -764f;
            l.lots.Add(new LotPlacement { center = new Vector2(quayX + 4f, 0f), yaw = 0f, size = new Vector2(30f, 640f), kind = LotKind.Concrete });
            l.reserved.Add(new LotPlacement { center = new Vector2(quayX + 4f, 0f), yaw = 0f, size = new Vector2(30f, 640f), kind = LotKind.Concrete });
            Color32 crane = new Color32(214, 120, 40, 255), steel = new Color32(90, 96, 104, 255);
            for (int i = 0; i < 5; i++)
            {
                float z = -240f + i * 120f + (float)rng.NextDouble() * 12f;
                float x = quayX + 2f;
                // 4 legs (two portal frames), cross beams, boom to the west, cab
                foreach (float dz in new[] { -9f, 9f })
                    foreach (float dx in new[] { -5f, 5f })
                        Box(l, new Vector3(x + dx, 0.05f, z + dz), new Vector3(1.1f, 22f, 1.1f), 0f, crane);
                Box(l, new Vector3(x, 22f, z), new Vector3(13f, 1.6f, 22f), 0f, crane);
                Box(l, new Vector3(x - 9f, 22.3f, z), new Vector3(24f, 1.2f, 3.2f), 0f, steel);         // boom over the water side
                Box(l, new Vector3(x + 9f, 22.3f, z), new Vector3(8f, 1.2f, 3.2f), 0f, steel);          // back boom
                Box(l, new Vector3(x - 1f, 23.6f, z), new Vector3(3.2f, 2.6f, 4f), 0f, new Color32(220, 220, 214, 255));   // cab
                Box(l, new Vector3(x - 15f, 11f, z), new Vector3(0.18f, 11.3f, 0.18f), 0f, steel);      // hoist rope
                Box(l, new Vector3(x - 15f, 10f, z), new Vector3(2.4f, 1.1f, 6f), 0f, steel);           // spreader
            }
        }

        static void PlaceRailYard(MapLayout l)
        {
            // three tracks along x in the east industrial block (between the mid ring and the outer ring), with a few wagons
            float x0 = 578f, x1 = 684f;
            float[] zs = { -86f, -74f, -62f };
            var bed = new LotPlacement { center = new Vector2((x0 + x1) * 0.5f, -74f), yaw = 90f, size = new Vector2(34f, x1 - x0), kind = LotKind.Gravel };
            l.lots.Add(bed); l.reserved.Add(bed);
            Color32 rail = new Color32(92, 88, 84, 255), sleeper = new Color32(84, 62, 44, 255);
            foreach (float z in zs)
            {
                Box(l, new Vector3((x0 + x1) * 0.5f, 0.07f, z - 0.72f), new Vector3(x1 - x0, 0.22f, 0.12f), 90f, rail);
                Box(l, new Vector3((x0 + x1) * 0.5f, 0.07f, z + 0.72f), new Vector3(x1 - x0, 0.22f, 0.12f), 90f, rail);
                for (float x = x0 + 1f; x < x1; x += 3.2f) Box(l, new Vector3(x, 0.05f, z), new Vector3(0.28f, 0.14f, 2.5f), 90f, sleeper);
            }
            Color32[] wag = { new Color32(120, 60, 44, 255), new Color32(70, 84, 100, 255), new Color32(60, 92, 70, 255), new Color32(130, 120, 100, 255) };
            int w = 0;
            foreach (float z in new[] { -86f, -62f })
                for (float x = x0 + 8f; x + 14f < x1; x += 15.5f, w++)
                    Box(l, new Vector3(x + 6f, 0.5f, z), new Vector3(3.0f, 3.1f, 13f), 90f, wag[w % wag.Length]);
            // buffer stops at the east end
            foreach (float z in zs) Box(l, new Vector3(x1 + 0.4f, 0.1f, z), new Vector3(0.5f, 1.1f, 2.6f), 90f, new Color32(190, 50, 40, 255));
        }

        static void PlacePlazas(MapLayout l)
        {
            // two small plazas in the downtown blocks (concrete + a few trees); they are reserved so no building is placed on them
            Vector2[] centres = { new Vector2(-60f, -60f), new Vector2(60f, 60f) };
            foreach (var c in centres)
            {
                var lot = new LotPlacement { center = c, yaw = 0f, size = new Vector2(30f, 30f), kind = LotKind.Concrete };
                l.lots.Add(lot); l.reserved.Add(lot);
                foreach (var o in new[] { new Vector2(-9f, -9f), new Vector2(9f, -9f), new Vector2(-9f, 9f), new Vector2(9f, 9f) })
                    l.trees.Add(new TreePlacement { pos = new Vector3(c.x + o.x, 0.045f, c.y + o.y), yaw = 0f, scale = 1f, variant = 0 });
                Box(l, new Vector3(c.x, 0.045f, c.y), new Vector3(3.2f, 0.7f, 3.2f), 0f, new Color32(150, 150, 146, 255));   // fountain basin (PLACEHOLDER)
                Box(l, new Vector3(c.x, 0.7f, c.y), new Vector3(1.0f, 1.8f, 1.0f), 0f, new Color32(176, 176, 170, 255));
                AddPlazaFurniture(l, c);
            }
        }

        // ---------------------------------------------------------------- farm fields (dirt patches, placed before the buildings)

        static void PlaceFarmFields(MapLayout l, RoadClearance clr)
        {
            int added = 0;
            for (float z = -690f; z <= 690f && added < 6; z += 60f)
                for (float x = -690f; x <= 690f && added < 6; x += 60f)
                {
                    var c = new Vector2(x, z);
                    if (DistrictMap.Of(c) != District.Farm) continue;
                    var size = new Vector2(54f, 68f);
                    bool ok = true;
                    foreach (var corner in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1), Vector2.zero })
                    {
                        Vector2 p = c + Vector2.Scale(corner, size * 0.5f);
                        if (clr.Clearance(p) < 8f || Wet(p, 14f) || Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)) > 690f) { ok = false; break; }
                    }
                    if (!ok) continue;
                    foreach (var d in l.dirtPatches) if (Mathf.Abs(d.center.x - c.x) < (d.size.x + size.x) * 0.5f + 20f && Mathf.Abs(d.center.y - c.y) < (d.size.y + size.y) * 0.5f + 20f) ok = false;
                    if (!ok) continue;
                    l.dirtPatches.Add(new DirtPatchPlacement { name = "Field" + added, center = c, size = size });
                    added++;
                }
        }
    }
}

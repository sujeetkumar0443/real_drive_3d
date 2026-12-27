using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.World
{
    /// <summary>One 250 m terrain chunk: where it is and how finely it is meshed.</summary>
    public struct TerrainChunkPlan
    {
        public int ix, iz;
        public Vector3 centre;
        public float half;
        public int tier;             // 0 = fine (play area and water), 1 = far (about 60 m cells), 2 = far mountains (about 80-100 m cells)
        public int cells;            // cells per chunk side
        public bool collider;        // MeshCollider only on the play area
        public float CellSize => half * 2f / cells;
        public string Name => $"Terrain_{ix}_{iz}";
    }

    /// <summary>Builds the terrain chunk meshes from <see cref="MapTerrain"/>: one material, vertex colours only (grass, dry grass, forest, rock by slope, snow, sand).</summary>
    public static class MapTerrainMesh
    {
        public const float ChunkSize = 250f;
        public const float Extent = 1750f;             // terrain half size (14 x 14 chunks)
        public const float PlayHalf = 1000f;           // solid (collider) area: the 8 x 8 chunks around the city
        public const float SkirtDepth = 8f;
        public const int FineCells = 24;               // 10.4 m cells
        public const int FarCells = 4;                 // 62.5 m cells
        public const int FarMountainSideCells = 6;     // 41.7 m cells for the first ring on the mountain side (north / east)
        public const int MountainCells = 3;            // 83 m cells

        public static List<TerrainChunkPlan> Plan(float chunkSize = ChunkSize)
        {
            var list = new List<TerrainChunkPlan>();
            int n = Mathf.RoundToInt(Extent * 2f / chunkSize);
            for (int iz = 0; iz < n; iz++)
                for (int ix = 0; ix < n; ix++)
                {
                    float half = chunkSize * 0.5f;
                    var centre = new Vector3(-Extent + (ix + 0.5f) * chunkSize, 0f, -Extent + (iz + 0.5f) * chunkSize);
                    float cheb = Mathf.Max(Mathf.Abs(centre.x), Mathf.Abs(centre.z));
                    bool inPlay = cheb < PlayHalf;
                    // lake and river chunks outside the play area keep the fine mesh so the banks stay smooth
                    float bx = Mathf.Max(0f, Mathf.Abs(MapTerrain.LakeCentre.x - centre.x) - half), bz = Mathf.Max(0f, Mathf.Abs(MapTerrain.LakeCentre.y - centre.z) - half);
                    bool lake = Mathf.Sqrt(bx * bx + bz * bz) < MapTerrain.LakeWaterRadius + MapTerrain.LakeSurround + 10f;
                    bool river = MapTerrain.RiverDistance(new Vector2(centre.x, centre.z)) < half * 1.5f + 40f;
                    var p = new TerrainChunkPlan { ix = ix, iz = iz, centre = centre, half = half };
                    if (inPlay || lake || river) { p.tier = 0; p.cells = FineCells; }
                    else if (cheb <= 1125f) { p.tier = 1; p.cells = (centre.z > 0f || centre.x > 0f) && cheb > 710f && (centre.z > 710f || centre.x > 710f) ? FarMountainSideCells : FarCells; }
                    else { p.tier = 2; p.cells = MountainCells; }
                    p.collider = inPlay;
                    list.Add(p);
                }
            return list;
        }

        // ------------------------------------------------------------------ colours

        static readonly Color Grass = new Color(0.27f, 0.50f, 0.15f), Dry = new Color(0.52f, 0.54f, 0.26f), Forest = new Color(0.22f, 0.36f, 0.17f),
            RockLight = new Color(0.80f, 0.66f, 0.46f), RockDark = new Color(0.20f, 0.20f, 0.26f), RockMid = new Color(0.52f, 0.36f, 0.23f), ForestDeep = new Color(0.12f, 0.27f, 0.12f), Snow = new Color(0.93f, 0.95f, 0.97f),
            Sand = new Color(0.80f, 0.73f, 0.53f), Bed = new Color(0.30f, 0.36f, 0.33f),
            // PROMPT_35: three grass tones (lush, meadow, olive) mixed by large-scale noise, plus dirt for fields / yards / quays
            GrassLush = new Color(0.20f, 0.46f, 0.14f), GrassMeadow = new Color(0.36f, 0.56f, 0.18f), GrassOlive = new Color(0.43f, 0.50f, 0.20f), Dirt = new Color(0.45f, 0.36f, 0.24f), DirtDark = new Color(0.33f, 0.27f, 0.20f);

        static float DirtWeight(District d) => d == District.Farm ? 0.9f : d == District.Industrial ? 1f : d == District.Port ? 0.8f : d == District.Suburb ? 0.12f : 0f;

        public static Color32 ColourAt(float x, float z, float h, float slope, int seed)
        {
            float n1 = MapTerrain.Noise(x * 0.007f, z * 0.007f, seed + 40);                 // dry patches
            float n2 = MapTerrain.Noise(x * 0.045f, z * 0.045f, seed + 41);                 // fine variation
            float n3 = MapTerrain.Noise(x * 0.012f + 31f, z * 0.012f, seed + 42);           // thresholds wander with this

            // 3 grass tones from two very low-frequency noises (patches roughly 150-300 m wide), still one vertex colour, no extra draw calls
            float g1 = MapTerrain.Noise(x * 0.0045f + 11f, z * 0.0045f - 5f, seed + 46), g2 = MapTerrain.Noise(x * 0.0031f - 40f, z * 0.0031f + 23f, seed + 47);
            Color grass = Color.Lerp(GrassLush, GrassMeadow, MapTerrain.Smooth01((g1 - 0.30f) / 0.40f));
            grass = Color.Lerp(grass, GrassOlive, MapTerrain.Smooth01((g2 - 0.52f) / 0.25f) * 0.9f);
            Color c = Color.Lerp(grass, Dry, MapTerrain.Smooth01((n1 - 0.58f) / 0.22f) * 0.45f);
            // dirt patches near the fields, the industrial yards and the port: blotchy noise, softened by sampling the district a few metres around
            float dirtDistrict = 0f;
            {
                const float r = 14f;
                dirtDistrict += DirtWeight(DistrictMap.Of(x, z)) * 0.4f + DirtWeight(DistrictMap.Of(x + r, z)) * 0.15f + DirtWeight(DistrictMap.Of(x - r, z)) * 0.15f
                              + DirtWeight(DistrictMap.Of(x, z + r)) * 0.15f + DirtWeight(DistrictMap.Of(x, z - r)) * 0.15f;
            }
            float dirtNoise = MapTerrain.Smooth01((MapTerrain.Noise(x * 0.028f + 5f, z * 0.028f + 9f, seed + 48) - 0.34f) / 0.22f);
            c = Color.Lerp(c, Color.Lerp(Dirt, DirtDark, n2), dirtDistrict * dirtNoise * (1f - MapTerrain.Smooth01((h - 30f) / 20f)) * 0.95f);
            c = Color.Lerp(c, Forest, MapTerrain.Smooth01((h - 8f) / 45f) * 0.7f);
            float v = 0.93f + 0.14f * n2; c = new Color(c.r * v, c.g * v, c.b * v, 1f);

            // rock (PROMPT_34): three tones (warm light, brown mid, blue-grey dark) picked by noise and steepness, steeper faces turn to rock sooner,
            // a darker ridge band just below the crests, only a part of the high ground is rock so the green is not washed out
            float steep = MapTerrain.Smooth01((slope - 0.38f) / 0.45f);
            float high = MapTerrain.Smooth01((h - (72f + 16f * n3)) / 40f) * 0.6f;
            float rockAmt = Mathf.Max(steep, high);
            float tone = Mathf.Clamp01(0.5f + 1.1f * (n2 - 0.5f) + (slope > 0.8f ? 0.22f : 0f));
            Color rock = tone < 0.5f ? Color.Lerp(RockLight, RockMid, tone * 2f) : Color.Lerp(RockMid, RockDark, (tone - 0.5f) * 2f);
            float ridge = MapTerrain.Smooth01((h - (58f + 10f * n3)) / 10f) * (1f - MapTerrain.Smooth01((h - (88f + 10f * n3)) / 10f));
            rock = Color.Lerp(rock, RockDark * 0.7f, ridge * 0.55f * rockAmt);
            // forest blotches on the lower slopes (the trees themselves are instanced near the player)
            float blotch = MapTerrain.Smooth01((MapTerrain.Noise(x * 0.02f + 77f, z * 0.02f, seed + 44) - 0.52f) / 0.12f) * MapTerrain.Smooth01((h - 5f) / 14f) * (1f - MapTerrain.Smooth01((h - 52f) / 14f)) * (1f - MapTerrain.Smooth01((slope - 0.35f) / 0.25f));
            c = Color.Lerp(c, ForestDeep, blotch * 0.8f);
            c = Color.Lerp(c, rock, rockAmt);
            float snowLine = 95f + 18f * (n3 - 0.5f);
            float snow = MapTerrain.Smooth01((h - snowLine) / 16f) * (1f - 0.6f * MapTerrain.Smooth01((slope - 0.9f) / 0.8f));
            c = Color.Lerp(c, Snow, snow);

            // water edges: sand strip on the banks, beach on the west coast, rock and sand around the lake
            float sand = 1f - MapTerrain.Smooth01((h - (MapTerrain.WaterLevel + 1.0f)) / 0.9f);
            float coast = MapTerrain.Smooth01((-x - (MapTerrain.CoreHalf - 6f)) / 9f);
            var p = new Vector2(x, z);
            float lakeDist = Vector2.Distance(p, MapTerrain.LakeCentre) - MapTerrain.LakeWaterRadius;
            float lakeBand = (1f - MapTerrain.Smooth01(Mathf.Abs(lakeDist - 1.5f) / 10f));
            float stones = MapTerrain.Smooth01((MapTerrain.Noise(x * 0.09f, z * 0.09f, seed + 43) - 0.5f) / 0.18f);
            Color shoreLake = Color.Lerp(Sand, RockLight, stones * 0.8f);
            float sandW = Mathf.Max(sand, coast);
            // only low ground near water is sand: keep dry hollows elsewhere green
            bool near = MapTerrain.InRiverCorridor(p, 2f) || MapTerrain.InLakeCorridor(p, 2f) || x < -MapTerrain.CoreHalf;
            if (!near) sandW = 0f;
            c = Color.Lerp(c, Sand, sandW);
            c = Color.Lerp(c, shoreLake, lakeBand * (lakeDist > -14f ? 1f : 0f));
            // under water: darker green-brown bed
            float deep = MapTerrain.Smooth01((MapTerrain.WaterLevel - h) / 1.6f);
            c = Color.Lerp(c, Bed, deep);
            return (Color32)c;
        }

        // ------------------------------------------------------------------ chunk mesh

        public static Mesh BuildChunk(TerrainChunkPlan plan, int seed = MapTerrain.DefaultSeed)
        {
            int n = plan.cells, stride = n + 1;
            float cell = plan.CellSize, x0 = plan.centre.x - plan.half, z0 = plan.centre.z - plan.half;
            int count = stride * stride;
            var verts = new List<Vector3>(count + 8 * n); var nrm = new List<Vector3>(count + 8 * n); var col = new List<Color32>(count + 8 * n);
            var h = new float[count];
            float e = Mathf.Max(1.5f, cell * 0.5f);
            for (int iz = 0; iz <= n; iz++)
                for (int ix = 0; ix <= n; ix++)
                {
                    float x = x0 + ix * cell, z = z0 + iz * cell;
                    float y = MapTerrain.Height(x, z, seed);
                    h[iz * stride + ix] = y;
                    float hx = MapTerrain.Height(x - e, z, seed) - MapTerrain.Height(x + e, z, seed), hz = MapTerrain.Height(x, z - e, seed) - MapTerrain.Height(x, z + e, seed);
                    var nm = new Vector3(hx, 2f * e, hz).normalized;
                    float slope = Mathf.Sqrt(hx * hx + hz * hz) / (2f * e);
                    verts.Add(new Vector3(x, y, z)); nrm.Add(nm); col.Add(ColourAt(x, z, y, slope, seed));
                }
            var tris = new List<int>(n * n * 6 + 12 * n);
            for (int iz = 0; iz < n; iz++)
                for (int ix = 0; ix < n; ix++)
                {
                    int a = iz * stride + ix, b = (iz + 1) * stride + ix, c = (iz + 1) * stride + ix + 1, d = iz * stride + ix + 1;
                    if (Mathf.Abs(h[a] - h[c]) > Mathf.Abs(h[b] - h[d])) { tris.Add(a); tris.Add(b); tris.Add(d); tris.Add(b); tris.Add(c); tris.Add(d); }
                    else { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(a); tris.Add(c); tris.Add(d); }
                }
            // skirts hide the cracks between chunks of different detail; dark green-brown whatever the surface colour (a snow or sand top made a pale rim when seen edge-on)
            Color32 SkirtColour(Color32 top) => Color32.Lerp(top, new Color32(52, 60, 38, 255), 0.85f);
            void Skirt(int i0, int i1, Vector3 outward)
            {
                int s0 = verts.Count;
                verts.Add(verts[i0] + Vector3.down * SkirtDepth); verts.Add(verts[i1] + Vector3.down * SkirtDepth);
                nrm.Add(Vector3.up); nrm.Add(Vector3.up); col.Add(SkirtColour(col[i0])); col.Add(SkirtColour(col[i1]));
                Vector3 geo = Vector3.Cross(verts[i1] - verts[i0], verts[s0] - verts[i0]);
                if (Vector3.Dot(geo, outward) >= 0f) { tris.Add(i0); tris.Add(i1); tris.Add(s0); tris.Add(i1); tris.Add(s0 + 1); tris.Add(s0); }
                else { tris.Add(i0); tris.Add(s0); tris.Add(i1); tris.Add(i1); tris.Add(s0); tris.Add(s0 + 1); }
            }
            for (int i = 0; i < n; i++)
            {
                Skirt(i, i + 1, Vector3.back);                                              // south edge
                Skirt(n * stride + i, n * stride + i + 1, Vector3.forward);                 // north edge
                Skirt(i * stride, (i + 1) * stride, Vector3.left);                          // west edge
                Skirt(i * stride + n, (i + 1) * stride + n, Vector3.right);                 // east edge
            }
            var mesh = new Mesh { name = plan.Name };
            if (verts.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(verts); mesh.SetNormals(nrm); mesh.SetColors(col);
            mesh.SetTriangles(tris, 0, true);
            mesh.RecalculateBounds();
            return mesh;
        }

        public static int TriangleCount(TerrainChunkPlan p) => p.cells * p.cells * 2 + p.cells * 8;
    }

    /// <summary>Flat water surfaces (river ribbon, lake disc, sea quads) at <see cref="MapTerrain.WaterLevel"/>. Vertex colour = water tint, vertex alpha = fake depth (clear in the shallows, opaque in the deep).</summary>
    public static class MapWaterMesh
    {
        static readonly Color Shallow = new Color(0.36f, 0.62f, 0.58f), Deep = new Color(0.10f, 0.32f, 0.44f);

        sealed class Grid
        {
            public readonly List<Vector3> v = new List<Vector3>(); public readonly List<Color32> c = new List<Color32>(); public readonly List<int> t = new List<int>();
            readonly bool _flat; readonly Color32 _flatColour; readonly float _y; readonly int _seed;
            public Grid(bool flat, Color32 flatColour, float y, int seed) { _flat = flat; _flatColour = flatColour; _y = y; _seed = seed; }
            public int Add(float x, float z)
            {
                v.Add(new Vector3(x, _y, z));
                if (_flat) c.Add(_flatColour);
                else
                {
                    float depth = Mathf.Max(0f, MapTerrain.WaterLevel - MapTerrain.Height(x, z, _seed));
                    float a = Mathf.Lerp(0.28f, 0.95f, MapTerrain.Smooth01(depth / 2.4f));
                    var col = Color.Lerp(Shallow, Deep, MapTerrain.Smooth01(depth / 4.5f)); col.a = a;
                    c.Add((Color32)col);
                }
                return v.Count - 1;
            }
            public void Quad(int a, int b, int cc, int d) { t.Add(a); t.Add(b); t.Add(cc); t.Add(a); t.Add(cc); t.Add(d); }
        }

        /// <param name="flat">true = one opaque colour at height y (used for the minimap)</param>
        public static Mesh Build(string name, bool flat = false, Color32 flatColour = default, float y = MapTerrain.WaterLevel, int seed = MapTerrain.DefaultSeed)
        {
            var g = new Grid(flat, flatColour, y, seed);

            // river ribbon
            int np = MapTerrain.RiverPointCount;
            float[] lat = { -1f, -0.62f, -0.28f, 0f, 0.28f, 0.62f, 1f };
            int prevStart = -1;
            for (int i = 0; i < np; i++)
            {
                float k = MapTerrain.RiverWidthFactor(i);
                if (k < 0.1f) { prevStart = -1; continue; }
                Vector2 p = MapTerrain.RiverPoint(i), a = MapTerrain.RiverPoint(Mathf.Max(0, i - 1)), b = MapTerrain.RiverPoint(Mathf.Min(np - 1, i + 1));
                Vector2 tg = (b - a).normalized, nn = new Vector2(-tg.y, tg.x);
                float half = MapTerrain.RiverWaterHalf * k + 7f * k + 2f;
                int start = g.v.Count;
                foreach (float l in lat) { Vector2 q = p + nn * (l * half); g.Add(q.x, q.y); }
                if (prevStart >= 0) for (int j = 0; j < lat.Length - 1; j++) g.Quad(prevStart + j, start + j, start + j + 1, prevStart + j + 1);
                prevStart = start;
            }

            // lake disc
            float[] rings = { 0f, 22f, 46f, MapTerrain.LakeWaterRadius - 12f, MapTerrain.LakeWaterRadius - 3f, MapTerrain.LakeWaterRadius + 6f, MapTerrain.LakeWaterRadius + 14f };
            const int sectors = 36;
            var c0 = MapTerrain.LakeCentre;
            int centre = g.Add(c0.x, c0.y);
            int[,] ids = new int[rings.Length, sectors];
            for (int r = 1; r < rings.Length; r++)
                for (int s = 0; s < sectors; s++)
                {
                    float ang = s / (float)sectors * Mathf.PI * 2f;
                    ids[r, s] = g.Add(c0.x + Mathf.Cos(ang) * rings[r], c0.y + Mathf.Sin(ang) * rings[r]);
                }
            for (int s = 0; s < sectors; s++)
            {
                int s2 = (s + 1) % sectors;
                g.t.Add(centre); g.t.Add(ids[1, s]); g.t.Add(ids[1, s2]);
                for (int r = 1; r < rings.Length - 1; r++) g.Quad(ids[r, s], ids[r + 1, s], ids[r + 1, s2], ids[r, s2]);
            }

            // sea (west of the beach)
            float[] seaOff = { 970f, 720f, 520f, 340f, 240f, 160f, 80f, 35f, 25f, 15f, 6f };
            var xs = new float[seaOff.Length]; for (int q = 0; q < xs.Length; q++) xs[q] = -(MapTerrain.CoreHalf + seaOff[q]);
            const int zStep = 28;
            for (int i = 0; i < xs.Length - 1; i++)
                for (int j = 0; j < zStep; j++)
                {
                    float z0 = -1750f + j * 125f, z1 = z0 + 125f;
                    int a = g.Add(xs[i], z0), b = g.Add(xs[i], z1), c = g.Add(xs[i + 1], z1), d = g.Add(xs[i + 1], z0);
                    g.Quad(a, b, c, d);
                }

            var mesh = new Mesh { name = name };
            if (g.v.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(g.v); mesh.SetColors(g.c);
            var nrm = new Vector3[g.v.Count]; for (int i = 0; i < nrm.Length; i++) nrm[i] = Vector3.up;
            mesh.SetNormals(nrm);
            // the triangles above are wound for a view from above only when the quads are clockwise in x/z; fix per triangle
            var tris = g.t;
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 geo = Vector3.Cross(g.v[tris[i + 1]] - g.v[tris[i]], g.v[tris[i + 2]] - g.v[tris[i]]);
                if (geo.y < 0f) { int tmp = tris[i + 1]; tris[i + 1] = tris[i + 2]; tris[i + 2] = tmp; }
            }
            mesh.SetTriangles(tris, 0, true);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.World
{
    public enum MapLayer
    {
        RoadStreet = 0, RoadRing, Asphalt, Markings, Sidewalk,   // "roads" renderer of a chunk
        Building, BuildingFar,                                    // building LOD0 / LOD1
        Props, Signs,                                             // static props (merged)
        Count
    }

    /// <summary>Growable triangle soup for one mesh. Winding is fixed up from the normals so callers never get it wrong.</summary>
    public sealed class MeshBucket
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Vector3> Normals = new List<Vector3>();
        public readonly List<Vector2> Uvs = new List<Vector2>();
        public readonly List<Color32> Colors = new List<Color32>();
        public readonly List<int> Indices = new List<int>();

        public int TriangleCount => Indices.Count / 3;

        public void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc,
                                Vector2 ua, Vector2 ub, Vector2 uc, Color32 color)
        {
            Vector3 geo = Vector3.Cross(b - a, c - a);
            if (geo.sqrMagnitude < 1e-12f) return;                       // degenerate
            if (Vector3.Dot(geo, na + nb + nc) < 0f)
            {
                (b, c) = (c, b); (nb, nc) = (nc, nb); (ub, uc) = (uc, ub);
            }
            int i = Vertices.Count;
            Vertices.Add(a); Vertices.Add(b); Vertices.Add(c);
            Normals.Add(na); Normals.Add(nb); Normals.Add(nc);
            Uvs.Add(ua); Uvs.Add(ub); Uvs.Add(uc);
            Colors.Add(color); Colors.Add(color); Colors.Add(color);
            Indices.Add(i); Indices.Add(i + 1); Indices.Add(i + 2);
        }

        /// <summary>Flat-shaded triangle facing `facing`.</summary>
        public void AddFlat(Vector3 a, Vector3 b, Vector3 c, Vector3 facing, Vector2 ua, Vector2 ub, Vector2 uc, Color32 color) =>
            AddTriangle(a, b, c, facing, facing, facing, ua, ub, uc, color);

        public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Color32 color)
        {
            AddFlat(a, b, c, facing, ua, ub, uc, color);
            AddFlat(a, c, d, facing, ua, uc, ud, color);
        }

        /// <summary>Axis-aligned-in-local-space box (rotated by yaw about its base centre). UV 0..1 per face; colour per whole box.</summary>
        public void AddBox(Vector3 baseCenter, Vector3 size, float yawDeg, Color32 color, bool includeBottom = false)
        {
            var rot = Quaternion.Euler(0f, yawDeg, 0f);
            float hx = size.x * 0.5f, hz = size.z * 0.5f, h = size.y;
            Vector3 P(float x, float y, float z) => baseCenter + rot * new Vector3(x, y, z);
            Vector3 N(float x, float y, float z) => rot * new Vector3(x, y, z);
            var uv00 = new Vector2(0, 0); var uv10 = new Vector2(1, 0); var uv11 = new Vector2(1, 1); var uv01 = new Vector2(0, 1);
            AddQuad(P(-hx, 0, hz), P(hx, 0, hz), P(hx, h, hz), P(-hx, h, hz), N(0, 0, 1), uv00, uv10, uv11, uv01, color);
            AddQuad(P(hx, 0, -hz), P(-hx, 0, -hz), P(-hx, h, -hz), P(hx, h, -hz), N(0, 0, -1), uv00, uv10, uv11, uv01, color);
            AddQuad(P(hx, 0, hz), P(hx, 0, -hz), P(hx, h, -hz), P(hx, h, hz), N(1, 0, 0), uv00, uv10, uv11, uv01, color);
            AddQuad(P(-hx, 0, -hz), P(-hx, 0, hz), P(-hx, h, hz), P(-hx, h, -hz), N(-1, 0, 0), uv00, uv10, uv11, uv01, color);
            AddQuad(P(-hx, h, hz), P(hx, h, hz), P(hx, h, -hz), P(-hx, h, -hz), Vector3.up, uv00, uv10, uv11, uv01, color);
            if (includeBottom) AddQuad(P(-hx, 0, -hz), P(hx, 0, -hz), P(hx, 0, hz), P(-hx, 0, hz), Vector3.down, uv00, uv10, uv11, uv01, color);
        }

        /// <summary>Low-poly cylinder/cone (radiusTop may be 0) about the base centre, smooth side normals.</summary>
        public void AddCylinder(Vector3 baseCenter, float radiusBottom, float radiusTop, float height, int sides, Color32 color, bool capTop = true)
        {
            for (int i = 0; i < sides; i++)
            {
                float a0 = i / (float)sides * Mathf.PI * 2f, a1 = (i + 1) / (float)sides * Mathf.PI * 2f;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                float slope = (radiusBottom - radiusTop) / Mathf.Max(0.001f, height);
                Vector3 n0 = (d0 + Vector3.up * slope).normalized, n1 = (d1 + Vector3.up * slope).normalized;
                Vector3 b0 = baseCenter + d0 * radiusBottom, b1 = baseCenter + d1 * radiusBottom;
                Vector3 t0 = baseCenter + Vector3.up * height + d0 * radiusTop, t1 = baseCenter + Vector3.up * height + d1 * radiusTop;
                var u = new Vector2(i / (float)sides, 0);
                if (radiusTop > 0.0001f)
                {
                    AddTriangle(b0, b1, t1, n0, n1, n1, u, u, u, color);
                    AddTriangle(b0, t1, t0, n0, n1, n0, u, u, u, color);
                }
                else AddTriangle(b0, b1, t0, n0, n1, n0, u, u, u, color);
                if (capTop && radiusTop > 0.0001f)
                    AddFlat(baseCenter + Vector3.up * height, t0, t1, Vector3.up, u, u, u, color);
            }
        }

        /// <summary>Low-poly ellipsoid (UV sphere with `rings` latitude bands), smooth normals.</summary>
        public void AddBlob(Vector3 center, Vector3 radii, int sides, int rings, Color32 color)
        {
            for (int r = 0; r < rings; r++)
            {
                float p0 = Mathf.PI * r / rings, p1 = Mathf.PI * (r + 1) / rings;
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i / (float)sides * Mathf.PI * 2f, a1 = (i + 1) / (float)sides * Mathf.PI * 2f;
                    Vector3 D(float p, float a) => new Vector3(Mathf.Sin(p) * Mathf.Cos(a), Mathf.Cos(p), Mathf.Sin(p) * Mathf.Sin(a));
                    Vector3 d00 = D(p0, a0), d01 = D(p0, a1), d10 = D(p1, a0), d11 = D(p1, a1);
                    Vector3 V(Vector3 d) => center + Vector3.Scale(d, radii);
                    var u = Vector2.zero;
                    if (r > 0) AddTriangle(V(d00), V(d10), V(d01), d00, d10, d01, u, u, u, color);
                    if (r < rings - 1) AddTriangle(V(d01), V(d10), V(d11), d01, d10, d11, u, u, u, color);
                }
            }
        }

        public void Append(MeshBucket other)
        {
            int off = Vertices.Count;
            Vertices.AddRange(other.Vertices); Normals.AddRange(other.Normals); Uvs.AddRange(other.Uvs); Colors.AddRange(other.Colors);
            foreach (int i in other.Indices) Indices.Add(i + off);
        }

        /// <summary>Order-independent-of-allocation hash of the geometry (rounded to 1 cm), for determinism tests.</summary>
        public int ContentHash()
        {
            unchecked
            {
                int h = 19;
                for (int i = 0; i < Vertices.Count; i++)
                {
                    var v = Vertices[i];
                    h = h * 31 + Mathf.RoundToInt(v.x * 100f);
                    h = h * 31 + Mathf.RoundToInt(v.y * 100f);
                    h = h * 31 + Mathf.RoundToInt(v.z * 100f);
                }
                return h * 31 + Indices.Count;
            }
        }
    }

    /// <summary>Per-layer, per-chunk buckets. Triangles go to the chunk containing their centroid.</summary>
    public sealed class MapGeometry
    {
        public readonly float ChunkSize;
        public readonly float Half;
        public readonly int Cells;
        readonly Dictionary<int, MeshBucket>[] _buckets;

        public MapGeometry(float mapHalfSize, float chunkSize)
        {
            Half = mapHalfSize; ChunkSize = chunkSize;
            Cells = Mathf.CeilToInt(mapHalfSize * 2f / chunkSize);
            _buckets = new Dictionary<int, MeshBucket>[(int)MapLayer.Count];
            for (int i = 0; i < _buckets.Length; i++) _buckets[i] = new Dictionary<int, MeshBucket>();
        }

        public int CellOf(float x, float z)
        {
            int cx = Mathf.Clamp(Mathf.FloorToInt((x + Half) / ChunkSize), 0, Cells - 1);
            int cz = Mathf.Clamp(Mathf.FloorToInt((z + Half) / ChunkSize), 0, Cells - 1);
            return cz * Cells + cx;
        }

        public Vector3 CellCenter(int cell)
        {
            int cx = cell % Cells, cz = cell / Cells;
            return new Vector3(-Half + (cx + 0.5f) * ChunkSize, 0f, -Half + (cz + 0.5f) * ChunkSize);
        }

        public MeshBucket Bucket(MapLayer layer, int cell)
        {
            var d = _buckets[(int)layer];
            if (!d.TryGetValue(cell, out var b)) { b = new MeshBucket(); d[cell] = b; }
            return b;
        }

        /// <summary>Bucket of the chunk that contains this point.</summary>
        public MeshBucket At(MapLayer layer, Vector3 p) => Bucket(layer, CellOf(p.x, p.z));

        public bool TryGet(MapLayer layer, int cell, out MeshBucket b) => _buckets[(int)layer].TryGetValue(cell, out b) && b.Indices.Count > 0;

        public SortedSet<int> UsedCells()
        {
            var s = new SortedSet<int>();
            foreach (var d in _buckets) foreach (var kv in d) if (kv.Value.Indices.Count > 0) s.Add(kv.Key);
            return s;
        }

        public int TotalTriangles()
        {
            int t = 0;
            foreach (var d in _buckets) foreach (var kv in d) t += kv.Value.TriangleCount;
            return t;
        }

        public int ContentHash()
        {
            unchecked
            {
                int h = 23;
                for (int l = 0; l < _buckets.Length; l++)
                {
                    var keys = new List<int>(_buckets[l].Keys); keys.Sort();
                    foreach (int k in keys) h = h * 31 + _buckets[l][k].ContentHash() + k;
                }
                return h;
            }
        }

        /// <summary>Converts a bucket to a Mesh (32-bit indices when needed). Returns null when empty.</summary>
        public static Mesh ToMesh(MeshBucket b, string name, bool withAttributes = true)
        {
            if (b == null || b.Indices.Count == 0) return null;
            var m = new Mesh { name = name };
            if (b.Vertices.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(b.Vertices);
            m.SetTriangles(b.Indices, 0, true);
            if (withAttributes) { m.SetNormals(b.Normals); m.SetUVs(0, b.Uvs); m.SetColors(b.Colors); }
            m.RecalculateBounds();
            return m;
        }
    }
}

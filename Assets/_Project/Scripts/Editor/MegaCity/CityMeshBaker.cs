using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>Collects world-space triangles per (key, square cell) and turns them into meshes with 16-bit indices. Reads meshes that are imported without read/write access.</summary>
    public sealed class CityMeshBaker<TKey>
    {
        public sealed class Bucket
        {
            public TKey key; public Vector2Int cell;
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<int> t = new List<int>();
            public readonly Dictionary<long, int> map = new Dictionary<long, int>();
        }

        const int MaxVertices = 65000;
        readonly Dictionary<(TKey, Vector2Int), List<Bucket>> _open = new Dictionary<(TKey, Vector2Int), List<Bucket>>();
        int _source;

        public IEnumerable<Bucket> Buckets => _open.OrderBy(k => k.Key.Item1.ToString()).ThenBy(k => k.Key.Item2.x).ThenBy(k => k.Key.Item2.y).SelectMany(k => k.Value);

        public static (Vector3[] v, Vector3[] n, Vector2[] uv, int[][] tris) Read(Mesh mesh)
        {
            using (var arr = MeshUtility.AcquireReadOnlyMeshData(mesh))
            {
                var d = arr[0]; int c = d.vertexCount;
                using (var v = new Unity.Collections.NativeArray<Vector3>(c, Unity.Collections.Allocator.Temp))
                using (var n = new Unity.Collections.NativeArray<Vector3>(c, Unity.Collections.Allocator.Temp))
                using (var uv = new Unity.Collections.NativeArray<Vector2>(c, Unity.Collections.Allocator.Temp))
                {
                    d.GetVertices(v); if (d.HasVertexAttribute(VertexAttribute.Normal)) d.GetNormals(n); if (d.HasVertexAttribute(VertexAttribute.TexCoord0)) d.GetUVs(0, uv);
                    var tris = new int[d.subMeshCount][];
                    for (int s = 0; s < tris.Length; s++)
                    {
                        var desc = d.GetSubMesh(s);
                        if (desc.topology != MeshTopology.Triangles) { tris[s] = new int[0]; continue; }
                        using (var idx = new Unity.Collections.NativeArray<int>(desc.indexCount, Unity.Collections.Allocator.Temp)) { d.GetIndices(idx, s); tris[s] = idx.ToArray(); }
                    }
                    return (v.ToArray(), n.ToArray(), uv.ToArray(), tris);
                }
            }
        }

        /// <summary>Adds triangles (indices into v) with a transform; every triangle goes to the cell of its centre. `key` may differ per triangle (null-returning selector = one key).</summary>
        public void Add(Vector3[] v, Vector3[] n, Vector2[] uv, int[] tris, Matrix4x4 m, float cellSize, Func<Vector3, Vector3, TKey> keyOf)
        {
            _source++;
            bool flip = m.determinant < 0f; var nm = m.inverse.transpose;
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2]; if (flip) (b, c) = (c, b);
                Vector3 pa = m.MultiplyPoint3x4(v[a]), pb = m.MultiplyPoint3x4(v[b]), pc = m.MultiplyPoint3x4(v[c]), mid = (pa + pb + pc) / 3f, face = Vector3.Cross(pb - pa, pc - pa);
                if (face.sqrMagnitude < 1e-12f) continue;     // no area
                var key = keyOf(mid, face.normalized);
                var cell = float.IsInfinity(cellSize) ? Vector2Int.zero : new Vector2Int(Mathf.FloorToInt(mid.x / cellSize), Mathf.FloorToInt(mid.z / cellSize));
                if (!_open.TryGetValue((key, cell), out var list)) _open[(key, cell)] = list = new List<Bucket>();
                if (list.Count == 0 || list[list.Count - 1].v.Count > MaxVertices - 3) list.Add(new Bucket { key = key, cell = cell });
                var bk = list[list.Count - 1];
                bk.t.Add(Vert(bk, a, pa)); bk.t.Add(Vert(bk, b, pb)); bk.t.Add(Vert(bk, c, pc));
            }

            int Vert(Bucket bk, int i, Vector3 p)
            {
                long id = ((long)_source << 32) | (uint)i;
                if (bk.map.TryGetValue(id, out int j)) return j;
                bk.map[id] = j = bk.v.Count; bk.v.Add(p);
                bk.n.Add(n != null ? nm.MultiplyVector(n[i]).normalized : Vector3.up); bk.uv.Add(uv != null ? uv[i] : Vector2.zero);
                return j;
            }
        }

        public static Mesh ToMesh(Bucket b, string name, bool collisionOnly)
        {
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt16 };
            m.SetVertices(b.v); if (!collisionOnly) { m.SetNormals(b.n); m.SetUVs(0, b.uv); }
            m.SetTriangles(b.t, 0, true);
            if (!collisionOnly) m.Optimize();
            m.RecalculateBounds();
            return m;
        }
    }
}

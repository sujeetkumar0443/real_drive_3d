using System.Collections.Generic;
using RealDrive.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.Vehicles
{
    /// <summary>
    /// Skid-mark trails as pooled mesh strips ("chunks"). Each chunk is a GameObject from <see cref="IPoolService"/>
    /// holding a pre-sized mesh of N quads. Everything (pool objects, meshes, arrays) is created up-front in the
    /// constructor; at runtime only pooled objects are reused and mesh data is rewritten in place (no allocations).
    /// Hard cap: <c>maxChunks * quadsPerChunk</c> quads; when full, the oldest chunk is recycled.
    /// Chunks fade out (hold, then fade) after their trail ends.
    /// </summary>
    public sealed class SkidMarkSystem
    {
        [System.Serializable]
        public struct Settings
        {
            public int maxChunks;
            public int quadsPerChunk;
            public float minSegment;
            public float width;
            public float holdSeconds;
            public float fadeSeconds;
            public float lift;

            public static Settings Default => new Settings
            {
                maxChunks = 16, quadsPerChunk = 40, minSegment = 0.15f, width = 0.26f,
                holdSeconds = 6f, fadeSeconds = 6f, lift = 0.02f,
            };
        }

        sealed class Chunk
        {
            public GameObject go;
            public Mesh mesh;
            public MeshRenderer renderer;
            public MaterialPropertyBlock block;
            public Vector3[] verts;
            public Color32[] colors;
            public Vector2[] uvs;
            public int quads;          // quads written (vertices used = 2 * (quads + 1))
            public float startedAt;
            public float finishedAt = -1f;
            public float alpha = 1f;
            public bool dirty;
            public int wheel = -1;     // wheel currently writing to this chunk, -1 when finished
        }

        struct WheelTrail
        {
            public Chunk chunk;
            public bool hasLast;
            public Vector3 lastPoint;
            public Vector3 lastLeft, lastRight;
        }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        readonly Settings _s;
        readonly IPoolService _pool;
        readonly GameObject _template;
        readonly Dictionary<GameObject, Chunk> _chunks;
        readonly List<Chunk> _active;
        readonly WheelTrail[] _trails;
        readonly Color _tint;

        public int ActiveChunkCount => _active.Count;
        public int MaxQuads => _s.maxChunks * _s.quadsPerChunk;
        public int TotalQuadCount { get { int n = 0; for (int i = 0; i < _active.Count; i++) n += _active[i].quads; return n; } }
        public int ChunkCapacity => _s.maxChunks;

        /// <summary>Mesh of an active chunk (diagnostics/tests).</summary>
        public Mesh GetActiveMesh(int index) => _active[index].mesh;

        /// <summary>Creates a hidden template object a pool can clone (call once, at set-up).</summary>
        public static GameObject CreateTemplate(Material material, Transform parent)
        {
            var go = new GameObject("SkidChunkTemplate");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            go.SetActive(false);
            return go;
        }

        public SkidMarkSystem(IPoolService pool, GameObject template, int wheelCount, Settings settings, Color tint)
        {
            _pool = pool; _template = template; _s = settings; _tint = tint;
            _trails = new WheelTrail[wheelCount];
            _chunks = new Dictionary<GameObject, Chunk>(settings.maxChunks);
            _active = new List<Chunk>(settings.maxChunks);

            // Warm-up: create every pooled object and mesh now, so nothing is created while driving.
            pool.Prewarm(template, settings.maxChunks);
            var tmp = new List<GameObject>(settings.maxChunks);
            for (int i = 0; i < settings.maxChunks; i++)
            {
                var go = pool.Get(template, Vector3.zero, Quaternion.identity, null);
                _chunks[go] = BuildChunk(go);
                tmp.Add(go);
            }
            for (int i = 0; i < tmp.Count; i++) pool.Release(tmp[i]);
        }

        Chunk BuildChunk(GameObject go)
        {
            int maxVerts = 2 * (_s.quadsPerChunk + 1);
            var c = new Chunk
            {
                go = go,
                verts = new Vector3[maxVerts],
                colors = new Color32[maxVerts],
                uvs = new Vector2[maxVerts],
                block = new MaterialPropertyBlock(),
                renderer = go.GetComponent<MeshRenderer>(),
            };
            var indices = new int[_s.quadsPerChunk * 6];
            for (int q = 0; q < _s.quadsPerChunk; q++)
            {
                int v = q * 2, i = q * 6;
                indices[i] = v; indices[i + 1] = v + 1; indices[i + 2] = v + 2;
                indices[i + 3] = v + 1; indices[i + 4] = v + 3; indices[i + 5] = v + 2;
            }
            for (int v = 0; v < maxVerts; v++) c.uvs[v] = new Vector2(v % 2, (v / 2) % 2);

            c.mesh = new Mesh { name = "SkidChunk" };
            c.mesh.MarkDynamic();
            c.mesh.SetVertices(c.verts);
            c.mesh.SetUVs(0, c.uvs);
            c.mesh.SetColors(c.colors);
            c.mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
            c.mesh.bounds = new Bounds(Vector3.zero, new Vector3(4000f, 200f, 4000f));
            go.GetComponent<MeshFilter>().sharedMesh = c.mesh;
            return c;
        }

        Chunk Acquire(int wheel, float now)
        {
            if (_active.Count >= _s.maxChunks) RecycleOldest();
            var go = _pool.Get(_template, Vector3.zero, Quaternion.identity, null);
            var c = _chunks[go];
            c.quads = 0; c.startedAt = now; c.finishedAt = -1f; c.alpha = 1f; c.dirty = false; c.wheel = wheel;
            ApplyAlpha(c, 1f, true);
            _active.Add(c);
            return c;
        }

        void RecycleOldest()
        {
            int oldest = 0;
            for (int i = 1; i < _active.Count; i++)
                if (_active[i].startedAt < _active[oldest].startedAt) oldest = i;
            Retire(oldest);
        }

        void Retire(int index)
        {
            var c = _active[index];
            if (c.wheel >= 0 && c.wheel < _trails.Length && _trails[c.wheel].chunk == c) _trails[c.wheel].chunk = null;
            c.wheel = -1;
            _active.RemoveAt(index);
            _pool.Release(c.go);
        }

        void ApplyAlpha(Chunk c, float alpha, bool force = false)
        {
            if (!force && Mathf.Abs(alpha - c.alpha) < 0.01f) return;
            c.alpha = alpha;
            var col = _tint; col.a = _tint.a * alpha;
            c.block.SetColor(BaseColorId, col);
            c.renderer.SetPropertyBlock(c.block);
        }

        /// <summary>Adds a point to a wheel's trail. <paramref name="direction"/> is the travel direction.</summary>
        public void AddPoint(int wheel, Vector3 point, Vector3 normal, Vector3 direction, float intensity01, float now)
        {
            ref WheelTrail t = ref _trails[wheel];
            point += normal * _s.lift;

            if (t.hasLast && (point - t.lastPoint).sqrMagnitude < _s.minSegment * _s.minSegment) return;

            Vector3 right = Vector3.Cross(normal, direction);
            if (right.sqrMagnitude < 1e-6f) return;
            right = right.normalized * (_s.width * 0.5f);
            byte a = (byte)(Mathf.Clamp01(intensity01) * 255f);

            if (t.chunk == null)
            {
                bool fresh = !t.hasLast;
                Vector3 startL = fresh ? point - right : t.lastLeft;
                Vector3 startR = fresh ? point + right : t.lastRight;
                var c = Acquire(wheel, now);
                t.chunk = c;
                WriteVertexPair(c, 0, startL, startR, a);
                if (fresh)
                {
                    // First sample of a new trail only anchors it; quads start with the next sample.
                    t.lastPoint = point; t.lastLeft = startL; t.lastRight = startR; t.hasLast = true;
                    c.dirty = true;
                    return;
                }
            }
            else if (t.chunk.quads >= _s.quadsPerChunk)
            {
                // Chunk full: finish it and continue the trail seamlessly in a new chunk.
                Finish(t.chunk, now);
                var c = Acquire(wheel, now);
                t.chunk = c;
                WriteVertexPair(c, 0, t.lastLeft, t.lastRight, a);
            }

            var cur = t.chunk;
            Vector3 left = point - right, rightV = point + right;
            cur.quads++;
            WriteVertexPair(cur, cur.quads, left, rightV, a);
            cur.dirty = true;
            t.lastPoint = point; t.lastLeft = left; t.lastRight = rightV; t.hasLast = true;
        }

        void WriteVertexPair(Chunk c, int pairIndex, Vector3 left, Vector3 right, byte alpha)
        {
            int i = pairIndex * 2;
            c.verts[i] = left; c.verts[i + 1] = right;
            var col = new Color32(255, 255, 255, alpha);
            c.colors[i] = col; c.colors[i + 1] = col;
            c.uvs[i] = new Vector2(0f, pairIndex & 1); c.uvs[i + 1] = new Vector2(1f, pairIndex & 1);
        }

        /// <summary>Ends a wheel's trail (wheel stopped slipping or left the ground); the strip then fades out.</summary>
        public void EndTrail(int wheel, float now)
        {
            ref WheelTrail t = ref _trails[wheel];
            if (t.chunk != null) { Finish(t.chunk, now); t.chunk = null; }
            t.hasLast = false;
        }

        void Finish(Chunk c, float now)
        {
            c.finishedAt = now;
            c.wheel = -1;
            c.dirty = true;
        }

        /// <summary>Uploads changed meshes and fades/retires finished chunks. Call once per frame.</summary>
        public void Tick(float now)
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var c = _active[i];
                if (c.dirty)
                {
                    // The mesh keeps a FIXED vertex count (the full arrays) and a fixed index buffer, so vertex,
                    // colour and uv counts always match what the triangles reference. Only the sub-mesh index
                    // count changes, which limits drawing to the quads written so far. Unused vertices are
                    // never referenced by the drawn range. No allocation: arrays are reused as-is.
                    const MeshUpdateFlags flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
                    c.mesh.SetVertices(c.verts, 0, c.verts.Length, flags);
                    c.mesh.SetColors(c.colors, 0, c.colors.Length, flags);
                    c.mesh.SetUVs(0, c.uvs, 0, c.uvs.Length, flags);
                    c.mesh.SetSubMesh(0, new SubMeshDescriptor(0, c.quads * 6), flags);
                    c.dirty = false;
                }

                if (c.finishedAt >= 0f)
                {
                    float age = now - c.finishedAt - _s.holdSeconds;
                    if (age >= _s.fadeSeconds) { Retire(i); continue; }
                    if (age > 0f) ApplyAlpha(c, 1f - age / _s.fadeSeconds);
                }
            }
        }

        /// <summary>Retires every trail immediately (scene reset / car removed).</summary>
        public void Clear()
        {
            for (int w = 0; w < _trails.Length; w++) { _trails[w].chunk = null; _trails[w].hasLast = false; }
            for (int i = _active.Count - 1; i >= 0; i--) Retire(i);
        }

        /// <summary>Destroys the meshes and pooled objects (call from OnDestroy).</summary>
        public void Dispose()
        {
            foreach (var c in _chunks.Values)
            {
                if (c.mesh != null) DestroyObject(c.mesh);
                if (c.go != null) DestroyObject(c.go);
            }
            _chunks.Clear();
            _active.Clear();
        }

        static void DestroyObject(Object o)
        {
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>
    /// GPU-instances the repeated props (lamps, trees, cones): one RenderMeshInstanced call per prop type,
    /// chunks culled by distance and by the camera frustum, then each instance by the frustum. No GameObjects, no shadows on these small props.
    /// </summary>
    public sealed class PropInstancer : MonoBehaviour
    {
        [Serializable] public sealed class ChunkBatch { public Vector3 centre; public float radius; public Matrix4x4[] matrices; }
        [Serializable] public sealed class Entry
        {
            public string name; public Mesh mesh; public Material material; public float maxDistance = 220f;
            public bool nightOnly;   // glow geometry: not drawn while _RDNight is 0
            public ChunkBatch[] batches = Array.Empty<ChunkBatch>();
        }

        [SerializeField] Entry[] entries = Array.Empty<Entry>();
        [SerializeField, Tooltip("Optional; defaults to Camera.main.")] Camera observer;
        readonly Plane[] _planes = new Plane[6];

        public int LastDrawnInstances { get; private set; }
        public int LastDrawCalls { get; private set; }
        public Entry[] Entries => entries;

        public void Configure(Entry[] list) { entries = list; }

        // PROMPT_49: the visible chunks of one prop type are gathered into one draw (two for the street lamps: near and far mesh), so a type costs one SetPass instead of one per chunk
        public const string LampEntryName = "Lamps";
        public const float FarLampDistance = 55f;
        const int MaxPerDraw = 500;
        sealed class Buffers { public Matrix4x4[] near, far; public int nearCount, farCount; }
        readonly Dictionary<Entry, Buffers> _buffers = new Dictionary<Entry, Buffers>();
        Mesh _farLamp;

        void OnDestroy() { if (_farLamp != null) Destroy(_farLamp); }

        Buffers BuffersFor(Entry e)
        {
            if (_buffers.TryGetValue(e, out var b)) return b;
            int total = 0; foreach (var c in e.batches) total += c.matrices != null ? c.matrices.Length : 0;
            _buffers[e] = b = new Buffers { near = new Matrix4x4[total], far = e.name == LampEntryName ? new Matrix4x4[total] : null };
            return b;
        }

        void Submit(in RenderParams rp, Mesh mesh, Matrix4x4[] matrices, int count)
        {
            for (int start = 0; start < count; start += MaxPerDraw)
            {
                Graphics.RenderMeshInstanced(rp, mesh, 0, matrices, Mathf.Min(MaxPerDraw, count - start), start);
                LastDrawCalls++;
            }
        }

        /// <summary>Whether the sphere round the placed mesh touches the view frustum.</summary>
        bool InView(in Matrix4x4 m, in Bounds local)
        {
            Vector3 centre = m.MultiplyPoint3x4(local.center);
            float sx = m.m00 * m.m00 + m.m10 * m.m10 + m.m20 * m.m20, sy = m.m01 * m.m01 + m.m11 * m.m11 + m.m21 * m.m21, sz = m.m02 * m.m02 + m.m12 * m.m12 + m.m22 * m.m22;
            float radius = local.extents.magnitude * Mathf.Sqrt(Mathf.Max(sx, Mathf.Max(sy, sz)));
            for (int k = 0; k < 6; k++) if (_planes[k].GetDistanceToPoint(centre) < -radius) return false;
            return true;
        }

        static readonly int NightId = Shader.PropertyToID("_RDNight");

        public void Draw(Camera cam)
        {
            LastDrawnInstances = 0; LastDrawCalls = 0;
            if (cam == null) return;
            Vector3 cp = cam.transform.position;
            GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            foreach (var e in entries)
            {
                if (e.mesh == null || e.material == null) continue;
                if (e.nightOnly && Shader.GetGlobalFloat(NightId) < 0.02f) continue;
                var rp = new RenderParams(e.material) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = false };
                float max = e.maxDistance;
                var buf = BuffersFor(e);
                buf.nearCount = buf.farCount = 0;
                var local = e.mesh.bounds;
                bool split = buf.far != null && Application.isPlaying;
                foreach (var b in e.batches)
                {
                    if (b.matrices == null || b.matrices.Length == 0) continue;
                    float dx = b.centre.x - cp.x, dz = b.centre.z - cp.z;
                    float lim = max + b.radius;
                    if (dx * dx + dz * dz > lim * lim) continue;
                    var bounds = new Bounds(b.centre + Vector3.up * 5f, new Vector3(b.radius * 2f, 40f, b.radius * 2f));
                    if (!GeometryUtility.TestPlanesAABB(_planes, bounds)) continue;
                    // one draw per type means Unity can no longer cull chunk by chunk, so each instance is tested here
                    foreach (var m in b.matrices)
                    {
                        if (!InView(m, local)) continue;
                        LastDrawnInstances++;
                        if (!split) { buf.near[buf.nearCount++] = m; continue; }
                        float x = m.m03 - cp.x, z = m.m23 - cp.z;
                        if (x * x + z * z < FarLampDistance * FarLampDistance) buf.near[buf.nearCount++] = m; else buf.far[buf.farCount++] = m;
                    }
                }
                Submit(rp, e.mesh, buf.near, buf.nearCount);
                if (buf.farCount > 0)
                {
                    if (_farLamp == null) { _farLamp = MapMeshBuilder.BuildFarLampMesh(e.mesh.bounds.max.y - 0.06f); _farLamp.hideFlags = HideFlags.HideAndDontSave; }
                    Submit(rp, _farLamp, buf.far, buf.farCount);
                }
            }
        }
    }
}

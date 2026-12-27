using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.Vehicles
{
    /// <summary>
    /// Draws the lit lamps of every car (player, traffic, parked) as ONE mesh with one shared material, so all car lights together cost one draw call.
    /// It does not depend on the car's renderers, so lamps look the same at every LOD and on cars drawn by CarBatchRenderer. No Light components.
    /// Callers queue lamps during Update; LateUpdate (or <see cref="Flush"/>) builds and draws the mesh. No allocation per frame after warm-up.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class CarLampBatcher : MonoBehaviour
    {
        public const int MaxLamps = 1500;

        static CarLampBatcher _instance;

        readonly List<Vector3> _verts = new List<Vector3>(1024);
        readonly List<Color> _colours = new List<Color>(1024);
        readonly List<int> _tris = new List<int>(3072);
        Mesh _mesh;
        Material _material;

        public int LastLamps { get; private set; }
        public int LastTriangles { get; private set; }
        public int QueuedLamps => _verts.Count / 5;

        /// <summary>The one batcher of the running game (created on first use, never twice).</summary>
        public static CarLampBatcher Instance
        {
            get
            {
                if (_instance == null) _instance = FindAnyObjectByType<CarLampBatcher>();
                if (_instance == null) _instance = new GameObject("CarLampBatcher").AddComponent<CarLampBatcher>();
                return _instance;
            }
        }

        /// <summary>The batcher if one exists (never creates one).</summary>
        public static CarLampBatcher Current => _instance;

        void Awake()
        {
            if (_instance != null && _instance != this) { Destroy(this); return; }
            _instance = this;
        }

        void OnDestroy()
        {
            if (_instance == this) _instance = null;
            if (_mesh != null) { if (Application.isPlaying) Destroy(_mesh); else DestroyImmediate(_mesh); }
        }

        /// <summary>Queues the lit lamps of one car. `pull` moves them that far towards `viewer` (for the simplified far meshes, which bulge a little). `car` is the car root's local-to-world matrix. Head and tail patches are drawn on every car: several models have lens textures too dark for their glow to read.</summary>
        public void Add(CarLightLayout layout, in Matrix4x4 car, in LampState state, Vector3 viewer = default, float pull = 0f)
        {
            if (layout == null || !state.AnyLit) return;
            var lamps = layout.lamps;
            for (int i = 0; i < lamps.Length; i++)
            {
                var slot = lamps[i].slot;
                if (!CarLampLogic.Lit(slot, state, out var colour) || QueuedLamps >= MaxLamps) continue;
                int o = _verts.Count;
                _verts.Add(car.MultiplyPoint3x4(lamps[i].centre));
                _verts.Add(car.MultiplyPoint3x4(lamps[i].c0)); _verts.Add(car.MultiplyPoint3x4(lamps[i].c1));
                _verts.Add(car.MultiplyPoint3x4(lamps[i].c2)); _verts.Add(car.MultiplyPoint3x4(lamps[i].c3));
                if (pull > 0f) for (int k = o; k < o + 5; k++) _verts[k] += (viewer - _verts[k]).normalized * pull;
                for (int k = 0; k < 5; k++) _colours.Add(colour);
                for (int k = 0; k < 4; k++) { _tris.Add(o); _tris.Add(o + 1 + k); _tris.Add(o + 1 + (k + 1) % 4); }
            }
        }

        void LateUpdate() { Flush(); }

        /// <summary>Draws and clears the queue (also called by the still / statistics tools before a manual camera render).</summary>
        public void Flush()
        {
            LastLamps = QueuedLamps; LastTriangles = _tris.Count / 3;
            if (_verts.Count == 0) { if (_mesh != null) _mesh.Clear(); return; }   // a draw submitted earlier this frame must not keep old lamps
            if (_material == null) { var cat = CarLightCatalog.Load(); _material = cat != null ? cat.lampMaterial : null; }
            if (_material == null) { Clear(); return; }
            if (_mesh == null) { _mesh = new Mesh { name = "CarLamps", hideFlags = HideFlags.HideAndDontSave }; _mesh.MarkDynamic(); }
            var bounds = new Bounds(_verts[0], Vector3.zero);
            for (int i = 1; i < _verts.Count; i++) bounds.Encapsulate(_verts[i]);
            _mesh.Clear();
            _mesh.SetVertices(_verts);
            _mesh.SetColors(_colours);
            _mesh.SetTriangles(_tris, 0, false);
            _mesh.bounds = bounds;
            var rp = new RenderParams(_material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, worldBounds = bounds };
            Graphics.RenderMesh(rp, _mesh, 0, Matrix4x4.identity);
            Clear();
        }

        public void Clear() { _verts.Clear(); _colours.Clear(); _tris.Clear(); }
    }
}

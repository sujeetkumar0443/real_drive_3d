using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>Scene root of the generated map: spawn points, lamp positions and boundary numbers for runtime systems.</summary>
    public sealed class MapRoot : MonoBehaviour
    {
        [SerializeField] int seed;
        [SerializeField] float mapHalfSize = 800f;
        [SerializeField] float warnHalfSize = 775f;
        [SerializeField] float hardHalfSize = 790f;
        [SerializeField, Tooltip("PROMPT_34: the named destinations and pickup stops of this map (a copy of Resources/DestinationCatalog).")] DestinationEntry[] destinations = Array.Empty<DestinationEntry>();
        [SerializeField] PlayerSpawnPoint[] spawns = Array.Empty<PlayerSpawnPoint>();
        [SerializeField] Vector3[] lampHeads = Array.Empty<Vector3>();
        [SerializeField] RoadNetworkData network;
        [SerializeField] MapSettings settings;

        [Header("PROMPT_55: a world that is not a square round the origin")]
        [SerializeField] bool useRect;
        [SerializeField] Vector2 rectMin, rectMax;

        /// <summary>The world uses a rectangle (x, z) instead of the half sizes.</summary>
        public bool UsesRect => useRect;
        public Vector2 RectMin => useRect ? rectMin : new Vector2(-mapHalfSize, -mapHalfSize);
        public Vector2 RectMax => useRect ? rectMax : new Vector2(mapHalfSize, mapHalfSize);
        public void SetRect(Vector2 min, Vector2 max) { useRect = true; rectMin = min; rectMax = max; }

        /// <summary>Metres past the warning line (negative = inside). The warning line lies as far inside the edge as in the square map.</summary>
        public float WarnExcess(Vector3 p)
        {
            if (!useRect) return Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) - warnHalfSize;
            float inset = mapHalfSize - warnHalfSize;
            return Mathf.Max(Mathf.Max(rectMin.x + inset - p.x, p.x - rectMax.x + inset), Mathf.Max(rectMin.y + inset - p.z, p.z - rectMax.y + inset));
        }

        /// <summary>Past the line where the car is returned at once.</summary>
        public bool PastHardLimit(Vector3 p) => WarnExcess(p) > hardHalfSize - warnHalfSize;

        public int Seed => seed;
        public float MapHalfSize => mapHalfSize;
        /// <summary>Beyond this square half size the out-of-bounds warning starts.</summary>
        public float WarnHalfSize => warnHalfSize;
        /// <summary>Beyond this the car is returned immediately.</summary>
        public float HardHalfSize => hardHalfSize;
        public IReadOnlyList<PlayerSpawnPoint> Spawns => spawns;
        public Vector3[] LampHeads => lampHeads;
        public DestinationEntry[] Destinations => destinations;
        public void SetDestinations(DestinationEntry[] list) { destinations = list ?? Array.Empty<DestinationEntry>(); }
        public RoadNetworkData Network => network;
        public MapSettings Settings => settings;

        public void Configure(int seedValue, float half, float warn, float hard, PlayerSpawnPoint[] spawnPoints, Vector3[] lamps, RoadNetworkData net, MapSettings cfg)
        {
            seed = seedValue; mapHalfSize = half; warnHalfSize = warn; hardHalfSize = hard; spawns = spawnPoints; lampHeads = lamps; network = net; settings = cfg;
        }

        public const float WaterTile = 500f;
        readonly List<Mesh> _waterMeshes = new List<Mesh>();

        void Awake() { SplitWater(); }
        void OnDestroy() { foreach (var m in _waterMeshes) if (m != null) Destroy(m); }

        /// <summary>PROMPT_49: the water is one mesh across the whole map, so all of it was drawn whenever any of it was in view. It is cut into tiles (same material, same look) that the camera can cull.</summary>
        void SplitWater()
        {
            var water = transform.Find("Water");
            if (water == null || !water.TryGetComponent(out MeshFilter mf) || !water.TryGetComponent(out MeshRenderer mr) || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;
            var src = mf.sharedMesh; var v = src.vertices; var c = src.colors32; var nrm = src.normals; var t = src.triangles;
            var tiles = new Dictionary<Vector2Int, List<int>>();
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 mid = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                var key = new Vector2Int(Mathf.FloorToInt(mid.x / WaterTile), Mathf.FloorToInt(mid.z / WaterTile));
                if (!tiles.TryGetValue(key, out var list)) tiles[key] = list = new List<int>();
                list.Add(t[i]); list.Add(t[i + 1]); list.Add(t[i + 2]);
            }
            foreach (var kv in tiles)
            {
                var map = new Dictionary<int, int>(); var tv = new List<Vector3>(); var tc = new List<Color32>(); var tn = new List<Vector3>(); var tt = new List<int>(kv.Value.Count);
                foreach (int i in kv.Value)
                {
                    if (!map.TryGetValue(i, out int j)) { map[i] = j = tv.Count; tv.Add(v[i]); if (c.Length > 0) tc.Add(c[i]); if (nrm.Length > 0) tn.Add(nrm[i]); }
                    tt.Add(j);
                }
                var mesh = new Mesh { name = "WaterTile", hideFlags = HideFlags.HideAndDontSave };
                mesh.SetVertices(tv); if (tc.Count > 0) mesh.SetColors(tc); if (tn.Count > 0) mesh.SetNormals(tn);
                mesh.SetTriangles(tt, 0, true);
                _waterMeshes.Add(mesh);
                var go = new GameObject($"Water_{kv.Key.x}_{kv.Key.y}") { layer = water.gameObject.layer };
                go.transform.SetParent(water, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mr.sharedMaterial; r.shadowCastingMode = mr.shadowCastingMode; r.receiveShadows = mr.receiveShadows; r.lightProbeUsage = mr.lightProbeUsage; r.reflectionProbeUsage = mr.reflectionProbeUsage;
            }
            mr.enabled = false;
        }

        /// <summary>True when the ground position is inside the playable square.</summary>
        public bool IsInside(Vector3 p, float margin = 0f) => WarnExcess(p) <= -margin;
    }
}

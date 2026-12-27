using System;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>PROMPT_55: what World_MegaCity tells the shared systems about its ground: the district of a point (traffic and crowd density) and where the sea is. Registers itself as <see cref="WorldRules.Active"/>
    /// before every other script wakes up and takes itself out again when the scene is left, so World_Test keeps its own rules.</summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class CityWorld : MonoBehaviour, IWorldRules
    {
        [Serializable] public struct Zone { public string name; public Vector2 centre; public float radius; public District district; }

        /// <summary>The surface of the sea (the pack's Ocean mesh lies at y = 0).</summary>
        public const float SeaLevel = 0f;

        [SerializeField, Tooltip("The first zone that contains the point wins.")] Zone[] zones = Array.Empty<Zone>();
        [SerializeField] District elsewhere = District.Suburb;
        [SerializeField] Vector2 gridMin;
        [SerializeField] float gridStep = 10f;
        [SerializeField] int gridWidth;
        [SerializeField, Tooltip("1 = open water. Rows of gridWidth cells, from gridMin.")] byte[] water = Array.Empty<byte>();

        public Zone[] Zones => zones;
        public int WaterCells { get { int n = 0; foreach (var b in water) n += b; return n; } }

        public void Configure(Zone[] list, District other, Vector2 min, float step, int width, byte[] cells) { zones = list; elsewhere = other; gridMin = min; gridStep = step; gridWidth = width; water = cells; }

        void Awake() { WorldRules.Active = this; }
        void OnDestroy() { if (ReferenceEquals(WorldRules.Active, this)) WorldRules.Active = null; }

        public District DistrictAt(Vector2 p)
        {
            foreach (var z in zones) if ((p - z.centre).sqrMagnitude <= z.radius * z.radius) return z.district;
            return elsewhere;
        }

        public bool IsWater(Vector2 p)
        {
            if (gridWidth <= 0) return false;
            int x = Mathf.FloorToInt((p.x - gridMin.x) / gridStep), z = Mathf.FloorToInt((p.y - gridMin.y) / gridStep);
            if (x < 0 || x >= gridWidth || z < 0) return false;
            int i = z * gridWidth + x;
            return i < water.Length && water[i] != 0;
        }

        public bool NearWater(Vector2 p, float margin)
        {
            if (IsWater(p)) return true;
            if (margin <= 0f) return false;
            for (int i = 0; i < 8; i++) { float a = i * Mathf.PI * 0.25f; if (IsWater(p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * margin)) return true; }
            return false;
        }

        /// <summary>In the sea: the wheels are under the surface over open water.</summary>
        public bool DeepWater(Vector3 p) => p.y < SeaLevel - 0.1f && IsWater(new Vector2(p.x, p.z));
    }
}

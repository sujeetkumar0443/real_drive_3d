using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.World
{
    public enum CityLayer : byte { Road = 0, Ground, Building, Prop, Tree, Backdrop }

    /// <summary>PROMPT_55: distance culling of the combined city cells (small props near 150 m, trees near 200 m, towers never) with a dithered fade of props and trees before they go (PROMPT_56) and shadow casting only for cells near the camera. A few times per second, no allocation.</summary>
    public sealed class CityLod : MonoBehaviour
    {
        [Serializable] public struct Cell { public Renderer renderer; public CityLayer layer; public Vector3 min, max; public bool casts; [Tooltip("PROMPT_58: draws only into the shadow map; switched off away from the camera.")] public bool shadowOnly; }

        [SerializeField] Cell[] cells = Array.Empty<Cell>();
        [SerializeField, Tooltip("Metres, by CityLayer.")] float[] distances = { 1000f, 1000f, 1000f, 150f, 200f, 10000f };
        [SerializeField] float shadowDistance = 75f, interval = 0.1f;
        [SerializeField, Tooltip("Props and trees fade over this last part of their distance (metres).")] float fadeBand = 35f;
        /// <summary>Shadow pieces stay on out to this many shadow distances: a tower outside the shadow range can still throw its shadow into it.</summary>
        public const float ShadowReach = 2f;
        byte[] _gone;
        float _next;

        public Cell[] Cells => cells;
        public float[] Distances => distances;
        public float ShadowDistance => shadowDistance;
        public void Configure(Cell[] list, float[] byLayer, float shadows) { cells = list; distances = byLayer; shadowDistance = shadows; }

        void OnEnable() { _next = 0f; }
        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + interval;
            var cam = Camera.main;
            if (cam != null) Apply(cam.transform.position);
        }

        /// <summary>Distance on the ground from a point to a cell's box (0 inside).</summary>
        public static float DistanceTo(in Cell c, Vector3 p)
        {
            float dx = Mathf.Max(0f, Mathf.Max(c.min.x - p.x, p.x - c.max.x)), dz = Mathf.Max(0f, Mathf.Max(c.min.z - p.z, p.z - c.max.z));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>0 = solid .. 255 = gone, for a cell at distance d that disappears at distance end.</summary>
        public static byte FadeOf(float d, float end, float band) => (byte)Mathf.RoundToInt(255f * Mathf.Clamp01((d - (end - band)) / Mathf.Max(0.01f, band)));

        public void Apply(Vector3 p)
        {
            if (_gone == null || _gone.Length != cells.Length) _gone = new byte[cells.Length];
            for (int i = 0; i < cells.Length; i++)
            {
                var r = cells[i].renderer; if (r == null) continue;
                float d = DistanceTo(cells[i], p);
                bool on = d < (cells[i].shadowOnly ? shadowDistance * ShadowReach : distances[(int)cells[i].layer]);
                if (r.enabled != on) r.enabled = on;
                if (on && (cells[i].layer == CityLayer.Prop || cells[i].layer == CityLayer.Tree))
                {
                    byte gone = FadeOf(d, distances[(int)cells[i].layer], fadeBand);
                    if (gone != _gone[i] && r is MeshRenderer mr) { _gone[i] = gone; mr.SetShaderUserValue(gone); }
                }
                if (!on || !cells[i].casts || cells[i].shadowOnly) continue;
                var mode = d < shadowDistance ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (r.shadowCastingMode != mode) r.shadowCastingMode = mode;
            }
        }
    }
}

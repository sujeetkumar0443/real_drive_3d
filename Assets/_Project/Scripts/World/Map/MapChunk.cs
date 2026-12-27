using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealDrive.World
{
    /// <summary>One block of the map (a square cell). Everything that can be switched by distance lives here, so streaming can be added later by
    /// enabling/disabling or loading whole chunk objects.</summary>
    public sealed class MapChunk : MonoBehaviour
    {
        [SerializeField] Vector2Int cell;
        [SerializeField] Vector3 centre;
        [SerializeField] float halfSize;
        [SerializeField] Renderer roads, buildingsNear, buildingsFar, props, signs;

        public Vector2Int Cell => cell;
        public Vector3 Centre => centre;
        public float HalfSize => halfSize;
        public Renderer Roads => roads;
        public Renderer BuildingsNear => buildingsNear;
        public Renderer BuildingsFar => buildingsFar;
        public Renderer Props => props;
        public Renderer Signs => signs;

        public void Configure(Vector2Int c, Vector3 center, float half, Renderer r, Renderer near, Renderer far, Renderer p, Renderer s)
        {
            cell = c; centre = center; halfSize = half; roads = r; buildingsNear = near; buildingsFar = far; props = p; signs = s;
        }

        /// <summary>Horizontal distance from a point to the chunk's square (0 inside).</summary>
        public float DistanceTo(Vector3 p)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(p.x - centre.x) - halfSize), dz = Mathf.Max(0f, Mathf.Abs(p.z - centre.z) - halfSize);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        public void ApplyLod(float distance, float nearDistance, float farDistance, float propDistance, float roadDistance, float shadowDistance = 90f)
        {
            Set(buildingsNear, distance < nearDistance);
            if (buildingsNear != null)
            {
                var mode = distance <= shadowDistance ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;   // far buildings never cast shadows
                if (buildingsNear.shadowCastingMode != mode) buildingsNear.shadowCastingMode = mode;
            }
            Set(buildingsFar, distance >= nearDistance && distance < farDistance);
            Set(props, distance < propDistance);
            Set(signs, distance < propDistance);
            Set(roads, distance < roadDistance);
        }

        static void Set(Renderer r, bool on) { if (r != null && r.enabled != on) r.enabled = on; }
    }
}

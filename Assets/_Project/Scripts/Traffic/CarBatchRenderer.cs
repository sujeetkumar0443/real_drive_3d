using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.Traffic
{
    /// <summary>
    /// PROMPT_37: draws the parked cars (and any car without a GameObject renderer) as one RenderMesh call per car: tier 0 = the 3,000-triangle mesh (casts a shadow when asked to),
    /// tier 1 = the far mesh of about 1,200 triangles (no shadow). The material is one of the 12 shared palette materials of the car model (RealDrive/PlaceholderLit mode 5, SRP-batcher compatible, no property block),
    /// so a car costs exactly one draw call and (almost) no extra SetPass. Callers queue cars during Update with <see cref="Add"/>; LateUpdate (or <see cref="Flush"/>) draws them. No allocation per frame.
    /// A GPU-instanced version with a per-instance colour (own shader) was built and measured first: it saved draw calls but cost about 10 more SetPass calls per view, and SetPass is the tight limit
    /// (40) on the Android asset, so it was removed (see Documentation/TrafficDensityNote.md).
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class CarBatchRenderer : MonoBehaviour
    {
        public const int MaxPerGroup = 96, Tiers = 2;

        sealed class Group { public Mesh mesh; public Matrix4x4[] m; public int[] pal; public bool[] shadow; public int n; public Material[] paints; }

        Group[] _groups = Array.Empty<Group>();
        int _modelCount;

        public int LastCars { get; private set; }
        public int LastDrawCalls { get; private set; }

        /// <summary>Registers the meshes of one car model (index = pool index of the model) and its shared palette materials.</summary>
        public void SetModel(int modelIndex, Mesh tier0, Mesh tier1, Material[] paints)
        {
            if (modelIndex < 0) return;
            if (modelIndex >= _modelCount) { _modelCount = modelIndex + 1; Array.Resize(ref _groups, _modelCount * Tiers); }
            _groups[modelIndex * Tiers] = tier0 != null ? new Group { mesh = tier0, paints = paints } : null;
            _groups[modelIndex * Tiers + 1] = tier1 != null ? new Group { mesh = tier1, paints = paints } : null;
        }

        public bool HasModel(int modelIndex, int tier) => modelIndex >= 0 && modelIndex < _modelCount && _groups[modelIndex * Tiers + tier] != null;

        /// <summary>Queues one car. `world` is the matrix of the LOD mesh (car root matrix times the mesh's local matrix). Only tier 0 can cast a shadow, and only when `castShadow` is set.</summary>
        public bool Add(int modelIndex, int tier, in Matrix4x4 world, int paletteIndex, bool castShadow = true)
        {
            if (modelIndex < 0 || modelIndex >= _modelCount) return false;
            var g = _groups[modelIndex * Tiers + tier];
            if (g == null) return false;
            if (g.m == null) { g.m = new Matrix4x4[MaxPerGroup]; g.pal = new int[MaxPerGroup]; g.shadow = new bool[MaxPerGroup]; }
            if (g.n >= MaxPerGroup) return false;
            g.m[g.n] = world; g.pal[g.n] = paletteIndex; g.shadow[g.n] = castShadow && tier == 0; g.n++;
            return true;
        }

        void LateUpdate() { Flush(); }

        /// <summary>Draws and clears the queue (also called by the still / statistics tools).</summary>
        public void Flush()
        {
            LastCars = 0; LastDrawCalls = 0;
            for (int i = 0; i < _groups.Length; i++)
            {
                var g = _groups[i];
                if (g == null || g.n == 0) continue;
                for (int k = 0; k < g.n; k++)
                {
                    Material mat = g.paints != null && g.paints.Length > 0 ? g.paints[Mathf.Clamp(g.pal[k], 0, g.paints.Length - 1)] : null;
                    if (mat == null) continue;
                    var rp = new RenderParams(mat) { shadowCastingMode = g.shadow[k] ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true, worldBounds = new Bounds(g.m[k].GetColumn(3), new Vector3(8f, 4f, 8f)) };
                    Graphics.RenderMesh(rp, g.mesh, 0, g.m[k]);
                    LastCars++; LastDrawCalls++;
                }
                g.n = 0;
            }
        }

        public void Clear() { for (int i = 0; i < _groups.Length; i++) if (_groups[i] != null) _groups[i].n = 0; }
    }
}

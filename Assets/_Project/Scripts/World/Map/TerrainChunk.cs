using UnityEngine;

namespace RealDrive.World
{
    /// <summary>Marker + data of one 250 m terrain chunk (ground mesh). Tier 0 = fine mesh (play area, lake, river), 1 = far (about 60 m cells), 2 = far mountains.</summary>
    public sealed class TerrainChunk : MonoBehaviour
    {
        [SerializeField] int tier;
        [SerializeField] Vector3 centre;
        [SerializeField] float halfSize;
        [SerializeField] Renderer terrainRenderer;

        public int Tier => tier;
        public Vector3 Centre => centre;
        public float HalfSize => halfSize;
        public Renderer TerrainRenderer => terrainRenderer;

        public void Configure(int t, Vector3 c, float half, Renderer r) { tier = t; centre = c; halfSize = half; terrainRenderer = r; }

        Mesh _light;

        /// <summary>PROMPT_49: fine chunks are drawn with a lighter copy (see TerrainRenderSimplifier); the collider keeps the full mesh.</summary>
        void Start()
        {
            if (tier != 0 || terrainRenderer == null || !terrainRenderer.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;
            var full = mf.sharedMesh;
            var plans = MapTerrainMesh.Plan(halfSize * 2f);
            bool Skirt(float dx, float dz)
            {
                foreach (var p in plans) if (Mathf.Abs(p.centre.x - (centre.x + dx)) < 1f && Mathf.Abs(p.centre.z - (centre.z + dz)) < 1f) return p.tier != 0;
                return true;
            }
            var verts = full.vertices; var colours = full.colors32; float s = halfSize * 2f;
            var tris = TerrainRenderSimplifier.Indices(verts, colours, full.triangles, MapTerrainMesh.FineCells, Skirt(0f, -s), Skirt(0f, s), Skirt(-s, 0f), Skirt(s, 0f));
            if (tris == null) return;
            _light = new Mesh { name = full.name, hideFlags = HideFlags.HideAndDontSave };
            _light.vertices = verts; _light.normals = full.normals; _light.colors32 = colours;
            _light.SetTriangles(tris, 0, false);
            _light.bounds = full.bounds;
            _light.UploadMeshData(true);
            mf.sharedMesh = _light;
        }

        void OnDestroy() { if (_light != null) Destroy(_light); }
    }
}

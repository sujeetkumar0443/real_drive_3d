using RealDrive.Navigation;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.Gameplay
{
    /// <summary>
    /// In-world guidance: a glowing ribbon on the road for the next 150 m of the route (ONE pooled mesh of fixed size whose vertices are rewritten 10 times a second, scrolling chevron texture via a property block)
    /// and ONE pooled 3D turn arrow that floats above the junction when the next turn is within 60 m. Transparent unlit materials, no lights, no allocation per frame.
    /// </summary>
    public sealed class RouteGuidance : MonoBehaviour
    {
        public const float Ahead = 150f, Step = 3f, ArrowRange = 60f, RibbonY = 0.10f, HalfWidth = 1.1f;
        const int Slices = (int)(Ahead / Step) + 1;

        [SerializeField, Tooltip("Transparent unlit, double sided (Materials/Levels/Route_Ribbon).")] Material ribbonMaterial;
        [SerializeField, Tooltip("Transparent unlit, double sided (Materials/Levels/Turn_Arrow).")] Material arrowMaterial;

        Mesh _mesh; MeshRenderer _ribbon;
        Vector3[] _v = new Vector3[Slices * 2]; Vector2[] _uv = new Vector2[Slices * 2];
        Transform _arrow; MeshRenderer _arrowR;
        MaterialPropertyBlock _mpb;
        float _nextBuild;
        int _lastVersion = -1;
        Material _ribbonInstance;
        static readonly int StId = Shader.PropertyToID("_BaseMap_ST");

        public void Configure(Material ribbon, Material arrow) { ribbonMaterial = ribbon; arrowMaterial = arrow; }

        void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            _mesh = new Mesh { name = "RouteRibbon" };
            _mesh.MarkDynamic();
            _mesh.vertices = _v; _mesh.uv = _uv;
            var tris = new int[(Slices - 1) * 6];
            for (int i = 0; i < Slices - 1; i++) { int a = i * 2, t = i * 6; tris[t] = a; tris[t + 1] = a + 1; tris[t + 2] = a + 2; tris[t + 3] = a + 2; tris[t + 4] = a + 1; tris[t + 5] = a + 3; }
            _mesh.triangles = tris;
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(2000f, 20f, 2000f));
            var go = new GameObject("RouteRibbon"); go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _ribbon = go.AddComponent<MeshRenderer>();
            if (ribbonMaterial != null) { _ribbonInstance = new Material(ribbonMaterial) { mainTexture = MakeChevron() }; _ribbon.sharedMaterial = _ribbonInstance; }
            Setup(_ribbon); _ribbon.enabled = false;

            var ag = new GameObject("TurnArrow3D"); ag.transform.SetParent(transform, false);
            ag.AddComponent<MeshFilter>().sharedMesh = MakeArrowMesh();
            _arrowR = ag.AddComponent<MeshRenderer>(); if (arrowMaterial != null) _arrowR.sharedMaterial = arrowMaterial;
            Setup(_arrowR); _arrowR.enabled = false; _arrow = ag.transform;
        }

        static void Setup(Renderer r)
        {
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        void OnDestroy() { if (_ribbonInstance != null) Destroy(_ribbonInstance); if (_mesh != null) Destroy(_mesh); }

        public void HideAll() { if (_ribbon != null) _ribbon.enabled = false; if (_arrowR != null) _arrowR.enabled = false; _lastVersion = -1; }

        public void UpdateGuidance(NavigationService nav, bool ribbonOn, bool arrowsOn, float time)
        {
            if (nav == null || !nav.HasTarget || !nav.Route.Valid) { HideAll(); return; }
            var route = nav.Route;

            if (ribbonOn)
            {
                if (time >= _nextBuild || nav.Version != _lastVersion) { _nextBuild = time + 0.1f; _lastVersion = nav.Version; BuildRibbon(route, nav.Along, nav.ProgressIndex); }
                _mpb.SetVector(StId, new Vector4(1f, 1f, 0f, -time * 1.4f));
                _ribbon.SetPropertyBlock(_mpb);
                _ribbon.enabled = true;
            }
            else _ribbon.enabled = false;

            if (arrowsOn && nav.NextTurnIndex >= 0 && nav.DistanceToNextTurn <= ArrowRange)
            {
                var t = route.turns[nav.NextTurnIndex];
                Vector3 dir = new Vector3(t.exitDirection.x, 0f, t.exitDirection.y);
                _arrow.position = new Vector3(t.position.x, t.height + 3.4f + 0.35f * Mathf.Sin(time * 3.2f), t.position.y) - dir * 3f;
                _arrow.rotation = Quaternion.LookRotation(dir, Vector3.up);
                _arrow.localScale = Vector3.one * 6f;
                _arrowR.enabled = true;
            }
            else _arrowR.enabled = false;
        }

        void BuildRibbon(NavRoute route, float along, int hint)
        {
            Vector2 lastP = default, lastD = Vector2.up; bool any = false; float lastH = 0f;
            for (int i = 0; i < Slices; i++)
            {
                float d = along + i * Step;
                if (route.Sample(d, ref hint, out Vector2 p, out Vector2 dir)) { lastP = p; lastD = dir; lastH = route.HeightAt(d, hint); any = true; }
                Vector2 n = new Vector2(lastD.y, -lastD.x) * HalfWidth;
                float v = (along + i * Step) / 4f;
                if (!any) { _v[i * 2] = _v[i * 2 + 1] = Vector3.zero; }
                else { _v[i * 2] = new Vector3(lastP.x - n.x, lastH + RibbonY, lastP.y - n.y); _v[i * 2 + 1] = new Vector3(lastP.x + n.x, lastH + RibbonY, lastP.y + n.y); }
                _uv[i * 2] = new Vector2(0f, v); _uv[i * 2 + 1] = new Vector2(1f, v);
            }
            _mesh.vertices = _v; _mesh.uv = _uv;   // array overloads copy into the mesh without allocating
            _mesh.bounds = new Bounds(new Vector3(lastP.x, lastH, lastP.y), new Vector3(400f, 40f, 400f));
        }

        static Texture2D MakeChevron()
        {
            const int w = 32, h = 64; var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w, v = (y + 0.5f) / h; float side = Mathf.Abs(u - 0.5f);
                    float centre = 0.78f - side * 0.8f; float dist = Mathf.Abs(v - centre);
                    float a = Mathf.Clamp01((0.11f - dist) / 0.04f) * Mathf.Clamp01((0.46f - side) / 0.06f);
                    px[y * w + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "RouteChevron", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            t.SetPixels32(px); t.Apply(true, true);
            return t;
        }

        /// <summary>Flat arrow in the XZ plane pointing +Z (about 1.2 units long).</summary>
        static Mesh MakeArrowMesh()
        {
            var m = new Mesh { name = "TurnArrow" };
            m.vertices = new[] { new Vector3(-0.15f, 0, 0), new Vector3(0.15f, 0, 0), new Vector3(0.15f, 0, 0.6f), new Vector3(-0.15f, 0, 0.6f), new Vector3(-0.5f, 0, 0.6f), new Vector3(0.5f, 0, 0.6f), new Vector3(0, 0, 1.2f) };
            m.triangles = new[] { 0, 3, 2, 0, 2, 1, 4, 6, 5 };
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }
}

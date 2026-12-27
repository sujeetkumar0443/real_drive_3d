using UnityEngine;

namespace RealDrive.World
{
    /// <summary>
    /// Cheap cloud layer: one hemisphere dome (generated once) following the camera, shaded with a scrolling
    /// tiling noise texture and tinted by the time of day. No volumetrics, one draw call, no per-frame allocation.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class CloudLayer : MonoBehaviour
    {
        [SerializeField] TimeOfDaySystem timeOfDay;
        [SerializeField] Material material;
        [SerializeField, Tooltip("Wind drift in noise-texture units per second.")] Vector2 wind = new Vector2(0.004f, 0.0015f);
        [SerializeField, Range(0.4f, 0.98f), Tooltip("Dome radius as a fraction of the camera far plane.")] float radiusFraction = 0.85f;

        static readonly int ScrollId = Shader.PropertyToID("_Scroll");
        static readonly int TintId = Shader.PropertyToID("_Tint");

        Material _instance;
        Transform _camera;
        Vector2 _scroll;

        public void Configure(TimeOfDaySystem system, Material cloudMaterial) { timeOfDay = system; material = cloudMaterial; }

        void Awake()
        {
            var mf = GetComponent<MeshFilter>();
            mf.sharedMesh = BuildDome(32, 10);
            var mr = GetComponent<MeshRenderer>();
            _instance = new Material(material);
            mr.sharedMaterial = _instance;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        void OnDestroy()
        {
            if (_instance != null) Destroy(_instance);
            var mf = GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
        }

        void LateUpdate()
        {
            if (_camera == null)
            {
                var cam = Camera.main;
                if (cam == null) return;
                _camera = cam.transform;
            }
            var c = _camera.GetComponent<Camera>();
            float radius = Mathf.Max(50f, c.farClipPlane * radiusFraction);
            transform.position = _camera.position;
            transform.localScale = new Vector3(radius, radius * 0.35f, radius);

            _scroll += wind * Time.deltaTime;
            _scroll.x = Mathf.Repeat(_scroll.x, 1000f);
            _scroll.y = Mathf.Repeat(_scroll.y, 1000f);
            _instance.SetVector(ScrollId, new Vector4(_scroll.x, _scroll.y, 0f, 0f));
            if (timeOfDay != null) _instance.SetColor(TintId, timeOfDay.Environment.Cloud);
        }

        /// <summary>Unit hemisphere (y >= 0) with the given segment counts.</summary>
        public static Mesh BuildDome(int around, int rings)
        {
            var verts = new Vector3[(around + 1) * (rings + 1)];
            for (int r = 0; r <= rings; r++)
            {
                float el = r / (float)rings * (Mathf.PI * 0.5f);
                float y = Mathf.Sin(el), rr = Mathf.Cos(el);
                for (int a = 0; a <= around; a++)
                {
                    float az = a / (float)around * Mathf.PI * 2f;
                    verts[r * (around + 1) + a] = new Vector3(Mathf.Sin(az) * rr, y, Mathf.Cos(az) * rr);
                }
            }
            var tris = new int[around * rings * 6];
            int t = 0;
            for (int r = 0; r < rings; r++)
                for (int a = 0; a < around; a++)
                {
                    int i0 = r * (around + 1) + a, i1 = i0 + 1, i2 = i0 + around + 1, i3 = i2 + 1;
                    tris[t++] = i0; tris[t++] = i2; tris[t++] = i1;
                    tris[t++] = i1; tris[t++] = i2; tris[t++] = i3;
                }
            var mesh = new Mesh { name = "CloudDome" };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.up * 0.5f, new Vector3(2f, 1f, 2f) * 2f);
            return mesh;
        }
    }
}

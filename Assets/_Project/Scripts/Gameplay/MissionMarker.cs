using RealDrive.UI;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>
    /// Cheap pooled mission markers: two glowing open columns (the next target and the one after it) built from ONE procedural mesh, one shared translucent unlit material,
    /// colours through property blocks set once. No real-time lights; per frame only a position/scale write (a slow pulse).
    /// </summary>
    public sealed class MissionMarker : MonoBehaviour
    {
        [SerializeField, Tooltip("Translucent unlit material (Materials/Levels/Marker_Glow).")] Material glow;
        [SerializeField] float columnHeight = 14f;

        Transform[] _t = new Transform[2];
        Renderer[] _r = new Renderer[2];
        float[] _radius = new float[2];
        Vector3[] _src = new Vector3[2];
        static Mesh s_tube;

        public void Configure(Material m) { glow = m; }

        void Awake()
        {
            if (s_tube == null) s_tube = BuildTube(24);
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("Marker" + i);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = s_tube;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = glow;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
                mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                var mpb = new MaterialPropertyBlock();
                var c = i == 0 ? UiTheme.MarkerPickup : UiTheme.MarkerDrop;
                c.a = 0.5f;
                mpb.SetColor("_BaseColor", c); mpb.SetColor("_Color", c);
                mr.SetPropertyBlock(mpb);
                _t[i] = go.transform; _r[i] = mr;
                go.SetActive(false);
            }
        }

        /// <summary>Slot 0 = pickup (yellow), slot 1 = drop-off (green). Current target, 1 = the one after. Places the column on the ground below the given position.</summary>
        public void Place(int slot, Vector3 position, float radius)
        {
            if (_t[slot].gameObject.activeSelf && _radius[slot] == radius && Mathf.Abs(_src[slot].x - position.x) < 0.01f && Mathf.Abs(_src[slot].z - position.z) < 0.01f) return;   // unchanged: no ray cast
            _src[slot] = position;
            if (Physics.Raycast(position + Vector3.up * 30f, Vector3.down, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore)) position.y = hit.point.y;
            _t[slot].position = position; _radius[slot] = radius;
            _t[slot].gameObject.SetActive(true);
            Pulse(slot, 0f);
        }

        public void Hide(int slot) { if (_t[slot] != null) _t[slot].gameObject.SetActive(false); }
        public void HideAll() { Hide(0); Hide(1); }

        void Update()
        {
            float time = Time.time;
            for (int i = 0; i < 2; i++) if (_t[i] != null && _t[i].gameObject.activeSelf) Pulse(i, time);
        }

        void Pulse(int i, float time)
        {
            float k = 1f + 0.06f * Mathf.Sin(time * 3f + i);
            _t[i].localScale = new Vector3(_radius[i] * k, columnHeight, _radius[i] * k);
        }

        /// <summary>Open unit tube (radius 1, height 1, base on y = 0), both sides visible.</summary>
        static Mesh BuildTube(int seg)
        {
            var v = new Vector3[(seg + 1) * 2]; var n = new Vector3[v.Length]; var tri = new int[seg * 12];
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f; float x = Mathf.Cos(a), z = Mathf.Sin(a);
                v[i * 2] = new Vector3(x, 0f, z); v[i * 2 + 1] = new Vector3(x, 1f, z);
                n[i * 2] = n[i * 2 + 1] = new Vector3(x, 0f, z);
            }
            int t = 0;
            for (int i = 0; i < seg; i++)
            {
                int a = i * 2, b = i * 2 + 1, c = (i + 1) * 2, d = (i + 1) * 2 + 1;
                tri[t++] = a; tri[t++] = b; tri[t++] = c; tri[t++] = c; tri[t++] = b; tri[t++] = d;
                tri[t++] = a; tri[t++] = c; tri[t++] = b; tri[t++] = c; tri[t++] = d; tri[t++] = b;
            }
            var m = new Mesh { name = "MarkerTube" };
            m.vertices = v; m.normals = n; m.triangles = tri; m.RecalculateBounds();
            return m;
        }
    }
}

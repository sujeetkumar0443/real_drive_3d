using System.Collections.Generic;
using RealDrive.Levels;
using RealDrive.Vehicles;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RealDrive.UI
{
    /// <summary>
    /// Owns the ONE preview car on the garage turntable. The preview is visual only: only the "Model" and "Wheels" children of the player car prefab are copied,
    /// so it has no Rigidbody, colliders, lights, audio or scripts and can never drive or fall. No per-frame allocations.
    /// </summary>
    public sealed class GarageCarViewer : MonoBehaviour
    {
        /// <summary>Turntable angle of a newly shown car: a three-quarter view with the nose to the right (yaw 180 = facing the camera, minus 30).</summary>
        public const float StartAngle = 30f;
        public const float AppearSeconds = 0.25f, FitLength = 4.6f;

        public Camera viewCamera;
        [Tooltip("Soft black blob for the contact shadow (one mesh under the car, one draw call).")] public Material shadowMaterial;
        public const float ShadowLift = 0.004f;
        Mesh _shadow;
        [Tooltip("Stands on the pedestal; turned by the rotator.")] public Transform turntable;
        [Tooltip("Pedestal disc / shadow, moved together with the turntable.")] public Transform pedestal;

        readonly TurntableRotator _rotator = new TurntableRotator();
        readonly List<Material> _materials = new List<Material>();
        GameObject _car;
        CarInfo _info;
        float _fit = 1f, _appear = 1f, _length = 1f;
        Vector3 _size;
        float _halfWidth;   // free half width for the car, part of the screen width; 0 = no limit
        public float Fit => _fit;

        /// <summary>The car must stay between these heights of the screen (title above, car strip below), 0 = bottom.</summary>
        public const float LowestY = 0.18f, HighestY = 0.87f;

        public TurntableRotator Rotator => _rotator;
        public GameObject Preview => _car;
        public CarInfo Shown => _info;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), EmissionId = Shader.PropertyToID("_EmissionColor");

        /// <summary>Copies the visual parts of a player car prefab. Paint materials are copied and tinted (returned in `owned`; the caller destroys them).</summary>
        public static GameObject CreateVisual(GameObject prefab, Transform parent, List<Material> owned)
        {
            var root = new GameObject("PreviewCar_" + (prefab != null ? prefab.name : "none"));
            if (parent != null) root.transform.SetParent(parent, false);
            if (prefab == null) return root;
            foreach (var part in new[] { "Model", "Wheels" })
            {
                var source = prefab.transform.Find(part);
                if (source == null) continue;
                var copy = Instantiate(source.gameObject, root.transform, false);
                copy.name = part;
            }
            var info = prefab.GetComponent<PlayerCarInfo>();
            if (info != null && info.paint != null)
                foreach (var m in CopyMaterials(prefab, root, info.paint, owned)) m.SetColor(BaseColorId, info.paintColour);
            // lamps in their "off" look (in the game VehicleLights does this; the preview has no scripts)
            var lights = prefab.GetComponent<VehicleLights>();
            if (lights != null)
                foreach (var group in new[] { lights.Headlights, lights.BrakeLights })
                {
                    if (group == null || !group.emissive || group.renderers == null) continue;
                    foreach (var r in group.renderers)
                    {
                        if (r == null) continue;
                        foreach (var m in CopyMaterials(prefab, root, r, owned))
                        {
                            m.SetColor(EmissionId, group.emissionOff);
                            if (group.tintBase) m.SetColor(BaseColorId, group.baseOff);
                        }
                    }
                }
            return root;
        }

        /// <summary>Gives the copy's renderer that matches `source` (same path under the prefab) its own materials and returns them.</summary>
        static List<Material> CopyMaterials(GameObject prefab, GameObject root, Renderer source, List<Material> owned)
        {
            var made = new List<Material>();
            string path = source.transform.name;
            for (var t = source.transform.parent; t != null && t != prefab.transform; t = t.parent) path = t.name + "/" + path;
            var target = root.transform.Find(path);
            var renderer = target != null ? target.GetComponent<Renderer>() : null;
            if (renderer == null) return made;
            var mats = renderer.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                mats[i] = new Material(mats[i]) { name = mats[i].name + " (garage)" };
                made.Add(mats[i]); owned?.Add(mats[i]);
            }
            renderer.sharedMaterials = mats;
            return made;
        }

        /// <summary>World bounds of the enabled renderers.</summary>
        public static Bounds BoundsOf(GameObject go)
        {
            var b = new Bounds(go.transform.position, Vector3.zero);
            bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return b;
        }

        /// <summary>Puts this car on the turntable (the previous one is destroyed) at the start angle, with a short scale-in.</summary>
        public void Show(CarInfo info, bool animate = true)
        {
            if (info == _info && _car != null) return;
            Clear();
            _info = info;
            if (info == null || turntable == null) return;
            turntable.localRotation = Quaternion.identity;
            turntable.localScale = Vector3.one;
            _car = CreateVisual(info.previewPrefab, turntable, _materials);
            var b = BoundsOf(_car);
            var wheels = WheelBounds(_car);
            float ground = b.min.y;
            if (wheels.Count > 0) { ground = float.MaxValue; foreach (var w in wheels) ground = Mathf.Min(ground, w.min.y); }
            // centre over the turntable axis, the lowest wheel point exactly on the turntable top
            var move = new Vector3(turntable.position.x - b.center.x, turntable.position.y - ground, turntable.position.z - b.center.z);
            _car.transform.position += move;
            b.center += move;
            for (int i = 0; i < wheels.Count; i++) { var w = wheels[i]; w.center += move; wheels[i] = w; }
            AddShadow(b, wheels);
            _length = Mathf.Max(b.size.x, b.size.z); _size = b.size;
            Refit();
            _rotator.Reset(StartAngle);
            _appear = animate && Application.isPlaying ? 0f : 1f;
            Apply();
        }

        /// <summary>World bounds of each wheel (the children of "Wheels").</summary>
        public static List<Bounds> WheelBounds(GameObject car)
        {
            var list = new List<Bounds>();
            var root = car.transform.Find("Wheels");
            if (root == null) return list;
            foreach (Transform wheel in root)
            {
                bool any = false; var b = new Bounds();
                foreach (var r in wheel.GetComponentsInChildren<Renderer>())
                {
                    if (!r.enabled) continue;
                    if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
                }
                if (any) list.Add(b);
            }
            return list;
        }

        /// <summary>One flat mesh on the turntable: a wide soft ellipse under the body and a darker spot under each wheel. It is a child of the car, so it turns with it.</summary>
        void AddShadow(Bounds body, List<Bounds> wheels)
        {
            if (shadowMaterial == null) return;
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            float y = turntable.position.y + ShadowLift;
            void Blob(Vector3 centre, float width, float length)
            {
                int n = verts.Count;
                foreach (var (dx, dz) in new[] { (0f, 0f), (0f, 1f), (1f, 1f), (1f, 0f) })
                {
                    verts.Add(_car.transform.InverseTransformPoint(new Vector3(centre.x + (dx - 0.5f) * width, y, centre.z + (dz - 0.5f) * length)));
                    uvs.Add(new Vector2(dx, dz));
                }
                tris.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
            }
            Blob(body.center, body.size.x * 1.45f, body.size.z * 1.3f);
            Blob(body.center, body.size.x * 1.05f, body.size.z * 0.95f);
            foreach (var w in wheels) Blob(w.center, Mathf.Max(0.5f, w.size.x * 2f), Mathf.Max(0.6f, w.size.z * 1.1f));
            _shadow = new Mesh { name = "ContactShadow" };
            _shadow.SetVertices(verts); _shadow.SetUVs(0, uvs); _shadow.SetTriangles(tris, 0); _shadow.RecalculateBounds();
            var go = new GameObject("ContactShadow", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(_car.transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = _shadow;
            var mr = go.GetComponent<MeshRenderer>(); mr.sharedMaterial = shadowMaterial; mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        }

        public void Clear()
        {
            if (_shadow != null) { Release(_shadow); _shadow = null; }
            if (_car != null) { _car.SetActive(false); Release(_car); _car = null; }
            foreach (var m in _materials) if (m != null) Release(m);
            _materials.Clear();
            _info = null;
        }

        static void Release(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        /// <summary>Sets the rotation and the appear scale from the rotator.</summary>
        public void Apply()
        {
            if (turntable == null) return;
            turntable.localRotation = Quaternion.Euler(0f, 180f - _rotator.Angle, 0f);
            float k = Mathf.SmoothStep(0.85f, 1f, _appear) * _fit;
            turntable.localScale = new Vector3(k, k, k);
        }

        /// <summary>Puts the car at `viewportX` of the screen and keeps it `halfWidth` (part of the screen width) to each side at every angle, so it never covers the panels.</summary>
        public void Frame(float viewportX, float halfWidth)
        {
            CentreAt(viewportX); _halfWidth = halfWidth; Refit(); Apply();
        }

        void Refit()
        {
            float fit = _length > 0.1f ? Mathf.Min(FitLength / _length, 1.15f) : 1f;
            if (_car != null && viewCamera != null && turntable != null && _halfWidth > 0f)
                for (int pass = 0; pass < 3; pass++) fit *= Mathf.Min(1f, Room(fit));
            _fit = fit;
        }

        /// <summary>How much of the free space the turning car uses at this scale: below 1 = it is too large by that factor.</summary>
        float Room(float scale)
        {
            var cam = viewCamera.transform; var origin = turntable.position;
            float tan = Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad), aspect = viewCamera.aspect;
            var mid = cam.InverseTransformPoint(origin); float centreX = 0.5f + mid.x / mid.z / (2f * tan * aspect), baseY = 0.5f + mid.y / mid.z / (2f * tan);
            float wide = 0f, high = 0f, low = 0f;
            float w = _size.x * 0.5f, h = _size.y, l = _size.z * 0.5f;
            // the car's outline without the empty corners of its box
            var outline = new[] { new Vector3(w, 0.5f * h, 0.72f * l), new Vector3(0.66f * w, 0.5f * h, l), new Vector3(0.8f * w, h, 0.45f * l), new Vector3(w, 0f, 0.72f * l) };
            for (int yaw = 0; yaw < 360; yaw += 15)
            {
                var turn = Quaternion.Euler(0f, yaw, 0f);
                foreach (var o in outline)
                    for (int side = 0; side < 4; side++)
                    {
                        var p = cam.InverseTransformPoint(origin + turn * new Vector3((side & 1) == 0 ? o.x : -o.x, o.y, (side & 2) == 0 ? o.z : -o.z) * scale);
                        wide = Mathf.Max(wide, Mathf.Abs(0.5f + p.x / p.z / (2f * tan * aspect) - centreX));
                        float y = 0.5f + p.y / p.z / (2f * tan); high = Mathf.Max(high, y - baseY); low = Mathf.Max(low, baseY - y);
                    }
            }
            float room = _halfWidth / Mathf.Max(wide, 1e-4f);
            room = Mathf.Min(room, (HighestY - baseY) / Mathf.Max(high, 1e-4f));
            return Mathf.Min(room, (baseY - LowestY) / Mathf.Max(low, 1e-4f));
        }

        /// <summary>Moves car and pedestal so they appear at this horizontal viewport position (0..1).</summary>
        public void CentreAt(float viewportX)
        {
            if (viewCamera == null || turntable == null) return;
            var cam = viewCamera.transform;
            float depth = Vector3.Dot(turntable.position - cam.position, cam.forward);
            float x = cam.position.x + (viewportX - 0.5f) * 2f * depth * Mathf.Tan(viewCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) * viewCamera.aspect;
            var p = turntable.position; p.x = x; turntable.position = p;
            if (pedestal != null) { var q = pedestal.position; q.x = x; pedestal.position = q; }
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _rotator.Tick(dt);
            if (_appear < 1f) _appear = Mathf.Min(1f, _appear + dt / AppearSeconds);
            Apply();
        }

        void OnDestroy() { foreach (var m in _materials) if (m != null) Release(m); _materials.Clear(); }

        /// <summary>
        /// One still picture of a car with a transparent background (rendered on black and on white to get the alpha). Used once per car that has no thumbnail, and by the builder.
        /// The car is placed far below the garage so nothing else is in the picture.
        /// </summary>
        public static Texture2D Snapshot(GameObject prefab, int width, int height, Scene scene = default)
        {
            var owned = new List<Material>();
            var car = CreateVisual(prefab, null, owned);
            var camGo = new GameObject("SnapshotCamera", typeof(Camera));
            if (scene.IsValid()) { SceneManager.MoveGameObjectToScene(car, scene); SceneManager.MoveGameObjectToScene(camGo, scene); }
            car.transform.SetPositionAndRotation(new Vector3(0f, -500f, 0f), Quaternion.Euler(0f, 150f, 0f));
            var b = BoundsOf(car);
            var cam = camGo.GetComponent<Camera>();
            cam.enabled = false; cam.fieldOfView = 20f; cam.clearFlags = CameraClearFlags.SolidColor; cam.nearClipPlane = 0.3f; cam.farClipPlane = 100f;
            if (scene.IsValid()) cam.scene = scene;
            float aspect = (float)width / height;
            float half = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            cam.transform.rotation = Quaternion.Euler(10f, 0f, 0f);
            // the closest distance at which all eight corners of the bounds are inside the picture
            var inverse = Quaternion.Inverse(cam.transform.rotation);
            float distance = 0f;
            for (int i = 0; i < 8; i++)
            {
                var corner = inverse * Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                distance = Mathf.Max(distance, Mathf.Abs(corner.x) / (half * aspect) - corner.z, Mathf.Abs(corner.y) / half - corner.z);
            }
            cam.transform.position = b.center - cam.transform.forward * distance;
            var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.aspect = aspect;
            var black = Grab(cam, rt, Color.black);
            var white = Grab(cam, rt, Color.white);
            var a = black.GetPixels(); var w = white.GetPixels();
            for (int i = 0; i < a.Length; i++)
            {
                float alpha = Mathf.Clamp01(1f - ((w[i].r - a[i].r) + (w[i].g - a[i].g) + (w[i].b - a[i].b)) / 3f);
                var c = alpha > 0.004f ? new Color(Mathf.Clamp01(a[i].r / alpha), Mathf.Clamp01(a[i].g / alpha), Mathf.Clamp01(a[i].b / alpha), alpha) : Color.clear;
                a[i] = c;
            }
            var result = new Texture2D(width, height, TextureFormat.RGBA32, false);
            result.SetPixels(a); result.Apply();
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            Release(black); Release(white); Release(camGo); Release(car);
            foreach (var m in owned) Release(m);
            return result;
        }

        static Texture2D Grab(Camera cam, RenderTexture rt, Color background)
        {
            cam.backgroundColor = background;
            cam.Render();
            var previous = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            RenderTexture.active = previous;
            return tex;
        }
    }
}

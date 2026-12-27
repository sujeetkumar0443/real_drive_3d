using UnityEngine;

namespace RealDrive.World
{
    /// <summary>
    /// Small flock of low-poly birds circling loosely near the camera, daytime only. All bird objects are created once
    /// (pooled: never instantiated or destroyed while playing). Birds beyond the cull distance are hidden and
    /// re-seated near the player. The wing flap runs in the shader.
    /// </summary>
    public sealed class BirdFlock : MonoBehaviour
    {
        [SerializeField] TimeOfDaySystem timeOfDay;
        [SerializeField] Material material;
        [SerializeField, Range(0, 24), Tooltip("Hard cap on simultaneously flying birds.")] int maxBirds = 8;
        [SerializeField] float cullDistance = 220f;
        [SerializeField] float orbitRadiusMin = 25f, orbitRadiusMax = 70f;
        [SerializeField] float heightMin = 22f, heightMax = 55f;
        [SerializeField] float birdScale = 0.9f;

        static readonly int PhaseId = Shader.PropertyToID("_Phase");

        struct Bird
        {
            public Transform t; public Renderer r;
            public Vector3 center; public float radius, height, angle, angularSpeed, bobPhase, scale01;
            public bool hidden;
        }

        Bird[] _birds;
        Transform _camera;
        Mesh _mesh;
        MaterialPropertyBlock _block;
        int _activeTarget;

        public int MaxBirds => maxBirds;
        public int ActiveBirdCount { get; private set; }

        public void Configure(TimeOfDaySystem system, Material birdMaterial, int max)
        {
            timeOfDay = system; material = birdMaterial; maxBirds = max;
        }

        /// <summary>How many birds should be flying for a daylight level (0 at night, all of them in full day).</summary>
        public static int TargetCount(float daylight01, int max)
        {
            if (max <= 0 || daylight01 < 0.15f) return 0;
            float f = Mathf.InverseLerp(0.15f, 0.8f, daylight01);
            return Mathf.Clamp(Mathf.CeilToInt(max * f), 1, max);
        }

        void Awake()
        {
            _mesh = BuildBirdMesh();
            _block = new MaterialPropertyBlock();
            _birds = new Bird[Mathf.Max(0, maxBirds)];
            var rng = new System.Random(1234);
            for (int i = 0; i < _birds.Length; i++)
            {
                var go = new GameObject("Bird_" + i, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(transform, false);
                go.GetComponent<MeshFilter>().sharedMesh = _mesh;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                _block.SetFloat(PhaseId, (float)(rng.NextDouble() * 6.283));
                r.SetPropertyBlock(_block);
                r.enabled = false;
                _birds[i] = new Bird { t = go.transform, r = r, hidden = true, bobPhase = (float)(rng.NextDouble() * 6.283) };
                Reseat(ref _birds[i], Vector3.zero, rng);
            }
        }

        void OnDestroy() { if (_mesh != null) Destroy(_mesh); }

        System.Random _seatRng = new System.Random(77);

        void Reseat(ref Bird b, Vector3 around, System.Random rng)
        {
            float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float dist = Mathf.Lerp(30f, 110f, (float)rng.NextDouble());
            b.center = around + new Vector3(Mathf.Sin(ang) * dist, 0f, Mathf.Cos(ang) * dist);
            b.radius = Mathf.Lerp(orbitRadiusMin, orbitRadiusMax, (float)rng.NextDouble());
            b.height = Mathf.Lerp(heightMin, heightMax, (float)rng.NextDouble());
            b.angle = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float dir = rng.NextDouble() < 0.5 ? -1f : 1f;
            b.angularSpeed = dir * Mathf.Lerp(0.12f, 0.25f, (float)rng.NextDouble()); // rad/s -> 20-50 s per loop
        }

        void Update()
        {
            if (_birds.Length == 0) return;
            if (_camera == null)
            {
                var cam = Camera.main;
                if (cam == null) return;
                _camera = cam.transform;
            }
            Vector3 target = _camera.position;
            float daylight = timeOfDay != null ? timeOfDay.Daylight01 : 1f;
            _activeTarget = TargetCount(daylight, _birds.Length);
            float dt = Time.deltaTime;
            int active = 0;

            for (int i = 0; i < _birds.Length; i++)
            {
                ref Bird b = ref _birds[i];
                bool wanted = i < _activeTarget;
                // Fade by scaling so birds never pop in or out.
                b.scale01 = Mathf.MoveTowards(b.scale01, wanted ? 1f : 0f, dt * 0.5f);
                if (b.scale01 <= 0.001f)
                {
                    if (!b.hidden) { b.r.enabled = false; b.hidden = true; }
                    continue;
                }

                b.angle += b.angularSpeed * dt;
                Vector3 pos = b.center + new Vector3(Mathf.Sin(b.angle) * b.radius,
                                                     b.height + Mathf.Sin(b.angle * 2.3f + b.bobPhase) * 2.5f,
                                                     Mathf.Cos(b.angle) * b.radius);

                float flatDist = Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(target.x, target.z));
                if (flatDist > cullDistance)
                {
                    // Far away: hide and re-seat near the player so the flock follows the car.
                    if (!b.hidden) { b.r.enabled = false; b.hidden = true; }
                    Reseat(ref b, new Vector3(target.x, 0f, target.z), _seatRng);
                    continue;
                }

                Vector3 tangent = new Vector3(Mathf.Cos(b.angle), 0f, -Mathf.Sin(b.angle)) * Mathf.Sign(b.angularSpeed);
                b.t.SetPositionAndRotation(pos, Quaternion.LookRotation(tangent, Vector3.up) * Quaternion.Euler(0f, 0f, -Mathf.Sign(b.angularSpeed) * 12f));
                b.t.localScale = Vector3.one * (birdScale * b.scale01);
                if (b.hidden) { b.r.enabled = true; b.hidden = false; }
                active++;
            }
            ActiveBirdCount = active;
        }

        /// <summary>Procedural low-poly bird (6 verts, 4 triangles). uv.x = wing-tip factor used by the flap shader.</summary>
        public static Mesh BuildBirdMesh()
        {
            var mesh = new Mesh { name = "PLACEHOLDER_Bird" };
            mesh.vertices = new[]
            {
                new Vector3(0f, 0f, 0.45f),   // 0 nose
                new Vector3(-0.1f, 0f, 0.05f),// 1 left root
                new Vector3(0.1f, 0f, 0.05f), // 2 right root
                new Vector3(0f, 0f, -0.45f),  // 3 tail
                new Vector3(-1f, 0f, -0.15f), // 4 left wing tip
                new Vector3(1f, 0f, -0.15f),  // 5 right wing tip
            };
            mesh.uv = new[] { Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.right, Vector2.right };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3, 1, 4, 3, 2, 3, 5 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

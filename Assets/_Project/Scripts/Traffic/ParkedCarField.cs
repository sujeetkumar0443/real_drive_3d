using System;
using RealDrive.Vehicles;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>
    /// PROMPT_37 parked cars: static, no GameObject per car. The baked list (ParkedCarPlanner) is drawn through CarBatchRenderer: the 3,000-triangle mesh out to the same screen-size distance as moving cars (TrafficLodRules.Lod1Reach, with hysteresis; shadow within 22 m),
    /// the far mesh without shadow from there to 120 m, nothing beyond; at most 40 cars are drawn per frame (the nearest in the camera frustum). A small pool of box colliders follows the nearest cars to the player, so a
    /// parked car is a solid obstacle like any other static prop. No allocation per frame.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class ParkedCarField : MonoBehaviour
    {
        public const int MaxVisible = 40, ColliderPool = 14;
        public const float DrawDistance = 120f, ShadowDistance = 30f, NearShadowDistance = 22f, ColliderDistance = 45f;   // NearShadowDistance <= ShadowDistance

        [SerializeField] ParkedCar[] cars = Array.Empty<ParkedCar>();
        [SerializeField] int[] fleet = Array.Empty<int>();            // parked-fleet slot -> pool index of the car model
        [SerializeField] CarBatchRenderer instancer;
        [SerializeField] TrafficManager manager;
        [SerializeField] float roadY = 0.04f;

        float[] _key; int[] _idx; int _n;
        Matrix4x4[] _local; float[] _height; byte[] _tier; bool _localReady;
        readonly Plane[] _planes = new Plane[6];
        BoxCollider[] _colliders; int[] _assigned;
        Camera _cam;
        float _nextCollider;

        public int Count => cars.Length;
        public int LastVisible { get; private set; }
        public ParkedCar[] Cars => cars;
        public int[] Fleet => fleet;
        public void Configure(ParkedCar[] list, int[] fleetModels, CarBatchRenderer inst, TrafficManager mgr) { cars = list; fleet = fleetModels; instancer = inst; manager = mgr; }

        void Awake()
        {
            if (instancer == null) instancer = GetComponent<CarBatchRenderer>();
            if (manager == null) manager = GetComponent<TrafficManager>();
            _key = new float[cars.Length]; _idx = new int[cars.Length];
            _colliders = new BoxCollider[ColliderPool]; _assigned = new int[ColliderPool];
            for (int i = 0; i < ColliderPool; i++)
            {
                var go = new GameObject("ParkedCarCollider_" + i) { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                var bc = go.AddComponent<BoxCollider>();
                bc.size = new Vector3(1.7f, 1.3f, 4.2f); bc.center = new Vector3(0f, 0.65f, 0f);
                go.SetActive(false);
                _colliders[i] = bc; _assigned[i] = -1;
            }
        }

        void PrepareLocal()
        {
            _localReady = true;
            if (manager == null) return;
            _local = new Matrix4x4[fleet.Length * 2]; _height = new float[fleet.Length];
            for (int f = 0; f < fleet.Length; f++)
            {
                var car = manager.PoolCar(fleet[f]);
                if (car == null || car.model == null) { _local[f * 2] = _local[f * 2 + 1] = Matrix4x4.identity; continue; }
                car.Prepare();
                _height[f] = car.model.height;
                _local[f * 2 + 1] = car.Lod2Local;
                _local[f * 2] = car.model.lod1 != null ? car.transform.worldToLocalMatrix * car.model.lod1.transform.localToWorldMatrix : car.Lod2Local;
            }
        }

        void Update()
        {
            if (_cam == null) _cam = Camera.main;
            if (_cam == null) return;
            Queue(_cam);
            if (Time.unscaledTime >= _nextCollider) { _nextCollider = Time.unscaledTime + 0.5f; UpdateColliders(); }
        }

        /// <summary>Queues the parked cars that `cam` sees (at most 40) on the CarBatchRenderer.</summary>
        public void Queue(Camera cam)
        {
            if (cars.Length == 0 || instancer == null) { LastVisible = 0; return; }
            if (_key == null || _key.Length != cars.Length) { _key = new float[cars.Length]; _idx = new int[cars.Length]; }
            if (!_localReady) PrepareLocal();
            Vector3 cp = cam.transform.position;
            GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            _n = 0;
            float max2 = DrawDistance * DrawDistance;
            for (int i = 0; i < cars.Length; i++)
            {
                float dx = cars[i].pos.x - cp.x, dz = cars[i].pos.y - cp.z;
                float d2 = dx * dx + dz * dz;
                if (d2 > max2) continue;
                bool vis = true;
                for (int k = 0; k < 6; k++)
                {
                    var pl = _planes[k];
                    if (pl.normal.x * cars[i].pos.x + pl.normal.y * (roadY + cars[i].y) + pl.normal.z * cars[i].pos.y + pl.distance < -3f) { vis = false; break; }
                }
                if (!vis) continue;
                _key[_n] = d2; _idx[_n] = i; _n++;
            }
            if (_n > MaxVisible) Array.Sort(_key, _idx, 0, _n);
            int draw = Mathf.Min(_n, MaxVisible);
            if (_tier == null || _tier.Length != cars.Length) { _tier = new byte[cars.Length]; for (int i = 0; i < _tier.Length; i++) _tier[i] = Unset; }
            int shown = 0;
            for (int k = 0; k < draw; k++)
            {
                var c = cars[_idx[k]];
                int slot = Mathf.Clamp(c.model, 0, fleet.Length - 1);
                int idx = _idx[k];
                float dist = Mathf.Sqrt(Dist2(c, cp));
                float reach = TrafficLodRules.Lod1Reach(_height != null && _height[slot] > 0f ? _height[slot] : 1.4f, cam.fieldOfView);
                int tier = TierFor(dist, reach, _tier[idx] == Unset ? -1 : _tier[idx]);
                _tier[idx] = (byte)tier;
                var root = Matrix4x4.TRS(new Vector3(c.pos.x, roadY + c.y, c.pos.y), Quaternion.Euler(0f, c.yaw, 0f), Vector3.one);
                if (!instancer.Add(fleet[slot], tier, root * _local[slot * 2 + tier], c.colour, dist < NearShadowDistance)) continue;
                shown++;
                if (manager != null && manager.IsDark)
                {
                    var car = manager.PoolCar(fleet[slot]);
                    if (car != null) CarLampBatcher.Instance.Add(car.Layout, root, TrafficLamps.Parked(true), cp, TrafficLamps.FarPull);
                }
            }
            LastVisible = shown;
        }

        const byte Unset = 255;

        /// <summary>Mesh of a parked car: 0 = 3,000 triangles, 1 = far. `current` is the mesh it has now (-1 = none yet).</summary>
        public static int TierFor(float distance, float lod1Reach, int current = -1) =>
            current < 0 ? (distance < lod1Reach ? 0 : 1)
            : current == 0 ? (distance >= lod1Reach + TrafficLodRules.Hysteresis ? 1 : 0)
            : (distance < lod1Reach - TrafficLodRules.Hysteresis ? 0 : 1);

        static float Dist2(ParkedCar c, Vector3 cp) { float dx = c.pos.x - cp.x, dz = c.pos.y - cp.z; return dx * dx + dz * dz; }

        /// <summary>The nearest cars to the player get a box collider (a few at a time; static, so they cost nothing while nobody drives into them).</summary>
        void UpdateColliders()
        {
            Vector3 p = manager != null && manager.PlayerPosition.HasValue ? manager.PlayerPosition.Value : (_cam != null ? _cam.transform.position : Vector3.zero);
            float lim = ColliderDistance * ColliderDistance;
            // keep an assignment while its car is still within range
            for (int c = 0; c < ColliderPool; c++)
            {
                int a = _assigned[c];
                if (a >= 0 && Dist2(cars[a], p) > lim * 1.44f) { _assigned[c] = -1; _colliders[c].gameObject.SetActive(false); }
            }
            for (int i = 0; i < cars.Length; i++)
            {
                float di = Dist2(cars[i], p);
                if (di > lim) continue;
                bool has = false;
                int free = -1, farthest = -1; float fd = -1f;
                for (int c = 0; c < ColliderPool; c++)
                {
                    if (_assigned[c] == i) { has = true; break; }
                    if (_assigned[c] < 0) { if (free < 0) free = c; }
                    else { float dc = Dist2(cars[_assigned[c]], p); if (dc > fd) { fd = dc; farthest = c; } }
                }
                if (has) continue;
                if (free < 0) { if (farthest >= 0 && fd > di) free = farthest; else continue; }   // the nearest cars to the player keep the colliders
                _assigned[free] = i;
                var t = _colliders[free].transform;
                t.SetPositionAndRotation(new Vector3(cars[i].pos.x, roadY + cars[i].y, cars[i].pos.y), Quaternion.Euler(0f, cars[i].yaw, 0f));
                _colliders[free].gameObject.SetActive(true);
            }
        }
    }
}

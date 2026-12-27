using System;
using RealDrive.Core;
using RealDrive.Vehicles;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Crowd
{
    /// <summary>
    /// PROMPT_38 / PROMPT_58 pedestrians. Owns the pool of 40 persons (instantiated once, no runtime Instantiate / Destroy afterwards), keeps at most 32 of them around the player, most of them ahead of him, places them (CrowdManager.Places.cs)
    /// in a ring of 15 to 95 m (never in view within 45 m, never in a mission ring or near the waiting passenger), despawns beyond 115 m, scales the number by district and hour, and steps them.
    /// The crowd never blocks the mission, the traffic, the minimap or the HUD: no colliders, no physics. Pause stops it; <see cref="ClearAll"/> removes everybody (level start / restart).
    /// </summary>
    [DefaultExecutionOrder(55)]
    public sealed partial class CrowdManager : MonoBehaviour
    {
        public static CrowdManager Instance { get; private set; }

        [SerializeField] CrowdPathData paths;
        [SerializeField] GameObject[] prefabs = Array.Empty<GameObject>();     // the 20 crowd prefabs, index = model
        [SerializeField, Range(0f, 1f)] float density = 1f;
        [SerializeField] int seed = 3838;

        readonly float[] _dist = new float[CrowdRules.PoolSize]; readonly int[] _lod = new int[CrowdRules.PoolSize];
        CrowdPerson[] _pool = Array.Empty<CrowdPerson>(); CrowdPerson[] _active = new CrowdPerson[CrowdRules.PoolSize]; int _activeCount;
        readonly CrowdWorld _world = new CrowdWorld();
        System.Random _rng;
        Transform _player; Rigidbody _body; Camera _cam; TimeOfDaySystem _tod;
        float _nextPass, _nextFind, _dense = 1f, _hours = 12f, _dark; int _target; bool _pausedApplied; bool _poolReady;
        bool _manual; Vector2 _manualPlayer, _manualCamPos, _manualCamFwd; float _manualHours, _manualDark; float _manualKmh; bool _manualCar; Vector2 _manualCarPos;
        long _ticks; double _msSum, _msPeak; int _msFrames; int _drawnPeak, _trisPeak;
        public float HalfFovDeg = 56f;
        /// <summary>Stepped simulation (editor): people walk and decide, nothing is drawn or animated.</summary>
        [NonSerialized] public bool LogicOnly;

        public int ActiveCount => _activeCount;
        public int PoolSize => _pool.Length;
        public int Target => _target;
        public float Density => density;
        public CrowdPathData Paths => paths;
        public CrowdPerson Active(int i) => _active[i];
        public float TimingAverageMs => _msFrames > 0 ? (float)(_msSum / _msFrames) : 0f;
        public float TimingPeakMs => (float)_msPeak;
        public int PeakDrawn => _drawnPeak; public int PeakTriangles => _trisPeak;
        public void ResetTiming() { _msSum = 0; _msPeak = 0; _msFrames = 0; _drawnPeak = 0; _trisPeak = 0; }
        static double Ms(long ticks) => ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        public int DrawnCount { get { int n = 0; for (int i = 0; i < _activeCount; i++) if (_active[i].Drawn) n++; return n; } }
        public int DrawnTriangles { get { int n = 0; for (int i = 0; i < _activeCount; i++) n += _active[i].Triangles; return n; } }

        public void Configure(CrowdPathData data, GameObject[] crowdPrefabs) { paths = data; prefabs = crowdPrefabs; }
        public void SetDensity(float d) { density = Mathf.Clamp01(d); }

        /// <summary>The pickup / drop-off rings of the active mission: nobody is spawned inside them (12 m clear zone) and nobody walks into them.</summary>
        public void SetMissionRings(bool hasA, Vector2 a, bool hasB, Vector2 b) { _world.zones.hasRingA = hasA; _world.zones.ringA = a; _world.zones.hasRingB = hasB; _world.zones.ringB = b; }
        /// <summary>The waiting passenger (8 m clear zone).</summary>
        public void SetPassengerPosition(bool has, Vector2 p) { _world.zones.hasPassenger = has; _world.zones.passenger = p; }

        /// <summary>Removes everybody (level start, restart).</summary>
        public void ClearAll()
        {
            while (_activeCount > 0) Despawn(_activeCount - 1);
            _nextPass = 0f; _fill = true;      // the street is there from the first frame of the new picture
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { enabled = false; return; }
            Instance = this;
            if (paths == null || prefabs == null || prefabs.Length < CrowdRules.ModelCount) { Debug.LogWarning("[Crowd] No path data or prefabs assigned: the crowd is off.", this); enabled = false; return; }
            BuildPool();
            _tod = FindAnyObjectByType<TimeOfDaySystem>();
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Instantiates the pool (inactive). Called by Awake; tests call it after Configure.</summary>
        public void BuildPool()
        {
            if (_poolReady) return;
            _poolReady = true;
            paths.Prepare();
            _rng = new System.Random(seed); PreparePlaces();
            _pool = new CrowdPerson[CrowdRules.PoolSize];
            for (int i = 0; i < _pool.Length; i++)
            {
                var go = Instantiate(prefabs[CrowdRules.PoolModel(i)], transform);
                go.name = "Person_" + i;
                var p = go.GetComponent<CrowdPerson>();
                p.PoolIndex = i; p.InitOnce();
                _pool[i] = p;
            }
        }

        // ------------------------------------------------------------------ frame

        void Update()
        {
            if (_cam == null) _cam = Camera.main;
            if (_player == null && Time.unscaledTime >= _nextFind) { _nextFind = Time.unscaledTime + 1f; var vc = FindAnyObjectByType<VehicleController>(); if (vc != null) { _player = vc.transform; _body = vc.GetComponent<Rigidbody>(); } }
            if (_player == null || _cam == null) return;
            Vector3 pp = _player.position, cp = _cam.transform.position, cf = _cam.transform.forward;
            float kmh = _body != null ? _body.linearVelocity.magnitude * 3.6f : 0f;
            Tick(Time.deltaTime, new Vector2(pp.x, pp.z), new Vector2(cp.x, cp.z), new Vector2(cf.x, cf.z), _tod != null ? _tod.Hours : 12f, _tod != null ? _tod.Darkness01 : 0f, true, new Vector2(pp.x, pp.z), kmh, cp.y, _body != null && kmh > 3f ? new Vector2(_body.linearVelocity.x, _body.linearVelocity.z).normalized : new Vector2(_player.forward.x, _player.forward.z));
        }

        /// <summary>One crowd step with the world given explicitly (Update calls it; tests and the stills call it directly).</summary>
        public void Tick(float dt, Vector2 player, Vector2 camPos, Vector2 camForward, float hours, float darkness, bool hasCar, Vector2 carPos, float carKmh, float camHeight = 2f, Vector2 carForward = default)
        {
            if (!_poolReady) return;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            bool paused = GamePauseState.Paused;
            if (paused != _pausedApplied) { _pausedApplied = paused; for (int i = 0; i < _activeCount; i++) _active[i].SetPaused(paused); }
            if (paused) return;

            _hours = hours; _dark = darkness;
            _world.paths = paths; _world.hasCar = hasCar; _world.carPos = carPos; _world.carKmh = carKmh; _world.carForward = carForward == default ? camForward.normalized : carForward; _world.traffic = CrossingControl.Traffic;
            var z = _world.zones; z.player = player; z.camPos = camPos; z.camForward = camForward; z.halfFovDeg = HalfFovDeg; _world.zones = z;

            _clock += dt; if (_clock >= _nextPass || _manual) { _nextPass = _clock + 0.25f; Pass(player, camPos, camForward); }
            KeepApart();

            int frame = Application.isPlaying ? Time.frameCount : ++_frames;
            // choose every tier first, then apply the triangle cap, then apply once (a demoted person must not swap meshes every frame)
            int tris = 0;
            for (int i = 0; i < _activeCount; i++)
            {
                var p = _active[i];
                p.Step(dt, _world);
                float d = Vector2.Distance(p.Position2, camPos);
                float dy = camHeight - paths.walkY; d = Mathf.Sqrt(d * d + dy * dy * 0.25f);
                _dist[i] = d; _lod[i] = LogicOnly ? 2 : CrowdRules.LodFor(d, p.Lod);
                tris += p.TrianglesAt(_lod[i]);
            }
            // triangle cap: demote the farthest full meshes to the light mesh
            while (tris > CrowdRules.MaxTriangles)
            {
                int far = -1;
                for (int i = 0; i < _activeCount; i++) if (_lod[i] == 0 && (far < 0 || _dist[i] > _dist[far])) far = i;
                if (far < 0) break;
                _lod[far] = 1; tris -= _active[far].TrianglesAt(0) - _active[far].TrianglesAt(1);
            }
            for (int i = 0; i < _activeCount; i++) _active[i].ApplyLod(_lod[i], _dist[i], frame, dt);
            int drawn = 0; for (int i = 0; i < _activeCount; i++) if (_active[i].Drawn) drawn++;
            if (drawn > _drawnPeak) _drawnPeak = drawn; if (tris > _trisPeak) _trisPeak = tris;
            double ms = Ms(System.Diagnostics.Stopwatch.GetTimestamp() - t0); _msSum += ms; _msFrames++; if (ms > _msPeak) _msPeak = ms;
        }

        /// <summary>Tests: step with the passed values (no camera, player or time system lookup); every call also runs the spawn pass.</summary>
        public void ManualTick(float dt, Vector2 player, Vector2 camPos, Vector2 camForward, float hours, float darkness, bool hasCar, Vector2 carPos, float carKmh)
        {
            _manual = true; Tick(dt, player, camPos, camForward, hours, darkness, hasCar, carPos, carKmh);
        }

        /// <summary>A pool person whose model differs from the neighbours within 15 m, keeping the male / female counts balanced.</summary>
        CrowdPerson PickModel(Vector2 spot)
        {
            int female = 0, male = 0;
            for (int i = 0; i < _activeCount; i++) { if (CrowdRules.IsFemale(_active[i].Model)) female++; else male++; }
            bool wantFemale = female < male || (female == male && _rng.Next(2) == 0);
            CrowdPerson best = null; int bestScore = int.MinValue; int ties = 0;
            for (int i = 0; i < _pool.Length; i++)
            {
                var c = _pool[i]; if (c.Active) continue;
                int score = 0;
                if (CrowdRules.IsFemale(c.Model) == wantFemale) score += 2;
                bool clash = false;
                for (int j = 0; j < _activeCount; j++) if (_active[j].Model == c.Model && Vector2.Distance(_active[j].Position2, spot) < 15f) { clash = true; break; }
                if (!clash) score += 4;
                if (score > bestScore) { bestScore = score; best = c; ties = 1; }
                else if (score == bestScore && _rng.Next(++ties) == 0) best = c;
            }
            return best;
        }

        /// <summary>QA / stills: puts a person (the given model, or any free one) on a chain; counts as active. Returns null when the pool is empty.</summary>
        public CrowdPerson DebugSpawn(int chain, float s, int dir, int model = -1, float speed = 1.2f)
        {
            CrowdPerson c = null;
            if (_activeCount >= CrowdRules.MaxActive) return null;
            for (int i = 0; i < _pool.Length; i++) if (!_pool[i].Active && (model < 0 || _pool[i].Model == model)) { c = _pool[i]; break; }
            if (c == null) return null;
            c.Activate(paths, chain, s, dir, speed, (float)_rng.NextDouble(), false, -1, -1f, 0f, 0f);
            _active[_activeCount++] = c;
            return c;
        }

        void Despawn(int index)
        {
            var p = _active[index];
            p.Deactivate();
            _active[index] = _active[--_activeCount]; _active[_activeCount] = null;
        }
    }
}

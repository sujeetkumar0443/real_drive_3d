using System;
using System.Collections.Generic;
using RealDrive.Core;
using RealDrive.Vehicles;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Traffic
{
    /// <summary>Diagnostics: why a car is (nearly) standing.</summary>
    public enum StopReason : byte { None, Red, Yellow, JunctionOwned, ExitNotClear, LaneGap, SphereCast, Hit, DeadEnd, SpawnBlocked, CastOtherPath, People, Count }

    [Serializable]
    public sealed class SignalHead
    {
        public Renderer renderer;            // the static body of the junction (poles, arms, housings, dark lenses)
        public int junction;
        public int phase;
        public Renderer[] lenses;            // one per colour, in SignalColour order (red, yellow, green)
        public Renderer[] glows;             // same order; only the lit one is enabled
        [NonSerialized] public int shown;    // 1 + the SignalColour on display, 0 = not set yet
    }

    /// <summary>
    /// Ambient traffic: owns the pool of car prefabs placed in the scene (no runtime Instantiate/Destroy), spawns and despawns cars around the
    /// player, steps them along the lane graph (IDM following, curve speed, stop lines, conflict-based junction reservation, timed lights) and animates the lights.
    /// Cheap: kinematic cars, distance-based update rate, no allocations in the update loop.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed partial class TrafficManager : MonoBehaviour
    {
        public static TrafficManager Instance { get; private set; }

        [SerializeField] LaneGraphData graph;
        [SerializeField, Tooltip("PROMPT_58: the graph of navigation and levels (one lane per direction). Empty = the traffic's own graph.")] LaneGraphData drivingGraph;
        [SerializeField] TrafficCar[] pool = Array.Empty<TrafficCar>();
        [SerializeField] SignalHead[] signalHeads = Array.Empty<SignalHead>();
        [SerializeField] Material[] signalMaterials = new Material[4];   // off, red, yellow, green (whole-head materials of the old heads; unused since PROMPT_42)

        /// <summary>Junction entries from an approach lane, counted by the light shown at that moment (SignalColour order).</summary>
        public int[] SignalEntries { get; } = new int[3];
        public int SignalHeadCount => signalHeads.Length;
        public void SetSignals(SignalHead[] heads) { signalHeads = heads; }
        [SerializeField, HideInInspector] Material headOff, headOn, brakeOff, brakeDim, brakeOn;   // unused since the lens materials are per car (kept so the scene still loads)
        [SerializeField, Range(0, 60)] int maxCars = 40;
        [SerializeField, Tooltip("PROMPT_37: draw calls the moving traffic may add to a frame (sets MaxCars).")] int drawBudget = TrafficBudget.DefaultDrawBudget;
        [SerializeField, Tooltip("PROMPT_37: draw calls the individually drawn cars (LOD0 / LOD1) in view may use per frame; a car that does not fit drops to the next cheaper tier.")] int visibleDrawBudget = 40;
        [SerializeField] CarBatchRenderer instancer;
        [SerializeField, Range(0f, 1f)] float density = 1f;
        [SerializeField, Tooltip("Standstill gap to the player car (m).")] float playerGap = 10f;
        [SerializeField] float roadY = 0.04f;
        [SerializeField] int seed = 12345;

        System.Random _rng;
        TrafficCar[] _active;
        int _activeCount;
        List<TrafficCar>[] _laneCars;
        JunctionBook _book;
        SignalCycle[] _cycles;
        Vector2[] _positions;
        Transform _player; Rigidbody _playerBody; Transform _cam; Camera _camC;
        float _nextSpawn, _nextSignals, _nextFind, _darkness;
        TimeOfDaySystem _tod;
        int _tick, _target;
        readonly Plane[] _planes = new Plane[6];
        int[] _order;
        bool _hasRingA, _hasRingB; Vector2 _ringA, _ringB;
        // timing of the traffic update (Update + the FixedUpdate steps of the frame), milliseconds
        long _fixedTicks; double _msSum, _msPeak; int _msFrames;
        public float TimingAverageMs => _msFrames > 0 ? (float)(_msSum / _msFrames) : 0f;
        public float TimingPeakMs => (float)_msPeak;
        long _drawTicks, _stepTicks, _poolTicks;
        /// <summary>Average milliseconds per frame of the LOD pass, of the car steps and of the pool pass.</summary>
        public Vector3 TimingParts => _msFrames == 0 ? Vector3.zero : new Vector3((float)Ms(_drawTicks), (float)Ms(_stepTicks - _poolTicks), (float)Ms(_poolTicks)) / _msFrames;
        public void ResetTiming() { _drawTicks = _stepTicks = _poolTicks = 0; _msSum = 0; _msPeak = 0; _msFrames = 0; }
        static double Ms(long ticks) => ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        /// <summary>The pickup / drop-off rings of the active mission: no car is spawned inside them (a ring is cleared of new traffic, not of existing cars).</summary>
        public void SetMissionRings(bool hasA, Vector2 a, bool hasB, Vector2 b) { _hasRingA = hasA; _ringA = a; _hasRingB = hasB; _ringB = b; }
        static Color[] _palette => TrafficPaint.Palette;

        public int ActiveCount => _activeCount;

        // ---- stepped simulation (PROMPT_39 diagnostics and tests): the same spawn pass and car step as in play, driven by an own clock and observer ----
        bool _sim; float _simTime, _simManage; Vector2 _simCamPos, _simCamFwd;
        float Now => _sim ? _simTime : Time.time;
        public float SimTime => _simTime;
        /// <summary>Cars removed because they stood too long (deadlock recovery), and cars that left each junction, since the start.</summary>
        public int StuckRemoved { get; private set; }
        public int[] JunctionPasses { get; private set; } = Array.Empty<int>();
        public void SimBegin() { _sim = true; _simTime = 0f; _simManage = 0f; if (_active == null) Awake(); }
        public void SimStep(float dt, Transform observer, Vector2 camForward, float darkness = 0f)
        {
            _player = observer; _darkness = darkness;
            _simCamFwd = camForward; _simCamPos = new Vector2(observer.position.x, observer.position.z) - camForward.normalized * 8f;
            Physics.SyncTransforms();
            FixedTick(dt, observer.position);
            _simTime += dt;
        }
        /// <summary>Diagnostics: how many active cars are at each LOD (index = lod, last = culled/unset).</summary>
        public int[] LodCounts()
        {
            var r = new int[5];
            for (int i = 0; i < _activeCount; i++) { int l = _active[i].Lod; r[l < 0 || l > 3 ? 4 : l]++; }
            return r;
        }
        /// <summary>Cars are now full models (interior, 12-18 draws each): the simultaneous count is capped so the scene stays near its draw-call budget.</summary>
        [Obsolete("Replaced by the budget based MaxCars (PROMPT_37); kept so old callers compile.")] public const int DrawCallCap = 12;
        /// <summary>Most cars that may exist at once: the draw-call budget (full cars at their real cost, far cars at 1), the pool and the serialized maximum, times the density setting.</summary>
        /// <summary>QA only: >= 0 replaces the budget based capacity (used to measure the old 12-car behaviour).</summary>
        public int DebugCapacityOverride = -1;
        public int MaxCapacity => DebugCapacityOverride >= 0 ? DebugCapacityOverride : Mathf.Min(maxCars, TrafficBudget.MaxCars(drawBudget, MaxFullDetailCars, TrafficBudget.AverageFullCost, pool.Length));
        public int MaxCars => Mathf.RoundToInt(MaxCapacity * density);
        public float Density => density;
        /// <summary>Cars wanted around the player right now: MaxCars scaled by the district and the time of day.</summary>
        public int TargetCars => _target;
        public CarBatchRenderer Instancer => instancer;
        /// <summary>QA / stills: put an inactive pool car (the given one, or any) on a lane position as normal traffic. Returns it, or null when there is none free.</summary>
        public TrafficCar DebugSpawn(int laneId, float s, int poolIndex = -1)
        {
            if (graph == null || laneId < 0 || laneId >= graph.lanes.Length) return null;
            TrafficCar car = null;
            if (poolIndex >= 0 && poolIndex < pool.Length && pool[poolIndex] != null && !pool[poolIndex].active) car = pool[poolIndex];
            else if (poolIndex < 0) car = PickModel(false);
            if (car == null) return null;
            Spawn(car, laneId, s);
            return car;
        }
        public TrafficCar ActiveAt(int i) => _active[i];
        public Vector3? PlayerPosition => _player != null ? _player.position : (Vector3?)null;
        public TrafficCar PoolCar(int i) => pool[i];
        public int PoolSize => pool.Length;
        public LaneGraphData Graph => graph;
        /// <summary>The graph the player's routes use: the same roads, one lane per direction.</summary>
        public LaneGraphData DrivingGraph => drivingGraph != null ? drivingGraph : graph;
        public void SetDrivingGraph(LaneGraphData g) { drivingGraph = g; }
        /// <summary>Cars seen in the picture (drawn, not behind a building) at the last pool pass.</summary>
        public int SeenCars { get; private set; }
        /// <summary>Test / diagnostics hook: a car appeared (distance to the camera, in the picture, hidden, first fill) or went away.</summary>
        public Action<TrafficCar, float, bool, bool, bool> Appeared, Vanished;

        public void Configure(LaneGraphData g, TrafficCar[] cars, SignalHead[] heads, Material[] signals, Material hOff, Material hOn, Material bOff, Material bDim, Material bOn)
        {
            graph = g; pool = cars; signalHeads = heads; signalMaterials = signals; headOff = hOff; headOn = hOn; brakeOff = bOff; brakeDim = bDim; brakeOn = bOn;
        }

        public void SetDensity(float d) { density = Mathf.Clamp01(d); }

        /// <summary>Removes every active car (level start/retry); new cars spawn again around the player on the next pool pass.</summary>
        public void ClearAll()
        {
            if (_active == null) return;
            while (_activeCount > 0) Despawn(_activeCount - 1);
            _nextSpawn = 0f; _simManage = 0f; _fill = true;      // the street is there from the first frame of the new picture
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { enabled = false; return; }
            Instance = this;
            if (graph == null) { Debug.LogError("[Traffic] No lane graph assigned.", this); enabled = false; return; }
            graph.Prepare(); if (drivingGraph != null && drivingGraph != graph) drivingGraph.Prepare();
            _spots = new TrafficSpawnIndex(graph); _beside = new int[graph.lanes.Length]; int single = DrivingGraph.lanes.Length;
            for (int i = 0; i < _beside.Length; i++) { _beside[i] = -1; if (i < single && !graph.lanes[i].isConnector) for (int k = single; k < graph.lanes.Length; k++) if (!graph.lanes[k].isConnector && graph.lanes[k].segment == graph.lanes[i].segment && graph.lanes[k].junction == graph.lanes[i].junction) _beside[i] = k; }
            _rng = new System.Random(seed);
            _active = new TrafficCar[Mathf.Max(pool.Length, 1)];
            _positions = new Vector2[_active.Length];
            _laneCars = new List<TrafficCar>[graph.lanes.Length];
            for (int i = 0; i < _laneCars.Length; i++) _laneCars[i] = new List<TrafficCar>(4);
            _book = new JunctionBook(graph) { Cleared = PastMeeting };
            JunctionPasses = new int[graph.junctions.Length]; _claims = new TrafficCar[graph.junctions.Length]; _claimEnd = new float[graph.junctions.Length];
            PrepareCrossings();
            _cycles = new SignalCycle[graph.junctions.Length];
            for (int i = 0; i < _cycles.Length; i++) _cycles[i] = CycleFor(graph, i);
            if (instancer == null) instancer = GetComponent<CarBatchRenderer>();
            _order = new int[_active.Length];
            for (int i = 0; i < pool.Length; i++)
            {
                var c = pool[i];
                if (c == null) continue;
                c.Init(); c.SetActive(false);
                c.PoolIndex = i;
                if (instancer != null)
                {
                    c.Prepare();
                    var m1 = c.model != null && c.model.lod1 != null ? c.model.lod1.GetComponent<MeshFilter>() : null;
                    instancer.SetModel(i, m1 != null ? m1.sharedMesh : null, c.Lod2Mesh, c.model != null ? ParkedPaint(c.model.lodPaint) : null);
                }
            }
            _tod = FindAnyObjectByType<TimeOfDaySystem>(); if (Application.isPlaying) gameObject.AddComponent<CityLevelDriver>();
        }

        readonly Dictionary<Material, Material> _parkedPaint = new Dictionary<Material, Material>();
        /// <summary>The 12 shared far paints once more for the parked cars: they have no renderer, so these fade by distance (the last 15 m before they are culled).</summary>
        Material[] ParkedPaint(Material[] paints)
        {
            var r = new Material[paints.Length];
            for (int i = 0; i < r.Length; i++)
            {
                if (paints[i] == null) continue;
                if (!_parkedPaint.TryGetValue(paints[i], out r[i])) { r[i] = new Material(paints[i]) { name = paints[i].name + " (parked)", hideFlags = HideFlags.DontSave }; r[i].EnableKeyword("_RD_FADE"); r[i].SetFloat("_FadeFar", ParkedCarField.DrawDistance); _parkedPaint[paints[i]] = r[i]; }
            }
            return r;
        }

        /// <summary>Shows one colour on every light (still images).</summary>
        public void ForceSignals(SignalColour colour) { foreach (var h in signalHeads) if (h.lenses != null && h.lenses.Length == 3) { h.shown = 0; ShowSignal(h, colour); } }

        void ShowSignal(SignalHead h, SignalColour colour)
        {
            int lit = (int)colour;
            if (h.shown == lit + 1) return;
            h.shown = lit + 1;
            for (int c = 0; c < 3; c++)
            {
                if (h.lenses[c] != null) h.lenses[c].enabled = c == lit;
                if (h.glows != null && h.glows[c] != null) h.glows[c].enabled = c == lit;
            }
        }

        /// <summary>Main avenues (the roads through the middle of the map) get the longer green; reds stay under 16 s; the offset follows the position, so a car meets a "green wave".</summary>
        public static SignalCycle CycleFor(LaneGraphData g, int junction)
        {
            Vector2 p = g.junctions[junction].position;
            const float Main = 12f, Side = 9f, Even = 10f;
            float g0 = Even, g1 = Even;                                   // phase 0 = traffic along x, phase 1 = along z
            if (Mathf.Abs(p.y) < 20f && Mathf.Abs(p.x) >= 20f) { g0 = Main; g1 = Side; }
            else if (Mathf.Abs(p.x) < 20f && Mathf.Abs(p.y) >= 20f) { g0 = Side; g1 = Main; }
            float period = g0 + g1 + 2f * 3.5f;
            return new SignalCycle(g0, 2.5f, 1f, Mathf.Repeat(-(p.x + p.y) / 10f, period), g1);
        }

        void OnDestroy() { if (Instance == this) Instance = null; if (ReferenceEquals(CrossingControl.Traffic, this)) CrossingControl.Traffic = null; foreach (var m in _parkedPaint.Values) if (Application.isPlaying) Destroy(m); else DestroyImmediate(m); _parkedPaint.Clear(); }

        void FindPlayer()
        {
            var vc = FindAnyObjectByType<VehicleController>();
            if (vc != null) { _player = vc.transform; _playerBody = vc.GetComponent<Rigidbody>(); }
        }

        void Update()
        {
            if (graph == null) return;
            float dt = Time.deltaTime;
            if (_cam == null && Camera.main != null) { _camC = Camera.main; _cam = _camC.transform; }
            if (_player == null && Time.unscaledTime >= _nextFind) { _nextFind = Time.unscaledTime + 1f; FindPlayer(); }

            if (Time.time >= _nextSignals)
            {
                _nextSignals = Time.time + 0.25f;
                _darkness = _tod != null ? _tod.Darkness01 : 0f;
                for (int i = 0; i < signalHeads.Length; i++)
                {
                    var h = signalHeads[i];
                    if (h.lenses == null || h.lenses.Length < 3) continue;
                    ShowSignal(h, _cycles[h.junction].ColourFor(h.phase, Now));
                }
            }

            // LOD by camera distance (TrafficLodRules, with hysteresis): 0 full model under 25 m (the nearest few in view), 1 about 3k triangles while the car is big enough on screen (70-110 m), 2 = far tier (about 1,200 triangles, one mesh,
            // one draw call, no shadow) to 230 m (it fades in and out from 175 m on), then nothing is drawn. Only cars under 30 m cast shadows. Wheels, lights and interior exist on LOD0 only.
            // PROMPT_41: the per-frame draw-call budget only decides which cars get the full model (LOD0, 12-18 draws), nearest and most central first. LOD1 and the far tier cost the same one draw
            // call, so no car is ever pushed below the tier of its distance (before, a car over budget could drop all the way to "not drawn").
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Vector3 cp = _cam != null ? _cam.position : Vector3.zero;
            bool dark = _darkness > 0.4f;
            if (_d2 == null || _d2.Length < _active.Length) { _d2 = new float[_active.Length]; _sort = new float[_active.Length]; _order = new int[_active.Length]; }
            bool haveCam = _camC != null;
            if (haveCam) GeometryUtility.CalculateFrustumPlanes(_camC, _planes);
            for (int i = 0; i < _activeCount; i++)
            {
                var pos = _active[i].at;
                float dx = pos.x - cp.x, dz = pos.z - cp.z, dy = pos.y - cp.y;
                _d2[i] = dx * dx + dz * dz + dy * dy * 0.25f;
                _sort[i] = _d2[i] * (haveCam ? TrafficBudget.OffCentreWeight(_cam.forward, new Vector3(dx, dy, dz)) : 1f);
                // insertion sort of the active indices by priority (at most about 40 entries, no allocation)
                int j = i;
                while (j > 0 && _sort[_order[j - 1]] > _sort[i]) { _order[j] = _order[j - 1]; j--; }
                _order[j] = i;
            }
            int used = 0, full = 0, lampRank = 0;
            var lamps = CarLampBatcher.Instance;
            bool blinkOn = CarLampLogic.Blink(Time.time);
            for (int k = 0; k < _activeCount; k++)
            {
                int i = _order[k];
                var c = _active[i];
                float d = Mathf.Sqrt(_d2[i]);
                int lod = TrafficLodRules.TierFor(d, TrafficLodRules.Lod1Reach(c.Height, haveCam ? _camC.fieldOfView : 60f), c.Lod);
                bool visible = !haveCam || InFrustum(c.at);
                c.StepFade(dt, visible, d < TrafficViewRules.ShownDistance);
                if (visible)
                {
                    if (lod == 0 && !TrafficBudget.FullModelFits(full, used, c.FullDraws, visibleDrawBudget)) lod = 1;
                    used += TrafficBudget.CostOf(lod, c.FullDraws);
                    if (lod == 0) full++;
                }
                else if (lod == 0) lod = 1;       // behind the camera: never holds one of the full-detail slots
                c.SetLod(lod);
                c.SetShadows(TrafficLodRules.CastsShadow(d));
                if (visible && lod < 3 && c.Fade > 0.6f && c.Layout != null)
                {
                    // only the nearest cars blink; farther ones show the steady lamps
                    bool blinks = lampRank++ < TrafficLamps.BlinkingCars;
                    c.turnSignal = blinks ? TurnSignalOf(c) : 0;
                    var st = TrafficLamps.State(dark, c.braking, c.turnSignal, blinks && c.hitTimer > 0f, blinkOn);
                    lamps.Add(c.Layout, c.transform.localToWorldMatrix, st, cp, lod > 0 ? TrafficLamps.FarPull : 0f);
                }
                if (lod != 0) continue;
                c.AnimateWheels(dt, c.lastYawRate);
                c.SetLights(dark, c.braking ? 2 : (dark ? 1 : 0));
            }
            _drawTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0; _stepTicks += _fixedTicks;
            long ticks = System.Diagnostics.Stopwatch.GetTimestamp() - t0 + _fixedTicks; _fixedTicks = 0;
            double ms = Ms(ticks); _msSum += ms; _msFrames++; if (ms > _msPeak) _msPeak = ms;
        }

        int TurnSignalOf(TrafficCar c)
        {
            if (c.lane < 0) return 0;
            var lane = graph.lanes[c.lane];
            var next = c.nextLane >= 0 ? graph.lanes[c.nextLane] : null;
            return TrafficLamps.TurnSignal(lane, next, lane.Length - c.s);
        }

        /// <summary>Night for the car lamps.</summary>
        public bool IsDark => _darkness > 0.4f;

        bool InFrustum(Vector3 p)
        {
            for (int i = 0; i < 6; i++)
            {
                var pl = _planes[i];
                if (pl.normal.x * p.x + pl.normal.y * p.y + pl.normal.z * p.z + pl.distance < -3.5f) return false;
            }
            return true;
        }

        public const int MaxFullDetailCars = TrafficLodRules.MaxFullDetailCars;
        float[] _d2, _sort;

        void FixedUpdate()
        {
            if (graph == null) return;
            long f0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Vector3 pp = _player != null ? _player.position : (_cam != null ? _cam.position : Vector3.zero);
            FixedTick(Time.fixedDeltaTime, pp);
            _fixedTicks += System.Diagnostics.Stopwatch.GetTimestamp() - f0;
        }

        void FixedTick(float fdt, Vector3 pp)
        {
            WatchPlayer(fdt);
            _tick++;
            if (_sim) { if (_simTime >= _simManage) { _simManage = _simTime + 0.4f; ManagePool(pp); } }
            else if (Time.time >= _nextSpawn) { _nextSpawn = Time.time + 0.4f; long m0 = System.Diagnostics.Stopwatch.GetTimestamp(); ManagePool(pp); _poolTicks += System.Diagnostics.Stopwatch.GetTimestamp() - m0; }

            for (int i = 0; i < _activeCount; i++)
            {
                var c = _active[i];
                c.accumDt += fdt;
                float dx = c.at.x - pp.x, dz = c.at.z - pp.z;
                float d2 = dx * dx + dz * dz; c.playerDistance2 = d2;
                int stride = d2 > 150f * 150f ? 4 : (d2 > 80f * 80f ? 2 : 1);
                if (stride > 1 && ((_tick + i) % stride) != 0) continue;
                float dt = c.accumDt; c.accumDt = 0f;
                Step(c, dt);
            }
        }

        // ------------------------------------------------------------------------------------------ spawning

        TrafficSpawnIndex _spots; bool _fill = true; Vector2 _lastPlayer;
        const int Tries = 40;
        float _nextRecycle;
        static readonly RaycastHit[] ViewHits = new RaycastHit[12];

        /// <summary>A building or wall of the city stands between the eye and this point (cars, people and trunks do not count).</summary>
        static bool Blocked(Vector3 eye, Vector3 p)
        {
            Vector3 d = p - eye; float far = d.magnitude; if (far < 1f) return false;
            int n = Physics.RaycastNonAlloc(eye, d / far, ViewHits, far - 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (ViewHits[i].collider.attachedRigidbody == null && !(ViewHits[i].collider is CapsuleCollider)) return true;
            return false;
        }

        /// <summary>The whole car (both ends and the middle, at roof height) is behind buildings.</summary>
        static bool CarHidden(Vector3 eye, Vector2 p, float y, Vector2 dir)
        {
            for (int k = -1; k <= 1; k++) { Vector2 q = p + dir * (k * 3f); if (!Blocked(eye, new Vector3(q.x, y + 1.5f, q.y))) return false; }
            return true;
        }

        void ManagePool(Vector3 playerPos)
        {
            if (pool.Length == 0) return;
            Vector2 pp = new Vector2(playerPos.x, playerPos.z);
            Vector2 camPos = _sim ? _simCamPos : (_cam != null ? new Vector2(_cam.position.x, _cam.position.z) : pp);
            Vector2 camFwd = _sim ? _simCamFwd : (_cam != null ? new Vector2(_cam.forward.x, _cam.forward.z) : Vector2.up);
            if (camFwd.sqrMagnitude < 1e-4f) camFwd = Vector2.up;
            camFwd.Normalize();
            Vector3 eye = _sim || _cam == null ? new Vector3(camPos.x, playerPos.y + 3f, camPos.y) : _cam.position;
            Vector2 heading = camFwd;
            if (!_sim && _player != null) { var f = _player.forward; heading = new Vector2(f.x, f.z); heading = heading.sqrMagnitude < 1e-4f ? camFwd : heading.normalized; }
            if ((pp - _lastPlayer).sqrMagnitude > 100f * 100f) _fill = true;      // the player was put somewhere else
            _lastPlayer = pp; _focus = pp + heading * 70f;

            SensorLights(pp, heading);

            // wanted count: budget, density setting, district around the player, time of day
            float dense = TrafficDensityRules.DenseAround(pp);
            int unhurried = Mathf.Min(TrafficDensityRules.TargetCars(MaxCapacity, density, dense, _darkness), pool.Length);      // without the frame rate protection
            _target = Mathf.RoundToInt(unhurried * CityLevel.Share);
            int wantSeen = Mathf.Min(_target, Mathf.CeilToInt(TrafficViewRules.WantedInView * dense * TrafficDensityRules.TimeFactor(_darkness) * CityLevel.Share));

            // despawn far / stuck (deadlock recovery) cars; a stuck car in view gets longer; a car in the picture fades out first
            SeenCars = 0; int near = 0; int spare = -1; float spareKey = 0f;
            for (int i = _activeCount - 1; i >= 0; i--)
            {
                var c = _active[i];
                Vector3 p = c.at;
                Vector2 p2 = new Vector2(p.x, p.z);
                float d2 = (p2 - pp).sqrMagnitude, dc = Vector2.Distance(p2, camPos);
                bool inView = TrafficSpawnPlanner.InView(p2, camPos, camFwd, 58f), hidden = inView && Blocked(eye, p + Vector3.up * 1.2f);
                bool stuck = c.stuckTime > TrafficDeadlock.StuckSeconds && TrafficDeadlock.ShouldRecover(c.stuckTime, inView && !hidden);
                if (stuck && !TrafficViewRules.MayVanish(dc, inView, hidden)) { stuck = false; if (c.stuckTime > 90f && !c.leaving) { c.leaving = true; StuckRemoved++; } }      // in the open picture only as the very last way out, and it fades
                bool far = d2 > TrafficViewRules.DespawnRadius * TrafficViewRules.DespawnRadius;
                if (c.lane < 0 || stuck || far || (c.leaving && (c.Fade <= 0f || !inView)))
                {
                    if (stuck) StuckRemoved++;
                    Vanished?.Invoke(c, dc, inView && c.Fade > 0f, hidden, false);
                    Despawn(i); if (spare == _activeCount) spare = i;      // the last car took the free place
                    continue;
                }
                if (inView && !hidden && dc < TrafficViewRules.ShownDistance && TrafficSpawnPlanner.InView(p2, camPos, camFwd, 44f, 0f)) { SeenCars++; if (IsCompany(p, playerPos, dc)) near++; }
                // a car nobody will see soon: out of the picture, not close behind the player, the farther and the more it drives away the better
                if (!inView && d2 > 70f * 70f && !c.leaving)
                {
                    float yaw = c.yaw * Mathf.Deg2Rad; Vector2 dir = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw)); float key = Mathf.Sqrt(d2) * (Vector2.Dot(dir, _focus - p2) < 0f ? 2f : 1f);
                    if (key > spareKey) { spareKey = key; spare = i; }
                }
            }
            NearCars = near;
            // density 0 removes everything now
            if (_target == 0 || density <= 0f) { while (_activeCount > 0) Despawn(_activeCount - 1); return; }
            // too many (density lowered, night fell, a quiet district), or enough cars but too few in the picture: one car that nobody sees goes per pass
            if (_activeCount > _target || (_activeCount == _target && (SeenCars < wantSeen || Lonely) && Now >= _nextRecycle))
            {
                _nextRecycle = Now + 0.8f;
                if (spare >= 0) { var c = _active[spare]; Vector3 p = c.at; Vanished?.Invoke(c, Vector2.Distance(new Vector2(p.x, p.z), camPos), false, false, false); Despawn(spare); }
                else if (_activeCount > unhurried)      // a slow phone never makes a car in the picture vanish
                    for (int i = 0; i < _activeCount; i++)
                    {
                        Vector3 p = _active[i].at;
                        if (Vector2.Distance(new Vector2(p.x, p.z), camPos) > TrafficViewRules.OpenAppearDistance && !_active[i].leaving) { _active[i].leaving = true; break; }
                    }
                if (_activeCount >= _target) return;
            }
            if (_player == null) return;

            for (int i = 0; i < _activeCount; i++) _positions[i] = new Vector2(_active[i].at.x, _active[i].at.z);
            var prm = TrafficSpawnPlanner.Params.Default;
            _spots.Refresh(pp, TrafficViewRules.MaxRadius);
            if (_spots.Count == 0) return;
            FindMyRoad(pp, playerPos.y, heading);
            // fill up quickly while far under the target; everything at once after a cut
            int burst = _fill ? _target : _target - _activeCount > 6 ? 4 : SeenCars < wantSeen || Lonely ? 2 : 1;
            for (int n = 0; n < burst && _activeCount < _target && _activeCount < pool.Length; n++)
            {
                // the best of some places of the ring: on the road ahead, coming towards the player
                int best = -1; float bestScore = 0f, bestSpeed = 0f; bool bestView = false, bestHidden = false;
                for (int k = 0; k < Tries; k++)
                {
                    int at = _rng.Next(_spots.Count); var spot = _spots[at]; float limit = graph.lanes[spot.lane].speedLimit;
                    float score = TrafficSpawnIndex.Score(spot, pp, heading) * (float)_rng.NextDouble() * TrafficDensityRules.RoadFactor(limit);
                    if (SeenCars < wantSeen && TrafficSpawnIndex.SoonSeen(spot, pp, heading)) score *= 4f; score *= Company(graph.lanes[spot.lane]);
                    if (score <= bestScore) continue;
                    score *= Mathf.Clamp01(TrafficDensityRules.DistrictFactor(DistrictMap.Of(spot.pos)) * 1.25f); if (score <= bestScore) continue;
                    if (!TrafficSpawnPlanner.IsFree(spot.pos, pp, _positions, _activeCount, _hasRingA, _ringA, _hasRingB, _ringB, prm)) continue;
                    float dc = Vector2.Distance(spot.pos, camPos); bool inView = TrafficSpawnPlanner.InView(spot.pos, camPos, camFwd, prm.halfFovDeg), hidden = false;
                    if (inView && !_fill && dc < TrafficViewRules.OpenAppearDistance) { if (dc < TrafficViewRules.HiddenAppearDistance) continue; hidden = CarHidden(eye, spot.pos, spot.y, spot.dir); }
                    if (!TrafficViewRules.MayAppear(inView ? dc : Mathf.Min(dc, Vector2.Distance(spot.pos, pp)), inView, hidden, _fill)) continue;
                    if (!SpawnSpeedAt(spot.lane, spot.s, limit * 0.95f, out float v)) continue;
                    best = at; bestScore = score; bestSpeed = v; bestView = inView; bestHidden = hidden;
                }
                if (best < 0) continue;
                var place = _spots[best];
                var car = PickModel(DistrictMap.Of(place.pos) == District.Industrial);
                if (car == null) break;
                Spawn(car, place.lane, place.s);
                car.v = Mathf.Min(bestSpeed, graph.lanes[place.lane].speedLimit * car.speedFactor);
                car.StartFade(!bestView || _fill);
                _positions[_activeCount - 1] = new Vector2(car.at.x, car.at.z);
                Appeared?.Invoke(car, Vector2.Distance(place.pos, camPos), bestView, bestHidden, _fill);
            }
            _fill = false;
        }

        float _playerWaits; int _greensHere; const int MostGreens = 2;      // a player who stays parked at the light does not keep the city waiting
        int _playerSignal = -1, _playerPhase, _queueAt = -1; float _playerQueues; const float PlayerQueue = 4f, LongestHold = 25f; const float SensorReach = 60f, SensorWait = 3f, ShortestGreen = 5f;
        /// <summary>PROMPT_58: the lights have a sensor for the player's side. When he has waited 3 s (driving up to the light counts half) at a red light (or in the queue in front of it), the crossing road's green ends early, through its normal yellow.</summary>
        void SensorLights(Vector2 player, Vector2 heading)
        {
            if (_playerBody == null) return; bool rolling = _playerBody.linearVelocity.sqrMagnitude > 4f; _playerSignal = -1;
            int at = -1, phase = 0; float best = SensorReach;
            for (int i = 0; i < graph.lanes.Length; i++)
            {
                var l = graph.lanes[i]; if (l.isConnector || l.junction < 0 || !graph.junctions[l.junction].signalised) continue; Vector2 end = l.PointAt(l.Length), d = end - player; float dist = d.magnitude; if (dist >= best || Vector2.Dot(l.DirectionAt(l.Length), heading) < 0.8f) continue;
                Vector2 dir = l.DirectionAt(l.Length); if (Vector2.Dot(d, dir) < -2f || Mathf.Abs(d.x * dir.y - d.y * dir.x) > 6f) continue; best = dist; at = l.junction; phase = l.phase;
            }
            if (at != _queueAt) { _queueAt = at; _playerQueues = 0f; _greensHere = 0; } if (at >= 0 && !rolling) _playerQueues += 0.4f;
            if (at < 0) { _playerWaits = 0f; return; } if (_cycles[at].ColourFor(phase, Now) != SignalColour.Red) { _playerWaits = 0f; return; } if (_greensHere < MostGreens) { _playerSignal = at; _playerPhase = phase; } _playerWaits += rolling ? 0.2f : 0.4f; if (_playerWaits < SensorWait) return;
            if (_cycles[at].InGreen(1 - phase, Now, out float since, out float left) && since > ShortestGreen && left > 0.5f && _greensHere < MostGreens) { _greensHere++; _cycles[at] = _cycles[at].Advanced(left); SensorGreens++; }
        }
        /// <summary>Greens that ended early for the waiting player.</summary>
        public int SensorGreens { get; private set; }

        /// <summary>Gaps to the cars ahead of and behind a spawn point; see TrafficFlowRules.SpawnSpeed.</summary>
        bool SpawnSpeedAt(int laneId, float s, float cruise, out float speed)
        {
            var lane = graph.lanes[laneId];
            float leadGap = 1e9f, leadV = 0f, followGap = 1e9f, followV = 0f;
            var list = _laneCars[laneId];
            for (int i = 0; i < list.Count; i++)
            {
                var o = list[i];
                if (o.v < 1f && lane.junction >= 0) { speed = 0f; return false; }          // the approach is already queued
                float g = Mathf.Abs(o.s - s) - o.HalfLength - 2.4f;
                if (o.s >= s) { if (g < leadGap) { leadGap = g; leadV = o.v; } }
                else if (g < followGap) { followGap = g; followV = o.v; }
            }
            return TrafficFlowRules.SpawnSpeed(cruise, leadGap, leadV, followGap, followV, lane.Length - s - 2.4f, out speed);
        }

        /// <summary>A random inactive pool car; in industrial districts half of the picks prefer pickups / vans / trucks when the pool has them.</summary>
        TrafficCar PickModel(bool preferUtility)
        {
            int start = _rng.Next(pool.Length);
            bool wantUtility = preferUtility && _rng.NextDouble() < 0.5;
            TrafficCar any = null;
            for (int k = 0; k < pool.Length; k++)
            {
                var cand = pool[(start + k) % pool.Length];
                if (cand == null || cand.active) continue;
                if (any == null) any = cand;
                if (!wantUtility || (cand.model != null && TrafficVariety.IsUtility(cand.model.modelId))) return cand;
            }
            return any;
        }

        void Spawn(TrafficCar car, int laneId, float s)
        {
            var lane = graph.lanes[laneId];
            car.lane = laneId; car.s = s;
            car.speedFactor = Mathf.Lerp(0.8f, 1.1f, (float)_rng.NextDouble()) * TrafficVariety.KindSpeedFactor(car.model != null ? car.model.modelId : null);
            car.headway = Mathf.Lerp(1.2f, 1.9f, (float)_rng.NextDouble());
            car.lateral = Mathf.Lerp(-0.1f, 0.1f, (float)_rng.NextDouble());   // cars stay centred in the lane (parked cars sit right at the kerb)
            car.curOffset = car.lateral;
            car.v = lane.speedLimit * 0.7f * car.speedFactor;
            car.nextLane = ChooseNext(lane);
            car.reservedJunction = -1; car.waitTime = 0f; car.rootStop = StopReason.None; car.stuckTime = 0f; car.accumDt = 0f; car.hitTimer = 0f; car.braking = false;
            car.spawnTime = Now; car.stop = StopReason.None;
            Vector2 dir = lane.DirectionAt(s);
            car.yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            car.lastYawRate = 0f;
            // colour spread: not one of the colours already on this lane
            int used = 0; var onLane = _laneCars[laneId];
            for (int i = 0; i < onLane.Count; i++) used |= 1 << onLane[i].PaintIndex;
            car.SetPaint(_palette[TrafficVariety.PickColour(_rng, _palette.Length, used)]);
            car.leaving = false; car.castWait = 0; car.castGap = 1e9f; car.castLead = null; car.castPlayer = false; car.StartFade(true);
            car.brakeLevel = -1; car.headlightsOn = !(_darkness > 0.4f);   // force a light refresh on the next frame
            _laneCars[laneId].Add(car);
            Place(car, lane, true);
            car.SetActive(true);
            _active[_activeCount++] = car;
        }

        void Despawn(int activeIndex)
        {
            var c = _active[activeIndex];
            if (c.lane >= 0) _laneCars[c.lane].Remove(c);
            if (c.reservedJunction >= 0) _book.Release(c.reservedJunction, c.PoolIndex);
            c.lane = -1; c.reservedJunction = -1;
            c.SetActive(false);
            _active[activeIndex] = _active[--_activeCount];
            _active[_activeCount] = null;
        }

        int ChooseNext(Lane lane)
        {
            if (lane.next == null || lane.next.Length == 0) return -1;
            if (lane.next.Length == 1) return lane.next[0];      // (every lane of the built graph has a next lane; unit tested)
            // prefer going straight: weight by alignment of the connector's exit direction with the current direction
            Vector2 d0 = lane.DirectionAt(lane.Length);
            float total = 0f;
            for (int i = 0; i < lane.next.Length; i++) total += Weight(d0, graph.lanes[lane.next[i]]) * Pull(graph.lanes[lane.next[i]]);
            float r = (float)_rng.NextDouble() * total;
            for (int i = 0; i < lane.next.Length; i++)
            {
                r -= Weight(d0, graph.lanes[lane.next[i]]) * Pull(graph.lanes[lane.next[i]]);
                if (r <= 0f) return lane.next[i];
            }
            return lane.next[lane.next.Length - 1];
        }

        Vector2 _focus;      // a point on the road ahead of the player
        /// <summary>PROMPT_58: cars like the ways that lead to the road ahead of the player, so they pass him instead of leaving the ring.</summary>
        float Pull(Lane connector)
        {
            if (connector.next == null || connector.next.Length == 0) return 1f;
            var road = graph.lanes[connector.next[0]]; Vector2 a = road.PointAt(0f), b = road.PointAt(Mathf.Min(road.Length, 80f));
            return (1f + 1.5f * Mathf.Clamp01((Vector2.Distance(a, _focus) - Vector2.Distance(b, _focus)) / 60f)) * Company(road);
        }

        static float Weight(Vector2 d0, Lane connector)
        {
            Vector2 d1 = connector.DirectionAt(connector.Length);
            return 0.4f + 0.6f * Mathf.Max(0f, Vector2.Dot(d0, d1) + 1f) * 0.5f;
        }

        // ------------------------------------------------------------------------------------------ simulation

        // PROMPT_39: Intelligent Driver Model following (lane gap, sphere cast and stop line are obstacles), conflict-based junction reservation, and a hard clamp so cars never overlap.
        const float CastReach = 60f;
        const float CornerSpeed = 5.5f, StopLineGap = 1f, StopLineHeadway = 0.8f;
        static readonly RaycastHit[] CastBuffer = new RaycastHit[16];

        void Step(TrafficCar car, float dt)
        {
            var lane = graph.lanes[car.lane];
            float L = lane.Length;
            float front = car.frontOffset;
            float toEndRaw = L - car.s;

            // target speed
            float cruise = lane.speedLimit * car.speedFactor;
            float target = Mathf.Min(cruise, lane.MaxSpeedAhead(car.s, 12f) * car.speedFactor);
            if (lane.isConnector) target = Mathf.Min(target, ConnectorSpeed(lane));
            else if (toEndRaw < 20f && car.nextLane >= 0)
            {
                float corner = ConnectorSpeed(graph.lanes[car.nextLane]);
                float t = Mathf.Clamp01(toEndRaw / 20f);
                target = Mathf.Min(target, Mathf.Lerp(corner, cruise, t));
            }
            float accel = TrafficFlowRules.FreeAcceleration(car.v, target);
            float brake = 0f, clamp = 1e9f;          // strongest obstacle term; farthest the car may move this step

            // stop line: red, yellow it can still stop for, crossing path taken, giving way, or no room on the exit
            bool light = false;
            var why = StopReason.None;
            // PROMPT_42: a junction reserved on green is given back when the light changes while the car can still stop, so nobody rolls in on red
            if (!lane.isConnector && lane.junction >= 0 && car.reservedJunction == lane.junction && graph.junctions[lane.junction].signalised)
            {
                float toLine = toEndRaw - front;
                if (toLine > -0.3f && toLine + 0.3f > car.v * car.v / (2f * 4f) && _cycles[lane.junction].ColourFor(lane.phase, Now) != SignalColour.Green)
                {
                    _book.Release(car.reservedJunction, car.PoolIndex);
                    car.reservedJunction = -1;
                }
            }
            if (!lane.isConnector && lane.junction >= 0 && graph.junctions[lane.junction].degree >= 3 && car.reservedJunction != lane.junction)
            {
                float toLine = toEndRaw - front;                           // front bumper to the stop line
                if (toLine < 70f)
                {
                    var jn = graph.junctions[lane.junction];
                    bool stop = false;
                    if (jn.signalised)
                    {
                        var col = _cycles[lane.junction].ColourFor(lane.phase, Now);
                        bool red = col == SignalColour.Red;
                        stop = red || (col == SignalColour.Yellow && toLine > car.v * car.v / (2f * 4f));   // yellow is only run when the car cannot stop any more
                        if (stop) why = red ? StopReason.Red : StopReason.Yellow;
                    }
                    if (!stop && toLine < Mathf.Max(8f, car.v * car.v / (2f * TrafficFlowRules.ComfortBrake) + 6f))
                    {
                        why = TryEnter(car, lane);
                        stop = why != StopReason.None;
                    }
                    if (stop && toLine > -0.3f)
                    {
                        light = true;
                        brake = TrafficFlowRules.Interaction(car.v, toLine + StopLineGap - 0.3f, 0f, StopLineGap, StopLineHeadway);
                        clamp = Mathf.Max(0f, toLine) + 0.2f;
                        if (car.v < 1f) car.waitTime += dt;
                        // PROMPT_58: it has already lost a whole green to the people on the zebra of its exit: the next one is its own
                        if (why == StopReason.Red && car.waitTime > LostGreen && car.nextLane >= 0 && _cutsOf[car.nextLane] != null) CarsTurn(car.nextLane);
                    }
                    else car.waitTime = 0f;
                }
            }

            // the car ahead: the lane lists and a sphere cast
            bool blocked = false;
            var gapWhy = StopReason.None;
            TrafficCar leader = null;
            float laneGap = LaneGap(car, lane, front, toEndRaw, out TrafficCar laneLead);
            // PROMPT_58: the sphere cast is the dear part of a car. Far from the player the lane lists and the junction book know everything; near him it is renewed every second step and counted down between.
            if (--car.castWait <= 0)
            {
                car.castWait = 2;
                if (car.playerDistance2 < CastReach * CastReach || _sim) car.castGap = CastGap(car, front, out car.castPlayer, out car.castLead); else { car.castGap = 1e9f; car.castLead = null; car.castPlayer = false; }
            }
            else if (car.castGap < 1e8f) car.castGap = Mathf.Max(0f, car.castGap - car.v * dt);
            float castGap = car.castGap; bool isPlayer = car.castPlayer; TrafficCar castLead = car.castLead;
            float gap = laneGap, leadV = laneLead != null ? laneLead.v : 0f, keep = TrafficFlowRules.MinGap;
            if (laneGap < 1e8f) { gapWhy = StopReason.LaneGap; leader = laneLead; }
            if (castGap < 1e8f)
            {
                float k = isPlayer && Mathf.Abs(car.curOffset - car.lateral) < 0.8f ? playerGap : TrafficFlowRules.MinGap;      // changing lane round the player: close up
                if (castGap - k < gap - keep)
                {
                    gap = castGap; keep = k; leader = castLead; gapWhy = StopReason.SphereCast;
                    leadV = castLead != null ? castLead.v * Mathf.Max(0f, Vector3.Dot(car.transform.forward, castLead.transform.forward)) : 0f;
                }
            }
            if (gap < 1e8f)
            {
                brake = Mathf.Max(brake, TrafficFlowRules.Interaction(car.v, gap, leadV, keep, car.headway));
                clamp = Mathf.Min(clamp, Mathf.Max(0f, gap - 0.6f));
                blocked = gap < keep + 1f;
            }

            // PROMPT_58: people on a zebra ahead
            float people = PeopleGap(car, lane, front); bool forPeople = people < 8f + car.v * car.v / (2f * TrafficFlowRules.ComfortBrake);
            if (forPeople)
            {
                brake = Mathf.Max(brake, TrafficFlowRules.Interaction(car.v, people + StopLineGap, 0f, StopLineGap, StopLineHeadway));
                clamp = Mathf.Min(clamp, people + 0.1f); if (people < 1.5f && !blocked && !light) { light = true; why = StopReason.People; }
            }

            bool hit = car.hitTimer > 0f;
            if (hit) car.hitTimer -= dt;
            float a = hit ? -30f : Mathf.Max(accel - brake, -TrafficFlowRules.EmergencyBrake);

            float oldV = car.v;
            car.v = Mathf.Max(0f, car.v + a * dt);
            if (car.v < 0.25f && a <= 0f) car.v = 0f;
            if (car.v * dt > clamp) car.v = clamp / dt;      // never into the car ahead, whatever the step length
            car.lastAccel = (car.v - oldV) / Mathf.Max(1e-4f, dt);
            car.braking = hit || car.lastAccel < -0.9f || (car.v < 0.4f && (light || blocked));
            car.s += car.v * dt;

            // why is it standing (diagnostics), and for how long without a good reason (deadlock recovery)
            if (hit) car.stop = StopReason.Hit;
            else if (car.v > 1f) car.stop = StopReason.None;
            else if (blocked || (gapWhy != StopReason.None && !light)) car.stop = Now - car.spawnTime < 4f ? StopReason.SpawnBlocked : gapWhy;
            else if (light) car.stop = why;
            else car.stop = car.nextLane < 0 ? StopReason.DeadEnd : StopReason.None;
            car.rootStop = car.stop == StopReason.None ? StopReason.None
                         : (car.stop == StopReason.LaneGap || car.stop == StopReason.SphereCast) && leader != null ? leader.rootStop : car.stop;
            car.blocker = car.v < 1f ? leader : null;
            if (isPlayer && car.v < 0.3f && car.stuckTime > PassWait && !lane.isConnector) { TryPassPlayer(car, lane); lane = graph.lanes[car.lane]; L = lane.Length; }
            if (car.v >= 0.2f) car.stuckTime = 0f;
            else if (!hit && car.rootStop != StopReason.Red && car.rootStop != StopReason.Yellow && car.rootStop != StopReason.People) car.stuckTime += dt;

            // lane transition
            int guard = 0;
            while (car.s >= L && guard++ < 3)
            {
                int nl = car.nextLane;
                if (nl < 0) { car.stuckTime = 99f; car.s = L; break; }
                car.s -= L;
                _laneCars[car.lane].Remove(car);
                if (lane.isConnector && lane.junction >= 0) JunctionPasses[lane.junction]++;
                var next = graph.lanes[nl];
                if (!lane.isConnector && next.isConnector && next.junction >= 0 && graph.junctions[next.junction].signalised)
                    SignalEntries[(int)_cycles[next.junction].ColourFor(lane.phase, Now)]++;
                car.lane = nl; lane = graph.lanes[nl]; L = lane.Length;
                _laneCars[nl].Add(car);
                car.nextLane = ChooseNext(lane);
            }
            // the junction is free again once the rear bumper has left it
            if (!lane.isConnector && car.reservedJunction >= 0 && car.reservedJunction != lane.junction && car.s > Mathf.Min(car.HalfLength + 0.3f, L - 1f))
            {
                _book.Release(car.reservedJunction, car.PoolIndex);
                car.reservedJunction = -1;
            }
            Place(car, lane, false, dt);
        }

        /// <summary>Reserves the car's path through the junction at the end of its lane; returns None on success, otherwise why it must wait.</summary>
        StopReason TryEnter(TrafficCar car, Lane lane)
        {
            if (car.nextLane < 0) return StopReason.None;
            var conn = graph.lanes[car.nextLane];
            if (!conn.isConnector) return StopReason.None;
            if (car.waitTime > CarPatience && _cutsOf[conn.id] != null) CarsTurn(conn.id);
            if (PeopleOnWay(conn.id)) return StopReason.People;
            int j = lane.junction;
            // only the front of the queue reserves (or a car following one that is already going)
            var mine = _laneCars[car.lane];
            for (int i = 0; i < mine.Count; i++) if (mine[i] != car && mine[i].s > car.s && mine[i].reservedJunction != j) return StopReason.LaneGap;
            if (PlayerHolds(j, conn.id) || PlayerOnWay(car, conn)) return StopReason.JunctionOwned;
            // PROMPT_58: nobody waits for ever at a junction without lights. A car that has stood for 2 s claims it; until it is through, cars whose way crosses its way stay behind the line.
            if (!graph.junctions[j].signalised)
            {
                var first = _claims[j];
                if (first != null && (!first.active || first.lane < 0 || graph.lanes[first.lane].junction != j || first.nextLane < 0 || first.reservedJunction == j || Now > _claimEnd[j])) { if (first != null && Now > _claimEnd[j]) { first.waitTime = ClaimAfter * 0.5f; _claimsLost++; } first = _claims[j] = null; }
                if (car.waitTime > ClaimAfter && (first == null || (first != car && car.waitTime > first.waitTime + 0.5f))) { _claims[j] = car; _claimEnd[j] = Now + ClaimSeconds; first = car; }
                else if (first != null && first != car && graph.Conflicts(conn.id, first.nextLane)) return StopReason.JunctionOwned;
            }
            if (!_book.PathFree(j, car.PoolIndex, conn.id)) return StopReason.JunctionOwned;
            if (conn.next.Length > 0)
            {
                var exit = graph.lanes[conn.next[0]];
                float room = 1e9f;
                var list = _laneCars[exit.id];
                for (int i = 0; i < list.Count; i++) if (list[i].v < 3f) room = Mathf.Min(room, list[i].s - list[i].HalfLength);
                for (int i = 0; i < _book.Count(j); i++)
                {
                    _book.Get(j, i, out int holder, out int held);
                    var h = pool[holder];
                    if (h != car && graph.lanes[held].next.Length > 0 && graph.lanes[held].next[0] == exit.id && h.lane != exit.id) room -= h.HalfLength * 2f + TrafficFlowRules.MinGap;
                }
                if (!TrafficFlowRules.ExitHasRoom(room, car.HalfLength * 2f)) return StopReason.ExitNotClear;
            }
            // a turning car gives way to cars going straight on a crossing path (for at most 8 s)
            if (IsTurn(conn) && car.waitTime < 8f && _claims[j] != car && conn.crosses != null)      // (a car whose turn it is does not give way again)
            {
                for (int i = 0; i < conn.crosses.Length; i++)
                {
                    var other = graph.lanes[conn.crosses[i]];
                    if (IsTurn(other) || other.from < 0) continue;
                    var from = graph.lanes[other.from];
                    if (graph.junctions[j].signalised && _cycles[j].ColourFor(from.phase, Now) != SignalColour.Green) continue;
                    var list = _laneCars[from.id];
                    for (int k = 0; k < list.Count; k++)
                        if (list[k].nextLane == other.id && list[k].v > 2f && from.Length - list[k].s - list[k].frontOffset < 20f) return StopReason.JunctionOwned;
                }
            }
            if (car.reservedJunction >= 0 && car.reservedJunction != j) _book.Release(car.reservedJunction, car.PoolIndex);
            if (!_book.TryReserve(j, car.PoolIndex, conn.id)) return StopReason.JunctionOwned;
            car.reservedJunction = j;
            return StopReason.None;
        }

        /// <summary>PROMPT_58: the player is driving through the junction on (or in the next 3.5 seconds, as long as a turn takes, onto) this path: he goes first. A standing player is left to the sphere cast.</summary>
        bool PlayerOnWay(TrafficCar car, Lane conn)
        {
            if (_playerBody == null || car.playerDistance2 > 45f * 45f) return false;
            Vector3 v = _playerBody.linearVelocity, p = _playerBody.position; if (v.x * v.x + v.z * v.z < 0.5f || Mathf.Abs(p.y - car.at.y) > 3f) return false;
            Vector2 at = new Vector2(p.x, p.z), move = new Vector2(v.x, v.z), start = conn.PointAt(0f); if (Vector2.Dot(at - start, conn.DirectionAt(0f)) < 0f) return false;      // behind the stop line: he queues like everybody
            for (float t = 0f; t <= 3.5f; t += 0.4f) { Vector2 q = at + move * t; for (float s = 2f; s < conn.Length; s += 2.5f) if ((conn.PointAt(s) - q).sqrMagnitude < 2.4f * 2.4f) return true; }
            return false;
        }

        readonly System.Collections.Generic.Dictionary<long, Vector4> _meet = new System.Collections.Generic.Dictionary<long, Vector4>();
        const float MeetWidth = 3f, MergeRunUp = 6f, CarAndMargin = 8f;

        /// <summary>Where two ways through a junction come closer than a car's width plus a margin: x first and y last metre on way a, z first and w last metre on way b (cached; measured once per pair).</summary>
        Vector4 Meeting(int a, int b)
        {
            long key = ((long)a << 32) | (uint)b; if (_meet.TryGetValue(key, out var m)) return m;
            Lane la = graph.lanes[a], lb = graph.lanes[b]; m = new Vector4(1e9f, -1f, 1e9f, 0f);
            for (float s = 0f; s <= la.Length; s += 0.5f) { var p = la.PointAt(s); for (float t = 0f; t <= lb.Length; t += 0.5f) if ((lb.PointAt(t) - p).sqrMagnitude < MeetWidth * MeetWidth) { m.x = Mathf.Min(m.x, s); m.y = Mathf.Max(m.y, s); m.z = Mathf.Min(m.z, t); m.w = Mathf.Max(m.w, t); } }
            _meet[key] = m; return m;
        }

        /// <summary>PROMPT_58: a car inside a junction no longer blocks a crossing way once its rear is past the crossing, nor a merging way when it is rolling out long before the next car can get there. And the next car may go first when it is through, even from a standstill, well before the holder arrives.</summary>
        bool PastMeeting(int holder, int held, int mine)
        {
            var h = pool[holder]; var way = graph.lanes[held]; if (h.lane < 0) return false;
            float s; if (h.lane == held) s = h.s; else if (way.next.Length > 0 && h.lane == way.next[0]) s = way.Length + h.s; else if (h.lane == way.from) s = h.s - graph.lanes[h.lane].Length; else return false;
            var m = Meeting(held, mine); float arrives = (m.x - s - h.HalfLength) / Mathf.Max(h.v + 1f, ConnectorSpeed(way)), through = Mathf.Sqrt(m.w + CarAndMargin) + 1.5f;      // (2 m/s2 from a standstill: t = sqrt(2 d / 2))
            if (arrives > through) return true; float rear = s - h.HalfLength - 0.5f;
            if (m.y < way.Length - 0.6f) return rear > m.y;
            return h.v > 2.5f && m.z > MergeRunUp && Mathf.Max(0f, way.Length - rear) / h.v < m.z / 5.5f;
        }

        int _claimsLost;
        /// <summary>Claims that ran out before their car got through (diagnostics).</summary>
        public int ClaimsLost => _claimsLost;
        TrafficCar[] _claims; float[] _claimEnd; const float ClaimAfter = 2f, ClaimSeconds = 8f;
        int[] _beside;                                   // outer lane -> inner lane of the same direction, or -1
        const float PassWait = 1.5f, PassRunUp = 30f;

        /// <summary>PROMPT_58: the player stands in the outer lane: the first car behind him goes round on the inner lane when that is free (the only lane change of the traffic).</summary>
        void TryPassPlayer(TrafficCar car, Lane lane)
        {
            int side = _beside[car.lane]; if (side < 0 || car.reservedJunction >= 0 || lane.Length - car.s < PassRunUp) return;
            var to = graph.lanes[side]; Vector2 here = lane.PointAt(car.s); float s = Mathf.Clamp(car.s * to.Length / Mathf.Max(1f, lane.Length), 0f, to.Length);
            for (int i = 0; i < 4; i++) s = Mathf.Clamp(s + Vector2.Dot(here - to.PointAt(s), to.DirectionAt(s)), 0f, to.Length);
            if (to.Length - s < PassRunUp) return;
            var list = _laneCars[side]; for (int i = 0; i < list.Count; i++) { float d = list[i].s - s; if (d > -(14f + list[i].v * 2.5f) && d < 16f) return; }
            Vector2 dir = to.DirectionAt(s); float offset = Vector2.Dot(here - to.PointAt(s), new Vector2(dir.y, -dir.x));
            _laneCars[car.lane].Remove(car); car.lane = side; car.s = s; car.curOffset += offset; _laneCars[side].Add(car); car.nextLane = ChooseNext(to); car.castWait = 0; car.stuckTime = 0f; Passed++;
        }
        /// <summary>Cars that went round a standing player.</summary>
        public int Passed { get; private set; }

        static bool IsTurn(Lane connector) => Vector2.Angle(connector.DirectionAt(0f), connector.DirectionAt(connector.Length)) > 25f;

        /// <summary>Corner limit of a junction connector: 16 km/h in a turn, faster when it just goes straight on.</summary>
        float ConnectorSpeed(Lane connector)
        {
            if (!connector.isConnector) return connector.speedLimit;
            float ang = Vector2.Angle(connector.DirectionAt(0f), connector.DirectionAt(connector.Length));
            if (ang < 15f) return Mathf.Min(connector.speedLimit, 9f);
            // PROMPT_58: a wide curve is driven at the speed its radius allows (2 m/s2 sideways), a tight one at the old 20 km/h
            float radius = connector.Length / (ang * Mathf.Deg2Rad); return Mathf.Clamp(Mathf.Sqrt(2f * radius), CornerSpeed, Mathf.Min(connector.speedLimit, 9f));
        }

        /// <summary>Is another traffic car something this car has to brake for? Cars on its own lanes, on a crossing path, coming off the same lane, or pushed out of their lane.
        /// Cars standing on other road lanes (the oncoming lane, a cross street's stop line) are not.</summary>
        bool Relevant(TrafficCar car, TrafficCar o)
        {
            if (o.lane < 0 || o.pushOffset.sqrMagnitude > 0.09f) return true;
            if (o.lane == car.lane || o.lane == car.nextLane) return true;
            var mine = graph.lanes[car.lane];
            var next = car.nextLane >= 0 ? graph.lanes[car.nextLane] : null;
            if (next != null && next.isConnector && next.next.Length > 0 && o.lane == next.next[0]) return true;
            var other = graph.lanes[o.lane];
            if (!other.isConnector) return false;
            if (other.from == car.lane || (mine.isConnector && other.from == mine.from)) return true;
            if (mine.isConnector) return graph.Conflicts(mine.id, other.id);
            return next != null && next.isConnector && graph.Conflicts(next.id, other.id);
        }

        /// <summary>Bumper gap to the nearest car on this lane or the next two lanes.</summary>
        float LaneGap(TrafficCar car, Lane lane, float front, float toEndRaw, out TrafficCar lead)
        {
            float half = car.HalfLength;
            float gap = 1e9f; lead = null;
            var list = _laneCars[car.lane];
            for (int i = 0; i < list.Count; i++)
            {
                var o = list[i];
                if (o == car || o.s <= car.s) continue;
                float g = o.s - car.s - o.HalfLength - half;
                if (g < gap) { gap = g; lead = o; }
            }
            if (lead == null && car.nextLane >= 0)
            {
                var n1 = graph.lanes[car.nextLane];
                ScanLane(n1.id, toEndRaw, half, ref gap, ref lead);
                if (n1.isConnector && n1.next.Length > 0 && lead == null) ScanLane(n1.next[0], toEndRaw + n1.Length, half, ref gap, ref lead);
            }
            return gap;
        }

        /// <summary>Sphere cast straight ahead: the nearest rigidbody (traffic car, player, heavy object) in metres from the front bumper.</summary>
        float CastGap(TrafficCar car, float front, out bool isPlayer, out TrafficCar lead)
        {
            isPlayer = false; lead = null;
            float look = 5f + car.v * 1.8f;
            float yaw = car.yaw * Mathf.Deg2Rad; Vector3 dir = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
            Vector3 origin = car.at + dir * (front - 0.1f) + Vector3.up * 0.6f + new Vector3(dir.z, 0f, -dir.x) * car.sideCentre;
            int n = Physics.SphereCastNonAlloc(origin, 0.7f, dir, CastBuffer, look, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = 1e9f;
            for (int i = 0; i < n; i++)
            {
                var h = CastBuffer[i];
                var other = h.collider.attachedRigidbody;
                if (other == null || other == car.body) continue;                      // roadside scenery is not on the lane
                if (!other.isKinematic && other.mass < 100f) continue;                   // debris
                if (h.distance >= best) continue;
                var traffic = other.GetComponent<TrafficCar>();
                if (traffic != null && !Relevant(car, traffic)) continue;
                best = h.distance; isPlayer = other == _playerBody; lead = traffic;
            }
            return best;
        }

        void ScanLane(int laneId, float baseDist, float half, ref float gap, ref TrafficCar lead)
        {
            var list = _laneCars[laneId];
            for (int i = 0; i < list.Count; i++)
            {
                var o = list[i];
                float g = baseDist + o.s - o.HalfLength - half;
                if (g < gap) { gap = g; lead = o; }
            }
        }

        void Place(TrafficCar car, Lane lane, bool snap, float dt = 0.02f)
        {
            lane.Sample(car.s, out Vector2 p, out Vector2 dir, out float laneY, out float slope);
            float targetOffset = lane.isConnector ? 0f : car.lateral;
            float before = car.curOffset, shift = Mathf.Abs(before - targetOffset) > 0.4f ? Mathf.Clamp(car.v * 0.5f, 0.6f * Mathf.Min(1f, car.v), 1.8f) : 0.6f;
            car.curOffset = snap ? targetOffset : Mathf.MoveTowards(before, targetOffset, shift * dt);
            Vector2 right = new Vector2(dir.y, -dir.x);
            Vector2 q = p + right * car.curOffset;
            // collision push, then recovery
            if (car.pushVelocity.sqrMagnitude > 1e-4f)
            {
                car.pushOffset += car.pushVelocity * dt;
                car.pushVelocity = Vector3.MoveTowards(car.pushVelocity, Vector3.zero, 6f * dt);
            }
            else if (car.hitTimer <= 0f) car.pushOffset = Vector3.MoveTowards(car.pushOffset, Vector3.zero, 1.2f * dt);
            // hard cap, in lane space: a pushed car never reaches the parked cars at the kerb (or far into the oncoming lane)
            if (car.pushOffset.sqrMagnitude > 1e-6f)
            {
                Vector3 along = new Vector3(dir.x, 0f, dir.y), side = new Vector3(right.x, 0f, right.y);
                car.pushOffset = along * Mathf.Clamp(Vector3.Dot(car.pushOffset, along), -1.5f, 1.5f) + side * Mathf.Clamp(Vector3.Dot(car.pushOffset, side), -0.8f, 0.5f);
            }
            float target = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
            if (!snap && Mathf.Abs(before - targetOffset) > 0.4f && car.v > 0.3f) target += Mathf.Atan(shift / Mathf.Max(car.v, shift)) * Mathf.Rad2Deg * Mathf.Sign(targetOffset - before) * 0.8f;
            float oldYaw = car.yaw;
            car.yaw = snap ? target : Mathf.MoveTowardsAngle(car.yaw, target, 140f * dt);
            car.lastYawRate = dt > 1e-4f ? Mathf.DeltaAngle(oldYaw, car.yaw) / dt : 0f;
            float y = lane.HasHeights ? laneY : roadY;
            Vector3 pos = new Vector3(q.x + car.pushOffset.x, y, q.y + car.pushOffset.z);
            var rot = slope == 0f ? new Quaternion(0f, Mathf.Sin(car.yaw * 0.5f * Mathf.Deg2Rad), 0f, Mathf.Cos(car.yaw * 0.5f * Mathf.Deg2Rad)) : Quaternion.Euler(-Mathf.Atan(slope) * Mathf.Rad2Deg, car.yaw, 0f);
            car.at = pos;
            if (snap || _sim) { car.transform.SetPositionAndRotation(pos, rot); car.body.position = pos; car.body.rotation = rot; }
            else { car.body.MovePosition(pos); car.body.MoveRotation(rot); }
        }
    }
}

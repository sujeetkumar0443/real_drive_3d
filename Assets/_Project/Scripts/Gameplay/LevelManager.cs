using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Navigation;
using RealDrive.Passengers;
using RealDrive.Traffic;
using RealDrive.UI;
using RealDrive.World;
using RealDrive.Vehicles;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>
    /// Runs one taxi level at a time in World_Test: spawns the player car at the level start (default 'urban' or the restricted car), applies the level's hour and traffic density, resets traffic,
    /// counts down 3-2-1, then runs the pickup / ride / drop-off flow (<see cref="TaxiJob"/>), shows the result and saves progress.
    /// With no level selected (free roam) it does nothing. Debug keys (development builds only): F5 next level, F6 complete the current trip at 100% mood, F7 reset progress, F8 open the Level Complete screen with a sample result, F9 open the Level Failed screen with a sample result, F4 navigation debug lines (moved from F9), F10 mood -10%.
    /// </summary>
    public sealed class LevelManager : MonoBehaviour
    {
        enum State { Idle, Countdown, Running, Result }

        [SerializeField] PlayerCarSpawner spawner;
        [SerializeField] MissionMarker marker;
        [SerializeField] float countdownSeconds = 3f;
        [SerializeField] string defaultCarId = "urban";

        LevelCatalog _catalog;
        ProgressStore _progress;
        MoodSettings _settings;
        IInputService _input;
        ITimeOfDay _tod;
        ISceneLoader _loader;
        IMissionHud _hud;
        GameplayHud _gameplayHud;
        MissionWorldMarker _worldMarker;
        LevelDefinition _level;
        TaxiJob _job;
        VehicleImpactSensor _sensor;
        VehicleController _car;
        Rigidbody _carBody;
        LaneGraphData _graph;
        Transform _passenger;
        PassengerDirector _pax;
        bool _paxActive;
        RoadNetworkData _net; DestinationCatalog _places; string _banner = ""; bool _zoneEntered;
        float _exitHold;
        NavigationService _nav;
        MinimapData _map;
        IMinimapView _minimap;
        TurnPanelView _turnPanel;
        RouteGuidance _guidance;
        IGameSettings _gameSettings;
        IAudioService _audioService;
        AudioClip _beepFar, _beepNear;
        bool _navDebug;
        State _state = State.Idle;
        float _countdown, _roadCheckAt;
        bool _started, _offRoad;
        const float StuckSeconds = 3f, FlippedSeconds = 2f;
        float _stuckFor, _flippedFor;
        string _toast = ""; float _toastUntil; GUIStyle _style;

        public LevelDefinition CurrentLevel => _level;
        public bool Active => _state != State.Idle;
        public int StateIndex => (int)_state;
        public ProgressStore Progress => _progress;
        public TaxiJob Job => _job;

        public void Configure(PlayerCarSpawner s, MissionMarker m) { spawner = s; marker = m; }

        void Awake()
        {
            if (GameServices.Instance == null) { enabled = false; return; }
            var gs = GameServices.Instance;
            gs.TryGet(out _input); gs.TryGet(out _loader);
            gs.TryGet(out ISaveService save); gs.TryGet(out _gameSettings); gs.TryGet(out _audioService);
            gs.TryGet(out ProfileService profiles); _progress = new ProgressStore(save, profiles != null ? profiles.CurrentProgressKey : ProgressStore.SaveKey);
            _catalog = LevelCatalog.Load();
            _settings = MoodSettings.Load();
            if (spawner == null) spawner = FindAnyObjectByType<PlayerCarSpawner>();
            if (marker == null) marker = FindAnyObjectByType<MissionMarker>();
            // The gameplay HUD (prefab instance in the scene) shows the mission, the minimap and the target marker. Without it (builder not run) the old placeholder bars are created instead.
            _gameplayHud = FindAnyObjectByType<GameplayHud>(FindObjectsInactive.Include);
            if (_gameplayHud != null)
            {
                _hud = _gameplayHud; _gameplayHud.SetMissionMode(false);
                _minimap = FindAnyObjectByType<HudMinimap>(FindObjectsInactive.Include);
                _worldMarker = MissionWorldMarker.Create(transform, _gameplayHud);
            }
            else { var old = new GameObject("MissionHud").AddComponent<MissionHudView>(); old.transform.SetParent(transform, false); old.Initialize(); _hud = old; }
            if (_minimap == null) { var m = new GameObject("Minimap").AddComponent<MinimapView>(); m.transform.SetParent(transform, false); m.Initialize(); _minimap = m; }
            if (_gameplayHud == null) { _turnPanel = new GameObject("TurnPanel").AddComponent<TurnPanelView>(); _turnPanel.transform.SetParent(transform, false); _turnPanel.Initialize(); }
            _guidance = GetComponent<RouteGuidance>();
        }

        void Update()
        {
            if (spawner == null) return;
            if (!_started)
            {
                if (spawner.Car == null) return;
                _started = true;
                ResolveSelection();
                if (LevelSession.Selected != null) StartLevel(LevelSession.Selected); else EnterFreeRoam();
            }
            if (_tod == null && GameServices.Instance != null) GameServices.Instance.TryGet(out _tod);
            HandleDebugKeys();
            if (_state == State.Countdown) TickCountdown();
            else if (_state == State.Running) TickJob();
        }

        // ------------------------------------------------------------------ flow

        /// <summary>Play from Level Selection: <see cref="LevelSession.CurrentLevel"/> (1-20) names the mission asset; Free Roam (no level) and levels without a mission leave <see cref="LevelSession.Selected"/> empty.</summary>
        void ResolveSelection()
        {
            if (LevelSession.Selected != null || _catalog == null || !LevelInfoCatalog.IsValid(LevelSession.CurrentLevel)) return;
            LevelSession.Selected = _catalog.Find(LevelInfoCatalog.IdFor(LevelSession.CurrentLevel));
        }

        /// <summary>No mission: the mission banner, passenger card, timer, route arrow and world marker are hidden; coins, pause, minimap and the controls stay.</summary>
        void EnterFreeRoam()
        {
            _state = State.Idle; _level = null;
            if (_pax != null) { _pax.Clear(); _paxActive = false; }
            _hud.Hide(); _hud.SetZone(false, 0f, false, false);
            if (_worldMarker != null) _worldMarker.Hide();
            if (marker != null) marker.HideAll();
            if (_gameplayHud != null) _gameplayHud.SetTarget(false, Vector3.zero, 0f, true, Vector3.zero);
        }

        public void StartLevel(LevelDefinition def)
        {
            if (def == null || spawner == null) return;
            _level = def;
            LevelSession.Selected = def;
            int number = MissionOutcome.NumberOf(def);
            if (number > 0) LevelSession.CurrentLevel = number;   // keeps the pause title and the result screens in step (F5 level skip)
            // WATCH AD TO CONTINUE: resume the lost trip with the bonus seconds. Every other start ignores (and clears) the snapshot.
            var resume = LevelSession.BonusSeconds > 0 && LevelSession.Resume != null && LevelSession.Resume.levelNumber == number ? LevelSession.Resume : null;
            float bonus = resume != null ? LevelSession.BonusSeconds : 0f;
            LevelSession.BonusSeconds = 0; LevelSession.Resume = null;
            if (_sensor != null) _sensor.Impact -= OnImpact;

            string chosen = spawner.SelectedCarId;   // the Garage selection
            string carId = !string.IsNullOrEmpty(def.carRestriction) ? def.carRestriction : !string.IsNullOrEmpty(chosen) ? chosen : defaultCarId;
            _car = resume != null ? spawner.SpawnAt(carId, resume.position, resume.headingDeg) : spawner.SpawnAt(carId, def.startPosition, def.startHeading);
            spawner.CycleLocked = true;
            _carBody = _car.GetComponent<Rigidbody>();
            _sensor = _car.GetComponent<VehicleImpactSensor>();
            if (_sensor != null) _sensor.Impact += OnImpact;

            if (_tod != null) _tod.SetHours(def.startHour);
            var traffic = TrafficManager.Instance;
            if (traffic != null) { traffic.SetDensity(TrafficDensityRules.LevelDensity(def.trafficDensity) * def.trafficShare); traffic.ClearAll(); _graph = traffic.DrivingGraph; }
            var crowd = RealDrive.Crowd.CrowdManager.Instance;       // PROMPT_38: a level start / restart leaves no pedestrians behind
            if (crowd != null) { crowd.SetDensity(1f); crowd.ClearAll(); crowd.SetPassengerPosition(false, Vector2.zero); crowd.SetMissionRings(false, Vector2.zero, false, Vector2.zero); }
            if (_graph != null)
            {
                if (_nav == null || _nav.Graph != _graph)
                {
                    _nav = new NavigationService(_graph); _nav.Beep += OnNavBeep;
                    _map = MinimapData.Bake(_graph); _minimap.SetMap(_map);
                }
                _nav.Clear();
                if (_gameSettings == null || _gameSettings.MinimapEnabled) _minimap.Show();
            }

            if (_job != null) _job.Mood.Dropped -= OnMoodDropped;
            _job = new TaxiJob(def, _settings);
            if (resume != null) _job.Restore(resume, bonus);
            _job.Mood.Dropped += OnMoodDropped;
            _offRoad = false; _roadCheckAt = 0f; _stuckFor = _flippedFor = 0f;
            _hud.Show(def.title); _hud.SetZone(false, 0f, false, false);
            _banner = TaxiJob.Banner(_job.Phase, "", _job.Trip.destinationName); RefreshHud();
            if (marker != null) marker.HideAll();
            if (_worldMarker != null) _worldMarker.Hide();
            ShowPassenger(false);
            // PROMPT_36: the passenger characters (levels 1-12); without the built prefabs the old placeholder capsule is used
            if (_pax == null) _pax = gameObject.AddComponent<PassengerDirector>();
            var mapRoot = FindAnyObjectByType<MapRoot>();
            _net = mapRoot != null ? mapRoot.Network : null; _places = DestinationCatalog.Load();
            _paxActive = _pax.Begin(def, number, _job, _net, _places); RefreshBanner(); RefreshHud();   // (now the passenger's name is known)
            _exitHold = 0f;
            if (_guidance != null) _guidance.HideAll();
            _countdown = countdownSeconds;
            if (_carBody != null) _carBody.isKinematic = true;     // held still during the countdown
            _state = State.Countdown;
        }

        void TickCountdown()
        {
            _countdown -= Time.deltaTime;
            _hud.SetCountdown(Mathf.CeilToInt(_countdown));
            if (_countdown > 0f) return;
            _hud.SetCountdown(0);
            if (_carBody != null) _carBody.isKinematic = false;
            _state = State.Running;
            RefreshTargets();
        }

        void TickJob()
        {
            if (_countdown > -0.8f) { _countdown -= Time.deltaTime; if (_countdown <= -0.8f) _hud.SetCountdown(-1); }
            if (_car == null) return;
            float time = Time.time;
            if (time >= _roadCheckAt) { _roadCheckAt = time + 0.25f; _offRoad = IsOffRoad(_car.transform.position); }
            var ctx = new JobContext { position = _car.transform.position, speedKmh = _car.Telemetry.SpeedKmh };
            var before = _job.Phase;
            _job.Tick(Time.deltaTime, ctx, _offRoad, time);
            if (!_job.Ended) RecoverStuckCar(Time.deltaTime);

            if (_job.PhaseChanged)
            {
                _job.PhaseChanged = false; RefreshBanner();
                if (_job.Phase == JobPhase.Boarding) { ShowPassenger(false); RefreshTargets(); }
                else if (_job.Phase == JobPhase.Riding) { _audioService?.PlaySfx(SfxId.PassengerPickup); RefreshTargets(); }
                else if (_job.Phase == JobPhase.ToPickup) { if (before == JobPhase.Riding) _audioService?.PlaySfx(SfxId.Coin); RefreshTargets(); }
                else if (_job.Phase == JobPhase.Finished && before == JobPhase.Riding) _audioService?.PlaySfx(SfxId.Coin);
            }
            RefreshHud();
            NavFrame(ctx.position, _car.transform.forward, _car.transform.eulerAngles.y);
            if (_paxActive) _pax.Tick(Time.deltaTime, _car.transform); else _job.TripJustCompleted = false;
            ZoneFrame(ctx.position);
            // PROMPT_37: no traffic is spawned inside the pickup / drop-off ring of the active trip
            if (TrafficManager.Instance != null && !_job.Ended)
            {
                var tr = _job.Trip;
                TrafficManager.Instance.SetMissionRings(_job.Phase == JobPhase.ToPickup || _job.Phase == JobPhase.Boarding, new Vector2(tr.pickup.x, tr.pickup.z), true, new Vector2(tr.drop.x, tr.drop.z));
            }
            // PROMPT_38: the crowd keeps 12 m clear of the same rings and 8 m clear of the waiting passenger
            var crowdNow = RealDrive.Crowd.CrowdManager.Instance;
            if (crowdNow != null && !_job.Ended)
            {
                var tr2 = _job.Trip;
                crowdNow.SetMissionRings(_job.Phase == JobPhase.ToPickup || _job.Phase == JobPhase.Boarding, new Vector2(tr2.pickup.x, tr2.pickup.z), true, new Vector2(tr2.drop.x, tr2.drop.z));
                var waiting = _paxActive && _pax.Current != null && _pax.Current.State == PassengerState.Waiting ? _pax.Current : null;
                crowdNow.SetPassengerPosition(waiting != null, waiting != null ? new Vector2(waiting.transform.position.x, waiting.transform.position.z) : Vector2.zero);
            }
            if (_job.Ended)
            {
                // the last passenger gets out and walks away first; the result flow never waits longer than the exit timeout
                if (_job.Succeeded && _paxActive && _pax.ExitInProgress && _exitHold < PassengerFlow.ExitTimeout)
                {
                    if (_exitHold == 0f && _worldMarker != null) _worldMarker.Hide();
                    if (_exitHold == 0f) _hud.SetZone(false, 0f, false, false);
                    _exitHold += Time.deltaTime; if (_exitHold <= 0f) _exitHold = 0.0001f;
                    return;
                }
                Finish();
            }
        }

        /// <summary>PROMPT_82: a pedal held for 3 s with the car not moving, or the car on its side for 2 s: back on the road (no mood cost).</summary>
        void RecoverStuckCar(float dt)
        {
            var t = _car.Telemetry;
            bool pushing = t.Throttle > 0.5f && t.Brake < 0.1f && t.Handbrake < 0.5f && t.SpeedKmh < 2f;
            _stuckFor = pushing ? _stuckFor + dt : 0f;
            _flippedFor = _car.transform.up.y < 0.4f ? _flippedFor + dt : 0f;
            if (_stuckFor < StuckSeconds && _flippedFor < FlippedSeconds) return;
            _stuckFor = _flippedFor = 0f;
            PutBackOnRoad();
        }

        /// <summary>Nearest road lane, 4 m back from the closest point (away from what blocked the car), facing the driving direction.</summary>
        void PutBackOnRoad()
        {
            var p = _car.transform.position;
            Lane lane = null;
            if (_graph != null && LevelRoadCheck.Locate(_graph, p, 100f, out int laneId, out _))
                foreach (var l in _graph.lanes) if (l.id == laneId) { lane = l; break; }
            if (lane == null) { _car.ResetUpright(); return; }

            var q = new Vector2(p.x, p.z);
            float best = float.MaxValue, along = 0f, run = 0f;
            for (int i = 0; i + 1 < lane.points.Length; i++)
            {
                Vector2 a = lane.points[i], ab = lane.points[i + 1] - a;
                float len = ab.magnitude, f = len < 0.001f ? 0f : Mathf.Clamp01(Vector2.Dot(q - a, ab) / (len * len));
                float d = Vector2.Distance(q, a + ab * f);
                if (d < best) { best = d; along = run + f * len; }
                run += len;
            }
            along = Mathf.Max(0f, along - 4f);

            run = 0f;
            for (int i = 0; i + 1 < lane.points.Length; i++)
            {
                Vector2 a = lane.points[i], ab = lane.points[i + 1] - a;
                float len = ab.magnitude;
                if (len < 0.001f) continue;
                if (run + len >= along || i + 2 == lane.points.Length)
                {
                    float f = Mathf.Clamp01((along - run) / len);
                    Vector2 at = a + ab * f;
                    float y = lane.HasHeights ? Mathf.Lerp(lane.heights[i], lane.heights[i + 1], f) : 0f;
                    _car.TeleportTo(new Vector3(at.x, y + 0.3f, at.y), Quaternion.Euler(0f, Mathf.Atan2(ab.x, ab.y) * Mathf.Rad2Deg, 0f));
                    return;
                }
                run += len;
            }
            _car.ResetUpright();
        }

        void NavFrame(Vector3 pos, Vector3 fwd, float yaw)
        {
            if (_nav == null) return;
            float time = Time.time;
            if (_nav.HasTarget) _nav.Update(pos, fwd, Time.deltaTime, time);
            bool mapOn = _gameSettings == null || _gameSettings.MinimapEnabled;
            if (mapOn != _minimap.Visible) { if (mapOn) _minimap.Show(); else _minimap.Hide(); }
            if (mapOn) { _minimap.SetRoute(_nav.Route, _nav.Version); _minimap.SetGuide(_nav); _minimap.UpdateView(pos, yaw); }

            bool active = _nav.HasTarget && _nav.Route.Valid;
            if (_turnPanel == null) { }
            else if (active)
            {
                _turnPanel.Show();
                var turns = _nav.Route.turns; int ti = _nav.NextTurnIndex;
                bool has = ti >= 0, hasNext = ti >= 0 && ti + 1 < turns.Count;
                _turnPanel.SetState(has, has ? turns[ti].type : TurnType.Straight, _nav.DistanceToNextTurn,
                    hasNext, hasNext ? turns[ti + 1].type : TurnType.Straight, hasNext ? turns[ti + 1].distance - _nav.Along : 0f, _nav.DistanceToTarget);
            }
            else _turnPanel.Hide();
            if (_guidance != null) _guidance.UpdateGuidance(_nav, _gameSettings == null || _gameSettings.RouteRibbonEnabled, _gameSettings == null || _gameSettings.TurnArrowsEnabled, time);

            if (_navDebug && _nav.Route.Valid)
            {
                var pts = _nav.Route.points;
                for (int i = 0; i + 1 < pts.Count; i++) Debug.DrawLine(new Vector3(pts[i].x, 1.2f, pts[i].y), new Vector3(pts[i + 1].x, 1.2f, pts[i + 1].y), Color.cyan);
                if (_nav.NextTurnIndex >= 0) { var t = _nav.Route.turns[_nav.NextTurnIndex]; Debug.DrawLine(new Vector3(t.position.x, 0f, t.position.y), new Vector3(t.position.x, 12f, t.position.y), Color.magenta); }
            }
        }

        void OnNavBeep(int stage)
        {
            if (_audioService == null || (_gameSettings != null && !_gameSettings.NavBeepsEnabled)) return;
            if (_beepFar == null) { _beepFar = MakeBeep(660f, 0.12f); _beepNear = MakeBeep(990f, 0.18f); }   // PLACEHOLDER beeps (generated once)
            _audioService.PlayOneShot(stage == 1 ? _beepFar : _beepNear, stage == 1 ? 0.5f : 0.8f);
        }

        static AudioClip MakeBeep(float hz, float seconds)
        {
            const int rate = 22050; int n = (int)(rate * seconds); var d = new float[n];
            for (int i = 0; i < n; i++) { float t = i / (float)rate; d[i] = Mathf.Sin(2f * Mathf.PI * hz * t) * Mathf.Clamp01(1f - t / seconds) * 0.5f; }
            var c = AudioClip.Create("beep", n, 1, rate, false); c.SetData(d, 0); return c;
        }

        bool IsOffRoad(Vector3 p)
        {
            if (_graph == null) return false;
            return !LevelRoadCheck.Locate(_graph, p, _settings.roadHalfWidth, out _, out _, true);
        }

        void RefreshHud()
        {
            _hud.SetObjective(_banner);
            _hud.SetTrip(Mathf.Min(_job.TripIndex, _job.TripCount - 1), _job.TripCount);
            _hud.SetTimer(_job.TripTimeLeft);
            bool riding = _job.Phase == JobPhase.Riding;
            _hud.SetMood(riding || _job.Phase == JobPhase.Finished ? _job.Mood.Value : 100f, riding);
            if (_job.TryGetTarget(out Vector3 target, out bool pickup) && _car != null)
            {
                var p = _car.transform.position; float dx = target.x - p.x, dz = target.z - p.z;
                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                if (_nav != null && _nav.HasTarget && _nav.Route.Valid) dist = _nav.DistanceToTarget;   // along the road, as the GPS counts it
                _hud.SetTarget(true, target, dist, pickup, GuidePoint(target, p));
            }
            else _hud.SetTarget(false, Vector3.zero, 0f, true, Vector3.zero);
        }

        /// <summary>PROMPT_63: PICK UP: GRACE, GRACE IS GETTING IN, DROP TO: RECYCLING POINT. Made once per phase, not per frame.</summary>
        void RefreshBanner()
        {
            int number = MissionOutcome.NumberOf(_level);
            _banner = _job.Ended ? "" : TaxiJob.Banner(_job.Phase, _paxActive ? PassengerNames.Name(PassengerNames.Slot(number, _job.TripIndex)) : "", _job.Trip.destinationName);
        }

        /// <summary>PROMPT_63: the box on the road and the progress ring of the HUD, once per frame. Only shows what the job says; the stop rules stay in <see cref="TaxiJob"/>.</summary>
        void ZoneFrame(Vector3 car)
        {
            bool boarding = _job.Phase == JobPhase.Boarding; float drop = _job.DropProgress; bool stopping = boarding || drop > 0.04f;
            _hud.SetZone(stopping, boarding ? _job.BoardProgress : drop, boarding, boarding && _job.BoardingPaused);
            if (_worldMarker == null || !_worldMarker.Active) return;
            _worldMarker.SetState(car, stopping, _tod != null ? _tod.Darkness01 : 0f);
            var waiting = _paxActive && _pax.Current != null && _pax.Current.State == PassengerState.Waiting ? _pax.Current : null; if (_worldMarker.Pickup) _worldMarker.SetPassenger(waiting != null, waiting != null ? waiting.transform.position : Vector3.zero);
            // the car reaches the zone: one white flash and the existing pick-up sound (again only after it was well outside)
            var c = _worldMarker.Centre; float dx = car.x - c.x, dz = car.z - c.z, d2 = dx * dx + dz * dz, r = _settings.stopZoneRadius;
            if (!_zoneEntered && d2 <= r * r) { _zoneEntered = true; _worldMarker.Flash(); _audioService?.PlaySfx(SfxId.PassengerPickup); } else if (_zoneEntered && d2 > r * r * 6f) _zoneEntered = false;
        }

        /// <summary>The box for the current pick-up or drop-off; it stays while the passenger gets in.</summary>
        void ShowZone()
        {
            if (!_job.TryGetZone(out Vector3 at, out bool pickup)) { _worldMarker.Hide(); return; }
            if (_worldMarker.Active && _worldMarker.Pickup == pickup && pickup && _job.Phase == JobPhase.Boarding) return;
            var trip = _job.Trip; bool lane = TaxiBox.Lane(_graph, at, out float heading, out int segment); if (pickup) heading = trip.pickupHeading; else if (!lane && _places != null && _places.TryFind(trip.destinationId, out var e)) heading = e.heading;
            _zoneEntered = false; _worldMarker.Show(new TaxiTarget
            {
                position = at, heading = heading, width = TaxiBox.WidthFor(_net, segment), pickup = pickup, sign = pickup ? "" : string.IsNullOrEmpty(trip.destinationName) ? "DESTINATION" : trip.destinationName,
                footpath = PassengerGeometry.SidewalkPoint(at, heading, PassengerGeometry.KerbOffset(_net, segment))
            });
        }

        /// <summary>The next navigation point the route arrow points at: about 15 m ahead along the route (the target itself when there is no route). No allocation.</summary>
        Vector3 GuidePoint(Vector3 target, Vector3 carPos)
        {
            if (_nav == null || !_nav.HasTarget || !_nav.Route.Valid) return target;
            var pts = _nav.Route.points; int n = pts.Count;
            for (int i = Mathf.Max(0, _nav.ProgressIndex), steps = 0; i < n && steps < 60; i++, steps++)
            {
                float dx = pts[i].x - carPos.x, dz = pts[i].y - carPos.z;
                if (dx * dx + dz * dz >= 15f * 15f) return new Vector3(pts[i].x, carPos.y, pts[i].y);
            }
            return target;
        }

        void RefreshTargets()
        {
            bool has = _job.TryGetTarget(out Vector3 target, out bool pickup);
            if (_worldMarker != null) ShowZone();
            if (marker != null)
            {
                marker.HideAll();
                if (has && _worldMarker == null) marker.Place(pickup ? 0 : 1, target, _settings.stopZoneRadius);   // the old glowing column only when the HUD's world marker is not in the scene
                if (has) ShowPassenger(pickup);
            }
            if (_nav != null && _car != null)
            {
                if (has) _nav.SetTarget(target, _car.transform.position, _car.transform.forward, Time.time); else _nav.Clear();
                bool showPickup = !_job.Ended && (_job.Phase == JobPhase.ToPickup || _job.Phase == JobPhase.Boarding);
                _minimap.SetMarker(0, showPickup, _job.Trip.pickup);
                _minimap.SetMarker(1, !_job.Ended, _job.Trip.drop);
            }
        }

        // placeholder passenger: one capsule standing at the side of the road at the pickup
        void ShowPassenger(bool show)
        {
            if (!show || _paxActive) { if (_passenger != null) _passenger.gameObject.SetActive(false); return; }
            if (_passenger == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);   // PLACEHOLDER passenger (final art later)
                go.name = "PLACEHOLDER_Passenger";
                Destroy(go.GetComponent<Collider>());
                go.transform.localScale = new Vector3(0.6f, 0.9f, 0.6f);
                go.transform.SetParent(transform, false);
                _passenger = go.transform;
            }
            var t = _job.Trip;
            float r = t.pickupHeading * Mathf.Deg2Rad;
            Vector3 right = new Vector3(Mathf.Cos(r), 0f, -Mathf.Sin(r));
            Vector3 pos = t.pickup + right * 4.2f; pos.y += 30f;
            if (Physics.Raycast(pos, Vector3.down, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore)) pos = hit.point;
            _passenger.position = pos + Vector3.up * 0.9f;
            _passenger.gameObject.SetActive(true);
        }

        void Finish()
        {
            _state = State.Result;
            _audioService?.EndDrive();
            if (marker != null) marker.HideAll();
            if (_worldMarker != null) _worldMarker.Hide();
            ShowPassenger(false);
            if (_pax != null) _pax.Clear();
            _hud.SetTarget(false, Vector3.zero, 0f, true, Vector3.zero); _hud.SetZone(false, 0f, false, false);
            if (_nav != null) _nav.Clear();
            if (_guidance != null) _guidance.HideAll();
            _minimap.Hide(); if (_turnPanel != null) _turnPanel.Hide();
            if (_carBody != null) _carBody.isKinematic = true;
            int number = MissionOutcome.NumberOf(_level);
            if (!_job.Succeeded && _car != null) LevelSession.Resume = _job.Snapshot(number, _car.transform.position, _car.transform.eulerAngles.y);   // for WATCH AD TO CONTINUE
            // Complete: the real stars / coins / time, saved once, next level unlocked. Failed: TIME IS UP / PASSENGER GOT ANGRY. Both through LevelResultFlow and the Loading flow.
            if (!MissionOutcome.Finish(_level, number, _job, _settings, _progress, _loader)) Debug.LogWarning("[LevelManager] The result screen could not be opened for " + (_level != null ? _level.levelId : "?") + ".");
        }

        void OnImpact(ImpactInfo info)
        {
            if (_state != State.Running || _job == null || _job.Phase != JobPhase.Riding) return;
            _job.Mood.OnImpact(info.Strength01, Time.time);
        }

        void OnMoodDropped(float amount, MoodCause cause) { _hud.ShowDrop(amount); }

        // ------------------------------------------------------------------ debug

        void HandleDebugKeys()
        {
            if (!Debug.isDebugBuild || _input == null) return;
            if (GamePauseState.Paused) return;   // Pause screen open: no debug keys
            var c = _input.Commands;
            if ((c & DriveCommands.LevelSkip) != 0 && _catalog != null && _catalog.levels.Length > 0)
            {
                var next = _level == null ? _catalog.levels[0] : (_catalog.NextAfter(_level) ?? _catalog.levels[0]);
                Toast("F5: " + next.title);
                StartLevel(next);
            }
            if ((c & DriveCommands.LevelComplete) != 0 && _job != null && _state == State.Running)
            {
                Toast("F6: trip completed at 100% mood");
                _job.ForceCompleteTrip();
                RefreshBanner(); RefreshTargets(); RefreshHud();
                if (_paxActive && _car != null) _pax.Tick(0f, _car.transform);
                if (_job.Ended) Finish();
            }
            if ((c & DriveCommands.MoodDrop) != 0 && _job != null && _state == State.Running && _job.Phase == JobPhase.Riding) { _job.Mood.DropBy(10f); Toast("F10: mood -10%"); }
            if ((c & DriveCommands.ShowLevelComplete) != 0) { int lvl = LevelSession.CurrentLevel > 0 ? LevelSession.CurrentLevel : 1; Toast("F8: Level Complete (sample result, level " + lvl + ")"); RealDrive.UI.LevelResultFlow.ShowComplete(RealDrive.UI.LevelResultFlow.SampleResult(lvl)); }
            if ((c & DriveCommands.ShowLevelFailed) != 0) { int lvl = LevelSession.CurrentLevel > 0 ? LevelSession.CurrentLevel : 1; Toast("F9: Level Failed (sample result, level " + lvl + ")"); RealDrive.UI.LevelResultFlow.ShowFailed(RealDrive.UI.LevelResultFlow.SampleFailedResult(lvl), RealDrive.Results.FailReason.TimeUp); }
            if ((c & DriveCommands.NavDebug) != 0) { _navDebug = !_navDebug; Toast("F4: navigation debug " + (_navDebug ? "on" : "off")); }
            if ((c & DriveCommands.ResetProgress) != 0) { _progress.Reset(); if (GameServices.Instance != null && GameServices.Instance.TryGet(out CountryService country)) country.Clear(); if (GameServices.Instance != null && GameServices.Instance.TryGet(out ProfileService pf) && GameServices.Instance.TryGet(out ISaveService sv) && pf.HasCurrent) { new DailyRewardService(sv, pf.CurrentId).Reset(); sv.Delete(CoinAdRewards.KeyPrefix + pf.CurrentId); } Toast("F7: progress, country and daily streak reset"); }
        }

        void Toast(string s) { _toast = s; _toastUntil = Time.unscaledTime + 2.5f; }

        void OnGUI()
        {
            if (Time.unscaledTime >= _toastUntil) return;
            if (_style == null) _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            _style.fontSize = Mathf.Max(16, Screen.height / 30);
            var rect = new Rect(0, Screen.height * 0.72f, Screen.width, Screen.height * 0.08f);
            _style.normal.textColor = Color.black; GUI.Label(new Rect(rect.x + 2, rect.y + 2, rect.width, rect.height), _toast, _style);
            _style.normal.textColor = Color.white; GUI.Label(rect, _toast, _style);
        }

        void OnDestroy() { if (_pax != null) _pax.Clear(); if (_sensor != null) _sensor.Impact -= OnImpact; if (spawner != null) spawner.CycleLocked = false; }
    }
}

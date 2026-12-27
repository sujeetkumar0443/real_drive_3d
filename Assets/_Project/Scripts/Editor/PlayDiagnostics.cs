using System.IO;
using System.Text;
using RealDrive.Core;
using RealDrive.Gameplay;
using RealDrive.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Developer diagnostic: enters play mode through Bootstrap, loads World_Test, lets the car settle, logs what the
    /// car, camera, input and clock really do, saves a screenshot to Logs/diag_play_*.png and leaves play mode.
    /// Menu: Real Drive/Diagnostics/Play World_Test and log. Also starts if Temp/rd_play_diag.flag exists.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayDiagnostics
    {
        const string Flag = "Temp/rd_play_diag.flag";
        const string Running = "Temp/rd_play_diag_running.flag";
        static double _start, _carSeen, _shot;
        static bool _requested, _shotTaken, _logged;
        static int _shots;
        const string DriveFlag = "Temp/rd_play_drive.flag";
        const string LevelFlag = "Temp/rd_play_level.flag";   // with the drive flag: start level 1 first and log the mission state
        static int _drivePhase; static double _phaseStart; static readonly StringBuilder DriveLog = new StringBuilder();

        static string LevelInfo()
        {
            var lm = Object.FindAnyObjectByType<RealDrive.Gameplay.LevelManager>();
            if (lm == null || !lm.Active || lm.Job == null) return "";
            var j = lm.Job;
            return $"[level {lm.CurrentLevel.title}: state {lm.StateIndex} phase {j.Phase} trip {j.TripIndex + 1}/{j.TripCount} left {j.TripTimeLeft:0.0}s mood {j.Mood.Value:0}] ";
        }

        /// <summary>Level check: steer straight at the current pickup/drop target, ease off near it and brake inside the zone.</summary>
        static void ChaseTarget(IInputService input, VehicleController car)
        {
            var lm = Object.FindAnyObjectByType<RealDrive.Gameplay.LevelManager>();
            if (lm == null || lm.Job == null || !lm.Job.TryGetTarget(out Vector3 target, out _)) { input.SetTouchOverride(new DriveInput(0f, 0f, 1f, false)); return; }
            Vector3 to = target - car.transform.position; to.y = 0f;
            float dist = to.magnitude;
            float ang = Vector3.SignedAngle(car.transform.forward, to, Vector3.up);
            float steer = Mathf.Clamp(ang / 30f, -1f, 1f);
            float speed = car.Telemetry.SpeedKmh;
            float throttle = dist > 40f ? (speed < 40f ? 0.8f : 0f) : (speed < 12f ? 0.35f : 0f);
            float brake = dist < 14f ? 1f : (dist < 40f && speed > 25f ? 0.6f : 0f);
            input.SetTouchOverride(new DriveInput(steer, throttle, brake, false));
        }

        /// <summary>Optional short drive (flag Temp/rd_play_drive.flag): settle log, 8 s full throttle, brake to a stop and hold brake 2 s (gear must not read R), cycle the car once.
        /// Writes Logs/player_drive.txt. Returns true while it is still running.</summary>
        static bool DriveTest(PlayerCarSpawner spawner, GameServices gs, double now)
        {
            if (!gs.TryGet(out IInputService input)) return false;
            var car = spawner.Car; if (car == null) return true;
            var t = car.Telemetry;
            void Mark(string what) => DriveLog.AppendLine($"[{now - _phaseStart:0.0}s] {what}: {LevelInfo()} car {car.name} ({car.Definition.displayName}) speed {t.SpeedKmh:0} km/h gear {t.Gear} rpm {t.Rpm:0} brakeIn {t.BrakeInput:0.0} grounded {t.GroundedWheels}/4 pos {car.transform.position}");
            switch (_drivePhase)
            {
                case 0:
                {
                    _phaseStart = now; _drivePhase = 1;
                    if (File.Exists(LevelFlag))
                    {
                        var lm = Object.FindAnyObjectByType<RealDrive.Gameplay.LevelManager>(); var cat = RealDrive.Levels.LevelCatalog.Load();
                        if (lm != null && cat != null && cat.levels.Length > 0) { lm.StartLevel(cat.levels[0]); car = spawner.Car; DriveLog.AppendLine("== level 1 started: " + cat.levels[0].title + " =="); }
                        else DriveLog.AppendLine("== level start FAILED: LevelManager or catalog missing ==");
                    }
                    DriveLog.AppendLine("== rest pose (4 s after spawn) ==");
                    for (int i = 0; i < 4; i++)
                    {
                        var s = car.Wheels[i]; var wc = s.collider;
                        wc.GetWorldPose(out Vector3 p, out _);
                        Vector3 local = car.transform.InverseTransformPoint(p);
                        DriveLog.AppendLine($"  wheel {i}: centre local y {local.y:0.000} (radius {wc.radius:0.000}) => bottom {(local.y - wc.radius):0.000} above the car origin plane; grounded {s.grounded}; visual y local {car.transform.InverseTransformPoint(s.visual.position).y:0.000}");
                    }
                    var info = car.GetComponent<PlayerCarInfo>();
                    DriveLog.AppendLine($"  info: {(info != null ? $"{info.displayName} {info.length:0.00} x {info.width:0.00} x {info.height:0.00} m, {info.triangles} tris, {info.drawCalls} draws" : "none")}; root y {car.transform.position.y:0.000}");
                    return true;
                }
                case 1: input.SetTouchOverride(new DriveInput(0f, 1f, 0f, false)); _phaseStart = now; _drivePhase = 2; return true;
                case 2:
                    if (File.Exists(LevelFlag)) ChaseTarget(input, car);
                    if (now - _phaseStart > (File.Exists(LevelFlag) ? 10.0 : 8.0)) { Mark("after full throttle"); input.SetTouchOverride(new DriveInput(0f, 0f, 1f, false)); _phaseStart = now; _drivePhase = 3; }
                    return true;
                case 3:
                    if (t.SpeedKmh < 1f || now - _phaseStart > 10.0) { Mark("stopped, brake held"); _phaseStart = now; _drivePhase = 4; }
                    return true;
                case 4:
                    if (now - _phaseStart > 0.6) { Mark("brake held 0.6 s at a standstill (gear must not be R unless rolling back)"); }
                    if (now - _phaseStart > 2.0) { Mark("brake held 2 s"); input.SetTouchOverride(new DriveInput(0f, 0f, 0f, false)); _phaseStart = now; _drivePhase = 5; }
                    return true;
                case 5:
                    if (now - _phaseStart > 0.5) { input.InjectCommands(DriveCommands.CycleCar); _phaseStart = now; _drivePhase = 6; }
                    return true;
                case 6:
                    if (now - _phaseStart > 2.5) { Mark("after cycling the car"); File.WriteAllText("Logs/player_drive.txt", DriveLog.ToString()); input.ClearTouchOverride(); File.Delete(DriveFlag); if (File.Exists(LevelFlag)) File.Delete(LevelFlag); _drivePhase = 0; return false; }
                    return true;
            }
            return false;
        }

        static PlayDiagnostics()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlaying) { if (File.Exists(Running)) Begin(); return; }
                if (EditorApplication.isCompiling || !File.Exists(Flag)) return;
                File.Delete(Flag);
                StartPlay();
            };
        }

        [MenuItem("Real Drive/Diagnostics/Play World_Test and log")]
        static void StartPlay()
        {
            File.WriteAllText(Running, "1");
            var boot = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/_Project/Scenes/Bootstrap.unity");
            EditorSceneManager.playModeStartScene = boot;
            EditorApplication.isPlaying = true;
        }

        static void Begin()
        {
            _start = EditorApplication.timeSinceStartup;
            _requested = _shotTaken = _logged = false; _carSeen = 0; _shots = 0;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        static void Finish(string why)
        {
            EditorApplication.update -= Tick;
            if (File.Exists(Running)) File.Delete(Running);
            EditorSceneManager.playModeStartScene = null;
            Debug.Log("[RealDrive] Play diagnostics finished: " + why);
            EditorApplication.isPlaying = false;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }
            double now = EditorApplication.timeSinceStartup;
            if (now - _start > 90) { Finish("timeout"); return; }

            var gs = GameServices.Instance;
            if (gs == null) return;
            var spawner = Object.FindAnyObjectByType<PlayerCarSpawner>();
            if (spawner == null)
            {
                if (!_requested && gs.TryGet(out ISceneLoader loader))
                {
                    _requested = true;
                    loader.Load(SceneNames.GameWorld);
                }
                return;
            }
            if (spawner.Car == null) return;
            if (_carSeen == 0) _carSeen = now;
            double since = now - _carSeen;

            if (!_logged && since > 4.0)
            {
                _logged = true;
                Log(spawner);
            }
            if (_logged && File.Exists(DriveFlag) && DriveTest(spawner, gs, now)) return;
            if (_logged && !_shotTaken)
            {
                _shotTaken = true; _shot = now;
                ScreenCapture.CaptureScreenshot("Logs/diag_play_a.png");
            }
            if (_shotTaken && now - _shot > 1.5) Finish("done");
        }

        static void Log(PlayerCarSpawner spawner)
        {
            var sb = new StringBuilder("[RealDrive] Play diagnostics (4 s after the car spawned):\n");
            var car = spawner.Car;
            var rb = car.GetComponent<Rigidbody>();
            var cam = Camera.main;
            var t = car.Telemetry;
            sb.AppendLine($"  car pos {car.transform.position}, velocity {(rb != null ? rb.linearVelocity : Vector3.zero)}, active {car.gameObject.activeInHierarchy}, timeScale {Time.timeScale}");
            sb.AppendLine($"  telemetry: speed {t.SpeedKmh:0.0} km/h gear {t.Gear} rpm {t.Rpm:0} throttle {t.Throttle:0.00} brake {t.Brake:0.00} grounded {t.GroundedWheels}/4 engineRunning {t.EngineRunning}");
            if (GameServices.Instance.TryGet(out IInputService input))
                sb.AppendLine($"  input drive: steer {input.Drive.Steering:0.00} throttle {input.Drive.Throttle:0.00} brake {input.Drive.Brake:0.00} handbrake {input.Drive.Handbrake}");
            var devices = new StringBuilder();
            foreach (var d in InputSystem.devices) devices.Append(d.displayName).Append(" [").Append(d.layout).Append("]; ");
            sb.AppendLine("  input devices: " + devices);
            int rend = 0, visible = 0;
            foreach (var r in car.GetComponentsInChildren<Renderer>(true)) { rend++; if (r.isVisible) visible++; }
            sb.AppendLine($"  car renderers {rend}, currently visible {visible}");
            if (cam != null)
            {
                float dist = Vector3.Distance(cam.transform.position, car.transform.position);
                sb.AppendLine($"  camera pos {cam.transform.position} fwd {cam.transform.forward} dist to car {dist:0.0} near {cam.nearClipPlane} far {cam.farClipPlane} fov {cam.fieldOfView:0} clear {cam.clearFlags}");
            }
            else sb.AppendLine("  Camera.main is null");
            if (GameServices.Instance.TryGet(out ITimeOfDay tod))
                sb.AppendLine($"  time {TimeOfDayFormat.Clock(tod.Hours)} speed x{tod.SpeedMultiplier} paused {tod.Paused} sun elevation {tod.SunElevationDeg:0.0} daylight {tod.Daylight01:0.00}");
            else sb.AppendLine("  ITimeOfDay not registered");
            sb.AppendLine($"  fog {RenderSettings.fog} {RenderSettings.fogMode} density {RenderSettings.fogDensity:0.0000} colour {RenderSettings.fogColor}; skybox {(RenderSettings.skybox != null ? RenderSettings.skybox.name : "none")}; reflection mode {RenderSettings.defaultReflectionMode}");
            Debug.Log(sb.ToString());
        }
    }
}
// retrigger

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Navigation;
using RealDrive.Traffic;
using RealDrive.UI;
using RealDrive.World;
using Unity.Profiling;
using UnityEngine;

namespace RealDrive.Gameplay
{
    public partial class MapDevRig
    {
        /// <summary>
        /// PROMPT_55, mode "city55" (RD_WORLD=World_MegaCity). RD_P55 = parts separated by commas: perf (draw calls / SetPass / triangles of the views in Logs/p55_views.txt, HUD on, three control schemes),
        /// jam (five minutes of traffic at full density), levelN (level N driven along the lanes to the last drop-off). Report: Logs/p55_play.txt, written after every line; stills Logs/p55_play_*.png.
        /// </summary>
        IEnumerator City55(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, StreetLightingController lighting, TrafficManager tm)
        {
            string parts = Environment.GetEnvironmentVariable("RD_P55"); if (string.IsNullOrEmpty(parts)) parts = "perf"; string path = Environment.GetEnvironmentVariable("RD_P55_OUT"); if (string.IsNullOrEmpty(path)) path = "Logs/p55_play.txt";
            var sb = new StringBuilder($"PROMPT_55 play check, scene {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}, {DateTime.Now}\n"); int errors = 0;
            void Put(string s) { sb.AppendLine(s); File.WriteAllText(path, sb.ToString()); Debug.Log("[City55] " + s); }
            void OnLog(string msg, string stack, LogType type) { if (type != LogType.Exception && type != LogType.Error) return; errors++; if (errors <= 10) { sb.AppendLine($"ERROR {msg} | {stack.Split('\n')[0]}"); File.WriteAllText(path, sb.ToString()); } }
            Application.logMessageReceived += OnLog;
#if UNITY_EDITOR
            var mobile = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset"); if (mobile != null) QualitySettings.renderPipeline = mobile;
#endif
            var p0 = spawner.Car.transform.position; Put($"start: car at {p0:0.0}, heading {spawner.Car.transform.eulerAngles.y:0}, wheels on the ground {spawner.Car.Telemetry.GroundedWheels}, surface {spawner.Car.CurrentSurface}");
            foreach (var part in parts.Split(','))
            {
                if (part == "perf") yield return Perf55(spawner, cam, tod, lighting, tm, Put);
                else if (part == "hudcost")   // PROMPT_57: the HUD drawn alone (RD_HUDCOST=1, RD_HUDCOST_OUT); the old modes need a pickup stop of the old city
                {
                    var dc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 8); var sp = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", 8); var tr = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 8);
                    float was = Time.timeScale; Time.timeScale = 0f; cam.enabled = false; tm.SetDensity(0f); tm.ClearAll(); for (int i = 0; i < 12; i++) yield return null;   // the city camera and the cars would be counted too
                    yield return HudCost(FindAnyObjectByType<GameplayHud>(FindObjectsInactive.Include), dc, sp, tr); cam.enabled = true; Time.timeScale = was; dc.Dispose(); sp.Dispose(); tr.Dispose();
                }
                else if (part == "break58") yield return Break58(spawner, cam, tod, tm, Put);
                else if (part == "picks58") Picks58(tm, Put);
                else if (part == "count58") yield return Count58(spawner, cam, tod, tm, Put);
                else if (part == "soak58") yield return Soak58(spawner, cam, tod, tm, Put);
                else if (part == "p63") yield return Stages63(spawner, cam, tod, lighting, tm, Put);
                else if (part == "map64") yield return MapCost64(spawner, cam, tm, Put);
                else if (part == "look64") yield return Look64(spawner, cam, tod, lighting, tm, Put);
                else if (part == "free64") yield return Free64(spawner, tm, Put);
                else if (part.StartsWith("turns")) { var watch = StartCoroutine(Turns64(spawner, Put)); yield return Level55(spawner, tm, int.Parse(part.Substring(5)), Put); StopCoroutine(watch); Put(TurnSum64()); }
                else if (part == "zones63") yield return Zones63(spawner, cam, tod, tm, Put);
                else if (part == "fly") yield return Fly55(spawner, cam, tm, Put);
                else if (part == "jam") yield return Jam55(spawner, tm, Put);
                else if (part.StartsWith("all")) { var span = part.Substring(3).Split('-'); for (int n = int.Parse(span[0]); n <= int.Parse(span[span.Length - 1]); n++) yield return Level55(spawner, tm, n, Put); }   // PROMPT_56: all6-10 = levels 6 to 10
                else if (part.StartsWith("level")) yield return Level55(spawner, tm, int.Parse(part.Substring(5)), Put);
            }
            Put($"errors and exceptions: {errors}"); Application.logMessageReceived -= OnLog;
        }

        static Lane NearestLane(LaneGraphData g, Vector2 p, float heading, out float at)
        {
            Lane best = null; at = 0f; float bd = float.MaxValue; var dir = new Vector2(Mathf.Sin(heading * Mathf.Deg2Rad), Mathf.Cos(heading * Mathf.Deg2Rad));
            foreach (var l in g.lanes) { if (l.isConnector) continue; for (float s = 0f; s <= l.Length; s += 2f) { if (Vector2.Dot(l.DirectionAt(s), dir) < 0.6f) continue; float d = (l.PointAt(s) - p).sqrMagnitude; if (d < bd) { bd = d; best = l; at = s; } } }
            return best;
        }

        // ---------------------------------------------------------------- render cost
        IEnumerator Perf55(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, StreetLightingController lighting, TrafficManager tm, Action<string> put)
        {
            var hud = FindAnyObjectByType<GameplayHud>(FindObjectsInactive.Include); var canvas = hud.rootCanvas; var chase = FindAnyObjectByType<RealDrive.CameraSystem.ChaseCamera>(); var manager = FindAnyObjectByType<LevelManager>();
            var dc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 8); var sp = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", 8); var tr = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 8);
            int Max(ProfilerRecorder r) { int m = 0; for (int i = Mathf.Max(0, r.Count - 3); i < r.Count; i++) m = Mathf.Max(m, (int)r.GetSample(i).Value); return m; }
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32); int worstD = 0, worstS = 0, worstT = 0; put("VIEW | hour | HUD | draw calls | SetPass | triangles");
            // name | x,z | heading | hours | level (0 = free roam; "wait" and "ride" play the level up to that point)
            string viewFile = Environment.GetEnvironmentVariable("RD_P55_VIEWS"), shotName = Environment.GetEnvironmentVariable("RD_P55_SHOT"); bool stillsOnly = Environment.GetEnvironmentVariable("RD_P55_STILLS") == "1", every = Environment.GetEnvironmentVariable("RD_P55_EVERY") == "1";   // RD_P55_EVERY=1 (PROMPT_57): a still of every control scheme at 1920x1080 and 2400x1080
            if (string.IsNullOrEmpty(viewFile)) viewFile = "Logs/p55_views.txt"; if (string.IsNullOrEmpty(shotName)) shotName = "p55_play";
            foreach (var line in File.ReadAllLines(viewFile))
            {
                var f = line.Split('|'); if (f.Length < 4 || line.StartsWith("#")) continue; var at = f[1].Split(','); float x = float.Parse(at[0], System.Globalization.CultureInfo.InvariantCulture), z = float.Parse(at[1], System.Globalization.CultureInfo.InvariantCulture), heading = float.Parse(f[2], System.Globalization.CultureInfo.InvariantCulture); string stage = f.Length > 4 ? f[4] : "";
                bool mission = stage.StartsWith("wait") || stage.StartsWith("ride");
                if (mission)
                {
                    manager.StartLevel(LevelCatalog.Load().Find(LevelInfoCatalog.IdFor(int.Parse(stage.Substring(4))))); yield return new WaitForSeconds(4.5f); var t = manager.Job.Trip; float r = t.pickupHeading * Mathf.Deg2Rad;
                    float before = stage.StartsWith("wait") ? 12f : 0f; spawner.Car.TeleportTo(new Vector3(t.pickup.x - Mathf.Sin(r) * before, t.pickup.y + 0.5f, t.pickup.z - Mathf.Cos(r) * before), Quaternion.Euler(0f, t.pickupHeading, 0f));
                    if (before == 0f) { float until = Time.time + 25f; while (manager.Job.Phase != JobPhase.Riding && Time.time < until) yield return null; put($"  {f[0]}: job phase {manager.Job.Phase}"); }
                }
                else { var l = NearestLane(tm.DrivingGraph, new Vector2(x, z), heading, out float s); var p = l.PointAt(s); var d = l.DirectionAt(s); spawner.Car.TeleportTo(new Vector3(p.x, l.HeightAt(s) + 0.5f, p.y), Quaternion.LookRotation(new Vector3(d.x, 0f, d.y))); }
                foreach (var h in f[3].Split(','))
                {
                    tod.SetHours(float.Parse(h, System.Globalization.CultureInfo.InvariantCulture)); cam.targetTexture = rt; float until = Time.time + (mission ? 2.5f : 5f); while (Time.time < until) { if (!mission) tm.SetDensity(0.8f); yield return null; }
                    if (lighting != null) lighting.Tick(1f, true); float scale = Time.timeScale; Time.timeScale = 0f; var mode = canvas.renderMode; canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = cam.nearClipPlane + 0.5f; var cost = new StringBuilder();
                    for (int k = stillsOnly ? 1 : 0; k < (stillsOnly && !every ? 2 : 4); k++)
                    {
                        canvas.enabled = k > 0; if (k > 0) hud.SetControlScheme((ControlScheme)(k - 1)); for (int i = 0; i < 4; i++) yield return null;
                        Canvas.ForceUpdateCanvases(); hud.fit.Apply(); cam.enabled = false; yield return null; yield return null;
                        RealDrive.Vehicles.CarLampBatcher.Current?.Flush(); if (tm.Instancer != null) tm.Instancer.Flush(); cam.Render(); yield return null;
                        int a = Max(dc), b = Max(sp), c = Max(tr); if (k > 0) { worstD = Mathf.Max(worstD, a); worstS = Mathf.Max(worstS, b); worstT = Mathf.Max(worstT, c); }
                        put($"{f[0]} | {h} | {(k == 0 ? "none" : ((ControlScheme)(k - 1)).ToString())} | {a} | {b} | {c}"); cam.enabled = true;
                        if (k == 1) { var was = RenderTexture.active; RenderTexture.active = rt; var shot = new Texture2D(1280, 720, TextureFormat.RGB24, false); shot.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); File.WriteAllBytes($"Logs/{shotName}_{f[0]}_{h.Replace('.', '_')}.png", shot.EncodeToPNG()); RenderTexture.active = was; Destroy(shot); }
                        if (every && k > 0) foreach (int wide in new[] { 1920, 2400 })
                            {
                                var big = new RenderTexture(wide, 1080, 24, RenderTextureFormat.ARGB32); cam.targetTexture = big; cam.ResetAspect(); for (int i = 0; i < 3; i++) yield return null; Canvas.ForceUpdateCanvases(); hud.fit.Apply(); yield return null; cam.Render();
                                var was = RenderTexture.active; RenderTexture.active = big; var shot = new Texture2D(wide, 1080, TextureFormat.RGB24, false); shot.ReadPixels(new Rect(0, 0, wide, 1080), 0, 0); RenderTexture.active = was;
                                File.WriteAllBytes($"Logs/{shotName}_{f[0]}_{(k == 1 ? "arrows" : k == 2 ? "tilt" : "wheel")}_{h.Replace('.', '_')}{(wide == 2400 ? "_wide" : "")}.png", shot.EncodeToPNG()); Destroy(shot); cam.targetTexture = rt; big.Release(); Destroy(big);
                            }
                    }
                    put($"  {f[0]} {h}: traffic {tm.ActiveCount}, camera {cam.transform.position:0.0} yaw {cam.transform.eulerAngles.y:0}, car {spawner.Car.transform.position:0.0}");
                    canvas.enabled = true; canvas.renderMode = mode; canvas.worldCamera = null; Time.timeScale = scale; cam.targetTexture = null;
                }
            }
            put($"HIGHEST with the HUD: draw calls {worstD} (250), SetPass {worstS} (40), triangles {worstT} (220000)"); dc.Dispose(); sp.Dispose(); tr.Dispose(); rt.Release(); Destroy(rt);
        }

        // ---------------------------------------------------------------- route line, minimap and arrows on and under the flyover
        IEnumerator Fly55(PlayerCarSpawner spawner, Camera cam, TrafficManager tm, Action<string> put)
        {
            var manager = FindAnyObjectByType<LevelManager>(); var g = tm.DrivingGraph; var hud = FindAnyObjectByType<GameplayHud>(FindObjectsInactive.Include); var canvas = hud.rootCanvas; var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            Lane deck = null; float top = 0f; foreach (var l in g.lanes) if (!l.isConnector) for (float s = 0f; s <= l.Length; s += 2f) if (l.HeightAt(s) > 6f && (deck == null || l.HeightAt(s) > deck.HeightAt(top))) { deck = l; top = s; }
            Lane under = null; float low = 0f, best = float.MaxValue; foreach (var l in g.lanes) if (!l.isConnector) for (float s = 0f; s <= l.Length; s += 2f) { if (l.HeightAt(s) > 1f) continue; float d = float.MaxValue; for (float t = 0f; t <= deck.Length; t += 4f) if (deck.HeightAt(t) > 6f) d = Mathf.Min(d, Vector2.Distance(l.PointAt(s), deck.PointAt(t))); if (d < best) { best = d; under = l; low = s; } }
            manager.StartLevel(LevelCatalog.Load().Find(LevelInfoCatalog.IdFor(1))); yield return new WaitForSeconds(4.5f);
            foreach (var (name, lane, at) in new[] { ("fly_on", deck, Mathf.Max(5f, top - 20f)), ("fly_under", under, Mathf.Max(3f, low - 18f)) })
            {
                var p = lane.PointAt(at); var d = lane.DirectionAt(at); spawner.Car.TeleportTo(new Vector3(p.x, lane.HeightAt(at) + 0.4f, p.y), Quaternion.LookRotation(new Vector3(d.x, 0f, d.y))); yield return new WaitForSeconds(6f);
                var nav = (NavigationService)typeof(LevelManager).GetField("_nav", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(manager); int h = 0; nav.Route.Sample(nav.Along, ref h, out var q, out _); float y = nav.Route.HeightAt(nav.Along, h); var car = spawner.Car.transform.position;
                put($"{name}: car {car:0.0}, route starts at {q:0.0} height {y:0.0} (difference {Mathf.Abs(y - car.y):0.0} m), {nav.Route.Length:0} m to go, turns {nav.Route.turns.Count}, next turn in {nav.DistanceToNextTurn:0} m, reroutes {nav.Reroutes}");
                cam.targetTexture = rt; float scale = Time.timeScale; Time.timeScale = 0f; var mode = canvas.renderMode; canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = cam.nearClipPlane + 0.5f; for (int i = 0; i < 4; i++) yield return null; Canvas.ForceUpdateCanvases(); hud.fit.Apply(); yield return null; cam.Render();
                var was = RenderTexture.active; RenderTexture.active = rt; var shot = new Texture2D(1280, 720, TextureFormat.RGB24, false); shot.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); File.WriteAllBytes($"Logs/p55_play_{name}.png", shot.EncodeToPNG()); RenderTexture.active = was; Destroy(shot);
                canvas.renderMode = mode; canvas.worldCamera = null; Time.timeScale = scale; cam.targetTexture = null;
            }
            rt.Release(); Destroy(rt);
        }

        // ---------------------------------------------------------------- traffic
        /// <summary>Five simulated minutes at full density at five places: cars that stand still for a minute without a red light are jams.</summary>
        IEnumerator Jam55(PlayerCarSpawner spawner, TrafficManager tm, Action<string> put)
        {
            var spots = new[] { new Vector2(-250f, 90f), new Vector2(290f, -290f), new Vector2(-650f, -300f), new Vector2(-790f, 330f), new Vector2(-1000f, 530f) }; int removed = tm.StuckRemoved, worst = 0; float lowest = 99f, longest = 0f; Time.timeScale = 4f; var tod = FindAnyObjectByType<TimeOfDaySystem>();   // full traffic is a daytime thing
            var still = new Dictionary<TrafficCar, (Vector3 p, float t)>(); int passes = tm.JunctionPasses.Sum();
            foreach (var c in spots)
            {
                // the player waits beside the road, 25 m off every lane, so it is no obstacle
                Vector2 q = c; for (float r = 0f; r < 90f; r += 5f) { bool found = false; for (int a = 0; a < 12; a++) { var v = c + new Vector2(Mathf.Sin(a * 0.5236f), Mathf.Cos(a * 0.5236f)) * r; if (tm.DrivingGraph.lanes.All(l => Vector2.Distance(l.PointAt(l.Length * 0.5f), v) > 9f && Enumerable.Range(0, (int)(l.Length / 4f) + 1).All(k => Vector2.Distance(l.PointAt(k * 4f), v) > 9f))) { q = v; found = true; break; } } if (found) break; }
                spawner.Car.TeleportTo(new Vector3(q.x, 0.8f, q.y), Quaternion.identity); spawner.Car.GetComponent<Rigidbody>().isKinematic = true; tm.ClearAll(); still.Clear(); int most = 0; float end = Time.time + 60f;
                while (Time.time < end)
                {
                    tm.SetDensity(1f); if (tod != null) tod.SetHours(12f); most = Mathf.Max(most, tm.ActiveCount); int now = 0;
                    for (int i = 0; i < tm.PoolSize; i++)
                    {
                        var car = tm.PoolCar(i); if (car == null || !car.gameObject.activeInHierarchy) { if (car != null) still.Remove(car); continue; }
                        var p = car.transform.position; lowest = Mathf.Min(lowest, p.y); if (!still.TryGetValue(car, out var s) || Vector3.Distance(s.p, p) > 1f) still[car] = (p, Time.time); else { longest = Mathf.Max(longest, Time.time - s.t); if (Time.time - s.t > 35f) now++; }
                    }
                    worst = Mathf.Max(worst, now); yield return null;
                }
                put($"TRAFFIC around ({c.x:0}, {c.y:0}): most cars {most}, target {tm.TargetCars}, standing longer than 35 s at once {worst}, longest stand {longest:0} s, removed as stuck {tm.StuckRemoved - removed}");
            }
            spawner.Car.GetComponent<Rigidbody>().isKinematic = false; Time.timeScale = 1f;
            put($"TRAFFIC 5 minutes: junction passes {tm.JunctionPasses.Sum() - passes}, longest stand {longest:0} s, removed as stuck {tm.StuckRemoved - removed}, lowest car {lowest:0.00} m");
        }

        /// <summary>What stands around the nose of the car (its own colliders and the ground left out).</summary>
        static string Ahead55(Transform car) => string.Join(", ", Physics.OverlapBox(car.position + car.forward * 2.6f + Vector3.up * 1f, new Vector3(1.6f, 0.7f, 2f), car.rotation, ~0, QueryTriggerInteraction.Ignore).Where(c => !c.transform.IsChildOf(car) && !c.name.StartsWith("Ground")).Select(c => $"{c.transform.root.name}/{c.name} at {c.ClosestPointOnBounds(car.position):0.0}").Distinct().Take(5));

        /// <summary>Does this car stand on the way of the test driver (and not beside it, like an oncoming car at its own stop line)?</summary>
        static bool OnRoute58(TrafficCar c, NavRoute route, float along, float reach)
        {
            Vector3 p = c.transform.position, f = c.transform.forward; int hint = 0;
            for (float s = along; s < Mathf.Min(route.Length, along + reach); s += 1f) { route.Sample(s, ref hint, out var q, out _); for (int k = -1; k <= 1; k++) if (Vector2.Distance(q, new Vector2(p.x + f.x * c.HalfLength * 0.8f * k, p.z + f.z * c.HalfLength * 0.8f * k)) < 2f) return true; }
            return false;
        }

        /// <summary>PROMPT_58: the nearest traffic car ahead. On a ramp the probe touches the road first, so everything along it is looked at, not only the first thing.</summary>
        static bool CarAhead58(Vector3 from, Vector3 dir, float reach, NavRoute route, float along, out RaycastHit hit, out TrafficCar car)
        {
            hit = default; car = null; float best = float.MaxValue;
            foreach (var h in Physics.SphereCastAll(from, 0.8f, dir, reach, ~0, QueryTriggerInteraction.Ignore)) { if (h.distance >= best) continue; var c = h.collider.GetComponentInParent<TrafficCar>(); if (c == null || !OnRoute58(c, route, along, reach + 8f)) continue; best = h.distance; hit = h; car = c; }
            return car != null;
        }

        /// <summary>PROMPT_58: every traffic car within 22 m: where it is, on which lane, and what it waits for.</summary>
        static string Around58(TrafficManager tm, Vector3 pos)
        {
            var text = new System.Text.StringBuilder(); for (int i = 0; i < tm.PoolSize; i++)
            {
                var c = tm.PoolCar(i); if (c == null || !c.gameObject.activeInHierarchy || c.lane < 0 || Vector3.Distance(c.transform.position, pos) > 22f) continue; bool known = c.lane < tm.DrivingGraph.lanes.Length; var l = tm.DrivingGraph.lanes[known ? c.lane : 0];      // (the added inner lanes are not in the player's graph)
                text.Append($"\n      {c.name} at ({c.transform.position.x:0.0}, {c.transform.position.z:0.0}) heading {c.transform.eulerAngles.y:0}, lane {c.lane}{(!known ? " (inner)" : l.isConnector ? " (junction)" : "")} {c.s:0}/{(known ? l.Length : 0f):0} m, next {c.nextLane}, speed {c.v:0.0}, stop {c.stop}, root {c.rootStop}, sees the player {c.castPlayer}, cast gap {(c.castGap > 1e8f ? -1f : c.castGap):0.0}, waits for {(c.blocker != null ? c.blocker.name : "-")}, junction held {c.reservedJunction}, stands {c.stuckTime:0} s");
            }
            return text.ToString();
        }

        // ---------------------------------------------------------------- one whole level, driven along the lanes
        IEnumerator Level55(PlayerCarSpawner spawner, TrafficManager tm, int number, Action<string> put, bool real = false)   // real (PROMPT_59): the level the player started, with its real result screen and save
        {
            var manager = FindAnyObjectByType<LevelManager>(); if (!GameServices.Instance.TryGet(out IInputService input)) yield break;
            // a test drive never opens the result screen (it would leave the scene) and never writes stars or coins into the save
            if (!real) foreach (var name in new[] { "_loader", "_progress" }) typeof(LevelManager).GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(manager, null);
            var def = LevelCatalog.Load().Find(LevelInfoCatalog.IdFor(number)); if (def.trips.Length == 0) yield break; if (!real) manager.StartLevel(def); put($"LEVEL {number} '{def.title}' starts at {def.startPosition:0.0}"); yield return new WaitForSeconds(real ? 0.1f : 4f);
            // 1/30 s of game per frame, however fast the computer draws, with an empty picture: the same drive every time, several times faster than real time
            var view = Camera.main; int mask = view.cullingMask; view.cullingMask = 0; Time.captureDeltaTime = 1f / 30f; int cap = Application.targetFrameRate; Application.targetFrameRate = -1; var used = new List<string>(); float tripLeft = 0f, tripLimit = 0f;
            var planner = new RoutePlanner(tm.DrivingGraph); var route = new NavRoute(); var phase = (JobPhase)(-1); int trip = -1, hint = 0, plans = 0, stuck = 0, offLevel = 0; float along = 0f, stand = 0f, lowest = 99f, driven = 0f, off = 0f; Vector3 last = spawner.Car.transform.position; float begin = Time.time; bool waitShot = false; int impacts = 0, backs = 0; var lost = new Dictionary<string, float>(); string held = "";      // PROMPT_58: seconds nearly standing, by reason
             float blocked = 0f, yielded = 0f;
            var sensor = spawner.Car.GetComponent<RealDrive.Vehicles.VehicleImpactSensor>(); Action<RealDrive.Vehicles.ImpactInfo> onHit = i => { impacts++; put($"  hit at {spawner.Car.transform.position:0.0} heading {spawner.Car.transform.eulerAngles.y:0}, touched at {i.Point:0.0}: {Ahead55(spawner.Car.transform)}"); }; if (sensor != null) sensor.Impact += onHit;
            while (manager.Job != null && !manager.Job.Ended && Time.time - begin < 1500f)
            {
                var job = manager.Job; var car = spawner.Car; var pos = car.transform.position; var body = car.GetComponent<Rigidbody>(); float speed = body.linearVelocity.magnitude; lowest = Mathf.Min(lowest, pos.y); driven += Vector3.Distance(pos, last); last = pos;
                if (job.TripIndex != trip && trip >= 0) used.Add($"{tripLimit - tripLeft:0}/{tripLimit:0}"); if (!job.Ended) { tripLeft = job.TripTimeLeft; tripLimit = def.trips[Mathf.Min(job.TripIndex, def.trips.Length - 1)].timeLimit; }
                bool driving = job.TryGetTarget(out var target, out bool pickup);
                if (job.Phase != phase || job.TripIndex != trip)
                {
                    phase = job.Phase; trip = job.TripIndex; put($"  {Time.time - begin:0} s: {phase}, trip {trip + 1}, time left {job.TripTimeLeft:0} s, mood {job.Mood.Value:0}, car {pos:0.0}");
                    if (driving) { bool ok = planner.Plan(new Vector2(pos.x, pos.z), new Vector2(car.transform.forward.x, car.transform.forward.z), new Vector2(target.x, target.z), route, pos.y, target.y); plans++; along = 0f; hint = 0; put($"  route to {target:0}: {(ok ? $"{route.Length:0} m, {route.turns.Count} turns" : "NOT FOUND")}"); if (!ok) break; }
                }
                if (!driving) { input.SetTouchOverride(new DriveInput(0f, 0f, speed > 0.8f ? 1f : 0f, speed <= 0.8f)); yield return null; continue; } // (the brake pedal reverses a standing car, so the handbrake holds it)
                // where on the route is the car
                Vector2 here = new Vector2(pos.x, pos.z); float bd = float.MaxValue, best = along; for (float s = Mathf.Max(0f, along - 5f); s < Mathf.Min(route.Length, along + 40f); s += 1f) { int h1 = 0; route.Sample(s, ref h1, out var q, out _); float d = Vector2.Distance(q, here); if (d < bd) { bd = d; best = s; } }
                along = best; off = Mathf.Max(off, bd); int h2 = 0; if (route.HasHeights) { route.Sample(along, ref h2, out _, out _); if (Mathf.Abs(route.HeightAt(along, h2) - pos.y) > 2f) offLevel++; }
                float look = Mathf.Clamp(2.5f + speed * 0.6f, 3.5f, 14f);   // (a longer look cuts straight across the inside of a corner, where the posts stand)
                look = Mathf.Min(look, speed < 3.2f ? 3.6f : speed < 6f ? 5f : 14f); int h = 0; route.Sample(Mathf.Min(route.Length, along + look), ref h, out var aim, out var dirA); int h3 = 0; route.Sample(Mathf.Min(route.Length, along + look + speed * 1.6f), ref h3, out _, out var dirB);
                Vector3 local = car.transform.InverseTransformPoint(new Vector3(aim.x, pos.y, aim.y)); float angle = Mathf.Atan2(local.x, Mathf.Max(0.1f, local.z)) * Mathf.Rad2Deg; float left = route.Length - along, bend = Vector2.Angle(new Vector2(car.transform.forward.x, car.transform.forward.z), dirB) + Vector2.Angle(dirA, dirB);
                float want = Mathf.Min(bend > 100f ? 2.4f : Mathf.Lerp(13f, 4.5f, Mathf.Clamp01(bend / 70f)), Mathf.Sqrt(Mathf.Max(0f, left - 1f) * 2f * 2.2f));
                float free = Mathf.Max(1f, want);      // the speed without anybody in the way
                // a car or a person ahead: stop behind it
                held = "";
                if (CarAhead58(pos + Vector3.up * 0.9f + car.transform.forward * 2.6f, Quaternion.Euler(0f, Mathf.Clamp(angle, -25f, 25f), 0f) * car.transform.forward, 6f + speed * 1.8f, route, along, out var hit, out var queue)) { held = queue.castPlayer && queue.v < 0.3f ? "nose to nose" : $"behind a car ({queue.rootStop})"; want = Mathf.Min(want, Mathf.Max(0f, hit.distance - 4f) * 0.6f); }
                // give way like a person does: a car that will be on our way in the next seconds has to pass first (at most 8 s, then go on slowly)
                bool cross = false; for (int i = 0; i < tm.PoolSize && !cross; i++)
                {
                    var o = tm.PoolCar(i); if (o == null || !o.gameObject.activeInHierarchy || o.Speed < 0.5f || (o.transform.position - pos).sqrMagnitude > 1600f || Mathf.Abs(o.transform.position.y - pos.y) > 3f) continue; if (Vector3.Dot(o.transform.forward, car.transform.forward) > 0.85f) continue;
                    for (float t = 0f; t <= 3f && !cross; t += 0.25f) { int hh = 0; route.Sample(Mathf.Min(route.Length, along + 2f + Mathf.Max(speed, 3f) * t), ref hh, out var mine, out _); var his = o.transform.position + o.transform.forward * (o.Speed * t); cross = Vector2.Distance(mine, new Vector2(his.x, his.z)) < 3f; }
                }
                // PROMPT_58: people on a zebra ahead: stop in front of them
                var folk = RealDrive.Crowd.CrowdManager.Instance; if (folk != null) for (int i = 0; i < folk.ActiveCount; i++)
                    {
                        var p = folk.Active(i); if (!p.OnRoad) continue; Vector3 rel = car.transform.InverseTransformPoint(new Vector3(p.Position2.x, pos.y, p.Position2.y)); if (rel.z < 1f || rel.z > 8f + speed * 2f) continue;
                        for (float s = 2f; s < rel.z + 4f; s += 1f) { int hh = 0; route.Sample(Mathf.Min(route.Length, along + s), ref hh, out var mine, out _); if (Vector2.Distance(mine, p.Position2) < 2.6f) { want = Mathf.Min(want, Mathf.Max(0f, s - 6f) * 0.6f); held = "people"; break; } }
                    }
                yielded = cross ? yielded + Time.deltaTime : Mathf.Max(0f, yielded - Time.deltaTime * 0.5f); if (cross) { if (want > 1.5f || held == "") held = "gives way"; want = Mathf.Min(want, yielded < 8f ? 0f : 1.5f); }
                if (speed < free * 0.8f && left > 12f) { if (held == "") held = "other"; string key = $"{held} at ({Mathf.Round(pos.x / 40f) * 40f:0}, {Mathf.Round(pos.z / 40f) * 40f:0})"; lost.TryGetValue(key, out float sum); lost[key] = sum + Time.deltaTime * (1f - speed / free); }
                input.SetTouchOverride(new DriveInput(Mathf.Clamp(angle / 24f, -1f, 1f), Mathf.Clamp01((want - speed) * 0.5f), speed > 0.8f ? Mathf.Clamp01((speed - want) * 0.35f + (want < 0.3f ? 0.5f : 0f)) : 0f, want < 0.3f && speed <= 0.8f));
                // pushed against something that is not a car: back up two seconds like a driver would (counted)
                blocked = speed < 0.5f && left > 5f && (want > 1f || held == "behind a car (Hit)" || held == "nose to nose") ? blocked + Time.deltaTime : 0f;
                if (blocked > 3f) { backs++; put($"  backs up at {pos:0.0}: {Ahead55(car.transform)}"); bool car0 = held != "" && held != "other"; for (float t = 0f; t < (car0 ? 1.5f : 2f); t += Time.deltaTime) { input.SetTouchOverride(new DriveInput(car0 ? 0f : -Mathf.Sign(angle) * 0.6f, 0f, 1f, false)); yield return null; } blocked = 0f; along = Mathf.Max(0f, along - 10f); hint = 0; }      // (from a car: straight back; from a wall: with the wheel turned; then find the lane again)
                stand = speed < 0.5f && left > 5f ? stand + Time.deltaTime : 0f; if (stand > 15f && stand - Time.deltaTime <= 15f) put($"  15 s standing at {pos:0.0} heading {car.transform.eulerAngles.y:0}, {held}, wanted {want:0.0}{Around58(tm, pos)}"); if (stand > 40f) { stuck++; stand = 0f; put($"  STUCK at {pos:0.0} heading {car.transform.eulerAngles.y:0}, {left:0} m to go, wanted speed {want:0.0}, near: {Ahead55(car.transform)}"); if (stuck > 2) break; }
                if (pickup && left < 14f) waitShot = true;
                yield return null;
            }
            input.ClearTouchOverride(); Time.captureDeltaTime = 0f; Application.targetFrameRate = cap; view.cullingMask = mask; var j = manager.Job; if (sensor != null) sensor.Impact -= onHit; if (used.Count < def.trips.Length) used.Add($"{tripLimit - tripLeft:0}/{tripLimit:0}");
            put($"LEVEL {number}: {(j != null && j.Succeeded ? "FINISHED" : "NOT FINISHED, " + (j != null ? j.Phase + " " + j.Failure : "no job"))} after {Time.time - begin:0} s, {driven:0} m driven, {(j != null ? j.CompletedTrips : 0)}/{def.trips.Length} trips, routes {plans}, furthest from the lane {off:0.0} m, frames on the wrong level {offLevel}, lowest y {lowest:0.00}, hits {impacts}, backed up {backs} times");
            put("  LOST " + string.Join("; ", lost.Where(q => q.Value > 3f).OrderByDescending(q => q.Value).Select(q => $"{q.Value:0} s {q.Key}")));
            put($"ROW | {number} | {(j != null && j.Succeeded ? "yes" : "NO")} | {string.Join(", ", used)} | {impacts} | {backs} | pickup seen {waitShot}");
        }
    }
}

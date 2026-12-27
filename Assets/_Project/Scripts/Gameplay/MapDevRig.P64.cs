using System;
using System.Collections;
using System.Reflection;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Traffic;
using RealDrive.UI;
using RealDrive.World;
using Unity.Profiling;
using UnityEngine;

namespace RealDrive.Gameplay
{
    public partial class MapDevRig
    {
        /// <summary>PROMPT_64, part "map64": what one picture of the map camera costs, drawn alone (main camera, HUD and traffic off), in five places. Works with any map camera, so the same code measured the old and the new one.</summary>
        IEnumerator MapCost64(PlayerCarSpawner spawner, Camera cam, TrafficManager tm, Action<string> put)
        {
            var manager = FindAnyObjectByType<LevelManager>(); var hud = FindAnyObjectByType<GameplayHud>(FindObjectsInactive.Include); var map = FindAnyObjectByType<HudMinimap>(FindObjectsInactive.Include); var once = typeof(HudMinimap).GetMethod("RenderOnce", BindingFlags.NonPublic | BindingFlags.Instance);
            var dc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 8); var sp = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", 8); var tr = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 8);
            int Max(ProfilerRecorder r) { int m = 0; for (int i = Mathf.Max(0, r.Count - 2); i < r.Count; i++) m = Mathf.Max(m, (int)r.GetSample(i).Value); return m; }
            put("MAP CAMERA | place | draw calls | SetPass | triangles | ms per picture (this computer, CPU side)");
            foreach (var (name, at, heading, level) in new[] { ("spawn", new Vector2(-214, -400), 355f, 0), ("downtown", new Vector2(-120, 77), 90f, 0), ("avenue", new Vector2(-245, -250), 350f, 0), ("waiting", Vector2.zero, 0f, 8), ("riding", Vector2.zero, 0f, 8) })
            {
                if (level > 0)
                {
                    manager.StartLevel(LevelCatalog.Load().Find(LevelInfoCatalog.IdFor(level))); yield return new WaitForSeconds(4.5f); var t = manager.Job.Trip; float r = t.pickupHeading * Mathf.Deg2Rad, before = name == "waiting" ? 12f : 0f; spawner.Car.TeleportTo(new Vector3(t.pickup.x - Mathf.Sin(r) * before, t.pickup.y + 0.5f, t.pickup.z - Mathf.Cos(r) * before), Quaternion.Euler(0f, t.pickupHeading, 0f));
                    if (name == "riding") { float until = Time.time + 25f; while (manager.Job.Phase != JobPhase.Riding && Time.time < until) yield return null; }
                }
                else { var l = NearestLane(tm.DrivingGraph, at, heading, out float s); var p = l.PointAt(s); var d = l.DirectionAt(s); spawner.Car.TeleportTo(new Vector3(p.x, l.HeightAt(s) + 0.5f, p.y), Quaternion.LookRotation(new Vector3(d.x, 0f, d.y))); }
                yield return new WaitForSeconds(1.5f);
                float scale = Time.timeScale; Time.timeScale = 0f; bool camOn = cam.enabled; cam.enabled = false; hud.rootCanvas.enabled = false; map.enabled = false; for (int i = 0; i < 10; i++) yield return null;
                int d0 = Max(dc), s0 = Max(sp), t0 = Max(tr); int a = 0, b = 0, c = 0; for (int i = 0; i < 4; i++) { once.Invoke(map, null); yield return null; a = Mathf.Max(a, Max(dc)); b = Mathf.Max(b, Max(sp)); c = Mathf.Max(c, Max(tr)); }
                var watch = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 100; i++) once.Invoke(map, null); double ms = watch.Elapsed.TotalMilliseconds / 100.0; yield return null;
                put($"MAP CAMERA | {name} | {a - d0} | {b - s0} | {c - t0} | {ms:0.000} (empty frame {d0} / {s0} / {t0}, job {(manager.Job != null ? manager.Job.Phase.ToString() : "none")})");
                map.enabled = true; hud.rootCanvas.enabled = true; cam.enabled = camOn; Time.timeScale = scale; yield return null;
            }
            dc.Dispose(); sp.Dispose(); tr.Dispose();
        }

        /// <summary>PROMPT_64, part "look64": stills. File Logs/p64_looks.txt: name | x,z | heading | hours | stage (empty, waitN, rideN, dropN, deck) | mph | engine 0..1 | arrows, tilt or wheel | widths. The numbers of the speedometer are set by hand, the rest is the running game.</summary>
        IEnumerator Look64(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, StreetLightingController lighting, TrafficManager tm, Action<string> put)
        {
            var hud = FindAnyObjectByType<GameplayHud>(FindObjectsInactive.Include); var canvas = hud.rootCanvas; var manager = FindAnyObjectByType<LevelManager>(); var driver = FindAnyObjectByType<GameplayHudDriver>(); foreach (var name in new[] { "_loader", "_progress" }) typeof(LevelManager).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(manager, null);
            float F(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture); string file = Environment.GetEnvironmentVariable("RD_P64_LOOKS"); if (string.IsNullOrEmpty(file)) file = "Logs/p64_looks.txt";
            foreach (var line in System.IO.File.ReadAllLines(file))
            {
                var f = line.Split((char)124); if (f.Length < 9 || line.StartsWith("#")) continue; for (int i = 0; i < f.Length; i++) f[i] = f[i].Trim(); var at = f[1].Split((char)44); string stage = f[4]; bool wait = stage.StartsWith("wait"), ride = stage.StartsWith("ride"), drop = stage.StartsWith("drop"); var car = spawner.Car;
                if (wait || ride || drop)
                {
                    manager.StartLevel(LevelCatalog.Load().Find(LevelInfoCatalog.IdFor(int.Parse(stage.Substring(4))))); yield return new WaitForSeconds(4.3f); car = spawner.Car; var trip = manager.Job.Trip; Before63(tm.DrivingGraph, trip.pickup, wait ? 45f : 0f, out var p, out var dir); car.TeleportTo(p + Vector3.up * 0.35f, Quaternion.LookRotation(dir));
                    if (!wait) { float until = Time.time + 25f; while (manager.Job.Phase != JobPhase.Riding && Time.time < until) yield return null; if (ride && F(at[0]) != 0f) { Before63(tm.DrivingGraph, trip.drop, F(at[0]), out p, out dir); car.TeleportTo(p + Vector3.up * 0.35f, Quaternion.LookRotation(dir)); } if (drop) { Before63(tm.DrivingGraph, trip.drop, 0f, out p, out dir); car.TeleportTo(p + Vector3.up * 0.35f, Quaternion.LookRotation(dir)); } }
                }
                else if (stage == "deck") { Lane deck = null; float top = 0f; foreach (var l in tm.DrivingGraph.lanes) if (!l.isConnector) for (float s = 0f; s <= l.Length; s += 2f) if (deck == null || l.HeightAt(s) > deck.HeightAt(top)) { deck = l; top = s; } float k = Mathf.Max(3f, top - F(at[0])); var q = deck.PointAt(k); var d = deck.DirectionAt(k); car.TeleportTo(new Vector3(q.x, deck.HeightAt(k) + 0.4f, q.y), Quaternion.LookRotation(new Vector3(d.x, 0f, d.y))); }
                else { var l = NearestLane(tm.DrivingGraph, new Vector2(F(at[0]), F(at[1])), F(f[2]), out float s); var p = l.PointAt(s); var d = l.DirectionAt(s); car.TeleportTo(new Vector3(p.x, l.HeightAt(s) + 0.5f, p.y), Quaternion.LookRotation(new Vector3(d.x, 0f, d.y))); }
                foreach (var h in f[3].Split((char)44))
                {
                    tod.SetHours(F(h)); float until = Time.time + (drop ? 0.75f : 2.5f); while (Time.time < until) yield return null; if (lighting != null) lighting.Tick(1f, true); float scale = Time.timeScale; Time.timeScale = 0f; if (driver != null) driver.enabled = false; hud.SetSpeed(F(f[5]) / HudMath.MphPerMetrePerSecond, 3); hud.SetEngine(F(f[6])); hud.SnapSpeed();
                    hud.SetControlScheme(f[7] == "tilt" ? ControlScheme.Tilt : f[7] == "wheel" ? ControlScheme.Wheel : ControlScheme.Buttons); var mode = canvas.renderMode; canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = cam.nearClipPlane + 0.5f;
                    foreach (var w in f[8].Split((char)44))
                    {
                        int wide = int.Parse(w); var big = new RenderTexture(wide, 1080, 24, RenderTextureFormat.ARGB32); cam.targetTexture = big; cam.ResetAspect(); for (int i = 0; i < 4; i++) yield return null; Canvas.ForceUpdateCanvases(); hud.fit.Apply(); for (int i = 0; i < 2; i++) yield return null; cam.Render();
                        var was = RenderTexture.active; RenderTexture.active = big; var shot = new Texture2D(wide, 1080, TextureFormat.RGB24, false); shot.ReadPixels(new Rect(0, 0, wide, 1080), 0, 0); RenderTexture.active = was; System.IO.File.WriteAllBytes($"Logs/p64_{f[0]}_{h}{(wide == 2400 ? "_wide" : wide == 1440 ? "_4x3" : "")}.png", shot.EncodeToPNG()); Destroy(shot); cam.targetTexture = null; big.Release(); Destroy(big);
                    }
                    var actor = FindAnyObjectByType<RealDrive.Passengers.PassengerActor>(); if (actor != null && actor.Seated) { RealDrive.Passengers.CarBounds.Compute(car.transform, out var cb); put($"  passenger: head bone {car.transform.InverseTransformPoint(actor.Animator.GetBoneTransform(HumanBodyBones.Head).position):0.00}, car top {cb.max.y:0.00}, sitting {actor.Animator.GetCurrentAnimatorStateInfo(0).IsName("SitIdle")}"); } var v = hud.minimap; put($"LOOK {f[0]} {h}: car {car.transform.position:0.0}, plate {v.ShownTurn} {(v.ShownTurn == MapTurn.None ? v.ShownPlace : v.turnText.text)}, icons {v.PlacesShown}, job {(manager.Job != null ? manager.Job.Phase.ToString() : "none")}"); canvas.renderMode = mode; canvas.worldCamera = null; if (driver != null) driver.enabled = true; Time.timeScale = scale; cam.ResetAspect();
                }
            }
        }

        // ------------------------------------------------------------------ was the symbol right?
        int _turnsRight64, _turnsWrong64, _turnsOpen64; string TurnSum64() { string s = $"TURNS: symbol right {_turnsRight64}, wrong {_turnsWrong64}, not judged (new route before the turn was finished) {_turnsOpen64}"; _turnsRight64 = _turnsWrong64 = _turnsOpen64 = 0; return s; }
        /// <summary>At every turn of the route: the symbol on the plate 8 m before it, against the change of the real heading of the car after it.</summary>
        IEnumerator Turns64(PlayerCarSpawner spawner, Action<string> put)
        {
            var manager = FindAnyObjectByType<LevelManager>(); var view = FindAnyObjectByType<HudMinimapView>(FindObjectsInactive.Include); var field = typeof(LevelManager).GetField("_nav", BindingFlags.NonPublic | BindingFlags.Instance); int version = -1, turn = -1; float yaw = 0f, end = 0f; MapTurn shown = MapTurn.None; string text = "";
            while (true)
            {
                yield return null; if (!(field.GetValue(manager) is RealDrive.Navigation.NavigationService nav) || !nav.HasTarget || !nav.Route.Valid) continue; if (nav.Version != version) { if (turn >= 0) _turnsOpen64++; version = nav.Version; turn = -1; } float now = spawner.Car.transform.eulerAngles.y; var turns = nav.Route.turns;
                if (turn >= 0 && nav.Along >= end) { float d = Mathf.DeltaAngle(yaw, now); bool ok = shown == MapTurn.Left ? d < -12f : shown == MapTurn.Right ? d > 12f : Mathf.Abs(d) < 30f; if (ok) _turnsRight64++; else _turnsWrong64++; put($"  TURN {(ok ? "right" : "WRONG")}: shown {shown} ({text}), route {turns[turn].type} {turns[turn].angle:0}, car turned {d:0} at {turns[turn].position:0}"); turn = -1; }
                int next = nav.NextTurnIndex; if (turn < 0 && next >= 0 && nav.DistanceToNextTurn < 8f && nav.DistanceToNextTurn > 0f) { turn = next; yaw = now; shown = view.ShownTurn; text = view.turnText.text; float room = next + 1 < turns.Count ? turns[next + 1].distance - 9f : nav.Route.Length - 2f; end = Mathf.Min(turns[next].distance + 32f, room); }
            }
        }

        // ------------------------------------------------------------------ three minutes of Free Roam
        IEnumerator Free64(PlayerCarSpawner spawner, TrafficManager tm, Action<string> put)
        {
            if (!GameServices.Instance.TryGet(out IInputService input)) yield break; var view = FindAnyObjectByType<HudMinimapView>(FindObjectsInactive.Include); var hud = FindAnyObjectByType<GameplayHud>(FindObjectsInactive.Include); var map = FindAnyObjectByType<HudMinimap>(FindObjectsInactive.Include); var planner = new RealDrive.Navigation.RoutePlanner(tm.DrivingGraph); var route = new RealDrive.Navigation.NavRoute(); var rnd = new System.Random(64);
            var names = new System.Collections.Generic.List<string>(); int empty = 0, wrong = 0, plans = 0, backs = 0; float along = 0f, driven = 0f, begin = Time.time, blocked = 0f, top = 0f; route.Clear(); var last = spawner.Car.transform.position; var main = Camera.main; int mask = main.cullingMask, cap = Application.targetFrameRate; main.cullingMask = 0; Application.targetFrameRate = -1; Time.captureDeltaTime = 1f / 30f; var places = DestinationCatalog.Load().entries;
            while (Time.time - begin < 180f)
            {
                var car = spawner.Car; var pos = car.transform.position; float speed = car.GetComponent<Rigidbody>().linearVelocity.magnitude; driven += Vector3.Distance(pos, last); last = pos; top = Mathf.Max(top, speed); string shown = view.placeText.text; if (string.IsNullOrEmpty(shown) || !view.placeText.gameObject.activeInHierarchy) empty++; if (view.turnIcon.gameObject.activeSelf || view.turnText.gameObject.activeSelf) wrong++; if (names.Count == 0 || names[names.Count - 1] != shown) names.Add(shown);
                if (!route.Valid || route.Length - along < 12f) { var to = places[rnd.Next(places.Length)].drop; planner.Plan(new Vector2(pos.x, pos.z), new Vector2(car.transform.forward.x, car.transform.forward.z), new Vector2(to.x, to.z), route, pos.y, to.y); plans++; along = 0f; if (!route.Valid) { yield return null; continue; } }
                var here = new Vector2(pos.x, pos.z); float bd = float.MaxValue, best = along; for (float s = Mathf.Max(0f, along - 5f); s < Mathf.Min(route.Length, along + 40f); s += 1f) { int h1 = 0; route.Sample(s, ref h1, out var q, out _); float d = Vector2.Distance(q, here); if (d < bd) { bd = d; best = s; } } along = best;
                float look = Mathf.Clamp(2.5f + speed * 0.6f, 3.6f, 14f); int h = 0; route.Sample(Mathf.Min(route.Length, along + look), ref h, out var aim, out var dirA); int h3 = 0; route.Sample(Mathf.Min(route.Length, along + look + speed * 1.6f), ref h3, out _, out var dirB); var local = car.transform.InverseTransformPoint(new Vector3(aim.x, pos.y, aim.y)); float angle = Mathf.Atan2(local.x, Mathf.Max(0.1f, local.z)) * Mathf.Rad2Deg;
                float bend = Vector2.Angle(new Vector2(car.transform.forward.x, car.transform.forward.z), dirB) + Vector2.Angle(dirA, dirB), want = Mathf.Lerp(14f, 4.5f, Mathf.Clamp01(bend / 70f)); if (CarAhead58(pos + Vector3.up * 0.9f + car.transform.forward * 2.6f, Quaternion.Euler(0f, Mathf.Clamp(angle, -25f, 25f), 0f) * car.transform.forward, 6f + speed * 1.8f, route, along, out var hit, out _)) want = Mathf.Min(want, Mathf.Max(0f, hit.distance - 4f) * 0.6f);
                input.SetTouchOverride(new DriveInput(Mathf.Clamp(angle / 24f, -1f, 1f), Mathf.Clamp01((want - speed) * 0.5f), speed > 0.8f ? Mathf.Clamp01((speed - want) * 0.35f) : 0f, false)); blocked = speed < 0.5f ? blocked + Time.deltaTime : 0f; if (blocked > 6f) { backs++; for (float t = 0f; t < 1.8f; t += Time.deltaTime) { input.SetTouchOverride(new DriveInput(-Mathf.Sign(angle) * 0.6f, 0f, 1f, false)); yield return null; } blocked = 0f; } yield return null;
            }
            input.ClearTouchOverride(); Time.captureDeltaTime = 0f; main.cullingMask = mask; Application.targetFrameRate = cap; put($"FREE ROAM 3 minutes: {driven:0} m, routes {plans}, top {top * 2.23694f:0} mph, backed up {backs} times; plate empty in {empty} frames, turn symbol shown in {wrong} frames; names: {string.Join(" > ", names)}");
            // memory: what one frame of map and speedometer allocates (after a warm-up)
            var p0 = spawner.Car.transform.position; yield return null; float yaw = 0f; for (int pass = 0; pass < 2; pass++) { long a = GC.GetAllocatedBytesForCurrentThread(); for (int i = 0; i < 600; i++) { yaw += 0.7f; map.UpdateView(p0 + new Vector3(0f, 0f, i * 0.05f), yaw); map.Pose(p0 + new Vector3(0f, 0f, i * 0.05f), yaw); hud.SetSpeed(i * 0.05f, 2); hud.SetEngine(i % 100 * 0.01f); hud.TickSpeed(Time.unscaledTime + i); hud.TickArc(0.016f, i * 0.016f); } long b = GC.GetAllocatedBytesForCurrentThread(); if (pass == 1) put($"MEMORY: 600 updates of map, pins, icons, plate, digits and arc: {b - a} bytes"); }
        }
    }
}

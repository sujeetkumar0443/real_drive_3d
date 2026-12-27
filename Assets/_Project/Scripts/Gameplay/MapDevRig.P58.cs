using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using RealDrive.Crowd;
using RealDrive.Traffic;
using RealDrive.UI;
using RealDrive.World;
using Unity.Profiling;
using UnityEngine;

namespace RealDrive.Gameplay
{
    public partial class MapDevRig
    {
        /// <summary>PROMPT_58 places: name | x,z | heading. The first eight are the PROMPT_56 views.</summary>
        static readonly (string name, float x, float z, float heading)[] Places58 =
        {
            ("spawn", -214, -400, 355), ("downtown", -120, 77, 90), ("avenue", -245, -250, 350), ("flyover", -850, 175, 25), ("beach", -540, -440, 280), ("stadium", 330, -285, 90), ("airport", -1100, 640, 315), ("hospital", 200, -390, 90),
            ("market", 300, -100, 0), ("homes", -410, 560, 0),
        };

        void Goto58(PlayerCarSpawner spawner, TrafficManager tm, float x, float z, float heading)
        {
            var l = NearestLane(tm.DrivingGraph, new Vector2(x, z), heading, out float s); var p = l.PointAt(s); var d = l.DirectionAt(s);
            spawner.Car.TeleportTo(new Vector3(p.x, l.HeightAt(s) + 0.5f, p.y), Quaternion.LookRotation(new Vector3(d.x, 0f, d.y)));
        }

        /// <summary>Draw calls by category: each category is switched off alone and the difference is counted.</summary>
        IEnumerator Break58(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, TrafficManager tm, Action<string> put)
        {
            var hud = FindAnyObjectByType<GameplayHud>(FindObjectsInactive.Include); var canvas = hud.rootCanvas; var lod = FindAnyObjectByType<CityLod>(); var parked = FindAnyObjectByType<ParkedCarField>(); var crowd = CrowdManager.Instance;
            var dc = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count", 8); var sp = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", 8); var tr = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count", 8);
            long Max(ProfilerRecorder r) { long m = 0; for (int i = Mathf.Max(0, r.Count - 3); i < r.Count; i++) m = Math.Max(m, r.GetSample(i).Value); return m; }
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            foreach (var place in new[] { Places58[0], Places58[2], Places58[1], Places58[4] })
                foreach (float hour in new[] { 12f, 22f })
                {
                    Goto58(spawner, tm, place.x, place.z, place.heading); tod.SetHours(hour); cam.targetTexture = rt; yield return new WaitForSeconds(5f);
                    Time.timeScale = 0f; var mode = canvas.renderMode; canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = cam.nearClipPlane + 0.5f; hud.SetControlScheme(RealDrive.Core.ControlScheme.Tilt);
                    long d = 0, s = 0, t = 0;
                    IEnumerator Measure()
                    {
                        for (int i = 0; i < 3; i++) yield return null; Canvas.ForceUpdateCanvases(); cam.enabled = false; yield return null; yield return null;
                        RealDrive.Vehicles.CarLampBatcher.Current?.Flush(); if (tm.Instancer != null) tm.Instancer.Flush(); cam.Render(); yield return null; d = Max(dc); s = Max(sp); t = Max(tr); cam.enabled = true;
                    }
                    yield return Measure(); long d0 = d, s0 = s, t0 = t; put($"BREAK {place.name} {hour}: total {d0} draw calls, {s0} SetPass, {t0} triangles, active cars {tm.ActiveCount}, people {(crowd != null ? crowd.ActiveCount : 0)}");
                    var groups = new List<(string, Renderer[])>();
                    foreach (CityLayer layer in Enum.GetValues(typeof(CityLayer))) groups.Add(("city " + layer, lod.Cells.Where(c => c.layer == layer && c.renderer != null).Select(c => c.renderer).ToArray()));
                    groups.Add(("traffic cars", Enumerable.Range(0, tm.PoolSize).Select(tm.PoolCar).Where(c => c != null).SelectMany(c => c.GetComponentsInChildren<Renderer>(true)).ToArray()));
                    groups.Add(("signals", tm.GetComponentsInChildren<Renderer>(true).Where(r => r.GetComponentInParent<TrafficCar>(true) == null).ToArray()));
                    if (crowd != null) groups.Add(("people", crowd.GetComponentsInChildren<Renderer>(true)));
                    groups.Add(("player car", spawner.Car.GetComponentsInChildren<Renderer>(true)));
                    foreach (var (name, list) in groups) { foreach (var r in list) r.forceRenderingOff = true; yield return Measure(); foreach (var r in list) r.forceRenderingOff = false; put($"   {name}: {d0 - d} draw calls, {s0 - s} SetPass, {t0 - t} triangles"); }
                    parked.enabled = false; yield return Measure(); parked.enabled = true; put($"   parked cars: {d0 - d} draw calls, {s0 - s} SetPass, {t0 - t} triangles");
                    canvas.enabled = false; yield return Measure(); canvas.enabled = true; put($"   HUD: {d0 - d} draw calls, {s0 - s} SetPass, {t0 - t} triangles");
                    var suns = FindObjectsByType<Light>().Where(l => l.type == LightType.Directional && l.shadows != LightShadows.None).ToArray(); var was = suns.Select(l => l.shadows).ToArray();
                    foreach (var l in suns) l.shadows = LightShadows.None; yield return Measure(); for (int i = 0; i < suns.Length; i++) suns[i].shadows = was[i]; put($"   all shadows (part of the above): {d0 - d} draw calls, {s0 - s} SetPass, {t0 - t} triangles");
                    var planes = GeometryUtility.CalculateFrustumPlanes(cam); foreach (var g in lod.Cells.Where(c => c.renderer != null && c.renderer.enabled && GeometryUtility.TestPlanesAABB(planes, c.renderer.bounds)).GroupBy(c => c.layer)) put($"   seen {g.Key}: {g.Count()} cells, {g.Select(c => c.renderer.sharedMaterial).Distinct().Count()} materials, beyond 75 m {g.Count(c => CityLod.DistanceTo(c, cam.transform.position) > 75f)}, casting {g.Count(c => c.renderer.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off)}");
                    canvas.renderMode = mode; canvas.worldCamera = null; Time.timeScale = 1f; cam.targetTexture = null;
                }
            dc.Dispose(); sp.Dispose(); tr.Dispose(); rt.Release(); Destroy(rt);
        }

        /// <summary>Why the whole-map pick of PROMPT_37 fails: 20,000 random picks per place, first reason that refuses each.</summary>
        void Picks58(TrafficManager tm, Action<string> put)
        {
            var rng = new System.Random(58); var prm = TrafficSpawnPlanner.Params.Default; const int N = 20000;
            foreach (var c in Places58)
            {
                var l0 = NearestLane(tm.DrivingGraph, new Vector2(c.x, c.z), c.heading, out float s0); Vector2 player = l0.PointAt(s0), fwd = l0.DirectionAt(s0), cam = player - fwd * 7f; int conn = 0, small = 0, near = 0, far = 0, water = 0, view = 0, ok = 0;
                for (int i = 0; i < N; i++)
                {
                    var l = tm.DrivingGraph.lanes[rng.Next(tm.DrivingGraph.lanes.Length)]; if (l.isConnector) { conn++; continue; } if (l.Length < 2f * prm.endMargin + 5f) { small++; continue; }
                    var p = l.PointAt(Mathf.Lerp(prm.endMargin, l.Length - prm.endMargin, (float)rng.NextDouble())); float d = Vector2.Distance(p, player);
                    if (d < prm.minRadius) near++; else if (d > prm.maxRadius) far++; else if (MapTerrain.IsNearWater(p, TrafficSpawnPlanner.WaterSpawnMargin)) water++; else if (TrafficSpawnPlanner.InView(p, cam, fwd, prm.halfFovDeg)) view++; else ok++;
                }
                float q = ok / (float)N; put($"PICKS {c.name}: accepted {q * 100f:0.0} %; refused: turn connector {conn * 100f / N:0.0} %, lane too short {small * 100f / N:0.0} %, nearer than 40 m {near * 100f / N:0.0} %, farther than 220 m {far * 100f / N:0.0} %, water {water * 100f / N:0.0} %, in view {view * 100f / N:0.0} %; a pass of 24 tries finds a place in {(1f - Mathf.Pow(1f - q, 24f)) * 100f:0} % of the cases");
            }
        }

        /// <summary>Drawn, inside the picture and not hidden behind a building or wall.</summary>
        static bool Seen58(Vector3 p, Vector3 eye, Plane[] planes, float reach)
        {
            if ((p - eye).sqrMagnitude > reach * reach || !GeometryUtility.TestPlanesAABB(planes, new Bounds(p, Vector3.one * 0.5f))) return false;
            Vector3 d = p - eye; float far = d.magnitude; foreach (var h in Physics.RaycastAll(eye, d / far, far - 0.5f, ~0, QueryTriggerInteraction.Ignore)) if (h.collider.attachedRigidbody == null && !h.collider.name.StartsWith("ParkedCarCollider") && h.collider.name != "Trunks") return false;
            return true;
        }

        /// <summary>10 places x 3 hours: active cars, cars / parked cars / people that can be seen (average and least over 10 s after 14 s of settling), script time of traffic and crowd.</summary>
        IEnumerator Count58(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, TrafficManager tm, Action<string> put)
        {
            var parked = FindAnyObjectByType<ParkedCarField>(); var crowd = CrowdManager.Instance; int mask = cam.cullingMask, cap = Application.targetFrameRate; cam.cullingMask = 0; Application.targetFrameRate = -1; Time.captureDeltaTime = 1f / 30f; float traffic = 0f, people = 0f; int rows = 0;
            int born = 0, gone = 0, pops = 0; float nearest = 1e9f;
            tm.Appeared = (car, d, inView, hidden, fill) => { born++; if (inView && !hidden && !fill) { nearest = Mathf.Min(nearest, d); if (d < 170f) pops++; } };
            tm.Vanished = (car, d, inView, hidden, fill) => { gone++; if (inView && !hidden && d < 170f) pops++; };
            put("COUNT | place | hour | active cars | target | seen cars avg (min) | seen parked | active people | seen people avg (min) | traffic ms | crowd ms");
            if (!float.TryParse(Environment.GetEnvironmentVariable("RD_P58_SETTLE"), out float settle)) settle = 10f;
            string only = Environment.GetEnvironmentVariable("RD_P58_PLACES"), when = Environment.GetEnvironmentVariable("RD_P58_HOURS"); var hours = string.IsNullOrEmpty(when) ? new[] { 12f, 18.6f, 22f } : when.Split(',').Select(q => float.Parse(q, CultureInfo.InvariantCulture)).ToArray();
            foreach (var c in Places58.Where(q => string.IsNullOrEmpty(only) || only.Split(',').Contains(q.name)))
                foreach (float hour in hours)
                {
                    tm.SetDensity(0.8f); if (hour == hours[0]) { tm.ClearAll(); crowd.ClearAll(); Goto58(spawner, tm, c.x, c.z, c.heading); } tod.SetHours(hour); float until = Time.time + settle; while (Time.time < until) yield return null;
                    tm.ResetTiming(); crowd.ResetTiming(); int n = 0, sumC = 0, sumP = 0, minC = 99, minP = 99, act = 0, ppl = 0, park = 0; until = Time.time + 10f; float next = 0f;
                    while (Time.time < until)
                    {
                        if (Time.time >= next)
                        {
                            next = Time.time + 1f; var planes = GeometryUtility.CalculateFrustumPlanes(cam); var eye = cam.transform.position; int cars = 0, walk = 0; n++;
                            for (int i = 0; i < tm.ActiveCount; i++) if (Seen58(tm.ActiveAt(i).transform.position + Vector3.up, eye, planes, Reach58)) cars++;
                            for (int i = 0; i < crowd.ActiveCount; i++) if (Seen58(crowd.Active(i).transform.position + Vector3.up * 1.2f, eye, planes, CrowdRules.DrawDistance)) walk++;
                            park = parked.Cars.Count(q => Seen58(new Vector3(q.pos.x, q.y + 1f, q.pos.y), eye, planes, ParkedCarField.DrawDistance)); sumC += cars; sumP += walk; minC = Mathf.Min(minC, cars); minP = Mathf.Min(minP, walk); act += tm.ActiveCount; ppl += crowd.ActiveCount;
                        }
                        yield return null;
                    }
                    if (Environment.GetEnvironmentVariable("RD_P58_LIST") == "1")
                    {
                        var me = spawner.Car.transform; put($"player {me.position}");
                        for (int i = 0; i < tm.ActiveCount; i++) { var q = tm.ActiveAt(i); var d = me.InverseTransformPoint(q.at); put($"  car lane {q.lane} s {q.s:0}/{tm.Graph.lanes[q.lane].Length:0} right {d.x:0} ahead {d.z:0} v {q.v:0.0} stop {q.stop}/{q.rootStop} stuck {q.stuckTime:0} next {q.nextLane}"); }
                    }
                    traffic += tm.TimingAverageMs; people += crowd.TimingAverageMs; rows++;
                    put(string.Format(CultureInfo.InvariantCulture, "COUNT | {0} | {1} | {2:0.0} | {3} | {4:0.0} ({5}) | {6} | {7:0.0} | {8:0.0} ({9}) | {10:0.000} | {11:0.000} | parts {12:0.000} own view {13}", c.name, hour, act / (float)n, tm.TargetCars, sumC / (float)n, minC, park, ppl / (float)n, sumP / (float)n, minP, tm.TimingAverageMs, crowd.TimingAverageMs, tm.TimingParts, tm.SeenCars));
                }
            var clock = System.Diagnostics.Stopwatch.StartNew(); float junk = 0f; for (int i = 0; i < 4000000; i++) junk += Mathf.Sqrt(i); put($"CPU YARDSTICK {clock.ElapsedMilliseconds} ms ({junk:0.0E0})");
            put(string.Format(CultureInfo.InvariantCulture, "SCRIPT TIME average: traffic {0:0.000} ms, crowd {1:0.000} ms, together {2:0.000} ms", traffic / rows, people / rows, (traffic + people) / rows));
            put($"CARS came {born}, went {gone}; in the open picture nearer than 170 m: {pops}; nearest open appearance {nearest:0} m; removed as stuck {tm.StuckRemoved}, went round the player {tm.Passed}");
            tm.Appeared = tm.Vanished = null; Time.captureDeltaTime = 0f; cam.cullingMask = mask; Application.targetFrameRate = cap;
        }
        /// <summary>Ten simulated minutes downtown at full density in the running game (fixed step of 1/30 s, picture off): jams, overlaps, memory after a clean-up every minute.</summary>
        IEnumerator Soak58(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, TrafficManager tm, Action<string> put)
        {
            var c = new Vector2(-250f, 110f); Vector2 at = c; for (float r = 5f; r < 90f && at == c; r += 5f) for (int a = 0; a < 12; a++) { var v = c + new Vector2(Mathf.Sin(a * 0.5236f), Mathf.Cos(a * 0.5236f)) * r; if (tm.Graph.lanes.All(l => Enumerable.Range(0, (int)(l.Length / 4f) + 1).All(k => Vector2.Distance(l.PointAt(k * 4f), v) > 9f))) { at = v; break; } }
            spawner.Car.TeleportTo(new Vector3(at.x, 0.8f, at.y), Quaternion.identity); var body = spawner.Car.GetComponent<Rigidbody>(); body.isKinematic = true; var crowd = CrowdManager.Instance; tm.ClearAll(); crowd.ClearAll();
            int mask = cam.cullingMask, cap = Application.targetFrameRate; cam.cullingMask = 0; Application.targetFrameRate = -1; Time.captureDeltaTime = 1f / 30f; var probe = new TrafficProbe(tm, null); float begin = Time.time, sample = 0f; int removed = tm.StuckRemoved, most = 0, folk = 0; long first = 0;
            for (int minute = 1; minute <= 10; minute++)
            {
                float end = begin + minute * 60f; while (Time.time < end) { tm.SetDensity(1f); tod.SetHours(12f); most = Mathf.Max(most, tm.ActiveCount); folk = Mathf.Max(folk, crowd.ActiveCount); if (Time.time - begin > 10f && Time.time >= sample) { sample = Time.time + 0.2f; probe.Sample(0.2f); } yield return null; }
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); long managed = GC.GetTotalMemory(true) / 1024, native = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1024; if (minute == 2) first = native;
                put($"SOAK minute {minute}: cars {tm.ActiveCount} of {tm.TargetCars}, people {crowd.ActiveCount}, moving share {probe.AverageShare:0.00}, overlaps {probe.OverlapMovingMoving}, removed as stuck {tm.StuckRemoved - removed}, managed memory {managed} KB, Unity memory {native} KB{(minute > 2 ? $" ({native - first:+0;-0} KB since minute 2)" : "")}");
            }
            probe.End(); put($"SOAK 10 minutes: most cars {most}, most people {folk}, moving share {probe.AverageShare:0.00} (worst minute {probe.MinWindowShare:0.00}), overlaps {probe.OverlapMovingMoving}, longest stop without red {probe.LongestNotRed:0} s, removed as stuck {tm.StuckRemoved - removed}"); foreach (var e in probe.Events.Take(10)) put("   " + e);
            body.isKinematic = false; Time.captureDeltaTime = 0f; cam.cullingMask = mask; Application.targetFrameRate = cap;
        }
        static float Reach58 => TrafficLodRules.Lod2Distance;
    }
}

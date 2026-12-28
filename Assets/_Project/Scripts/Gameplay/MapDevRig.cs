using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RealDrive.CameraSystem;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Passengers;
using RealDrive.Vehicles;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Gameplay
{
    /// <summary>
    /// DEVELOPER QA TOOL (not part of the game). Does nothing unless the file Temp/rd_map_check.flag exists in the editor. Then it:
    /// 1) takes screenshots of the map from fixed viewpoints at day/sunset/night (Logs/map_*.png),
    /// 2) drives the car along a route that covers every road with a simple auto-driver and records what happened
    ///    (distance, stuck events, falls, out-of-bounds returns) and the frame rate,
    /// and writes Logs/map_check.txt. The editor side (MapPlayCheck) starts play mode and stops it when Temp/rd_map_check_done.flag appears.
    /// </summary>
    public sealed partial class MapDevRig : MonoBehaviour
    {
        public const string FlagPath = "Temp/rd_map_check.flag";
        public const string DonePath = "Temp/rd_map_check_done.flag";
        public const string ReportPath = "Logs/map_check.txt";

        struct Shot { public string name; public Vector3 pos; public Vector3 euler; public float hour; public float fov; }

        readonly StringBuilder _log = new StringBuilder();
        string _mode = "all";   // "shots", "drive" or "all"

        IEnumerator Start()
        {
#if UNITY_EDITOR
            if (!File.Exists(FlagPath)) yield break;
            _mode = File.ReadAllText(FlagPath).Trim();
            File.Delete(FlagPath);
            yield return Run();
#else
            yield break;
#endif
        }

        void Log(string s) { _log.AppendLine(s); Debug.Log("[MapCheck] " + s); }

        IEnumerator Run()
        {
            var spawner = FindAnyObjectByType<PlayerCarSpawner>();
            var map = FindAnyObjectByType<MapRoot>();
            var tod = FindAnyObjectByType<TimeOfDaySystem>();
            var teleporter = FindAnyObjectByType<SpawnTeleporter>();
            var guard = FindAnyObjectByType<MapBoundaryGuard>();
            var chase = FindAnyObjectByType<ChaseCamera>();
            var instancer = FindAnyObjectByType<PropInstancer>();
            var lighting = FindAnyObjectByType<StreetLightingController>();
            var lod = FindAnyObjectByType<MapLodController>();
            float timeout = Time.realtimeSinceStartup + 20f;
            while ((spawner == null || spawner.Car == null) && Time.realtimeSinceStartup < timeout) { spawner = spawner != null ? spawner : FindAnyObjectByType<PlayerCarSpawner>(); yield return null; }
            if (spawner == null || spawner.Car == null || map == null) { Log("FAILED: no car or map in the scene"); Finish(); yield break; }
            var cam = Camera.main;
            if (tod != null) { tod.SetPaused(true); }
            Reseed49();
            yield return new WaitForSeconds(8f);   // lets the traffic spawn
            var trafficMgr = RealDrive.Traffic.TrafficManager.Instance;
            Log($"traffic after 8 s: {(trafficMgr != null ? trafficMgr.ActiveCount : -1)} / {(trafficMgr != null ? trafficMgr.MaxCars : -1)} cars (pool {(trafficMgr != null ? trafficMgr.PoolSize : -1)})");

            if (_mode == "city55") { yield return City55(spawner, cam, tod, lighting, trafficMgr); Finish(); yield break; }
            if (_mode == "drive80") { yield return Drive80(spawner, cam, chase); Finish(); yield break; }
            if (_mode == "stills44") { yield return Stills44(spawner, cam); Finish(); yield break; }
            if (_mode == "drive42") { yield return Drive42(spawner, trafficMgr); Finish(); yield break; }
            if (_mode == "stills42") { yield return Stills42(spawner, cam, tod, chase, lod, instancer, lighting, trafficMgr); Finish(); yield break; }
            if (_mode == "lod41") { yield return Lod41(spawner, cam, tod, chase, lod, instancer, lighting, trafficMgr, map); Finish(); yield break; }
            if (_mode == "stills37") { yield return Stills37(spawner, cam, tod, chase, lod, instancer, lighting, trafficMgr, map); Finish(); yield break; }
            if (_mode == "shots38") { yield return Stats37(spawner, cam, tod, chase, lod, instancer, lighting, trafficMgr); Finish(); yield break; }
            if (_mode == "stills38") { yield return Stills38(spawner, cam, tod, chase, lod, instancer, lighting, trafficMgr); Finish(); yield break; }
            RealDrive.Core.AudioCpu.Reset();
            if (_mode == "shots37") { yield return Stats37(spawner, cam, tod, chase, lod, instancer, lighting, trafficMgr); Finish(); yield break; }
            if (_mode == "shots36") { yield return Stats36(spawner, cam, tod, chase, lod, instancer, lighting, map); Finish(); yield break; }
            if (_mode == "shots35") { yield return Stats35(spawner, cam, tod, chase, lod, instancer, lighting, trafficMgr); Finish(); yield break; }
            if (_mode == "shots33" || _mode == "shots34") { yield return Stats33(spawner, cam, tod, chase, lod, instancer, lighting, trafficMgr); Finish(); yield break; }

            // ---------------- screenshots ----------------
            if (_mode != "drive") {
            if (chase != null) chase.enabled = false;
            var shots = new List<Shot>
            {
                new Shot { name = "day_overview", pos = new Vector3(-60, 150, -330), euler = new Vector3(32, 18, 0), hour = 12, fov = 62 },
                new Shot { name = "day_street", pos = new Vector3(6, 3.2f, -30), euler = new Vector3(8, 0, 0), hour = 12, fov = 62 },
                new Shot { name = "day_junction", pos = new Vector3(-100, 9, -100), euler = new Vector3(20, 45, 0), hour = 12, fov = 70 },
                new Shot { name = "day_downtown", pos = new Vector3(-8, 14, 12), euler = new Vector3(14, 22, 0), hour = 12, fov = 70 },
                new Shot { name = "day_highway", pos = new Vector3(-245, 3.0f, -396), euler = new Vector3(6, 90, 0), hour = 12, fov = 62 },
                new Shot { name = "day_ring_curve", pos = new Vector3(300, 12, -330), euler = new Vector3(22, 140, 0), hour = 12, fov = 70 },
                new Shot { name = "day_culdesac", pos = new Vector3(-235, 10, -235), euler = new Vector3(24, 225, 0), hour = 12, fov = 70 },
                new Shot { name = "day_yard", pos = new Vector3(-250, 9, -30), euler = new Vector3(20, 270, 0), hour = 12, fov = 70 },
                new Shot { name = "sunset_street", pos = new Vector3(6, 3.2f, -30), euler = new Vector3(8, 0, 0), hour = 18.2f, fov = 62 },
                new Shot { name = "night_street", pos = new Vector3(6, 3.2f, -30), euler = new Vector3(8, 0, 0), hour = 0f, fov = 62 },
                new Shot { name = "night_downtown", pos = new Vector3(-8, 14, 12), euler = new Vector3(14, 22, 0), hour = 0f, fov = 70 },
                new Shot { name = "night_overview", pos = new Vector3(-60, 150, -330), euler = new Vector3(32, 18, 0), hour = 0f, fov = 62 },
            };
            foreach (var s in shots)
            {
                if (tod != null) tod.SetHours(s.hour);
                cam.transform.SetPositionAndRotation(s.pos, Quaternion.Euler(s.euler)); cam.fieldOfView = s.fov;
                if (lighting != null) lighting.Tick(1f, true);
                if (lod != null) lod.Apply();
                for (int i = 0; i < 4; i++) yield return null;
                yield return new WaitForEndOfFrame();
                if (instancer != null) instancer.Draw(cam);
                SaveShot(cam, $"Logs/map_{s.name}.png");
                yield return null;
                Log($"shot {s.name}: instanced draws {(instancer != null ? instancer.LastDrawCalls : -1)} instances {(instancer != null ? instancer.LastDrawnInstances : -1)}, real street lights {(lighting != null ? lighting.ActiveRealLights : -1)}, traffic {(trafficMgr != null ? trafficMgr.ActiveCount : -1)}");
            }
            if (chase != null) chase.enabled = true;
            if (tod != null) tod.SetHours(12f);
            if (lighting != null) lighting.Tick(1f, true);
            }
            if (_mode == "shots") { Finish(); yield break; }

            // ---------------- spawn teleports ----------------
            for (int i = 0; i < map.Spawns.Count; i++)
            {
                if (teleporter != null) teleporter.TeleportTo(i);
                yield return new WaitForSeconds(0.8f);
                var car = spawner.Car;
                var rb = car.GetComponent<Rigidbody>();
                Log($"spawn {i} '{map.Spawns[i].Label}': car at {car.transform.position:0.0}, grounded wheels {car.Telemetry.GroundedWheels}/4, surface {car.CurrentSurface}, speed {rb.linearVelocity.magnitude:0.0} m/s");
            }

            // ---------------- auto drive over the whole network ----------------
            yield return AutoDrive(spawner, map, guard, instancer);
            Finish();
        }

        /// <summary>PROMPT_33 render statistics: draw calls, SetPass calls and triangles (profiler render counters) from the player's spawn view and from a set of wide views over the new terrain,
        /// written to Logs/map_stats33.txt. Each wide view is rendered by hand once (main camera switched off for that frame, one frame later the counters of that frame are read)
        /// and also saved as Logs/map33_play_*.png. Works in batch mode (no Game view needed).</summary>
        IEnumerator Stats33(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, ChaseCamera chase, MapLodController lod, PropInstancer instancer, StreetLightingController lighting, RealDrive.Traffic.TrafficManager trafficMgr)
        {
            string path = _mode == "shots34" ? "Logs/map_stats34.txt" : "Logs/map_stats33.txt";
            var sb = new StringBuilder();
            sb.AppendLine("PROMPT_33 render statistics (play mode in the editor, batch mode; profiler render counters of one frame; traffic and the player car included, UI excluded when it is not part of the camera frame)");
            if (tod != null) tod.SetHours(12f);
            if (lighting != null) lighting.Tick(1f, true);
            var dc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count");
            var sp = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count");
            var tr = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count");
            sb.AppendLine($"counters valid: draw calls {dc.Valid}, SetPass {sp.Valid}, triangles {tr.Valid}");
            int aeroN = 0, aeroMaxDraw = 0, aeroMaxTris = 0, aeroMaxSet = 0;
            long sumDraw = 0, sumTris = 0; int n = 0, maxDraw = 0, maxTris = 0, maxSet = 0;
            int Last3(Unity.Profiling.ProfilerRecorder r) { int m = 0; for (int i = Mathf.Max(0, r.Count - 3); i < r.Count; i++) m = Mathf.Max(m, (int)r.GetSample(i).Value); return m; }
            (int d, int s, int t) Read() => (Last3(dc), Last3(sp), Last3(tr));
            void Record(string label)
            {
                var (d, s2, t) = Read();
                if (d == 0) { sb.AppendLine($"{label}: counters empty (frame not rendered), skipped"); return; }
                bool aerial = label.Contains("overview");     // 150-300 m high cameras that see the whole map: not a view the chase camera can ever have
                if (aerial) { aeroN++; aeroMaxDraw = Mathf.Max(aeroMaxDraw, d); aeroMaxTris = Mathf.Max(aeroMaxTris, t); aeroMaxSet = Mathf.Max(aeroMaxSet, s2); sb.AppendLine($"{label} [aerial, informational]: draw calls {d}, SetPass calls {s2}, triangles {t}"); return; }
                sb.AppendLine($"{label}: draw calls {d}, SetPass calls {s2}, triangles {t}, traffic {(trafficMgr != null ? trafficMgr.ActiveCount : -1)}");
                sumDraw += d; sumTris += t; n++; maxDraw = Mathf.Max(maxDraw, d); maxTris = Mathf.Max(maxTris, t); maxSet = Mathf.Max(maxSet, s2);
            }
            var mapRoot = FindAnyObjectByType<MapRoot>();
            var landscape = new List<GameObject>();
            foreach (var nm in new[] { "Terrain", "Water", "Bridges", "MinimapWater" }) { var tf = mapRoot != null ? mapRoot.transform.Find(nm) : null; if (tf != null) landscape.Add(tf.gameObject); }
            void SetLandscape(bool on) { foreach (var g in landscape) g.SetActive(on); }
            for (int i = 0; i < 4; i++) { yield return new WaitForSeconds(0.5f); yield return null; yield return null; yield return null; Record($"spawn view (chase camera, automatic frames) t{i}"); }
            sb.AppendLine($"landscape objects found: {landscape.Count} (Terrain, Water, Bridges, MinimapWater)");
            const int OldGroundDraws = 2, OldGroundTris = 8400;      // the old flat ground (2 tris) + hill ring (about 4200 cells x 2) that PROMPT_33 replaced
            long dDraw = 0, dTris = 0; int dn = 0, maxAddDraw = 0, maxAddSet = 0, maxAddTris = 0;

            if (chase != null) chase.enabled = false;
            var views = _mode == "shots34" ? new List<(string name, Vector3 pos, Vector3 target, float fov, bool euler, Vector3 e)>
            {
                ("overview_aerial_south", new Vector3(-60, 260, -1100), new Vector3(0, 0, -150), 62, false, default),
                ("overview_aerial_high", new Vector3(0, 420, -700), new Vector3(0, 0, 100), 66, false, default),
                ("downtown_street", new Vector3(3, 5f, -150), new Vector3(3, 3, 20), 62, false, default),
                ("downtown_corner", new Vector3(-8, 14, 12), Vector3.zero, 70, true, new Vector3(14, 22, 0)),
                ("commercial_street", new Vector3(215, 5f, -4), new Vector3(400, 3, -4), 62, false, default),
                ("residential_street", new Vector3(-124, 5f, 410), new Vector3(-124, 3, 550), 62, false, default),
                ("industrial_street", new Vector3(540, 6f, -30), new Vector3(640, 3, -75), 62, false, default),
                ("port_quay", new Vector3(-690, 6f, -20), new Vector3(-764, 8, 70), 62, false, default),
                ("hotel_front", new Vector3(-14, 6f, 119), new Vector3(-60, 22, 105), 62, false, default),
                ("mall_front", new Vector3(364, 6f, 122), new Vector3(324, 8, 150), 62, false, default),
                ("bridge_approach", new Vector3(-124, 5f, -270), new Vector3(-120, 1, -339), 62, false, default),
                ("mountains", new Vector3(0, 14, 520), new Vector3(40, 70, 900), 62, false, default),
            } : new List<(string name, Vector3 pos, Vector3 target, float fov, bool euler, Vector3 e)>
            {
                ("old_overview_aerial", new Vector3(-60, 150, -330), Vector3.zero, 62, true, new Vector3(32, 18, 0)),
                ("overview_aerial", new Vector3(20, 250, -690), new Vector3(20, 0, -300), 70, false, default),
                ("overview_high_aerial", new Vector3(0, 300, -520), new Vector3(0, 0, 60), 66, false, default),
                ("overview_ne_aerial", new Vector3(60, 230, 40), new Vector3(520, 0, 520), 66, false, default),
                ("river_bridge", new Vector3(-72, 9, -288), new Vector3(-120, 0, -339), 62, false, default),
                ("highway_bridge_side", new Vector3(150, 16, -330), new Vector3(190, -1, -400), 64, false, default),
                ("mountains", new Vector3(0, 14, 420), new Vector3(40, 70, 900), 62, false, default),
                ("lake", new Vector3(372, 12, 372), new Vector3(470, -2, 480), 66, false, default),
                ("coast", new Vector3(-432, 9, -60), new Vector3(-540, -2, -60), 66, false, default),
                ("downtown", new Vector3(-8, 14, 12), Vector3.zero, 70, true, new Vector3(14, 22, 0)),
            };
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            cam.enabled = false;
            foreach (var v in views)
            {
                cam.transform.position = v.pos;
                if (v.euler) cam.transform.rotation = Quaternion.Euler(v.e); else cam.transform.LookAt(v.target);
                cam.fieldOfView = v.fov;
                if (lod != null) lod.Apply();
                yield return null; yield return null;
                if (instancer != null) instancer.Draw(cam);
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;     // the one render of this frame
                yield return null;
                Record("view " + v.name);
                var withLand = Read();
                if (_mode == "shots34" && (v.name == "downtown_street" || v.name == "hotel_front"))
                {
                    // diagnostics: triangles of every renderer the camera sees, grouped by object name (mesh triangle count, once per renderer; shadow passes are not counted here)
                    var groups = new Dictionary<string, (int n, long tris)>();
                    var planes = GeometryUtility.CalculateFrustumPlanes(cam);
                    foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                    {
                        if (!r.enabled || !GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                        var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                        string key = r.name; int us = key.IndexOf('_'); if (us > 0) key = key.Substring(0, us);
                        groups.TryGetValue(key, out var g); groups[key] = (g.n + 1, g.tris + mf.sharedMesh.triangles.Length / 3);
                    }
                    var list = new List<KeyValuePair<string, (int n, long tris)>>(groups); list.Sort((x, y) => y.Value.tris.CompareTo(x.Value.tris));
                    sb.AppendLine($"    visible mesh renderers in {v.name} (frustum test, once, no shadow passes):");
                    for (int gi = 0; gi < Mathf.Min(12, list.Count); gi++) sb.AppendLine($"      {list[gi].Key}: {list[gi].Value.n} renderers, {list[gi].Value.tris} tris");
                    var inst = FindAnyObjectByType<PropInstancer>();
                }
                // the same view without terrain, water and bridges: what the landscape costs
                SetLandscape(false);
                yield return null; yield return null;
                if (instancer != null) instancer.Draw(cam);
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                yield return null;
                var without = Read();
                SetLandscape(true);
                sb.AppendLine($"    without terrain/water/bridges: draw calls {without.d}, SetPass {without.s}, triangles {without.t} -> landscape adds {withLand.d - without.d} draw calls, {withLand.t - without.t} triangles; OLD ground+hill ring would have been about +{OldGroundDraws} draw calls, +{OldGroundTris} triangles");
                maxAddDraw = Mathf.Max(maxAddDraw, withLand.d - without.d); maxAddSet = Mathf.Max(maxAddSet, withLand.s - without.s); maxAddTris = Mathf.Max(maxAddTris, withLand.t - without.t);
                dDraw += withLand.d - without.d - OldGroundDraws; dTris += withLand.t - without.t - OldGroundTris; dn++;
                if (instancer != null) instancer.Draw(cam);
                SaveShot(cam, _mode == "shots34" ? $"Logs/map34_play_{v.name}.png" : $"Logs/map33_play_{v.name}.png");
                yield return null;
            }
            cam.enabled = true; rt.Release(); Destroy(rt);
            if (chase != null) chase.enabled = true;
            if (dn > 0) sb.AppendLine($"DELTA vs the old ground + hill ring (average over the {dn} wide views): {dDraw / dn:+0;-0} draw calls, {dTris / dn:+0;-0} triangles");
            sb.AppendLine($"LANDSCAPE cost (terrain + water + bridges + minimap water), worst of {dn} views: +{maxAddDraw} draw calls, +{maxAddSet} SetPass calls, +{maxAddTris} triangles");
            sb.AppendLine($"AERIAL {aeroN} informational views (camera 150-300 m up, whole map in view; not reachable by the chase camera): max draw calls {aeroMaxDraw}; max SetPass {aeroMaxSet}; max triangles {aeroMaxTris}");
            sb.AppendLine($"SUMMARY {n} samples (spawn view + ground-level views): draw calls avg {(n > 0 ? sumDraw / n : 0)} max {maxDraw}; SetPass max {maxSet}; triangles avg {(n > 0 ? sumTris / n : 0)} max {maxTris}");
            File.WriteAllText(path, sb.ToString());
            Log(sb.ToString());
            dc.Dispose(); sp.Dispose(); tr.Dispose();
        }


        // ------------------------------------------------------------------ PROMPT_35 statistics

        struct View35 { public string name; public Vector3 pos, target; public float fov; public bool euler; public Vector3 e; public bool aerial; }

        static float ShadowDistanceOfPipeline()
        {
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            return urp != null ? urp.shadowDistance : QualitySettings.shadowDistance;
        }

        static string TypeOf(Renderer r)
        {
            if (r.GetComponentInParent<RealDrive.Traffic.TrafficCar>() != null) return "Traffic car";
            var t = r.transform;
            string n = r.name; int us = n.IndexOf('_'); if (us > 0) n = n.Substring(0, us);
            if (t.parent != null && t.parent.name.StartsWith("Chunk_")) return "Chunk/" + n;
            for (var p = t; p != null; p = p.parent) { if (p.name == "Terrain") return "Terrain"; if (p.name == "Bridges") return "Bridges"; if (p.name == "SignalHeads") return "Signals"; }
            return n;
        }

        /// <summary>Diagnostic for one camera view: per object type + material: renderers, draws (submeshes), triangles, property-block use, shadow casters. Single pass, no shadow pass doubling.</summary>
        static void Diagnose(StringBuilder sb, Camera cam, string label)
        {
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            float shadowDist = ShadowDistanceOfPipeline(); Vector3 cp = cam.transform.position;
            var groups = new Dictionary<string, int[]>();   // renderers, draws, tris, mpb, casters, casterTris
            int casters = 0; long casterTris = 0; int castersAll = 0;
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (!r.enabled || (cam.cullingMask & (1 << r.gameObject.layer)) == 0) continue;
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                bool inView = GeometryUtility.TestPlanesAABB(planes, r.bounds);
                bool caster = r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off;
                float dist = Mathf.Sqrt(r.bounds.SqrDistance(cp));
                var mesh = mf.sharedMesh; var mats = r.sharedMaterials;
                int meshTris = 0; for (int s = 0; s < mesh.subMeshCount; s++) meshTris += (int)(mesh.GetIndexCount(s) / 3);
                if (caster) { castersAll++; if (dist <= shadowDist) { casters++; casterTris += meshTris; } }
                if (!inView) continue;
                string type = TypeOf(r);
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var m = s < mats.Length ? mats[s] : (mats.Length > 0 ? mats[mats.Length - 1] : null);
                    string key = $"{type} | {(m != null ? m.name : "none")} [{(m != null && m.shader != null ? m.shader.name : "?")}]";
                    if (!groups.TryGetValue(key, out var g)) groups[key] = g = new int[6];
                    g[1]++; g[2] += (int)(mesh.GetIndexCount(s) / 3); if (s == 0) { g[0]++; if (r.HasPropertyBlock()) g[3]++; if (caster) g[4]++; }
                }
            }
            var list = new List<KeyValuePair<string, int[]>>(groups); list.Sort((a, b) => b.Value[2].CompareTo(a.Value[2]));
            sb.AppendLine($"    DIAG {label}: shadow distance {shadowDist:0} m; shadow casters within that distance {casters} renderers / {casterTris} triangles (of {castersAll} casters in the scene); visible groups (object type | material [shader]): renderers, draws, tris, with property block, casters");
            int shown = 0; int distinctShaders = 0; var shaders = new HashSet<string>();
            foreach (var kv in list)
            {
                int l = kv.Key.LastIndexOf('['); shaders.Add(kv.Key.Substring(l));
                if (shown++ < 22) sb.AppendLine($"      {kv.Key}: {kv.Value[0]} rend, {kv.Value[1]} draws, {kv.Value[2]} tris, mpb {kv.Value[3]}, casters {kv.Value[4]}");
            }
            distinctShaders = shaders.Count;
            sb.AppendLine($"      ({list.Count} groups, {distinctShaders} distinct shaders in view)");
        }

        /// <summary>PROMPT_36: render counters of a chase view with a waiting passenger and with a seated passenger, each BEFORE (passenger off) and AFTER (on), on the Android pipeline asset.</summary>
        /// <summary>PROMPT_37 stills (play mode in the editor so the real traffic, LOD and instancing code runs): Logs/traffic37_*.png.</summary>
        IEnumerator Stills37(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, ChaseCamera chase, MapLodController lod, PropInstancer instancer, StreetLightingController lighting, RealDrive.Traffic.TrafficManager tm, MapRoot map)
        {
            var log = new StringBuilder();
            var field = FindAnyObjectByType<RealDrive.Traffic.ParkedCarField>();
            var ins = tm.Instancer;
            var car = spawner.Car; var rb = car.GetComponent<Rigidbody>(); if (rb != null) rb.isKinematic = true;
            if (chase != null) chase.enabled = false;
            var minimap = FindAnyObjectByType<HudMinimap>(); bool minimapWas = minimap != null && minimap.enabled; if (minimap != null) minimap.enabled = false;
            var startAsset = QualitySettings.renderPipeline;
#if UNITY_EDITOR
            var mobile = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            if (mobile != null) QualitySettings.renderPipeline = mobile;
#endif
            for (int i = 0; i < 4; i++) yield return null;
            var rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32);
            cam.enabled = false;

            int bestScore = -1;
            IEnumerator SaveBest(string name, int tries, float interval)
            {
                bestScore = -1;
                for (int t = 0; t < tries; t++) { yield return Save(name, true); yield return new WaitForSeconds(interval); }
            }
            IEnumerator Save(string name, bool onlyIfBetter = false)
            {
                for (int i = 0; i < 2; i++) yield return null;
                { var lc = tm.LodCounts(); int score = lc[0] * 4 + lc[1] * 2 + lc[2] + (field != null ? field.LastVisible : 0); if (onlyIfBetter) { if (score <= bestScore) yield break; bestScore = score; } }
                if (lod != null) lod.Apply();
                if (instancer != null) instancer.Draw(cam);
                if (ins != null) ins.Flush(); RealDrive.Vehicles.CarLampBatcher.Current?.Flush();
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes("Logs/" + name + ".png", tex.EncodeToPNG()); Destroy(tex);
                log.AppendLine($"{name}: moving cars {tm.ActiveCount} (target {tm.TargetCars}), lods {string.Join("/", tm.LodCounts())}, parked drawn {(field != null ? field.LastVisible : 0)}");
            }
            IEnumerator Place(Vector3 pos, Vector3 look, float fov, float wait)
            {
                cam.transform.position = pos; cam.transform.LookAt(look); cam.fieldOfView = fov;
                Vector3 under = new Vector3(pos.x, 0.6f, pos.z);
                if (Physics.Raycast(under + Vector3.up * 40f, Vector3.down, out var hit, 80f, ~0, QueryTriggerInteraction.Ignore)) under.y = hit.point.y + 0.6f;
                car.TeleportTo(under, Quaternion.Euler(0, cam.transform.eulerAngles.y, 0));
                tm.ClearAll();
                yield return null;
                yield return new WaitForSeconds(wait);
            }
            if (tod != null) tod.SetHours(12f); if (lighting != null) lighting.Tick(1f, true);
            yield return Place(new Vector3(-8, 14, 12), new Vector3(10, 2, 40), 70f, 8f); yield return SaveBest("traffic37_downtown", 5, 1.5f);
            yield return Place(new Vector3(3, 4.2f, -150), new Vector3(3, 2, 20), 62f, 8f); yield return SaveBest("traffic37_street", 5, 1.5f);
            yield return Place(new Vector3(-124, 4.2f, 410), new Vector3(-124, 2, 550), 62f, 8f); yield return SaveBest("traffic37_residential", 5, 1.5f);

            // highway: a highway segment of the road network, camera 5 m up looking along it
            {
                var net = map.Network; int hs = -1;
                for (int i = 0; i < net.segments.Count; i++) if (net.segments[i].kind == RoadKind.Highway) { hs = i; break; }
                if (hs >= 0)
                {
                    var line = net.Centerline(hs, 3f); float L = line.Length;
                    Vector2 a0 = line.PointAt(L * 0.3f), a1 = line.PointAt(L * 0.3f + 60f);
                    Vector3 cpos = new Vector3(a0.x, 5.5f, a0.y), look = new Vector3(a1.x, 1.5f, a1.y);
                    yield return Place(cpos, look, 62f, 6f); yield return SaveBest("traffic37_highway", 8, 1.5f);
                    log.AppendLine($"highway segment {hs} at ({a0.x:0},{a0.y:0})");
                }
            }

            // parked: the camera at the kerb of the densest cluster of parked cars
            if (field != null && field.Count > 0)
            {
                int bestI = 0, bestN = -1;
                for (int i = 0; i < field.Count; i++)
                {
                    int n = 0; for (int j = 0; j < field.Count; j++) if ((field.Cars[j].pos - field.Cars[i].pos).sqrMagnitude < 25f * 25f) n++;
                    if (n > bestN) { bestN = n; bestI = i; }
                }
                var pc = field.Cars[bestI]; var fwd = new Vector2(Mathf.Sin(pc.yaw * Mathf.Deg2Rad), Mathf.Cos(pc.yaw * Mathf.Deg2Rad));
                Vector2 cp2 = pc.pos - fwd * 14f; Vector2 lk = pc.pos + fwd * 14f;
                log.AppendLine($"parked cluster at ({pc.pos.x:0},{pc.pos.y:0}), {bestN} cars within 25 m");
                yield return Place(new Vector3(cp2.x, 3.2f, cp2.y), new Vector3(lk.x, 0.8f, lk.y), 62f, 9f); yield return Save("traffic37_parked");
            }

            // junction queue: four cars placed in the lane of a signalised junction, filmed while the lead car waits at the line
            {
                var g = tm.DrivingGraph; int jn = -1; float bd = float.MaxValue;
                for (int i = 0; i < g.junctions.Length; i++) if (g.junctions[i].signalised) { float d = g.junctions[i].position.magnitude; if (d < bd) { bd = d; jn = i; } }
                int laneId = -1;
                if (jn >= 0) for (int i = 0; i < g.lanes.Length; i++) { var l = g.lanes[i]; if (!l.isConnector && l.junction == jn && l.Length > 60f) { laneId = i; break; } }
                if (laneId >= 0)
                {
                    var lane = g.lanes[laneId]; float L = lane.Length;
                    Vector2 q = lane.PointAt(L - 38f), q2 = lane.PointAt(L - 4f); Vector2 dir = lane.DirectionAt(L - 20f);
                    Vector3 cpos = new Vector3(q.x - dir.x * 22f, 5.2f, q.y - dir.y * 22f), look = new Vector3(q2.x, 1.2f, q2.y);
                    tm.SetDensity(0.0f); yield return Place(cpos, look, 62f, 0.5f); tm.SetDensity(1f); tm.ClearAll();
                    int[] pools = { 3, 9, 14, 21, 27 }; float[] ss = { L - 8f, L - 15f, L - 22f, L - 29f, L - 36f };
                    for (int k = 0; k < pools.Length; k++) tm.DebugSpawn(laneId, ss[k], pools[k]);
                    float stopWait = 0f; bool stopped = false;
                    while (stopWait < 40f && !stopped) { yield return new WaitForSeconds(1f); stopWait += 1f; int still = 0; for (int i = 0; i < tm.ActiveCount; i++) { var c = tm.ActiveAt(i); if (c.lane == laneId && c.v < 0.3f) still++; } stopped = still >= 3; }
                    log.AppendLine($"junction {jn} lane {laneId}: queue reached after {stopWait:0} s ({stopped})");
                    yield return Save("traffic37_junction_queue");
                }
            }

            // swap distance: the same model drawn as LOD1 (own mesh renderer, 68 m) next to the far tier (instanced, 72 m), same paint; narrow field of view
            {
                tm.SetDensity(0f); tm.ClearAll(); tm.enabled = false; if (field != null) field.enabled = false;
                var c0 = tm.PoolCar(5); var c1b = tm.PoolCar(5);
                Vector3 cpos = new Vector3(0, 1.6f, -240), fwdv = Vector3.forward;
                cam.transform.position = cpos; cam.transform.rotation = Quaternion.LookRotation(fwdv); cam.fieldOfView = 12f;
                Vector3 under = new Vector3(3, 0.6f, -240); car.TeleportTo(under + Vector3.back * 30f, Quaternion.identity);
                yield return null;
                c0.SetActive(true); c0.transform.SetPositionAndRotation(new Vector3(-2.6f, 0.04f, -240 + 68f), Quaternion.Euler(0, 35, 0)); c0.body.position = c0.transform.position; c0.body.rotation = c0.transform.rotation;
                c0.SetPaint(RealDrive.Traffic.TrafficPaint.Palette[0]); c0.SetLod(1); c0.SetShadows(false);
                var farM = Matrix4x4.TRS(new Vector3(2.6f, 0.04f, -240 + 72f), Quaternion.Euler(0, 35, 0), Vector3.one) * c0.Lod2Local;
                for (int i = 0; i < 3; i++) yield return null;
                if (instancer != null) instancer.Draw(cam);
                ins.Add(c0.PoolIndex, 1, farM, c0.PaintIndex);
                ins.Flush(); RealDrive.Vehicles.CarLampBatcher.Current?.Flush();
                ins.Add(c0.PoolIndex, 1, farM, c0.PaintIndex);
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); RenderTexture.active = prev;
                File.WriteAllBytes("Logs/traffic37_far_swap.png", tex.EncodeToPNG()); Destroy(tex);
                c0.SetActive(false); tm.enabled = true; if (field != null) field.enabled = true; tm.SetDensity(1f);
                log.AppendLine("far_swap: left = LOD1 own mesh at 68 m, right = far tier (LOD2 mesh, 1 draw call) at 72 m, same model and colour, 12 degree field of view");
            }

            // night
            if (tod != null) tod.SetHours(22f); if (lighting != null) lighting.Tick(1f, true);
            yield return Place(new Vector3(3, 4.2f, -150), new Vector3(3, 2, 20), 62f, 9f); yield return SaveBest("traffic37_night", 5, 1.5f);
            if (tod != null) tod.SetHours(12f);

            if (minimap != null) minimap.enabled = minimapWas;
            QualitySettings.renderPipeline = startAsset;
            cam.enabled = true; rt.Release(); Destroy(rt); if (chase != null) chase.enabled = true; if (rb != null) rb.isKinematic = false;
            File.WriteAllText("Logs/traffic37_stills.txt", log.ToString());
            Log("stills37 written");
        }

        /// <summary>PROMPT_37: the gameplay views with the player car teleported under the camera so the traffic fills the ring around the view. RD_STATS_BEFORE=1 measures the old rules (12 cars, no parked cars, same LOD tiers).</summary>
        /// <summary>The map culls by Camera.main, which is null while the rig renders with a disabled camera: without this the chunks far from the start point keep no roads.</summary>
        static void ApplyMapLod(MapLodController lod, Camera cam)
        {
            bool was = cam.enabled; cam.enabled = true; lod.Apply(); cam.enabled = was;
        }

        /// <summary>QA worst case (RD_CROWD_NEAR=1): people stand on the sidewalks inside the view, 5 to 40 m ahead. The spawn rules never put them there, but they walk there in play.</summary>
        static void PlaceCrowdInView(RealDrive.Crowd.CrowdManager crowd, Camera cam)
        {
            if (crowd == null || Environment.GetEnvironmentVariable("RD_CROWD_NEAR") != "1") return;
            var paths = crowd.Paths; paths.Prepare();
            var chains = new int[4096]; var dist = new float[4096];
            Vector2 eye = new Vector2(cam.transform.position.x, cam.transform.position.z), fwd = new Vector2(cam.transform.forward.x, cam.transform.forward.z).normalized;
            int n = paths.CollectRing(eye + fwd * 20f, 0f, 25f, chains, dist);
            var spots = new List<(float d, int chain, float s)>();
            for (int i = 0; i < n; i++)
            {
                paths.PointAt(chains[i], dist[i], out Vector2 p, out _, out _);
                float d = Vector2.Distance(p, eye);
                if (d > 5f && d < 40f && RealDrive.Crowd.CrowdRules.InViewWithin(p, eye, fwd, 35f, 40f)) spots.Add((d, chains[i], dist[i]));
            }
            spots.Sort((a, b) => a.d.CompareTo(b.d));
            crowd.ClearAll();
            int want = Mathf.Min(RealDrive.Crowd.CrowdRules.MaxActive, spots.Count);
            for (int i = 0; i < want; i++) { var q = spots[i * spots.Count / want]; crowd.DebugSpawn(q.chain, q.s, i % 2 == 0 ? 1 : -1); }
        }

        IEnumerator Stills38(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, ChaseCamera chase, MapLodController lod, PropInstancer instancer, StreetLightingController lighting, RealDrive.Traffic.TrafficManager tm)
        {
            var log = new StringBuilder();
            var crowd = RealDrive.Crowd.CrowdManager.Instance;
            if (crowd == null) { File.WriteAllText("Logs/crowd38_stills.txt", "no crowd manager"); yield break; }
            var paths = crowd.Paths; paths.Prepare();
            var ins = tm != null ? tm.Instancer : null;
            var car = spawner.Car; var rb = car.GetComponent<Rigidbody>(); if (rb != null) rb.isKinematic = true;
            if (chase != null) chase.enabled = false;
            var minimap = FindAnyObjectByType<HudMinimap>(); bool minimapWas = minimap != null && minimap.enabled; if (minimap != null) minimap.enabled = false;
            var startAsset = QualitySettings.renderPipeline;
#if UNITY_EDITOR
            var mobile = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            if (mobile != null) QualitySettings.renderPipeline = mobile;
#endif
            for (int i = 0; i < 4; i++) yield return null;
            var rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32);
            cam.enabled = false;
            var cc = new int[2048]; var cs = new float[2048];
            IEnumerator Save(string name)
            {
                for (int i = 0; i < 2; i++) yield return null;
                if (lod != null) ApplyMapLod(lod, cam);
                if (instancer != null) instancer.Draw(cam);
                if (ins != null) ins.Flush(); RealDrive.Vehicles.CarLampBatcher.Current?.Flush();
                cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes("Logs/" + name + ".png", tex.EncodeToPNG()); Destroy(tex);
                log.AppendLine($"{name}: crowd active {crowd.ActiveCount} drawn {crowd.DrawnCount} tris {crowd.DrawnTriangles} target {crowd.Target}; traffic {(tm != null ? tm.ActiveCount : 0)}");
            }
            // a street shot: the camera stands on the sidewalk chain nearest to `near`, looks along it; `count` persons are put ahead at `first + k * gap` metres
            IEnumerator Street(string name, Vector2 near, int count, float first, float gap, float camHeight, bool traffic, float wait, int model = -1)
            {
                crowd.ClearAll(); if (tm != null) { tm.ClearAll(); tm.SetDensity(traffic ? 1f : 0f); }
                int n = paths.CollectRing(near, 0f, 25f, cc, cs); if (n == 0) n = paths.CollectRing(near, 0f, 60f, cc, cs); if (n == 0) { log.AppendLine(name + ": no chain near " + near); yield break; }
                int bi = 0; float bd = float.MaxValue;
                for (int i = 0; i < n; i++) { paths.PointAt(cc[i], cs[i], out Vector2 pp, out _, out _); float d = (pp - near).sqrMagnitude; if (d < bd) { bd = d; bi = i; } }
                int chain = cc[bi]; float s0 = cs[bi];
                paths.PointAt(chain, s0, out Vector2 p0, out Vector2 t0, out Vector2 o0);
                int dir = 1; Vector2 fwd = t0;
                Vector2 camXZ = p0 - fwd * 2f;
                cam.transform.position = new Vector3(camXZ.x, paths.walkY + camHeight, camXZ.y);
                cam.transform.rotation = Quaternion.LookRotation(new Vector3(fwd.x, -0.03f, fwd.y)); cam.fieldOfView = 62f;
                Vector3 under = new Vector3(cam.transform.position.x, 0.6f, cam.transform.position.z) + new Vector3(-o0.x, 0, -o0.y) * 8f;
                if (Physics.Raycast(under + Vector3.up * 40f, Vector3.down, out var hit, 80f, ~0, QueryTriggerInteraction.Ignore)) under.y = hit.point.y + 0.6f;
                car.TeleportTo(under, Quaternion.Euler(0, cam.transform.eulerAngles.y, 0));
                crowd.SetDensity(count > 0 ? 0.45f : 1f);     // leave room under the cap of 16 for the persons placed by hand
                yield return new WaitForSeconds(wait);
                crowd.SetDensity(1f);     // or the manager removes the persons placed by hand as "too many"
                for (int k = 0; k < count; k++) crowd.DebugSpawn(chain, s0 + dir * (first + k * gap), k % 2 == 0 ? 1 : -1, model, 1.0f + 0.1f * (k % 5));
                for (int i = 0; i < 20; i++) yield return null;
            }

            if (tod != null) tod.SetHours(12f); if (lighting != null) lighting.Tick(1f, true);
            crowd.SetDensity(1f);
            if (Environment.GetEnvironmentVariable("RD_STILLS40") == "1")      // PROMPT_40: the walk at game distance
            {
                yield return Street("crowd40_street", new Vector2(-124f, 440f), 6, 7f, 9f, 2.0f, false, 6f); yield return Save("crowd40_street");
                // as the player sees it: the parked player car on the road, the camera behind it, people 8 to 20 m from the camera
                yield return Street("crowd40_behind_car", new Vector2(8f, -60f), 0, 0f, 0f, 2.0f, false, 3f);
                int m = paths.CollectRing(new Vector2(8f, -60f), 0f, 40f, cc, cs);
                if (m > 0)
                {
                    int chain = cc[0]; float s0 = cs[0];
                    paths.PointAt(chain, s0, out Vector2 p0, out Vector2 t0, out Vector2 o0);
                    crowd.ClearAll();
                    Vector2 carAt = p0 - o0 * 3.5f, eye = carAt - t0 * 6f;
                    car.TeleportTo(new Vector3(carAt.x, paths.walkY + 0.6f, carAt.y), Quaternion.LookRotation(new Vector3(t0.x, 0f, t0.y)));
                    cam.transform.position = new Vector3(eye.x, paths.walkY + 2.6f, eye.y);
                    cam.transform.LookAt(new Vector3(carAt.x + t0.x * 9f, paths.walkY + 0.8f, carAt.y + t0.y * 9f)); cam.fieldOfView = 60f;
                    ApplyMapLod(lod, cam);
                    for (int k = 0; k < 6; k++) crowd.DebugSpawn(chain, s0 + 2f + k * 2.3f, k % 2 == 0 ? 1 : -1, k % 2 == 0 ? k : 10 + k, 1.1f + 0.06f * k);
                    for (int i = 0; i < 40; i++) yield return null;
                    yield return Save("crowd40_behind_car");
                }
            }
            else
            {
            yield return Street("crowd38_downtown", new Vector2(8f, -60f), 9, 8f, 6f, 2.2f, false, 6f); yield return Save("crowd38_downtown");
            yield return Street("crowd38_street", new Vector2(-124f, 440f), 6, 7f, 9f, 2.0f, false, 6f); yield return Save("crowd38_street");
            yield return Street("crowd38_park", new Vector2(128f, 475f), 7, 6f, 5f, 2.0f, false, 6f); yield return Save("crowd38_park");
            yield return Street("crowd38_lod_swap", new Vector2(8f, -150f), 7, 16f, 4f, 1.9f, false, 4f); cam.fieldOfView = 26f; cam.transform.position += cam.transform.right * 2.2f + Vector3.up * 1.1f; cam.transform.rotation = Quaternion.Euler(3f, cam.transform.eulerAngles.y - 4f, 0f); yield return Save("crowd38_lod_swap");     // LOD0 up to 25 m, LOD1 beyond
            yield return Street("crowd38_with_traffic", new Vector2(8f, 30f), 8, 8f, 6f, 2.4f, true, 10f); yield return Save("crowd38_with_traffic");
            // shop stop: a person standing at the first shop POI, looking at it
            {
                int poi = -1; for (int i = 0; i < paths.PoiCount; i++) if (paths.poiKind[i] == (byte)RealDrive.Crowd.CrowdPoiKind.Shop) { poi = i; break; }
                if (poi >= 0)
                {
                    int chain = paths.poiChain[poi]; float s = paths.poiS[poi];
                    paths.PointAt(chain, s, out Vector2 pp, out Vector2 tt, out Vector2 oo);
                    yield return Street("crowd38_shop_stop", pp - tt * 12f, 0, 0f, 0f, 2.0f, false, 3f);
                    for (int k = 0; k < 3; k++) { var pr = crowd.DebugSpawn(chain, s - 0.8f * k + 0.6f, 1, k == 0 ? 5 : k == 1 ? 14 : 8); if (pr != null) pr.ForceStop(paths.poiFace[poi], 60f); }
                    Vector2 eye = pp - tt * 5.5f - oo * 3.5f, mid = Vector2.Lerp(pp, paths.poiFace[poi], 0.3f);     // from the kerb side: the people in front, the shop behind them
                    cam.transform.position = new Vector3(eye.x, paths.walkY + 1.8f, eye.y); cam.transform.LookAt(new Vector3(mid.x, 1.1f, mid.y));
                    ApplyMapLod(lod, cam);
                    for (int i = 0; i < 20; i++) yield return null;
                    yield return Save("crowd38_shop_stop");
                }
            }
            if (tod != null) tod.SetHours(22f); if (lighting != null) lighting.Tick(1f, true);
            yield return Street("crowd38_night", new Vector2(8f, -60f), 5, 8f, 9f, 2.2f, true, 8f); yield return Save("crowd38_night");
            if (tod != null) tod.SetHours(12f);
            }

            if (minimap != null) minimap.enabled = minimapWas;
            QualitySettings.renderPipeline = startAsset;
            cam.enabled = true; rt.Release(); Destroy(rt); if (chase != null) chase.enabled = true; if (rb != null) rb.isKinematic = false;
            File.WriteAllText("Logs/crowd38_stills.txt", log.ToString());
            Log("stills38 written");
        }

        /// <summary>PROMPT_42: camera on the approach (driving towards +Z, right-hand lane) of the signalised junction nearest the city centre.</summary>
        static Vector3 SignalJunctionCentre()
        {
            var root = GameObject.Find("SignalHeads");
            Vector3 best = Vector3.zero; float bd = float.MaxValue;
            if (root != null)
                foreach (Transform t in root.transform)
                {
                    var c = t.position; float d = c.x * c.x + c.z * c.z;
                    if (t.GetComponentsInChildren<Transform>().Length > 4 && d < bd) { bd = d; best = c; }
                }
            return new Vector3(best.x, 0f, best.z);
        }

        static View35 JunctionView()
        {
            var c = SignalJunctionCentre();
            return new View35 { name = "junction", pos = c + new Vector3(1.6f, 3.2f, -30f), target = c + new Vector3(0f, 3.5f, 0f), fov = 62 };
        }

        static int RealDriveAudioVoices() { var m = RealDrive.Audio.AudioManager.Instance; int n = 0; if (m != null) foreach (var src in m.GetComponentsInChildren<AudioSource>()) if (src.isPlaying) n++; return n; }

        IEnumerator Stats37(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, ChaseCamera chase, MapLodController lod, PropInstancer instancer, StreetLightingController lighting, RealDrive.Traffic.TrafficManager trafficMgr)
        {
            bool before = Environment.GetEnvironmentVariable("RD_STATS_BEFORE") == "1";
            var crowd = RealDrive.Crowd.CrowdManager.Instance; bool crowdOff = Environment.GetEnvironmentVariable("RD_CROWD") == "0"; if (crowd != null && crowdOff) crowd.SetDensity(0f);
            float hour = 12f; float.TryParse(Environment.GetEnvironmentVariable("RD_STATS_HOUR") ?? "12", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hour);
            string path = Environment.GetEnvironmentVariable("RD_STATS_OUT"); if (string.IsNullOrEmpty(path)) path = before ? "Logs/map_stats37_before.txt" : "Logs/map_stats37_after.txt";
            var sb = new StringBuilder();
            sb.AppendLine($"PROMPT_37 render statistics, {(before ? "BEFORE (old rules: 12 cars, no parked cars, same LOD tiers)" : "AFTER (budget based cap, instanced far tier, parked cars, district + night density)")}; hour {hour:0}");
            sb.AppendLine("play mode in the editor, batch mode, Mobile_RPAsset; profiler render counters, shadow passes included; the player car is teleported under each camera and the traffic fills in for 9 s; the worst of 3 samples is reported");
            sb.AppendLine("limits: draw calls <= 250, SetPass <= 40, triangles <= 220000");
            if (tod != null) tod.SetHours(hour);
            if (lighting != null) lighting.Tick(1f, true);
            var field = FindAnyObjectByType<RealDrive.Traffic.ParkedCarField>();
            if (before) { if (trafficMgr != null) { trafficMgr.DebugCapacityOverride = 12; } if (field != null) field.enabled = false; }
            var dc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count");
            var sp = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count");
            var tr = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count");
            int Last3(Unity.Profiling.ProfilerRecorder r) { int m = 0; for (int i = Mathf.Max(0, r.Count - 3); i < r.Count; i++) m = Mathf.Max(m, (int)r.GetSample(i).Value); return m; }
            var views = new List<View35>
            {
                new View35 { name = "downtown_corner", pos = new Vector3(-8, 14, 12), euler = true, e = new Vector3(14, 22, 0), fov = 70 },
                new View35 { name = "downtown_street", pos = new Vector3(3, 5f, -150), target = new Vector3(3, 3, 20), fov = 62 },
                new View35 { name = "hotel_front", pos = new Vector3(-14, 6f, 119), target = new Vector3(-60, 22, 105), fov = 62 },
                new View35 { name = "mall_front", pos = new Vector3(364, 6f, 122), target = new Vector3(324, 8, 150), fov = 62 },
                new View35 { name = "commercial_street", pos = new Vector3(215, 5f, -4), target = new Vector3(400, 3, -4), fov = 62 },
                new View35 { name = "residential_street", pos = new Vector3(-124, 5f, 410), target = new Vector3(-124, 3, 550), fov = 62 },
                new View35 { name = "industrial_street", pos = new Vector3(540, 6f, -30), target = new Vector3(640, 3, -75), fov = 62 },
                new View35 { name = "port_quay", pos = new Vector3(-690, 6f, -20), target = new Vector3(-764, 8, 70), fov = 62 },
                new View35 { name = "bridge_approach", pos = new Vector3(-124, 5f, -270), target = new Vector3(-120, 1, -339), fov = 62 },
                new View35 { name = "mountains", pos = new Vector3(0, 14, 520), target = new Vector3(40, 70, 900), fov = 62 },
                new View35 { name = "highway", pos = new Vector3(-245, 3.0f, -396), euler = true, e = new Vector3(6, 90, 0), fov = 62 },
            };
            views.Add(JunctionView());   // PROMPT_42: an approach of the signalised junction nearest the city centre
            var startAsset = QualitySettings.renderPipeline;
#if UNITY_EDITOR
            var mobile = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            if (mobile != null) QualitySettings.renderPipeline = mobile;
#endif
            for (int i = 0; i < 4; i++) yield return null;
            var car = spawner.Car; var rb = car.GetComponent<Rigidbody>(); if (rb != null) rb.isKinematic = true;
            if (chase != null) chase.enabled = false;
            var minimap = FindAnyObjectByType<HudMinimap>(); bool minimapWas = minimap != null && minimap.enabled; if (minimap != null) minimap.enabled = false;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            string only = Environment.GetEnvironmentVariable("RD_STATS_VIEWS");
            int worstDc = 0, worstSp = 0, worstTr = 0; double sumMs = 0; int nMs = 0; double peakMs = 0;
            foreach (var v in views)
            {
                if (!string.IsNullOrEmpty(only) && !(";" + only + ";").Contains(";" + v.name + ";")) continue;
                cam.enabled = false;
                cam.transform.position = v.pos;
                if (v.euler) cam.transform.rotation = Quaternion.Euler(v.e); else cam.transform.LookAt(v.target);
                cam.fieldOfView = v.fov; ApplyAspect49(cam);
                // the player car stands under the camera (clear of its view), the traffic ring fills around it
                Vector3 under = new Vector3(v.pos.x, 0.6f, v.pos.z);
                if (Physics.Raycast(under + Vector3.up * 40f, Vector3.down, out var hit, 80f, ~0, QueryTriggerInteraction.Ignore)) under.y = hit.point.y + 0.6f;
                car.TeleportTo(under, Quaternion.Euler(0, cam.transform.eulerAngles.y, 0));
                if (trafficMgr != null) trafficMgr.ClearAll();
                if (crowd != null) crowd.ClearAll();
                yield return null;
                if (lod != null) ApplyMapLod(lod, cam);
                yield return new WaitForSeconds(9f);
                PlaceCrowdInView(crowd, cam);
                if (trafficMgr != null) trafficMgr.ResetTiming();
                if (crowd != null) crowd.ResetTiming();
                int d = 0, s2 = 0, t = 0, pv = 0, ic = 0, ii = 0, flushCalls = 0, flushCars = 0; int[] l2 = new int[5]; int act = 0, target = 0;
                for (int smp = 0; smp < 3; smp++)
                {
                    if (smp > 0) yield return new WaitForSeconds(0.5f);
                    yield return null; yield return null;
                    if (instancer != null) instancer.Draw(cam);
                    RealDrive.Vehicles.CarLampBatcher.Current?.Flush(); if (trafficMgr != null && trafficMgr.Instancer != null) { trafficMgr.Instancer.Flush(); flushCalls = trafficMgr.Instancer.LastDrawCalls; flushCars = trafficMgr.Instancer.LastCars; }   // the cars of this frame's queue (far tier, parked) are drawn into this manual render
                    cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                    yield return null;
                    int d1 = Last3(dc), s1 = Last3(sp), t1 = Last3(tr);
                    if (d1 + s1 + t1 == 0) continue;
                    if (d1 >= d) { l2 = trafficMgr != null ? trafficMgr.LodCounts() : new int[5]; act = trafficMgr != null ? trafficMgr.ActiveCount : 0; target = trafficMgr != null ? trafficMgr.TargetCars : 0; pv = field != null ? field.LastVisible : 0; ic = flushCalls; ii = flushCars; }
                    d = Mathf.Max(d, d1); s2 = Mathf.Max(s2, s1); t = Mathf.Max(t, t1);
                }
                float avg = trafficMgr != null ? trafficMgr.TimingAverageMs : 0f, pk = trafficMgr != null ? trafficMgr.TimingPeakMs : 0f;
                sumMs += avg; nMs++; if (pk > peakMs) peakMs = pk;
                worstDc = Mathf.Max(worstDc, d); worstSp = Mathf.Max(worstSp, s2); worstTr = Mathf.Max(worstTr, t);
                sb.AppendLine($"RESULT {v.name}: dc {d} sp {s2} tris {t} | moving cars {act} (target {target}) lods {l2[0]}/{l2[1]}/{l2[2]}/{l2[3]} | parked cars drawn {pv} | parked draw calls {ic} ({ii} cars) | traffic update avg {avg:0.000} ms peak {pk:0.000} ms | crowd active {(crowd != null ? crowd.ActiveCount : -1)} drawn {(crowd != null ? crowd.DrawnCount : -1)} tris {(crowd != null ? crowd.DrawnTriangles : -1)} target {(crowd != null ? crowd.Target : -1)} update avg {(crowd != null ? crowd.TimingAverageMs : 0f):0.000} ms peak {(crowd != null ? crowd.TimingPeakMs : 0f):0.000} ms");
                yield return Compare53(sb, v.name, cam, rt, instancer, dc, sp, tr);
            }
            sb.AppendLine($"WORST dc {worstDc} sp {worstSp} tris {worstTr}; traffic update average {(nMs > 0 ? sumMs / nMs : 0):0.000} ms, worst frame {peakMs:0.000} ms");
            if (minimap != null) minimap.enabled = minimapWas;
            QualitySettings.renderPipeline = startAsset;
            cam.enabled = true; rt.Release(); Destroy(rt); if (chase != null) chase.enabled = true; if (rb != null) rb.isKinematic = false;
            sb.AppendLine($"AUDIO scripts main-thread average {RealDrive.Core.AudioCpu.AverageMs:0.000} ms per frame over {RealDrive.Core.AudioCpu.Frames} frames, voices playing {RealDriveAudioVoices()}");
            File.WriteAllText(path, sb.ToString());
            Log("stats37 written to " + path);
            dc.Dispose(); sp.Dispose(); tr.Dispose();
        }

        IEnumerator Stats36(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, ChaseCamera chase, MapLodController lod, PropInstancer instancer, StreetLightingController lighting, MapRoot map)
        {
            var sb = new StringBuilder();
            sb.AppendLine("PROMPT_36 passenger render statistics (play mode in the editor, batch mode; profiler render counters, shadow passes included; player car and traffic included)");
            if (tod != null) tod.SetHours(12f);
            if (lighting != null) lighting.Tick(1f, true);
            var cat = DestinationCatalog.Load(); DestinationEntry stop = default; bool found = false;
            if (cat != null) foreach (var pk in cat.Pickups) { stop = pk; found = true; break; }
            if (!found) { File.WriteAllText("Logs/map_stats36.txt", "no pickup stop"); yield break; }
            var dcR = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count");
            var spR = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count");
            var trR = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count");
            int Last3(Unity.Profiling.ProfilerRecorder r) { int m = 0; for (int i = Mathf.Max(0, r.Count - 3); i < r.Count; i++) m = Mathf.Max(m, (int)r.GetSample(i).Value); return m; }
            { string abl = Environment.GetEnvironmentVariable("RD_ABL") ?? ""; var tmA = RealDrive.Traffic.TrafficManager.Instance; var fA = FindAnyObjectByType<RealDrive.Traffic.ParkedCarField>();
              if (abl.Contains("noparked") && fA != null) fA.enabled = false; if (abl.Contains("nocars") && tmA != null) { tmA.SetDensity(0f); tmA.ClearAll(); } }
            var startAsset = QualitySettings.renderPipeline;
#if UNITY_EDITOR
            var mobile = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            if (mobile != null) QualitySettings.renderPipeline = mobile;
#endif
            for (int i = 0; i < 4; i++) yield return null;
            if (chase != null) chase.enabled = false;
            var car = spawner.Car; var rb = car.GetComponent<Rigidbody>(); if (rb != null) rb.isKinematic = true;
            float h = stop.heading; var fwd = PassengerGeometry.Forward(h); var right = PassengerGeometry.Right(h);
            Vector3 lane = stop.drop; if (Physics.Raycast(lane + Vector3.up * 20f, Vector3.down, out var hit, 40f, ~0, QueryTriggerInteraction.Ignore)) lane.y = hit.point.y + 0.6f;
            float kerb = PassengerGeometry.KerbOffset(map.Network, stop.roadSegment);
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            var minimap = FindAnyObjectByType<HudMinimap>(); bool minimapWas = minimap != null && minimap.enabled; if (minimap != null) minimap.enabled = false;
            var actor = PassengerActor.Spawn(7, PassengerGeometry.SidewalkPoint(stop.drop, h, kerb), h, null);
            if (actor == null) { sb.AppendLine("passenger prefab missing"); File.WriteAllText("Logs/map_stats36.txt", sb.ToString()); yield break; }
            actor.PlaceOnGround();
            { var cw0 = RealDrive.Crowd.CrowdManager.Instance; if (cw0 != null) { if (Environment.GetEnvironmentVariable("RD_CROWD") == "0") cw0.SetDensity(0f); cw0.ClearAll(); cw0.SetPassengerPosition(true, new Vector2(actor.transform.position.x, actor.transform.position.z)); } }
            CarBounds.Compute(car.transform, out var cb); var seat = CarSeatFit.For(car.transform, 1f);
            JobPhase phase = JobPhase.ToPickup;

            IEnumerator Measure(string label, Vector3 pos, Vector3 look, float seconds)
            {
                cam.enabled = false;
                cam.transform.position = pos; cam.transform.LookAt(look); cam.fieldOfView = 62f;
                ApplyAspect49(cam);
                if (lod != null) ApplyMapLod(lod, cam);
                int d = 0, s2 = 0, t = 0;
                float until = Time.time + seconds;
                while (Time.time < until) { if (actor != null && actor.gameObject.activeSelf && actor.Model.gameObject.activeSelf) actor.Tick(Time.deltaTime, phase, false, 0.4f, false, car.transform, seat, Vector3.zero); yield return null; }
                PlaceCrowdInView(RealDrive.Crowd.CrowdManager.Instance, cam);
                for (int smp = 0; smp < 3; smp++)
                {
                    yield return null; yield return null;
                    if (actor != null && actor.gameObject.activeSelf && actor.Model.gameObject.activeSelf) actor.Tick(Time.deltaTime, phase, false, 0.4f, false, car.transform, seat, Vector3.zero);
                    if (instancer != null) instancer.Draw(cam);
                    { var ti = RealDrive.Traffic.TrafficManager.Instance; RealDrive.Vehicles.CarLampBatcher.Current?.Flush(); if (ti != null && ti.Instancer != null) ti.Instancer.Flush(); }
                    cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                    yield return null;
                    d = Mathf.Max(d, Last3(dcR)); s2 = Mathf.Max(s2, Last3(spR)); t = Mathf.Max(t, Last3(trR));
                }
                { var cw = RealDrive.Crowd.CrowdManager.Instance; sb.AppendLine($"RESULT {label}: dc {d} sp {s2} tris {t} | crowd active {(cw != null ? cw.ActiveCount : -1)} drawn {(cw != null ? cw.DrawnCount : -1)} tris {(cw != null ? cw.DrawnTriangles : -1)}"); }
                if (label.Contains("AFTER")) yield return Compare53(sb, label, cam, rt, instancer, dcR, spR, trR);
            }

            // waiting: the car 40 m back, the camera behind it looking up the street at the passenger on the kerb
            Vector3 ap = actor.transform.position;
            car.TeleportTo(ap - fwd * 40f - right * kerb + Vector3.up * 0.6f, Quaternion.Euler(0, h, 0));
            yield return null;
            Vector3 wcam = ap - fwd * 46f + Vector3.up * 3.5f, wlook = ap + Vector3.up * 1.2f;
            actor.Model.gameObject.SetActive(false); actor.gameObject.SetActive(false); yield return Measure("waiting_view BEFORE (no passenger)", wcam, wlook, 1.0f);
            actor.gameObject.SetActive(true); actor.Model.gameObject.SetActive(true); yield return Measure("waiting_view AFTER (passenger waving, name tag)", wcam, wlook, 2.0f);
            if (Environment.GetEnvironmentVariable("RD_STILL") != null) yield return Stills49(cam, instancer, rt, lod);
            if (Environment.GetEnvironmentVariable("RD_BREAKDOWN") == "1") yield return Breakdown49(sb, cam, instancer, rt, trR, spR);
            sb.AppendLine($"    waiting actor: visible {actor.ModelVisible}, state {actor.State}");
            // seated: the car stands at the pickup, chase camera behind
            car.TeleportTo(lane, Quaternion.Euler(0, h, 0)); yield return null; yield return null;
            phase = JobPhase.Riding; actor.Tick(0.05f, JobPhase.Boarding, false, 1f, false, car.transform, seat, Vector3.zero); actor.Tick(0.05f, JobPhase.Riding, false, 1f, false, car.transform, seat, Vector3.zero);
            Vector3 ccam = lane - fwd * 7f + Vector3.up * 3.2f, clook = lane + fwd * 4f + Vector3.up * 0.8f;
            actor.Model.gameObject.SetActive(false); actor.gameObject.SetActive(false); yield return Measure("seated_view BEFORE (empty car)", ccam, clook, 1.0f);
            actor.gameObject.SetActive(true); actor.Model.gameObject.SetActive(true); yield return Measure("seated_view AFTER (passenger on board)", ccam, clook, 2.0f);
            sb.AppendLine($"    seated actor: seated {actor.Seated}, visible {actor.ModelVisible}");
            // PROMPT_46: the same stop with the passenger door open, camera beside the door (shut first, so the difference is the door's own cost)
            var doors = car.GetComponent<CarDoors>();
            if (doors != null)
            {
                actor.Model.gameObject.SetActive(false); actor.gameObject.SetActive(false);
                Vector3 dcam = lane - fwd * 4f + right * 4.5f + Vector3.up * 2.2f, dlook = lane + Vector3.up * 0.8f;
                yield return Measure("open_door_view BEFORE (door shut)", dcam, dlook, 1.0f);
                doors.SetOpen(1f, 1f);
                yield return Measure("open_door_view AFTER (door open)", dcam, dlook, 1.0f);
                yield return Measure("chase_view with open door", ccam, clook, 1.0f);
                doors.SetOpen(1f, 0f);
                actor.gameObject.SetActive(true); actor.Model.gameObject.SetActive(true);
            }
            sb.AppendLine("limits: draw calls <= 250, SetPass <= 40, triangles <= 220000");
            if (actor != null) actor.Remove();
            if (minimap != null) minimap.enabled = minimapWas;
            QualitySettings.renderPipeline = startAsset;
            cam.enabled = true; rt.Release(); Destroy(rt); if (chase != null) chase.enabled = true; if (rb != null) rb.isKinematic = false;
            sb.AppendLine($"AUDIO scripts main-thread average {RealDrive.Core.AudioCpu.AverageMs:0.000} ms per frame over {RealDrive.Core.AudioCpu.Frames} frames, voices playing {RealDriveAudioVoices()}");
            File.WriteAllText("Logs/map_stats36.txt", sb.ToString());
            Log("stats36 written to Logs/map_stats36.txt");
            dcR.Dispose(); spR.Dispose(); trR.Dispose();
        }

        IEnumerator Stats35(PlayerCarSpawner spawner, Camera cam, TimeOfDaySystem tod, ChaseCamera chase, MapLodController lod, PropInstancer instancer, StreetLightingController lighting, RealDrive.Traffic.TrafficManager trafficMgr)
        {
            string path = Environment.GetEnvironmentVariable("RD_STATS_OUT"); if (string.IsNullOrEmpty(path)) path = "Logs/map_stats35.txt";
            var sb = new StringBuilder();
            sb.AppendLine("PROMPT_35 render statistics (play mode in the editor, batch mode; profiler render counters of one frame, shadow passes included; traffic and the player car included)");
            sb.AppendLine("limits for every ground-level view: draw calls <= 250, SetPass <= 40, triangles <= 220000. Aerial views are informational (the chase camera cannot reach them).");
            if (tod != null) tod.SetHours(12f);
            if (lighting != null) lighting.Tick(1f, true);
            var dc = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count");
            var sp = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count");
            var tr = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count");
            int Last3(Unity.Profiling.ProfilerRecorder r) { int m = 0; for (int i = Mathf.Max(0, r.Count - 3); i < r.Count; i++) m = Mathf.Max(m, (int)r.GetSample(i).Value); return m; }
            var views = new List<View35>
            {
                new View35 { name = "downtown_corner", pos = new Vector3(-8, 14, 12), euler = true, e = new Vector3(14, 22, 0), fov = 70 },
                new View35 { name = "downtown_street", pos = new Vector3(3, 5f, -150), target = new Vector3(3, 3, 20), fov = 62 },
                new View35 { name = "hotel_front", pos = new Vector3(-14, 6f, 119), target = new Vector3(-60, 22, 105), fov = 62 },
                new View35 { name = "mall_front", pos = new Vector3(364, 6f, 122), target = new Vector3(324, 8, 150), fov = 62 },
                new View35 { name = "commercial_street", pos = new Vector3(215, 5f, -4), target = new Vector3(400, 3, -4), fov = 62 },
                new View35 { name = "residential_street", pos = new Vector3(-124, 5f, 410), target = new Vector3(-124, 3, 550), fov = 62 },
                new View35 { name = "industrial_street", pos = new Vector3(540, 6f, -30), target = new Vector3(640, 3, -75), fov = 62 },
                new View35 { name = "port_quay", pos = new Vector3(-690, 6f, -20), target = new Vector3(-764, 8, 70), fov = 62 },
                new View35 { name = "bridge_approach", pos = new Vector3(-124, 5f, -270), target = new Vector3(-120, 1, -339), fov = 62 },
                new View35 { name = "mountains", pos = new Vector3(0, 14, 520), target = new Vector3(40, 70, 900), fov = 62 },
                new View35 { name = "aerial_overview_south", pos = new Vector3(-60, 260, -1100), target = new Vector3(0, 0, -150), fov = 62, aerial = true },
                new View35 { name = "aerial_overview_high", pos = new Vector3(0, 420, -700), target = new Vector3(0, 0, 100), fov = 66, aerial = true },
            };
            // the Windows editor only lists the PC quality level, so the two URP assets are swapped by hand: Mobile_RPAsset is what the Android build uses
            var startAsset = QualitySettings.renderPipeline;
            var assets = new UnityEngine.Rendering.RenderPipelineAsset[2];
#if UNITY_EDITOR
            assets[0] = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            assets[1] = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
#endif
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            string only = Environment.GetEnvironmentVariable("RD_STATS_VIEWS");
            foreach (int q in new[] { 0, 1 })
            {
                if (assets[q] == null) continue;
                QualitySettings.renderPipeline = assets[q];
                string qn = q == 0 ? "Mobile" : "PC";
                for (int i = 0; i < 4; i++) yield return null;
                sb.AppendLine($"=== {qn} (pipeline asset {(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null ? UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.name : "none")}, shadow distance {ShadowDistanceOfPipeline():0} m) ===");
                if (chase != null) chase.enabled = true;
                cam.enabled = true;
                int bd = 0, bs = 0, bt = 0;
                for (int i = 0; i < 10; i++)
                {
                    yield return new WaitForSeconds(0.4f); yield return null; yield return null; yield return null;
                    int d = Last3(dc), s2 = Last3(sp), t = Last3(tr);
                    if (d == 0) continue;
                    bd = Mathf.Max(bd, d); bs = Mathf.Max(bs, s2); bt = Mathf.Max(bt, t);
                }
                int[] lc = trafficMgr != null ? trafficMgr.LodCounts() : new int[5];
                sb.AppendLine($"RESULT spawn_view {qn} dc {bd} sp {bs} tris {bt} traffic {(trafficMgr != null ? trafficMgr.ActiveCount : -1)} lods {lc[0]}/{lc[1]}/{lc[2]}/{lc[3]}/{lc[4]} aerial 0");
                if (chase != null) chase.enabled = false;
                cam.enabled = false;
                var minimap = FindAnyObjectByType<HudMinimap>(); bool minimapWas = minimap != null && minimap.enabled;
                if (minimap != null) minimap.enabled = false;   // its camera renders the map top-down every 3rd frame; that frame must not leak into the counters of a hand-placed view
                foreach (var v in views)
                {
                    if (!string.IsNullOrEmpty(only) && !(";" + only + ";").Contains(";" + v.name + ";")) continue;
                    cam.transform.position = v.pos;
                    if (v.euler) cam.transform.rotation = Quaternion.Euler(v.e); else cam.transform.LookAt(v.target);
                    cam.fieldOfView = v.fov;
                    if (lod != null) lod.Apply();
                    // traffic moves between samples: three renders half a second apart, the worst of the three is reported
                    int d = 0, s2 = 0, t = 0; int[] l2 = new int[5];
                    for (int smp = 0; smp < 3; smp++)
                    {
                        if (smp > 0) yield return new WaitForSeconds(0.5f);
                        yield return null; yield return null;
                        if (instancer != null) instancer.Draw(cam);
                        cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                        yield return null;
                        int d1 = Last3(dc), s1 = Last3(sp), t1 = Last3(tr);
                        if (d1 + s1 + t1 == 0) continue;
                        if (t1 >= t) { l2 = trafficMgr != null ? trafficMgr.LodCounts() : new int[5]; }
                        d = Mathf.Max(d, d1); s2 = Mathf.Max(s2, s1); t = Mathf.Max(t, t1);
                    }
                    sb.AppendLine($"RESULT {v.name} {qn} dc {d} sp {s2} tris {t} traffic {(trafficMgr != null ? trafficMgr.ActiveCount : -1)} lods {l2[0]}/{l2[1]}/{l2[2]}/{l2[3]}/{l2[4]} aerial {(v.aerial ? 1 : 0)}");
                    if (q == 0 && !v.aerial) Diagnose(sb, cam, v.name);
                    if (q == 0 && v.aerial) Diagnose(sb, cam, v.name);
                    if (q == 0 && !v.aerial && Environment.GetEnvironmentVariable("RD_ABLATE") == "1" && (v.name == "downtown_street" || v.name == "downtown_corner" || v.name == "hotel_front"))
                    {
                        var groups = new (string name, Func<Renderer, bool> pick)[]
                        {
                            ("player car only", r => r.GetComponentInParent<RealDrive.Traffic.TrafficCar>() == null && r.GetComponentInParent<RealDrive.Vehicles.VehicleController>() != null),
                            ("traffic cars only", r => r.GetComponentInParent<RealDrive.Traffic.TrafficCar>() != null),
                            ("signal heads", r => TypeOf(r) == "Signals"),
                            ("road meshes (5 materials per chunk)", r => TypeOf(r) == "Chunk/Roads"),
                            ("terrain", r => TypeOf(r) == "Terrain"),
                            ("buildings (near + far)", r => TypeOf(r).StartsWith("Chunk/Buildings")),
                            ("chunk props + signs", r => TypeOf(r) == "Chunk/Props"),
                            ("water + clouds", r => TypeOf(r) == "Water" || TypeOf(r) == "Clouds"),
                        };
                        foreach (var g in groups)
                        {
                            var off = new List<Renderer>();
                            foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude)) if (r.enabled && r is MeshRenderer && g.pick(r)) { off.Add(r); r.enabled = false; }
                            yield return null; yield return null;
                            if (instancer != null) instancer.Draw(cam);
                            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                            yield return null;
                            int d2 = Last3(dc), s3 = Last3(sp), t2 = Last3(tr);
                            foreach (var r in off) if (r != null) r.enabled = true;
                            sb.AppendLine($"    ABLATION {v.name}: without {g.name} ({off.Count} renderers): dc {d2} (-{d - d2}), SetPass {s3} (-{s2 - s3}), tris {t2} (-{t - t2})");
                        }
                        yield return null; yield return null;
                    }
                    if (instancer != null) sb.AppendLine($"    instanced props this frame: {instancer.LastDrawCalls} draws, {instancer.LastDrawnInstances} instances");
                }
                if (minimap != null) minimap.enabled = minimapWas;
            }
            QualitySettings.renderPipeline = startAsset;
            cam.enabled = true; rt.Release(); Destroy(rt);
            if (chase != null) chase.enabled = true;
            File.WriteAllText(path, sb.ToString());
            Log("stats35 written to " + path);
            dc.Dispose(); sp.Dispose(); tr.Dispose();
        }

        IEnumerator AutoDrive(PlayerCarSpawner spawner, MapRoot map, MapBoundaryGuard guard, PropInstancer instancer)
        {
            var net = map.Network;
            if (!GameServices.Instance.TryGet(out IInputService input)) { Log("FAILED: no input service"); yield break; }
            // start at the node nearest to the first spawn
            int startNode = 0; float best = float.MaxValue;
            Vector2 sp = new Vector2(map.Spawns[0].transform.position.x, map.Spawns[0].transform.position.z);
            for (int i = 0; i < net.nodes.Count; i++) { float d = Vector2.Distance(net.nodes[i].pos, sp); if (d < best) { best = d; startNode = i; } }
            var route = RoadRoutePlanner.Plan(net, startNode, 8f);
            Log($"route: {route.points.Count} points, {route.length / 1000f:0.00} km, covers {route.covered.Count}/{net.segments.Count} roads");

            var teleporter = FindAnyObjectByType<SpawnTeleporter>();
            var car = spawner.Car;
            var rb = car.GetComponent<Rigidbody>();
            // put the car at the route start, aligned to the first leg
            Vector2 p0 = route.points[0], p1 = route.points[Mathf.Min(3, route.points.Count - 1)];
            Vector2 d0 = (p1 - p0).normalized;
            car.TeleportTo(new Vector3(p0.x, 0.8f, p0.y), Quaternion.LookRotation(new Vector3(d0.x, 0, d0.y)));
            if (guard != null) guard.NotifyTeleported(car.transform.position, car.transform.rotation);
            yield return new WaitForSeconds(1f);

            Time.timeScale = 4f;
            int idx = 0; float stuckTimer = 0f; int stuckEvents = 0; int fallEvents = 0; float minY = 99f, distance = 0f;
            float maxExtent = 0f; int returnsBefore = guard != null ? guard.ReturnCount : 0;
            var surfaces = new Dictionary<SurfaceType, float>();
            Vector3 last = car.transform.position;
            float start = Time.realtimeSinceStartup, simStart = Time.time, lastReportT = Time.time;
            var fps = new List<float>(); float fpsAcc = 0f; int fpsN = 0;
            var stuckSpots = new List<string>();
            float timeLimit = Mathf.Max(300f, route.length / 7f) + 120f;   // simulated seconds

            while (idx < route.points.Count - 2)
            {
                float dt = Time.unscaledDeltaTime; fpsAcc += dt; fpsN++;
                if (fpsAcc > 1f) { fps.Add(fpsN / fpsAcc); fpsAcc = 0; fpsN = 0; }

                Vector3 pos = car.transform.position; Vector2 pos2 = new Vector2(pos.x, pos.z);
                // advance the route index to the nearest point in a forward window
                float bestD = float.MaxValue; int bestI = idx;
                for (int i = idx; i < Mathf.Min(route.points.Count, idx + 25); i++)
                {
                    float d = Vector2.Distance(pos2, route.points[i]);
                    if (d < bestD) { bestD = d; bestI = i; }
                }
                idx = bestI;
                // look-ahead target
                float speed = rb.linearVelocity.magnitude;
                float look = Mathf.Clamp(6f + speed * 0.9f, 7f, 22f);
                int ti = idx; float acc = 0f;
                while (ti < route.points.Count - 1 && acc < look) { acc += Vector2.Distance(route.points[ti], route.points[ti + 1]); ti++; }
                Vector2 target = route.points[ti];
                Vector3 local = car.transform.InverseTransformPoint(new Vector3(target.x, pos.y, target.y));
                float angle = Mathf.Atan2(local.x, Mathf.Max(0.1f, local.z)) * Mathf.Rad2Deg;
                float steer = Mathf.Clamp(angle / 26f, -1f, 1f);
                // slow down for upcoming turns
                float turn = 0f;
                if (ti + 3 < route.points.Count)
                {
                    int far = ti; float acc2 = 0f;
                    while (far < route.points.Count - 1 && acc2 < 28f) { acc2 += Vector2.Distance(route.points[far], route.points[far + 1]); far++; }
                    Vector2 a = (route.points[ti] - route.points[idx]); Vector2 b = (route.points[far] - route.points[ti]);
                    if (a.sqrMagnitude > 0.01f && b.sqrMagnitude > 0.01f) turn = Vector2.Angle(a, b);
                }
                float targetSpeed = Mathf.Lerp(15f, 4.5f, Mathf.Clamp01(turn / 70f));
                targetSpeed = Mathf.Min(targetSpeed, Mathf.Lerp(15f, 5f, Mathf.Clamp01(Mathf.Abs(angle) / 45f)));
                float throttle = Mathf.Clamp01((targetSpeed - speed) * 0.45f);
                float brake = Mathf.Clamp01((speed - targetSpeed) * 0.25f);
                input.SetTouchOverride(new DriveInput(steer, throttle, brake, false));

                // statistics
                float step = Vector3.Distance(pos, last);
                distance += step; last = pos;
                minY = Mathf.Min(minY, pos.y);
                maxExtent = Mathf.Max(maxExtent, Mathf.Max(Mathf.Abs(pos.x), Mathf.Abs(pos.z)));
                var surf = car.CurrentSurface; surfaces.TryGetValue(surf, out float sd); surfaces[surf] = sd + step;
                if (pos.y < -3f) { fallEvents++; }
                if (speed < 0.6f && throttle > 0.3f) stuckTimer += Time.deltaTime; else stuckTimer = 0f;
                if (stuckTimer > 6f)
                {
                    stuckEvents++; stuckSpots.Add($"{pos:0} (route idx {idx}/{route.points.Count}, surface {surf}, grounded {car.Telemetry.GroundedWheels})");
                    Log($"STUCK at {pos:0.0}, route index {idx}; nudging to the next route point");
                    var np = route.points[Mathf.Min(route.points.Count - 1, idx + 4)]; var nd = (route.points[Mathf.Min(route.points.Count - 1, idx + 6)] - np).normalized;
                    car.TeleportTo(new Vector3(np.x, 0.8f, np.y), Quaternion.LookRotation(new Vector3(nd.x, 0, nd.y)));
                    stuckTimer = 0f;
                }
                if (Time.time - lastReportT > 40f) { lastReportT = Time.time; Log($"progress: route {idx * 100 / route.points.Count}% at {pos:0}, {distance / 1000f:0.00} km, speed {speed:0.0} m/s, stuck {stuckEvents}, falls {fallEvents}"); }
                if (Time.time - simStart > timeLimit) { Log("TIMEOUT: route not finished within the time limit"); break; }
                yield return null;
            }
            input.ClearTouchOverride();
            Time.timeScale = 1f;
            float avgFps = 0f, minFps = float.MaxValue;
            foreach (float f in fps) { avgFps += f; minFps = Mathf.Min(minFps, f); }
            if (fps.Count > 0) avgFps /= fps.Count; else minFps = 0f;
            bool finished = idx >= route.points.Count - 2;
            Log($"AUTODRIVE {(finished ? "FINISHED" : "NOT FINISHED")}: driven {distance / 1000f:0.00} km in {Time.time - simStart:0} simulated s ({Time.realtimeSinceStartup - start:0} real s), route index {idx}/{route.points.Count}");
            Log($"  stuck events {stuckEvents}, fell below the ground {fallEvents} frames, lowest y {minY:0.00}, furthest from centre {maxExtent:0} m, out-of-bounds returns {(guard != null ? guard.ReturnCount - returnsBefore : -1)}");
            foreach (var spot in stuckSpots) Log("  stuck at " + spot);
            Log($"  editor frame rate during the drive (timeScale 4, Editor, GPU shared with the editor UI): avg {avgFps:0} fps, min 1-s average {minFps:0} fps");
            var sb = new StringBuilder("  surface distance share: ");
            foreach (var kv in surfaces) sb.Append($"{kv.Key} {kv.Value:0} m; ");
            Log(sb.ToString());
        }

        static void SaveShot(Camera cam, string path)
        {
            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var request = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
            if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, request)) UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, request);
            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Destroy(tex); rt.Release(); Destroy(rt);
        }

        void Finish()
        {
            Directory.CreateDirectory("Logs");
            File.WriteAllText(ReportPath, _log.ToString());
            File.WriteAllText(DonePath, "done");
        }
    }
}

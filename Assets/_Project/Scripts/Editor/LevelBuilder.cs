using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RealDrive.Gameplay;
using RealDrive.Levels;
using RealDrive.Traffic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Creates the 20 taxi levels from the map's lane graph (Data/World/LaneGraph_Default.asset): start, pickup and drop-off points are all taken from road lane
    /// geometry, and every route is a real path of lanes (so it is reachable on the road). Also creates the level catalog (Resources), the marker material and wires World_Test.
    /// Menu: Real Drive > Levels > Build levels. Flag: Logs/rd_levels.flag. Report: Logs/levels.txt. Deterministic (fixed seeds).
    /// </summary>
    [InitializeOnLoad]
    public static class LevelBuilder
    {
        const string GraphPath = "Assets/_Project/Data/World/LaneGraph_Default.asset";
        const string LevelDir = "Assets/_Project/Data/Levels";
        const string ResourcesDir = "Assets/_Project/Resources";
        const string MaterialPath = "Assets/_Project/Materials/Levels/Marker_Glow.mat";
        const string ScenePath = "Assets/_Project/Scenes/World_Test.unity";

        static double _next;
        static LevelBuilder() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            const string flag = "Logs/rd_levels.flag";
            if (!File.Exists(flag)) return;
            File.Delete(flag);
            try { Build(); } catch (Exception e) { Debug.LogError("[RealDrive] Level build failed: " + e); }
        }

        public static void BuildBatch()
        {
            try { Build(); EditorApplication.Exit(0); } catch (Exception e) { Debug.LogError("[RealDrive] Level build failed: " + e); EditorApplication.Exit(1); }
        }

        [MenuItem("Real Drive/Levels/Build levels")]
        static void MenuBuild() => Build();

        // ---------------------------------------------------------------- level plan (PROMPT_34): every trip is (pickup stop id -> destination id) from the DestinationCatalog
        struct Plan
        {
            public string title; public float hour, density; public string car; public string[] trips;   // "pickup>destination"
            public float margin;   // PROMPT_44: time-limit margin of this level (0 = MoodSettings.limitMargin, levels 1-12)
            public float share;    // PROMPT_58: share of the usual street traffic (0 = all of it)
            public Plan(string title, float hour, float density, string car, params string[] trips)
            { this.title = title; this.hour = hour; this.density = density; this.car = car; this.trips = trips; margin = 0f; share = 0f; }
        }

        // 1-3 short downtown trips, 4-6 hotel / office / mall, 7-9 across the river (south bank <-> city: the bridges), 10-12 long trips to the factory, hospital, home and the far suburbs.
        static readonly Plan[] Plans =
        {
            new Plan("Morning Fare", 10f, 0.10f, "", "pk_west_street>office"),
            new Plan("Grand Arrival", 11f, 0.15f, "", "pk_maple_court>hotel"),
            new Plan("Lunch Rush", 13f, 0.20f, "", "pk_maple_court>office"),
            new Plan("Check In", 14f, 0.30f, "", "pk_market_cross>hotel"),
            new Plan("Office Hours", 15.5f, 0.35f, "", "pk_library_row>office"),
            new Plan("Mall Run", 16.5f, 0.40f, "", "pk_north_gate>mall"),
            new Plan("Over The River", 18f, 0.50f, "", "pk_south_bank>hotel", "pk_ferry_quay>office"),
            new Plan("Sunset Shift", 19f, 0.55f, "duke_muscle", "pk_freight_depot>hotel", "pk_harbour_gate>office"),
            new Plan("Dusk Doubles", 20f, 0.60f, "", "pk_west_dock>mall", "pk_east_avenue>hospital"),
            new Plan("Night Trio", 21f, 0.70f, "", "pk_north_gate>factory", "pk_freight_depot>home", "pk_maple_court>hospital"),
            new Plan("Late Shift", 22f, 0.75f, "", "pk_library_row>home", "pk_maple_court>hospital", "pk_harbour_gate>factory"),
            new Plan("Last Call", 23.5f, 0.80f, "", "pk_lake_view>hospital", "pk_hillside_farm>factory", "pk_freight_depot>home"),
            // PROMPT_44: 13-20 keep level 12's three trips and traffic (the triangle budget has no room for more cars); the time per metre gets shorter every level.
            new Plan("Riverside", 8f, 0.80f, "", "pk_south_bank>home", "pk_west_dock>office", "pk_freight_depot>mall") { margin = 1.20f },
            new Plan("Downtown Rush", 17.5f, 0.80f, "", "pk_fountain_square>factory", "pk_north_gate>home", "pk_central_plaza>mall") { margin = 1.18f },
            new Plan("Harbor Loop", 6.5f, 0.80f, "", "pk_harbour_gate>factory", "pk_ferry_quay>hotel", "pk_west_dock>hospital") { margin = 1.16f },
            new Plan("Night Shift", 22.5f, 0.80f, "", "pk_market_cross>home", "pk_rail_yard_gate>factory", "pk_library_row>mall") { margin = 1.14f },
            new Plan("Hillside Fare", 7f, 0.80f, "", "pk_lake_view>office", "pk_hillside_farm>factory", "pk_oak_park>home") { margin = 1.12f },
            new Plan("City Circuit", 13f, 0.80f, "", "pk_rail_yard_gate>home", "pk_east_avenue>factory", "pk_library_row>mall") { margin = 1.10f },
            new Plan("Midnight Run", 0f, 0.80f, "", "pk_oak_park>factory", "pk_ferry_quay>office", "pk_freight_depot>hospital") { margin = 1.075f },
            new Plan("Grand Tour", 19f, 0.80f, "", "pk_hillside_farm>factory", "pk_harbour_gate>mall", "pk_lake_view>home") { margin = 1.05f },
        };

        static float Yaw(Vector2 d) => Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;

        static LaneGraphData _g;

        // ---------------------------------------------------------------- build
        public static void Build() => Build(OldCity);

        /// <summary>Everything that differs between the two worlds; the rules (time formula, stars, coins, moods) are the same.</summary>
        sealed class World { public string graph, catalog, levelDir, levels, scene, report; public Plan[] plans; public bool flat; }
        static readonly World OldCity = new World { graph = GraphPath, catalog = "Assets/_Project/Resources/DestinationCatalog.asset", levelDir = LevelDir, levels = $"{ResourcesDir}/LevelCatalog.asset", scene = ScenePath, report = "Logs/levels.txt", plans = Plans, flat = true };

        static void Build(World w)
        {
            _g = AssetDatabase.LoadAssetAtPath<LaneGraphData>(w.graph);
            if (_g == null) { Debug.LogError("[RealDrive] Lane graph missing: " + w.graph); return; }
            _g.Prepare();
            Directory.CreateDirectory(w.levelDir); Directory.CreateDirectory(ResourcesDir); Directory.CreateDirectory(Path.GetDirectoryName(MaterialPath));

            string msPath = $"{ResourcesDir}/MoodSettings.asset";
            var settings = AssetDatabase.LoadAssetAtPath<MoodSettings>(msPath);
            if (settings == null) { settings = ScriptableObject.CreateInstance<MoodSettings>(); AssetDatabase.CreateAsset(settings, msPath); }

            var dest = AssetDatabase.LoadAssetAtPath<RealDrive.World.DestinationCatalog>(w.catalog);
            if (dest == null) { Debug.LogError("[RealDrive] DestinationCatalog missing: generate the map first"); return; }
            var planner = new RealDrive.Navigation.RoutePlanner(_g);
            var navRoute = new RealDrive.Navigation.NavRoute();
            var sb = new StringBuilder();
            var defs = new List<LevelDefinition>();

            for (int i = 0; i < w.plans.Length; i++)
            {
                var plan = w.plans[i];
                string id = $"level_{i + 1:00}";
                string path = $"{w.levelDir}/Level_{i + 1:00}.asset";
                var def = AssetDatabase.LoadAssetAtPath<LevelDefinition>(path);
                if (def == null) { def = ScriptableObject.CreateInstance<LevelDefinition>(); AssetDatabase.CreateAsset(def, path); }
                var fresh = ScriptableObject.CreateInstance<LevelDefinition>(); EditorUtility.CopySerialized(fresh, def); UnityEngine.Object.DestroyImmediate(fresh);

                var trips = new TripDefinition[plan.trips.Length];
                var line = new StringBuilder();
                Vector2 pos = default, fwd = default; bool failed = false;
                for (int t = 0; t < trips.Length; t++)
                {
                    var parts = plan.trips[t].Split('>');
                    if (!dest.TryFind(parts[0], out var pk) || !dest.TryFind(parts[1], out var dr)) { sb.AppendLine($"FAILED {id}: unknown destination in '{plan.trips[t]}'"); failed = true; break; }
                    Vector2 pu = new Vector2(pk.drop.x, pk.drop.z), dp = new Vector2(dr.drop.x, dr.drop.z);
                    Vector2 puDir = new Vector2(Mathf.Sin(pk.heading * Mathf.Deg2Rad), Mathf.Cos(pk.heading * Mathf.Deg2Rad));
                    Vector2 drDir = new Vector2(Mathf.Sin(dr.heading * Mathf.Deg2Rad), Mathf.Cos(dr.heading * Mathf.Deg2Rad));
                    if (t == 0) { pos = pu - puDir * 40f; fwd = puDir; if (!w.flat) { float yaw = pk.heading; StartOnLane(ref pos, ref yaw); fwd = new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad)); } }       // the car starts 40 m before the first pickup, on its lane
                    float len = 0f;
                    if (!planner.Plan(pos, fwd, pu, navRoute)) { sb.AppendLine($"FAILED {id}: no route {pos} -> {parts[0]}"); failed = true; break; }
                    len += navRoute.Length;
                    if (!planner.Plan(pu, puDir, dp, navRoute)) { sb.AppendLine($"FAILED {id}: no route {parts[0]} -> {parts[1]}"); failed = true; break; }
                    len += navRoute.Length;
                    trips[t] = new TripDefinition
                    {
                        pickup = new Vector3(pu.x, w.flat ? 0.04f : pk.drop.y, pu.y), drop = new Vector3(dp.x, w.flat ? 0.04f : dr.drop.y, dp.y), pickupHeading = pk.heading, routeLength = len,
                        pickupId = pk.id, destinationId = dr.id, destinationName = dr.displayName,
                        timeLimit = Mathf.Max(40f, Mathf.Ceil(len / settings.limitSpeed * (plan.margin > 0f ? plan.margin : settings.limitMargin) / 5f) * 5f)
                    };
                    line.Append($" [trip {t + 1}: {pk.displayName} ({pu.x:0},{pu.y:0}) -> {dr.displayName} ({dp.x:0},{dp.y:0}) route {len:0} m, straight {Vector2.Distance(pu, dp):0} m, limit {trips[t].timeLimit:0}s]");
                    pos = dp; fwd = drDir;
                }
                if (failed) continue;
                Vector2 first = new Vector2(trips[0].pickup.x, trips[0].pickup.z);
                Vector2 fd = new Vector2(Mathf.Sin(trips[0].pickupHeading * Mathf.Deg2Rad), Mathf.Cos(trips[0].pickupHeading * Mathf.Deg2Rad));
                Vector2 startPos = first - fd * 40f; float startYaw = trips[0].pickupHeading;

                def.levelId = id; def.title = plan.title;
                float startY = w.flat ? 0.04f : StartOnLane(ref startPos, ref startYaw);   // moves startPos on to the lane, so before it is read
                def.startPosition = new Vector3(startPos.x, startY, startPos.y); def.startHeading = startYaw;
                def.startHour = plan.hour; def.trafficDensity = plan.density; def.trafficShare = plan.share > 0f ? plan.share : 1f;
                def.coinsPerStar = 40 + i * 10; def.moodBonus = 5 + i;
                def.unlockRequiresLevelId = i == 0 ? "" : $"level_{i:00}";
                def.carRestriction = "";   // PROMPT_82: every level uses the car chosen in the Garage
                def.description = trips.Length == 1 ? $"Pick up the passenger at {trips[0].pickupId} and take them to {trips[0].destinationName}. Keep them happy." : $"{trips.Length} passengers in a row. Each one starts happy; crashes and rough driving make them angry.";
                def.trips = trips;
                EditorUtility.SetDirty(def);
                defs.Add(def);
                sb.AppendLine($"OK {id} '{plan.title}': {trips.Length} passenger(s), start ({startPos.x:0},{startPos.y:0}) hdg {def.startHeading:0}, hour {plan.hour:0.0}, traffic {plan.density:0.00}, car '{plan.car}',{line}");
            }

            string catPath = w.levels;
            var cat = AssetDatabase.LoadAssetAtPath<LevelCatalog>(catPath);
            if (cat == null) { cat = ScriptableObject.CreateInstance<LevelCatalog>(); AssetDatabase.CreateAsset(cat, catPath); }
            cat.levels = defs.ToArray(); EditorUtility.SetDirty(cat);
            EditorUtility.SetDirty(settings);
            var mat = MarkerMaterial();
            AssetDatabase.SaveAssets();
            sb.Insert(0, $"LEVELS: {defs.Count}/{w.plans.Length} built\n");
            File.WriteAllText(w.report, sb.ToString());
            Debug.Log("[RealDrive] " + sb);
            Wire(mat, w.scene);
        }

        /// <summary>The start of a level on a road that bends: the nearest lane point that runs in the same direction; returns its height.</summary>
        static float StartOnLane(ref Vector2 p, ref float yaw)
        {
            Vector2 dir = new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad)), at = p; float best = float.MaxValue, h = 0f;
            foreach (var l in _g.lanes) for (float s = 0f; s <= l.Length; s += 1f) { if (l.isConnector || Vector2.Dot(l.DirectionAt(s), dir) < 0.5f) continue; Vector2 q = l.PointAt(s); float d = (q - p).sqrMagnitude; if (d < best) { best = d; at = q; h = l.HeightAt(s); yaw = Yaw(l.DirectionAt(s)); } }
            p = at; return h;
        }

        /// <summary>PROMPT_55: the levels of World_MegaCity (places of the city pack), same rules as the first city.</summary>
        public static void BuildMegaCity()
        {
            Matrix("Assets/_Project/Resources/DestinationCatalog_MegaCity.asset", MegaCityRoads.GraphPath);
            Build(new World { graph = MegaCityRoads.GraphPath, catalog = "Assets/_Project/Resources/DestinationCatalog_MegaCity.asset", levelDir = "Assets/_Project/Data/LevelsMegaCity", levels = $"{ResourcesDir}/LevelCatalog_MegaCity.asset", scene = MegaCityBuilder.ScenePath, report = "Logs/levels_megacity.txt", plans = MegaPlans });
        }

        /// <summary>Route length from every place to every other place (Logs/p55_matrix.txt).</summary>
        static void Matrix(string catalog, string graph)
        {
            var g = AssetDatabase.LoadAssetAtPath<LaneGraphData>(graph); g.Prepare(); var e = AssetDatabase.LoadAssetAtPath<RealDrive.World.DestinationCatalog>(catalog).entries; var planner = new RealDrive.Navigation.RoutePlanner(g); var nav = new RealDrive.Navigation.NavRoute(); var sb = new StringBuilder();
            foreach (var a in e) { sb.Append(a.id); var dir = new Vector2(Mathf.Sin(a.heading * Mathf.Deg2Rad), Mathf.Cos(a.heading * Mathf.Deg2Rad)); foreach (var b in e) sb.Append(' ').Append(a.id == b.id ? "0" : planner.Plan(new Vector2(a.drop.x, a.drop.z), dir, new Vector2(b.drop.x, b.drop.z), nav) ? nav.Length.ToString("0") : "-1"); sb.AppendLine(); }
            File.WriteAllText("Logs/p55_matrix.txt", sb.ToString());
        }

        // The same 20 levels (passengers, hours, traffic, margins) with the places of the city pack.
        static readonly Plan[] MegaPlans =
        {
            // 1-3 short trips in the east of downtown, 4-6 across the city, 7-9 two passengers, 10-12 the airport, junkyard and dockyard
            new Plan("Morning Fare", 10f, 0.10f, "", "showroom>monument") { share = 0.6f },
            new Plan("Doctor's Visit", 11f, 0.15f, "", "market>hospital"),
            new Plan("Back To School", 13f, 0.20f, "", "machine_depot>school") { share = 0.6f },
            new Plan("Truckers' Lunch", 14f, 0.30f, "", "refinery>truck_terminal"),
            new Plan("Home From The Zoo", 15.5f, 0.35f, "", "zoo>neighbourhood"),
            new Plan("Lost Property", 16.5f, 0.40f, "", "electronics>police"),
            new Plan("Building Works", 18f, 0.50f, "", "old_town>materials_depot", "workshop>warehouse"),
            new Plan("Sunset Shift", 19f, 0.55f, "duke_muscle", "clock_tower>recycling", "bus_terminal>market"),
            new Plan("Dusk Doubles", 20f, 0.60f, "", "police>stadium", "school>mall"),
            new Plan("Night Flight", 21f, 0.70f, "", "fuel>materials_depot", "workshop>junkyard", "railway>airport"),
            new Plan("Late Shift", 22f, 0.75f, "", "stadium>refinery", "workshop>clock_tower", "dockyard>old_town"),
            new Plan("Last Call", 23.5f, 0.80f, "", "airport>warehouse", "recycling>dockyard", "railway>market"),
            new Plan("Early Orders", 8f, 0.80f, "", "warehouse_2>showroom", "wash>electronics", "junkyard>fire_station") { margin = 1.20f },
            new Plan("Downtown Rush", 17.5f, 0.80f, "", "wash>zoo", "monument>electronics", "hotel>police") { margin = 1.18f },
            new Plan("Runway Dawn", 6.5f, 0.80f, "", "machine_depot>neighbourhood", "police>recycling", "truck_terminal>airport") { margin = 1.16f },
            new Plan("Night Shift", 22.5f, 0.80f, "", "fuel_3>refinery", "fuel_2>junkyard", "dockyard>hospital") { margin = 1.14f },
            new Plan("First Train", 7f, 0.80f, "", "bus_terminal_2>machine_depot", "fuel_2>railway", "hotel>mall") { margin = 1.12f },
            new Plan("City Circuit", 13f, 0.80f, "", "dockyard>fire_station", "monument>truck_terminal", "hotel>neighbourhood") { margin = 1.10f },
            new Plan("Midnight Run", 0f, 0.80f, "", "warehouse_2>zoo", "monument>airport", "clock_tower>wash") { margin = 1.075f },
            new Plan("Grand Tour", 19f, 0.80f, "", "hospital>junkyard", "bus_terminal>workshop", "airport>hotel") { margin = 1.05f },
        };

        /// <summary>PROMPT_35 analysis: route length and straight distance for every (pickup stop -> destination) pair and every (destination -> pickup stop) approach. Writes Logs/level_matrix35.txt. Batch: -executeMethod RealDrive.EditorTools.LevelBuilder.AnalyseBatch</summary>
        public static void AnalyseBatch()
        {
            try
            {
                _g = AssetDatabase.LoadAssetAtPath<LaneGraphData>(GraphPath); _g.Prepare();
                var dest = AssetDatabase.LoadAssetAtPath<RealDrive.World.DestinationCatalog>("Assets/_Project/Resources/DestinationCatalog.asset");
                var planner = new RealDrive.Navigation.RoutePlanner(_g); var nav = new RealDrive.Navigation.NavRoute();
                var sb = new StringBuilder();
                var pickups = new List<RealDrive.World.DestinationEntry>(); var lands = new List<RealDrive.World.DestinationEntry>();
                foreach (var e in dest.entries) { if (e.id.StartsWith("pk_")) pickups.Add(e); else lands.Add(e); }
                sb.AppendLine("LEG pickup -> destination: route m / straight m / ratio");
                foreach (var p in pickups)
                {
                    sb.Append($"{p.id,-18}");
                    foreach (var d in lands)
                    {
                        Vector2 pu = new Vector2(p.drop.x, p.drop.z), dp = new Vector2(d.drop.x, d.drop.z);
                        Vector2 dir = new Vector2(Mathf.Sin(p.heading * Mathf.Deg2Rad), Mathf.Cos(p.heading * Mathf.Deg2Rad));
                        float len = planner.Plan(pu, dir, dp, nav) ? nav.Length : -1f; float st = Vector2.Distance(pu, dp);
                        sb.Append($" | {d.id,-8} {len,5:0}/{st,4:0}={(len / Mathf.Max(st, 1f)),4:0.00}");
                    }
                    sb.AppendLine();
                }
                sb.AppendLine("\nAPPROACH destination -> pickup: route m / straight m / ratio");
                foreach (var d in lands)
                {
                    sb.Append($"{d.id,-18}");
                    foreach (var p in pickups)
                    {
                        Vector2 pu = new Vector2(p.drop.x, p.drop.z), dp = new Vector2(d.drop.x, d.drop.z);
                        Vector2 dir = new Vector2(Mathf.Sin(d.heading * Mathf.Deg2Rad), Mathf.Cos(d.heading * Mathf.Deg2Rad));
                        float len = planner.Plan(dp, dir, pu, nav) ? nav.Length : -1f; float st = Vector2.Distance(pu, dp);
                        sb.Append($" | {p.id.Substring(3),-12} {len,5:0}/{st,4:0}={(len / Mathf.Max(st, 1f)),4:0.00}");
                    }
                    sb.AppendLine();
                }
                File.WriteAllText("Logs/level_matrix35.txt", sb.ToString());
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogError("[RealDrive] Analyse failed: " + e); EditorApplication.Exit(1); }
        }

        static Material MarkerMaterial()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(m, MaterialPath); }
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.SetFloat("_Cull", 0f);
            m.SetFloat("_SrcBlend", 5f); m.SetFloat("_DstBlend", 10f); m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000;
            m.SetColor("_BaseColor", new Color(1f, 0.85f, 0.15f, 0.5f));
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material GuidanceMaterial(string name, Color color)
        {
            string path = $"Assets/_Project/Materials/Levels/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(m, path); }
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f); m.SetFloat("_Cull", 0f);
            m.SetFloat("_SrcBlend", 5f); m.SetFloat("_DstBlend", 10f); m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = 3000 + (name == "Route_Ribbon" ? 1 : 2);
            m.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Wire(Material mat, string scenePath)
        {
            if (!File.Exists(scenePath)) return;
            var active = EditorSceneManager.GetActiveScene();
            var scene = active.path == scenePath ? active : EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var spawner = UnityEngine.Object.FindAnyObjectByType<PlayerCarSpawner>();
            var lm = UnityEngine.Object.FindAnyObjectByType<LevelManager>();
            if (lm == null) lm = new GameObject("LevelManager").AddComponent<LevelManager>();
            var marker = lm.GetComponent<MissionMarker>();
            if (marker == null) marker = lm.gameObject.AddComponent<MissionMarker>();
            marker.Configure(mat);
            lm.Configure(spawner, marker);
            var guide = lm.GetComponent<RouteGuidance>();
            if (guide == null) guide = lm.gameObject.AddComponent<RouteGuidance>();
            guide.Configure(GuidanceMaterial("Route_Ribbon", new Color(0.3f, 0.85f, 1f, 0.75f)), GuidanceMaterial("Turn_Arrow", new Color(0.3f, 1f, 0.5f, 0.7f)));
            EditorUtility.SetDirty(guide);
            EditorUtility.SetDirty(lm); EditorUtility.SetDirty(marker);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[RealDrive] {scene.name} wired: LevelManager + MissionMarker.");
        }
    }
}

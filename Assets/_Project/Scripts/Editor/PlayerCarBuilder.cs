using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RealDrive.CameraSystem;
using RealDrive.Gameplay;
using RealDrive.Traffic;
using RealDrive.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Builds one drivable player prefab per usable car model. The visuals come from the traffic prefab of the same car (built by TrafficCarBuilder: merged
    /// Paint/Body/Glass/Lights meshes, 4 separate wheel meshes centred on their pivots, origin over the middle of the wheels, wheels at y = 0, scale 1, the model's own
    /// textures). The physics side is the existing PlayerCar prefab (VehicleController, lights, audio, impact sensor, effects, camera anchors) with its placeholder
    /// box body replaced: WheelColliders at the wheel centres, body colliders from the body bounds, a CarDefinition from the CrashDrive spec table.
    /// Menu: Real Drive > Vehicles > Build player cars. Flag: Logs/rd_player_cars.flag. Report: Logs/player_cars.txt.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayerCarBuilder
    {
        public const string TemplatePath = "Assets/_Project/Prefabs/PlayerCar.prefab";
        public const string OutDir = "Assets/_Project/Prefabs/PlayerCars";
        public const string DefinitionDir = "Assets/_Project/Data/Vehicles/Cars";
        public const string ReportPath = "Logs/player_cars.txt";
        public const string DefaultCarId = "urban";
        public const int MaxDrawCalls = 25;       // informational budget for the player car (a car over it is still built and flagged)
        public const int MaxTriangles = 40000;    // informational budget for the player car
        const string ScenePath = "Assets/_Project/Scenes/World_Test.unity";
        const string MaterialDir = "Assets/_Project/Materials/Vehicle";

        // Data from CrashDrive's NewCarImporter.Specs (read only): id, display name, top speed km/h, mass kg, torque (CrashDrive units), grip, paint colour.
        struct Spec
        {
            public string id, name; public float speed, mass, torque, grip; public Color paint;
            public Spec(string id, string name, float speed, float mass, float torque, float grip, float r, float g, float b)
            { this.id = id; this.name = name; this.speed = speed; this.mass = mass; this.torque = torque; this.grip = grip; paint = new Color(r, g, b); }
        }

        static readonly Spec[] Specs =
        {
            new Spec("apex_gt", "Apex GT", 260, 1300, 820, 1.1f, 0.80f, 0.06f, 0.06f),
            new Spec("strada_s", "Strada S", 250, 1250, 800, 1.05f, 0.93f, 0.93f, 0.93f),
            new Spec("canyon_rod", "Canyon Rod", 220, 1400, 760, 1f, 0.10f, 0.55f, 0.18f),
            new Spec("carter_sedan", "Carter", 180, 1600, 600, 1f, 0.20f, 0.22f, 0.25f),
            new Spec("casini_cl", "Casini", 200, 1200, 650, 1f, 0.95f, 0.80f, 0.08f),
            new Spec("patrol_73", "Patrol 73", 210, 1650, 720, 1f, 0.93f, 0.93f, 0.93f),
            new Spec("cheetah", "Cheetah", 270, 1350, 880, 1.1f, 0.95f, 0.45f, 0.05f),
            new Spec("duke_muscle", "Duke", 240, 1650, 950, 1f, 0.08f, 0.25f, 0.85f),
            new Spec("duntov_cr", "Duntov", 230, 1300, 800, 1f, 0.05f, 0.58f, 0.58f),
            new Spec("triello", "Triello", 200, 1500, 700, 1f, 0.95f, 0.80f, 0.08f),
            new Spec("exterminator", "Exterminator", 270, 1500, 950, 1.05f, 0.03f, 0.03f, 0.04f),
            new Spec("turbo_90", "Turbo 90", 290, 1300, 950, 1.1f, 0.80f, 0.06f, 0.06f),
            new Spec("gallo_sport", "Gallo Sport", 260, 1250, 850, 1.15f, 0.08f, 0.25f, 0.85f),
            new Spec("lasley_gt", "Lasley", 220, 1400, 800, 1f, 0.45f, 0.15f, 0.70f),
            new Spec("lightbody_pickup", "Lightbody Pickup", 170, 2100, 780, 1f, 0.74f, 0.76f, 0.78f),
            new Spec("lolita", "Lolita", 230, 1200, 700, 1f, 0.95f, 0.45f, 0.70f),
            new Spec("murphy_sp", "Murphy SP", 220, 1700, 780, 1f, 0.03f, 0.03f, 0.04f),
            new Spec("murphy_cruiser", "Murphy Cruiser", 200, 1700, 720, 1f, 0.93f, 0.93f, 0.93f),
            new Spec("nevada", "Nevada Special", 230, 1550, 820, 1f, 0.95f, 0.45f, 0.05f),
            new Spec("nfr_90", "NFR 90", 260, 1450, 900, 1.05f, 0.80f, 0.06f, 0.06f),
            new Spec("phoenix", "Phoenix", 240, 1350, 800, 1f, 0.20f, 0.22f, 0.25f),
            new Spec("phoenix_retro", "Phoenix Retro", 230, 1350, 780, 1f, 0.10f, 0.55f, 0.18f),
            new Spec("roadster", "Roadster", 250, 1400, 820, 1.05f, 0.74f, 0.76f, 0.78f),
            new Spec("saba_v12", "Saba V12", 320, 1450, 1100, 1.15f, 0.80f, 0.06f, 0.06f),
            new Spec("sanremo", "Sanremo", 210, 1250, 700, 1f, 0.05f, 0.58f, 0.58f),
            new Spec("stinger", "Hornet", 280, 1400, 900, 1.1f, 0.95f, 0.80f, 0.08f),
            new Spec("thunderbolt", "Thunderbolt", 290, 1550, 980, 1.1f, 0.08f, 0.25f, 0.85f),
            new Spec("tipo_400", "Tipo 400", 200, 1300, 650, 1f, 0.80f, 0.06f, 0.06f),
            new Spec("tozzo", "Tozzo", 250, 1150, 800, 1.1f, 0.45f, 0.15f, 0.70f),
            new Spec("interceptor", "Interceptor", 240, 1600, 820, 1f, 0.03f, 0.03f, 0.04f),
            new Spec("trinity", "Trinity", 230, 1500, 780, 1f, 0.74f, 0.76f, 0.78f),
            new Spec("enforcer", "Enforcer", 200, 1450, 700, 1f, 0.93f, 0.93f, 0.93f),
            new Spec("urban", "Urban", 170, 1250, 560, 1f, 0.95f, 0.45f, 0.05f),
        };

        /// <summary>Paint colour of a car (CrashDrive spec table), so the prefab is coloured without any runtime tint.</summary>
        public static Color PaintColour(string id)
        {
            foreach (var s in Specs) if (s.id == id) return s.paint;
            return new Color(0.8f, 0.8f, 0.8f);
        }

        /// <summary>The spec table for the garage catalog: id, name, top speed km/h, mass kg, torque, grip.</summary>
        public static IEnumerable<(string id, string name, float speed, float mass, float torque, float grip)> CatalogSpecs()
        {
            foreach (var s in Specs) yield return (s.id, s.name, s.speed, s.mass, s.torque, s.grip);
        }

        static double _next;
        static PlayerCarBuilder() { EditorApplication.update += Poll; }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < _next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            _next = EditorApplication.timeSinceStartup + 2.0;
            const string flag = "Logs/rd_player_cars.flag";
            if (!File.Exists(flag)) return;
            File.Delete(flag);
            try { Run(); } catch (Exception e) { Debug.LogError("[RealDrive] Player car build failed: " + e); }
        }

        [MenuItem("Real Drive/Vehicles/Build player cars")]
        static void MenuBuild() => Run();

        public static void Run()
        {
            if (!File.Exists(TemplatePath)) { Debug.LogError("[RealDrive] PlayerCar.prefab (physics template) missing; run Real Drive > Build Vehicle Assets."); return; }
            if (Directory.GetFiles(TrafficCarBuilder.PrefabDir, "*.prefab").Length == 0) TrafficCarBuilder.Run(false);
            Directory.CreateDirectory(OutDir); Directory.CreateDirectory(DefinitionDir); Directory.CreateDirectory(MaterialDir);

            var template = AssetDatabase.LoadAssetAtPath<GameObject>(TemplatePath);
            var reverseMat = ReverseLampMaterial();
            var sb = new StringBuilder();
            var built = new List<VehicleController>();
            int okCount = 0, total = 0;
            var results = new List<string>();
            foreach (var spec in Specs)
            {
                total++;
                string trafficPath = $"{TrafficCarBuilder.PrefabDir}/{spec.id}.prefab";
                string outPath = $"{OutDir}/{spec.id}.prefab";
                var traffic = AssetDatabase.LoadAssetAtPath<GameObject>(trafficPath);
                if (traffic == null)
                {
                    results.Add($"SKIP {spec.id,-17} no traffic prefab (model skipped by TrafficCarBuilder: too many triangles or wheel nodes not found); see Logs/traffic_cars.txt");
                    if (File.Exists(outPath)) AssetDatabase.DeleteAsset(outPath);
                    continue;
                }
                try
                {
                    string why = Build(spec, template, traffic, reverseMat, outPath, out string line, out VehicleController prefab);
                    if (why != null)
                    {
                        results.Add($"SKIP {spec.id,-17} {why}");
                        if (File.Exists(outPath)) AssetDatabase.DeleteAsset(outPath);
                        continue;
                    }
                    results.Add("OK   " + line);
                    built.Add(prefab); okCount++;
                }
                catch (Exception e) { results.Add($"SKIP {spec.id,-17} exception: {e.Message}"); }
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            sb.AppendLine($"PLAYER CARS: {okCount}/{total} built");
            foreach (var r in results) sb.AppendLine(r);
            File.WriteAllText(ReportPath, sb.ToString());
            Debug.Log("[RealDrive] " + sb);
            WireWorldTest();
        }

        static Material ReverseLampMaterial()
        {
            string path = $"{MaterialDir}/Player_ReverseLamp.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", new Color(0.85f, 0.86f, 0.88f));
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(2.5f, 2.5f, 2.4f));
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(m);
            return m;
        }

        static PhysicsMaterial BodyPhysics()
        {
            string path = "Assets/_Project/Materials/Vehicle/PlayerCar_Body.asset";
            var pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (pm != null) return pm;
            pm = new PhysicsMaterial("PlayerCar_Body") { dynamicFriction = 0.1f, staticFriction = 0.1f, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Minimum };
            AssetDatabase.CreateAsset(pm, path);
            return pm;
        }

        // ------------------------------------------------------------------ one car

        /// <summary>Returns null on success, else the reason the car was skipped.</summary>
        static string Build(Spec spec, GameObject template, GameObject trafficPrefab, Material reverseMat, string outPath, out string line, out VehicleController prefabOut)
        {
            line = null; prefabOut = null;
            var traffic = UnityEngine.Object.Instantiate(trafficPrefab);
            var root = UnityEngine.Object.Instantiate(template);
            try
            {
                var tm = traffic.GetComponent<TrafficCarModel>();
                if (tm == null || tm.wheels.Length != 4) return "traffic prefab has no model data / 4 wheels";
                root.name = spec.id;

                // 1. placeholder box body, lights, wheels and colliders of the template go; components (controller, audio, effects, impact sensor) and camera anchors stay
                foreach (var n in new[] { "PLACEHOLDER_Body", "Lights", "WheelColliders", "Wheels" })
                {
                    var t = root.transform.Find(n);
                    if (t != null) UnityEngine.Object.DestroyImmediate(t.gameObject);
                }

                // 2. visuals: move the merged model parts from the traffic prefab
                var model = new GameObject("Model").transform; model.SetParent(root.transform, false);
                var wheelsGroup = new GameObject("Wheels").transform; wheelsGroup.SetParent(root.transform, false);
                var pivots = new Transform[4];
                for (int i = 0; i < 4; i++) { pivots[i] = tm.wheels[i].pivot; pivots[i].SetParent(wheelsGroup, true); }
                Renderer paint = tm.paint, head = tm.headLights, brake = tm.brakeLights;
                var parts = new List<Transform>();
                foreach (Transform c in traffic.transform) if (c.name != "Lod1" && c.name != "Lod2") parts.Add(c);   // the player car always uses the full model (PROMPT_35 LOD meshes stay on traffic)
                foreach (var c in parts) c.SetParent(model, true);

                // body bounds from the merged meshes (model space = root space)
                var bounds = new Bounds(); bool any = false;
                foreach (var mr in model.GetComponentsInChildren<MeshRenderer>())
                {
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var b = mf.sharedMesh.bounds;
                    if (!any) { bounds = b; any = true; } else bounds.Encapsulate(b);
                }
                if (!any) return "no body meshes";
                float length = bounds.size.z, width = Mathf.Max(bounds.size.x, tm.width), height = bounds.max.y;
                float radiusSum = 0f; foreach (var w in tm.wheels) radiusSum += w.radius;
                float wheelRadius = radiusSum / 4f;
                float wheelBase = Mathf.Abs((pivots[0].localPosition.z + pivots[1].localPosition.z) * 0.5f - (pivots[2].localPosition.z + pivots[3].localPosition.z) * 0.5f);

                // 3. CarDefinition from the spec table
                var def = BuildDefinition(spec, wheelRadius, height);

                // 4. WheelColliders at the wheel centres (origin = top of the suspension travel)
                var colRoot = new GameObject("WheelColliders").transform; colRoot.SetParent(root.transform, false);
                var slots = new WheelSlot[4];
                string[] names = { "FL", "FR", "RL", "RR" };
                for (int i = 0; i < 4; i++)
                {
                    var wp = pivots[i].localPosition;
                    var go = new GameObject("WC_" + names[i]); go.transform.SetParent(colRoot, false);
                    // at rest the loaded spring sits ~0.12 of the travel below the origin (see Phase 10 notes), so the origin is that far above the wheel centre
                    go.transform.localPosition = new Vector3(wp.x, wp.y + def.suspensionTravel * 0.12f, wp.z);
                    var wc = go.AddComponent<WheelCollider>();
                    wc.radius = def.wheelRadius; wc.suspensionDistance = def.suspensionTravel; wc.mass = def.wheelMass;
                    pivots[i].name = "Wheel_" + names[i];
                    slots[i] = new WheelSlot { position = (WheelPosition)i, collider = wc, visual = pivots[i] };
                }
                var controller = root.GetComponent<VehicleController>();
                controller.Configure(def, slots);
                var rb = root.GetComponent<Rigidbody>(); rb.mass = def.mass;

                // 5. body colliders from the body bounds: lower body + narrower cabin
                var phys = BodyPhysics();
                var colBody = new GameObject("BodyColliders").transform; colBody.SetParent(root.transform, false);
                float chassisTop = Mathf.Max(0.55f, bounds.max.y * 0.62f), chassisBottom = 0.3f;
                var ch = colBody.gameObject.AddComponent<BoxCollider>();
                ch.size = new Vector3(bounds.size.x * 0.94f, chassisTop - chassisBottom, bounds.size.z * 0.97f);
                ch.center = new Vector3(bounds.center.x, (chassisTop + chassisBottom) * 0.5f, bounds.center.z); ch.sharedMaterial = phys;
                var cabinGo = new GameObject("Cabin"); cabinGo.transform.SetParent(colBody, false);
                var cb = cabinGo.AddComponent<BoxCollider>();
                float cabinH = Mathf.Max(0.2f, bounds.max.y * 0.97f - chassisTop);
                cb.size = new Vector3(bounds.size.x * 0.8f, cabinH, bounds.size.z * 0.5f);
                cb.center = new Vector3(bounds.center.x, chassisTop + cabinH * 0.5f, bounds.center.z - bounds.size.z * 0.05f); cb.sharedMaterial = phys;

                // 6. lights: the model's own lens meshes (emission through a property block) + two real spot lights + two small reverse lamps
                var lights = new GameObject("Lights").transform; lights.SetParent(root.transform, false);
                var spots = new List<Light>();
                Bounds hb = head != null ? head.GetComponent<MeshFilter>().sharedMesh.bounds : new Bounds(new Vector3(0f, height * 0.5f, length * 0.5f), new Vector3(width * 0.8f, 0.2f, 0.1f));
                float hx = Mathf.Clamp(hb.extents.x * 0.8f, 0.3f, width * 0.32f);
                foreach (int side in new[] { -1, 1 })
                {
                    var anchor = new GameObject(side < 0 ? "Anchor_Headlight_L" : "Anchor_Headlight_R").transform; anchor.SetParent(lights, false);
                    anchor.localPosition = new Vector3(side * hx, hb.center.y, hb.max.z);
                    anchor.localRotation = Quaternion.Euler(2f, 0f, 0f);
                    var spot = new GameObject("Spot").AddComponent<Light>(); spot.transform.SetParent(anchor, false);
                    spot.type = LightType.Spot; spot.range = 50f; spot.spotAngle = 70f; spot.innerSpotAngle = 35f; spot.intensity = 25f; spot.shadows = LightShadows.None; spot.enabled = false;
                    spots.Add(spot);
                }
                Bounds tb = brake != null ? brake.GetComponent<MeshFilter>().sharedMesh.bounds : new Bounds(new Vector3(0f, height * 0.5f, -length * 0.5f), new Vector3(width * 0.8f, 0.2f, 0.1f));
                var reverse = MakeReverseLamps(model, tb, reverseMat, spec.id);
                var lv = root.GetComponent<VehicleLights>();
                lv.Configure(
                    new LightGroup { renderers = head != null ? new[] { head } : new Renderer[0], emissive = true, emissionOn = new Color(1.9f, 1.8f, 1.4f), emissionOff = Color.black, tintBase = true, baseOn = new Color(1f, 0.95f, 0.8f), baseDim = new Color(0.8f, 0.84f, 0.88f), baseOff = new Color(0.8f, 0.84f, 0.88f), lights = spots.ToArray() },
                    new LightGroup { renderers = brake != null ? new[] { brake } : new Renderer[0], emissive = true, emissionOn = CarLampLogic.LensBrake, emissionDim = CarLampLogic.LensTail, emissionOff = Color.black, tintBase = true, baseOn = new Color(1f, 0.12f, 0.07f), baseDim = new Color(0.78f, 0.04f, 0.03f), baseOff = new Color(0.5f, 0.03f, 0.03f) },
                    new LightGroup { renderers = new[] { reverse }, toggleRenderers = true },
                    new LightGroup(), new LightGroup());   // no indicator geometry on the model yet (HUD indicators only)

                // 7. camera anchors scaled to the body (the template anchors fit the old 4.2 m box)
                var anchors = root.transform.Find("CameraAnchors");
                if (anchors != null)
                {
                    var hood = anchors.Find("CameraAnchor_Hood"); if (hood != null) hood.localPosition = new Vector3(0f, bounds.max.y * 0.75f, length * 0.2f);
                    var cockpit = anchors.Find("CameraAnchor_Cockpit"); if (cockpit != null) cockpit.localPosition = new Vector3(0f, bounds.max.y * 0.68f, -length * 0.03f);
                }

                // 8. info + paint
                var info = root.AddComponent<PlayerCarInfo>();
                info.modelId = spec.id; info.displayName = spec.name; info.length = length; info.width = width; info.height = height; info.wheelBase = wheelBase;
                info.paint = paint; info.paintColour = spec.paint;
                int draws = 0; foreach (var r in root.GetComponentsInChildren<Renderer>(true)) draws += Mathf.Max(1, r.sharedMaterials.Length);
                info.drawCalls = draws; info.triangles = tm.triangles + 4;
                string flags = (info.triangles > MaxTriangles ? " OVER the 40k triangle budget" : "") + (draws > MaxDrawCalls ? " OVER the 25 draw budget" : "");
                // Paint tint is applied by PlayerCarInfo at runtime; the traffic model's own data component is not needed here.
                OriginalCarParts.Apply(root, spec.id);   // PROMPT_80: the model's own lamps, interior and wheel

                var saved = PrefabUtility.SaveAsPrefabAsset(root, outPath);
                prefabOut = saved.GetComponent<VehicleController>();
                line = $"{spec.id,-17} {info.triangles,6} tris, {draws,2} draws, {length:0.00} x {width:0.00} x {height:0.00} m, wheel r {wheelRadius:0.000}, mass {def.mass:0}, top {spec.speed:0} km/h (gear-limited target), top gear {def.gearRatios[def.gearRatios.Length - 1]:0.00}{flags}";
                return null;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(traffic);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static Renderer MakeReverseLamps(Transform parent, Bounds tail, Material mat, string id)
        {
            // PLACEHOLDER lamps: the source models have no reverse light geometry. Two small white quads just behind the tail lens, shown only in reverse.
            float x = Mathf.Clamp(tail.extents.x * 0.55f, 0.25f, 0.8f), y = tail.center.y, z = tail.min.z - 0.012f, w = 0.07f, h = 0.035f;
            var verts = new List<Vector3>(); var tris = new List<int>(); var norms = new List<Vector3>();
            foreach (int side in new[] { -1, 1 })
            {
                int o = verts.Count;
                verts.Add(new Vector3(side * x - w, y - h, z)); verts.Add(new Vector3(side * x - w, y + h, z));
                verts.Add(new Vector3(side * x + w, y + h, z)); verts.Add(new Vector3(side * x + w, y - h, z));
                for (int i = 0; i < 4; i++) norms.Add(Vector3.back);
                tris.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 });
            }
            var mesh = new Mesh { name = "PlayerReverseLamps" };
            mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetTriangles(tris, 0);
            string path = $"{TrafficCarBuilder.MeshDir}/{id}_ReverseLamps.asset";
            if (File.Exists(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject("PLACEHOLDER_ReverseLamps"); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.enabled = false;
            return mr;
        }

        // ------------------------------------------------------------------ CarDefinition

        /// <summary>Spec table values drive the car: mass and grip directly; torque scaled so the Apex GT (820) equals our Sport GT (390 Nm); gearing so the top gear reaches
        /// the spec top speed at redline; suspension/brakes scaled with the mass. Everything else keeps the Sport GT handling data.</summary>
        static CarDefinition BuildDefinition(Spec spec, float wheelRadius, float height)
        {
            string path = $"{DefinitionDir}/{spec.id}.asset";
            var def = AssetDatabase.LoadAssetAtPath<CarDefinition>(path);
            if (def == null) { def = ScriptableObject.CreateInstance<CarDefinition>(); AssetDatabase.CreateAsset(def, path); }
            var d = ScriptableObject.CreateInstance<CarDefinition>();   // defaults = Sport GT
            EditorUtility.CopySerialized(d, def);
            UnityEngine.Object.DestroyImmediate(d);

            def.name = spec.id;
            def.displayName = spec.name;
            def.mass = spec.mass;
            float massK = spec.mass / 1300f;
            float torqueK = spec.torque * (390f / 820f) / 390f;
            def.torqueCurve = CarDefinition.BuildCurve(
                new[] { 900f, 1500f, 2500f, 3500f, 4500f, 5500f, 6500f, 7200f },
                new[] { 230f * torqueK, 285f * torqueK, 335f * torqueK, 370f * torqueK, 385f * torqueK, 390f * torqueK, 350f * torqueK, 300f * torqueK });
            def.wheelRadius = wheelRadius;

            // gearing: top gear at redline = spec top speed (+3 %), first gear 3.6, geometric in between
            float vTop = spec.speed / 3.6f * 1.03f;
            float topRatio = Mathf.Clamp(def.redlineRpm * 2f * Mathf.PI / 60f * wheelRadius / vTop / def.finalDrive, 0.55f, 1.5f);
            int n = def.gearRatios.Length;
            var gears = new float[n];
            for (int i = 0; i < n; i++) gears[i] = 3.6f * Mathf.Pow(topRatio / 3.6f, i / (float)(n - 1));
            def.gearRatios = gears;

            def.frontGrip = 1.05f * spec.grip; def.rearGrip = 1.0f * spec.grip;
            def.springRate = 38000f * massK; def.damperRate = 4200f * massK;
            def.antiRollFront = 6000f * massK; def.antiRollRear = 4000f * massK;
            def.maxBrakeTorque = 5200f * massK; def.handbrakeTorque = 3200f * massK; def.parkingHoldTorque = 400f * massK;
            def.dragArea = spec.speed >= 260f ? 0.62f : spec.speed >= 230f ? 0.7f : 0.8f;
            def.downforce = spec.speed >= 260f ? 0.45f : 0.35f;
            def.centerOfMass = new Vector3(0f, Mathf.Clamp(height * 0.32f, 0.32f, 0.5f), 0.05f);
            EditorUtility.SetDirty(def);
            return def;
        }

        // ------------------------------------------------------------------ scene

        static void WireWorldTest()
        {
            if (!File.Exists(ScenePath)) return;
            var active = EditorSceneManager.GetActiveScene();
            var scene = active.path == ScenePath ? active : EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var spawner = UnityEngine.Object.FindAnyObjectByType<PlayerCarSpawner>();
            if (spawner == null) { Debug.LogError("[RealDrive] World_Test has no PlayerCarSpawner."); return; }
            var list = new List<VehicleController>(); int def = 0;
            foreach (var spec in Specs)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>($"{OutDir}/{spec.id}.prefab");
                if (go == null) continue;
                if (spec.id == DefaultCarId) def = list.Count;
                list.Add(go.GetComponent<VehicleController>());
            }
            spawner.ConfigureCars(list.ToArray(), def);
            EditorUtility.SetDirty(spawner);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[RealDrive] World_Test spawner now has {list.Count} player cars, default '{DefaultCarId}' (index {def}).");
        }
    }
}

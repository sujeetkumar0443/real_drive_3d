using System.IO;
using RealDrive.CameraSystem;
using RealDrive.Core;
using RealDrive.Gameplay;
using RealDrive.Vehicles;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Builds the default Sport GT CarDefinition, the PLACEHOLDER "PlayerCar" prefab (box body + 4 wheels)
    /// and wires World_Test (spawner + chase camera). Menu: Real Drive > Build Vehicle Assets.
    /// Runs automatically once if the prefab is missing.
    /// </summary>
    public static class VehicleAssetBuilder
    {
        const string PrefabPath = "Assets/_Project/Prefabs/PlayerCar.prefab";
        const string DefinitionPath = "Assets/_Project/Data/Vehicles/SportGT.asset";
        const string MaterialDir = "Assets/_Project/Materials/Vehicle";
        const string ScenePath = "Assets/_Project/Scenes/World_Test.unity";

        // Placeholder dimensions (metres). Wheel collider origin = top of suspension travel.
        const float TrackHalf = 0.9f, FrontZ = 1.35f, RearZ = -1.3f, ColliderY = 0.44f, WheelY = 0.37f;

        [InitializeOnLoadMethod]
        static void AutoBuild()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
                if (!File.Exists(PrefabPath) || !File.Exists(DefinitionPath)) Build();
            };
        }

        [MenuItem("Real Drive/Build Vehicle Assets")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(ScenePath)) ProjectSceneBuilder.Build();

            Directory.CreateDirectory("Assets/_Project/Prefabs");
            Directory.CreateDirectory("Assets/_Project/Data/Vehicles");
            Directory.CreateDirectory(MaterialDir);

            var definition = GetOrCreateDefinition();
            var prefab = BuildPrefab(definition);
            WireWorldTest(prefab);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[RealDrive] Vehicle assets built: SportGT definition, PlayerCar prefab, World_Test wired.");
        }

        static CarDefinition GetOrCreateDefinition()
        {
            var def = AssetDatabase.LoadAssetAtPath<CarDefinition>(DefinitionPath);
            if (def != null) return def;
            def = ScriptableObject.CreateInstance<CarDefinition>();
            def.displayName = "Sport GT";
            AssetDatabase.CreateAsset(def, DefinitionPath);
            return def;
        }

        static Material Mat(string name, Color color, Color? emission = null)
        {
            string path = $"{MaterialDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static GameObject Box(string name, Transform parent, Vector3 localPos, Vector3 size, Material mat, bool keepCollider = false, PhysicsMaterial phys = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            var col = go.GetComponent<Collider>();
            if (!keepCollider) Object.DestroyImmediate(col);
            else if (phys != null) col.sharedMaterial = phys;
            return go;
        }

        static Transform Empty(string name, Transform parent, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }

        static PhysicsMaterial GetBodyPhysics()
        {
            string path = "Assets/_Project/Materials/Vehicle/PlayerCar_Body.asset";
            var pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (pm != null) return pm;
            pm = new PhysicsMaterial("PlayerCar_Body")
            {
                dynamicFriction = 0.1f, staticFriction = 0.1f, bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
            };
            AssetDatabase.CreateAsset(pm, path);
            return pm;
        }

        static VehicleController BuildPrefab(CarDefinition definition)
        {
            var body = Mat("PLACEHOLDER_Body", new Color(0.75f, 0.1f, 0.1f));
            var glass = Mat("PLACEHOLDER_Glass", new Color(0.08f, 0.1f, 0.14f));
            var tyre = Mat("PLACEHOLDER_Tyre", new Color(0.05f, 0.05f, 0.05f));
            var mark = Mat("PLACEHOLDER_WheelMark", new Color(0.85f, 0.85f, 0.85f));
            var headOn = Mat("PLACEHOLDER_Headlight_On", Color.white, new Color(3f, 3f, 2.6f));
            var headOff = Mat("PLACEHOLDER_Headlight_Off", new Color(0.7f, 0.7f, 0.7f));
            var tailOn = Mat("PLACEHOLDER_Tail_On", new Color(0.6f, 0f, 0f), new Color(3f, 0f, 0f));
            var tailDim = Mat("PLACEHOLDER_Tail_Dim", new Color(0.5f, 0f, 0f), new Color(0.8f, 0f, 0f));
            var tailOff = Mat("PLACEHOLDER_Tail_Off", new Color(0.25f, 0f, 0f));
            var revOn = Mat("PLACEHOLDER_Reverse_On", Color.white, new Color(2.5f, 2.5f, 2.5f));
            var revOff = Mat("PLACEHOLDER_Reverse_Off", new Color(0.6f, 0.6f, 0.6f));
            var indOn = Mat("PLACEHOLDER_Indicator_On", new Color(1f, 0.5f, 0f), new Color(3f, 1.4f, 0f));
            var indOff = Mat("PLACEHOLDER_Indicator_Off", new Color(0.35f, 0.2f, 0f));
            var phys = GetBodyPhysics();

            var root = new GameObject("PlayerCar");
            var controller = root.AddComponent<VehicleController>(); // adds Rigidbody + VehicleInputHandler
            var rb = root.GetComponent<Rigidbody>();
            rb.mass = definition.mass;
            root.AddComponent<VehicleLights>();
            root.AddComponent<VehicleAudio>();

            // ---- Body (PLACEHOLDER box shapes) ----
            var bodyRoot = Empty("PLACEHOLDER_Body", root.transform, Vector3.zero);
            Box("Chassis", bodyRoot, new Vector3(0f, 0.62f, 0f), new Vector3(1.6f, 0.45f, 4.2f), body, true, phys);
            Box("Cabin_Glass", bodyRoot, new Vector3(0f, 1.05f, -0.25f), new Vector3(1.4f, 0.4f, 1.9f), glass, true, phys);
            Box("Spoiler", bodyRoot, new Vector3(0f, 1.0f, -1.95f), new Vector3(1.5f, 0.05f, 0.35f), body);

            // ---- Lights (empty anchors + emissive placeholder meshes) ----
            var lights = Empty("Lights", root.transform, Vector3.zero);
            var headR = new System.Collections.Generic.List<Renderer>();
            var headL = new System.Collections.Generic.List<Light>();
            var tailR = new System.Collections.Generic.List<Renderer>();
            var revR = new System.Collections.Generic.List<Renderer>();
            var indLeft = new System.Collections.Generic.List<Renderer>();
            var indRight = new System.Collections.Generic.List<Renderer>();
            foreach (int side in new[] { -1, 1 })
            {
                string s = side < 0 ? "L" : "R";
                var ha = Empty($"Anchor_Headlight_{s}", lights, new Vector3(side * 0.55f, 0.7f, 2.1f));
                headR.Add(Box("Mesh", ha, Vector3.zero, new Vector3(0.35f, 0.12f, 0.05f), headOff).GetComponent<Renderer>());
                var spot = new GameObject("Spot").AddComponent<Light>();
                spot.transform.SetParent(ha, false);
                spot.type = LightType.Spot; spot.range = 50f; spot.spotAngle = 70f; spot.innerSpotAngle = 35f; spot.intensity = 25f; spot.shadows = LightShadows.None;
                spot.enabled = false;
                headL.Add(spot);

                var ta = Empty($"Anchor_Taillight_{s}", lights, new Vector3(side * 0.6f, 0.72f, -2.1f));
                tailR.Add(Box("Mesh", ta, Vector3.zero, new Vector3(0.4f, 0.1f, 0.05f), tailOff).GetComponent<Renderer>());

                var ra = Empty($"Anchor_Reverse_{s}", lights, new Vector3(side * 0.25f, 0.62f, -2.11f));
                revR.Add(Box("Mesh", ra, Vector3.zero, new Vector3(0.15f, 0.08f, 0.05f), revOff).GetComponent<Renderer>());

                var ifa = Empty($"Anchor_IndicatorFront_{s}", lights, new Vector3(side * 0.74f, 0.62f, 2.1f));
                var ira = Empty($"Anchor_IndicatorRear_{s}", lights, new Vector3(side * 0.74f, 0.62f, -2.11f));
                var f = Box("Mesh", ifa, Vector3.zero, new Vector3(0.15f, 0.08f, 0.05f), indOff).GetComponent<Renderer>();
                var r = Box("Mesh", ira, Vector3.zero, new Vector3(0.15f, 0.08f, 0.05f), indOff).GetComponent<Renderer>();
                (side < 0 ? indLeft : indRight).AddRange(new[] { f, r });
            }
            root.GetComponent<VehicleLights>().Configure(
                new LightGroup { renderers = headR.ToArray(), onMaterial = headOn, offMaterial = headOff, lights = headL.ToArray() },
                new LightGroup { renderers = tailR.ToArray(), onMaterial = tailOn, dimMaterial = tailDim, offMaterial = tailOff },
                new LightGroup { renderers = revR.ToArray(), onMaterial = revOn, offMaterial = revOff },
                new LightGroup { renderers = indLeft.ToArray(), onMaterial = indOn, offMaterial = indOff },
                new LightGroup { renderers = indRight.ToArray(), onMaterial = indOn, offMaterial = indOff });

            // ---- Wheels: separate colliders and visuals ----
            var colliderRoot = Empty("WheelColliders", root.transform, Vector3.zero);
            var visualRoot = Empty("Wheels", root.transform, Vector3.zero);
            var slots = new WheelSlot[4];
            string[] names = { "FL", "FR", "RL", "RR" };
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                float x = (i % 2 == 0 ? -1f : 1f) * TrackHalf;
                float z = front ? FrontZ : RearZ;

                var wcGo = Empty("WC_" + names[i], colliderRoot, new Vector3(x, ColliderY, z));
                var wc = wcGo.gameObject.AddComponent<WheelCollider>();
                wc.radius = definition.wheelRadius;
                wc.suspensionDistance = definition.suspensionTravel;

                var visual = Empty("Wheel_" + names[i], visualRoot, new Vector3(x, WheelY, z)); // origin = wheel centre, +X = axle
                var tyreGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                tyreGo.name = "PLACEHOLDER_Tyre";
                tyreGo.transform.SetParent(visual, false);
                tyreGo.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                tyreGo.transform.localScale = new Vector3(definition.wheelRadius * 2f, 0.125f, definition.wheelRadius * 2f);
                tyreGo.GetComponent<MeshRenderer>().sharedMaterial = tyre;
                Object.DestroyImmediate(tyreGo.GetComponent<Collider>());
                float outward = x < 0 ? -1f : 1f;
                Box("RotationMark", visual, new Vector3(outward * 0.13f, 0f, 0f), new Vector3(0.02f, definition.wheelRadius * 1.6f, 0.08f), mark);

                slots[i] = new WheelSlot { position = (WheelPosition)i, collider = wc, visual = visual };
            }
            controller.Configure(definition, slots);

            var saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return saved.GetComponent<VehicleController>();
        }

        static void WireWorldTest(VehicleController prefab)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var spawn = GameObject.Find("PlayerSpawn");
            var camGo = GameObject.Find("Main Camera");
            if (spawn == null || camGo == null)
            {
                Debug.LogError("[RealDrive] World_Test is missing PlayerSpawn or Main Camera; cannot wire vehicle.");
                return;
            }
            var chase = camGo.GetComponent<ChaseCamera>();
            if (chase == null) chase = camGo.AddComponent<ChaseCamera>();
            var spawner = Object.FindAnyObjectByType<PlayerCarSpawner>();
            if (spawner == null) spawner = new GameObject("PlayerCarSpawner").AddComponent<PlayerCarSpawner>();
            spawner.Configure(prefab, spawn.transform, chase);
            EditorUtility.SetDirty(spawner);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}

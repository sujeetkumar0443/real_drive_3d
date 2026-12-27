using System.IO;
using RealDrive.CameraSystem;
using RealDrive.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Phase 04 set-up (idempotent): adds the hood/cockpit camera anchors to the PlayerCar prefab and adds the
    /// GameplayUI object (HUD, touch controls, pause menu) to World_Test.
    /// Menu: Real Drive > Setup Phase 04 (Cameras + UI). Also runs once if Temp/rd_build_phase04.flag exists.
    /// </summary>
    public static class Phase04Builder
    {
        const string Flag = "Temp/rd_build_phase04.flag";
        const string PrefabPath = "Assets/_Project/Prefabs/PlayerCar.prefab";
        const string ScenePath = "Assets/_Project/Scenes/World_Test.unity";

        [InitializeOnLoadMethod]
        static void AutoRun()
        {
            if (!File.Exists(Flag)) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Flag)) return;
                File.Delete(Flag);
                Run();
            };
        }

        [MenuItem("Real Drive/Setup Phase 04 (Cameras + UI)")]
        public static void Run()
        {
            if (!File.Exists(PrefabPath) || !File.Exists(ScenePath))
            {
                Debug.LogError("[RealDrive] Phase 04 setup needs PlayerCar.prefab and World_Test.unity (run Real Drive > Build Vehicle Assets first).");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            AddCameraAnchors();
            AddGameplayUi();
            AssetDatabase.SaveAssets();
            Debug.Log("[RealDrive] Phase 04 set up: camera anchors on PlayerCar, GameplayUI in World_Test.");
        }

        static void AddCameraAnchors()
        {
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var holder = root.transform.Find("CameraAnchors");
                if (holder == null)
                {
                    holder = new GameObject("CameraAnchors").transform;
                    holder.SetParent(root.transform, false);
                }
                Ensure(holder, "CameraAnchor_Hood", new Vector3(0f, 0.98f, 1.0f));
                Ensure(holder, "CameraAnchor_Cockpit", new Vector3(0f, 1.1f, 0.1f)); // PLACEHOLDER: inside the box cabin
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static void Ensure(Transform parent, string name, Vector3 localPos)
        {
            var t = parent.Find(name);
            if (t == null)
            {
                t = new GameObject(name).transform;
                t.SetParent(parent, false);
            }
            t.localPosition = localPos;
            t.localRotation = Quaternion.identity;
        }

        static void AddGameplayUi()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var spawner = Object.FindAnyObjectByType<PlayerCarSpawner>();
            if (spawner == null) { Debug.LogError("[RealDrive] World_Test has no PlayerCarSpawner."); return; }

            var ui = Object.FindAnyObjectByType<GameplayUiController>();
            if (ui == null) ui = new GameObject("GameplayUI").AddComponent<GameplayUiController>();
            ui.Configure(spawner);
            EditorUtility.SetDirty(ui);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}

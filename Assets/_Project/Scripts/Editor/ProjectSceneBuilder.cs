using System.Collections.Generic;
using System.IO;
using RealDrive.Core;
using RealDrive.Gameplay;
using RealDrive.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Creates Bootstrap, MainMenu and World_Test scenes and registers them in Build Settings.
    /// Menu: Real Drive > Build Core Scenes. Runs automatically once if the scenes are missing.
    /// </summary>
    public static class ProjectSceneBuilder
    {
        const string SceneDir = "Assets/_Project/Scenes";
        const string MaterialDir = "Assets/_Project/Materials";

        [InitializeOnLoadMethod]
        static void AutoBuildIfMissing()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
                bool missing = !File.Exists($"{SceneDir}/{SceneNames.Bootstrap}.unity")
                            || !File.Exists($"{SceneDir}/{SceneNames.MainMenu}.unity")
                            || !File.Exists($"{SceneDir}/{SceneNames.WorldTest}.unity");
                if (missing) Build();
            };
        }

        [MenuItem("Real Drive/Build Core Scenes")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(SceneDir);
            Directory.CreateDirectory(MaterialDir);

            BuildBootstrap();
            BuildMainMenu();
            BuildWorldTest();
            RegisterInBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[RealDrive] Core scenes built and added to Build Settings.");
        }

        static Scene NewScene() => EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        static Camera AddCamera(string name, Color bg, Vector3 pos, Vector3 euler)
        {
            var go = new GameObject(name) { tag = "MainCamera" };
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(euler));
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = bg;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 500f;
            go.AddComponent<AudioListener>();
            return cam;
        }

        static void BuildBootstrap()
        {
            NewScene();
            AddCamera("Main Camera", Color.black, new Vector3(0, 1, -10), Vector3.zero);
            new GameObject("GameBootstrap").AddComponent<GameBootstrap>();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), $"{SceneDir}/{SceneNames.Bootstrap}.unity");
        }

        static void BuildMainMenu()
        {
            NewScene();
            AddCamera("Main Camera", new Color(0.06f, 0.08f, 0.12f), new Vector3(0, 1, -10), Vector3.zero);
            var es = new GameObject("EventSystem", typeof(EventSystem));
            var module = es.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
            new GameObject("MainMenu").AddComponent<MainMenuController>();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), $"{SceneDir}/{SceneNames.MainMenu}.unity");
        }

        static void BuildWorldTest()
        {
            NewScene();
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.55f, 0.6f, 0.65f);

            AddCamera("Main Camera", new Color(0.5f, 0.7f, 0.9f), new Vector3(0, 6, -14), new Vector3(20, 0, 0));

            var lightGo = new GameObject("Directional Light");
            lightGo.transform.rotation = Quaternion.Euler(50, -30, 0);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.shadows = LightShadows.Soft;

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "PLACEHOLDER_Ground";
            ground.transform.localScale = new Vector3(200, 1, 200); // 2000 m x 2000 m
            ground.isStatic = true;
            ground.GetComponent<MeshRenderer>().sharedMaterial = GetGroundMaterial();

            new GameObject("PlayerSpawn").transform.position = new Vector3(0, 0.5f, 0); // used by the vehicle phase
            new GameObject("WorldTest").AddComponent<WorldTestController>();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), $"{SceneDir}/{SceneNames.WorldTest}.unity");
        }

        static Material GetGroundMaterial()
        {
            string path = $"{MaterialDir}/PLACEHOLDER_Ground.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            mat = new Material(shader);
            mat.SetColor("_BaseColor", new Color(0.35f, 0.37f, 0.4f));
            mat.SetFloat("_Smoothness", 0.08f);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static void RegisterInBuildSettings()
        {
            var list = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene($"{SceneDir}/{SceneNames.Bootstrap}.unity", true),
                new EditorBuildSettingsScene($"{SceneDir}/{SceneNames.Splash}.unity", File.Exists($"{SceneDir}/{SceneNames.Splash}.unity")),
                new EditorBuildSettingsScene($"{SceneDir}/{SceneNames.MainMenu}.unity", true),
                new EditorBuildSettingsScene($"{SceneDir}/{SceneNames.WorldTest}.unity", true),
            };
            // Keep the original template scene (not deleted), disabled and last.
            const string sample = "Assets/Scenes/SampleScene.unity";
            if (File.Exists(sample)) list.Add(new EditorBuildSettingsScene(sample, false));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}

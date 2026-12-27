using System.IO;
using RealDrive.Vehicles;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Phase 05 set-up (idempotent): generates effect materials/texture,
    /// then adds VehicleImpactSensor and VehicleEffects to the PlayerCar prefab.
    /// Menu: Real Drive > Setup Phase 05 (Effects + Audio). Also runs once if Temp/rd_build_phase05.flag exists.
    /// </summary>
    public static class Phase05Builder
    {
        const string Flag = "Temp/rd_build_phase05.flag";
        const string PrefabPath = "Assets/_Project/Prefabs/PlayerCar.prefab";
        const string MaterialDir = "Assets/_Project/Materials/Effects";
        const string TexturePath = "Assets/_Project/Art/Effects/PLACEHOLDER_SoftCircle.png";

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

        [MenuItem("Real Drive/Setup Phase 05 (Effects + Audio)")]
        public static void Run()
        {
            if (!File.Exists(PrefabPath)) { Debug.LogError("[RealDrive] PlayerCar.prefab missing; run Real Drive > Build Vehicle Assets first."); return; }

            Directory.CreateDirectory(MaterialDir);
            Directory.CreateDirectory("Assets/_Project/Art/Effects");

            var skidMat = BuildMaterial("Skid_Mark", "RealDrive/SkidMark", null);
            var particleMat = BuildMaterial("PLACEHOLDER_Particle", "RealDrive/EffectParticle", BuildSoftCircle());
            AddComponentsToPrefab(skidMat, particleMat);
            AssetDatabase.SaveAssets();
            Debug.Log("[RealDrive] Phase 05 set up: effect materials, PlayerCar updated.");
        }

        static Texture2D BuildSoftCircle()
        {
            if (!File.Exists(TexturePath))
            {
                const int size = 64;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x, y), new Vector2((size - 1) / 2f, (size - 1) / 2f)) / (size / 2f);
                        float a = Mathf.Clamp01(1f - d);
                        a = a * a * (3f - 2f * a);
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                File.WriteAllBytes(TexturePath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(TexturePath);
                var imp = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
                imp.alphaIsTransparency = true;
                imp.mipmapEnabled = false;
                imp.maxTextureSize = 64;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
        }

        static Material BuildMaterial(string name, string shaderName, Texture2D texture)
        {
            string path = $"{MaterialDir}/{name}.mat";
            var shader = Shader.Find(shaderName);
            if (shader == null) throw new System.InvalidOperationException($"Shader '{shaderName}' not found (does it have compile errors?)");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            if (texture != null) mat.SetTexture("_MainTex", texture);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static T GetOrAdd<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        static void AddComponentsToPrefab(Material skid, Material particle)
        {
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                // Remove components whose script link is broken (renamed/moved/deleted) on the root and all
                // children, otherwise SaveAsPrefabAsset refuses ("saving a Prefab with a missing script").
                // The real components are re-added below, so nothing needed is lost.
                int removed = 0;
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
                if (removed > 0) Debug.Log($"[RealDrive] Removed {removed} missing-script component(s) from PlayerCar before re-adding them.");

                if (root.GetComponent<VehicleImpactSensor>() == null) root.AddComponent<VehicleImpactSensor>();
                var fx = GetOrAdd<VehicleEffects>(root);
                fx.Configure(skid, particle);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }
}

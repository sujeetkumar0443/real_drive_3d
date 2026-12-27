using System.Collections.Generic;
using System.IO;
using RealDrive.Levels;
using RealDrive.Passengers;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_45 Part D filmstrips (6 frames each): wave, getting in, getting out, fade. Stepped by hand, no play mode. Batch (needs graphics): -executeMethod RealDrive.EditorTools.Prompt45PaxStills.RunBatch ; RD_PAX_CAR, RD_PAX_SLOT.</summary>
    public static class Prompt45PaxStills
    {
        const int W = 420, H = 520;
        const float Dt = 1f / 60f;

        public static void RunBatch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] Prompt45PaxStills failed: " + e); EditorApplication.Exit(1); }
        }

        /// <summary>PROMPT_46: one open-door shot per car, 3/4 view from the passenger side, into Logs/door46_cars.png.</summary>
        public static void CarsBatch()
        {
            try { Cars(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] door stills failed: " + e); EditorApplication.Exit(1); }
        }

        static void Cars()
        {
            const int w = 640, h = 480, cols = 4;
            var cam = Stage(out var restore);
            string[] ids = { "urban", "casini_cl", "carter_sedan", "lightbody_pickup", "triello", "apex_gt", "patrol_73", "nevada" };
            var sheet = new Texture2D(w * cols, h * 2, TextureFormat.RGB24, false);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            for (int i = 0; i < ids.Length; i++)
            {
                var car = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/PlayerCars/{ids[i]}.prefab"));
                foreach (var b in car.GetComponentsInChildren<MonoBehaviour>()) if (!(b is CarDoors)) b.enabled = false;
                var info = car.GetComponent<RealDrive.Vehicles.PlayerCarInfo>(); if (info != null) info.SetPaint(info.paintColour);
                CarBounds.Compute(car.transform, out var cb);
                car.transform.position = new Vector3(0f, -cb.min.y + 0.12f, 0f);
                var doors = car.GetComponent<CarDoors>(); doors.SetOpen(1f, 1f);
                var aim = car.transform.position + new Vector3(0.9f, cb.center.y, (doors.rearZ + doors.frontZ) * 0.5f);
                cam.transform.position = aim + new Vector3(3.6f, 0.9f, -2.3f); cam.transform.LookAt(aim); cam.fieldOfView = 40f;
                cam.targetTexture = rt; cam.Render(); cam.Render(); RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
                RenderTexture.active = null; cam.targetTexture = null;
                sheet.SetPixels((i % cols) * w, (1 - i / cols) * h, w, h, tex.GetPixels());
                Object.DestroyImmediate(tex); Object.DestroyImmediate(car);
            }
            sheet.Apply(); File.WriteAllBytes("Logs/door46_cars.png", sheet.EncodeToPNG());
            rt.Release(); Object.DestroyImmediate(rt); restore();
        }

        static Camera Stage(out System.Action restore)
        {
            Directory.CreateDirectory("Logs");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.6f, 0.62f, 0.66f);
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.1f; sun.shadows = LightShadows.None; sun.transform.rotation = Quaternion.Euler(40f, -55f, 0f);
            var cam = new GameObject("Cam").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.72f, 0.77f, 0.82f);
            cam.tag = "MainCamera"; cam.nearClipPlane = 0.1f; cam.farClipPlane = 200f;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube); ground.transform.position = new Vector3(0f, -0.5f, 0f); ground.transform.localScale = new Vector3(60f, 1f, 60f);
            var gm = new Material(Shader.Find("Universal Render Pipeline/Lit")); gm.SetColor("_BaseColor", new Color(0.45f, 0.46f, 0.48f)); ground.GetComponent<MeshRenderer>().sharedMaterial = gm;
            Physics.SyncTransforms();
            var pipe = GraphicsSettings.currentRenderPipeline; var scaleProp = pipe != null ? pipe.GetType().GetProperty("renderScale") : null;
            object oldScale = scaleProp?.GetValue(pipe); scaleProp?.SetValue(pipe, 1f);
            ShaderUtil.allowAsyncCompilation = false;
            restore = () => scaleProp?.SetValue(pipe, oldScale);
            return cam;
        }

        static void Run()
        {
            var cam = Stage(out var restore);

            string carId = System.Environment.GetEnvironmentVariable("RD_PAX_CAR"); if (string.IsNullOrEmpty(carId)) carId = "urban";
            if (!int.TryParse(System.Environment.GetEnvironmentVariable("RD_PAX_SLOT"), out int slot)) slot = 7;
            var car = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/PlayerCars/{carId}.prefab"));
            foreach (var b in car.GetComponentsInChildren<MonoBehaviour>()) if (!(b is CarDoors)) b.enabled = false;
            CarBounds.Compute(car.transform, out var cb);
            car.transform.position = new Vector3(0f, -cb.min.y + 0.12f, 0f);
            var seat = CarSeatFit.For(car.transform, 1f);
            var far = new Vector3(0f, car.transform.position.y, -30f); var home = car.transform.position;

            var actor = PassengerActor.Spawn(slot, new Vector3(3.6f, 0f, seat.seatLocal.z - 0.9f), 0f, null);
            var anim = actor.Animator; anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var phase = JobPhase.ToPickup; Vector3 target = Vector3.zero; bool completed = false;
            void Advance(float seconds)
            {
                for (float t = 0f; t < seconds - 1e-4f; t += Dt)
                {
                    actor.Tick(Dt, phase, completed, 0.4f, false, car.transform, seat, target); completed = false;
                    anim.Update(Dt); actor.PostAnimate();
                }
            }
            var frames = new List<Texture2D>();
            void Shot(Vector3 from, Vector3 look, float fov)
            {
                cam.transform.position = from; cam.transform.LookAt(look); cam.fieldOfView = fov;
                foreach (var smr in actor.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.forceMatrixRecalculationPerRender = true;
                var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;
                if (frames.Count == 0) { cam.Render(); cam.Render(); }
                cam.Render(); RenderTexture.active = rt;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                RenderTexture.active = null; cam.targetTexture = null; rt.Release(); Object.DestroyImmediate(rt);
                frames.Add(tex);
            }
            void Save(string name)
            {
                var sheet = new Texture2D(W * 3, H * 2, TextureFormat.RGB24, false);
                for (int i = 0; i < frames.Count && i < 6; i++) sheet.SetPixels((i % 3) * W, (1 - i / 3) * H, W, H, frames[i].GetPixels());
                sheet.Apply(); File.WriteAllBytes($"Logs/{name}.png", sheet.EncodeToPNG());
                foreach (var f in frames) Object.DestroyImmediate(f); frames.Clear(); Object.DestroyImmediate(sheet);
            }

            // ---- wave ----
            car.transform.position = new Vector3(0f, home.y, far.z); actor.PlaceOnGround();
            cam.transform.position = actor.transform.position + new Vector3(0f, 1.4f, -3f);
            anim.Update(0.5f);
            foreach (float step in new[] { 0.05f, 0.35f, 0.55f, 0.3f, 0.35f, 0.75f })
            {
                Advance(step);
                var p = actor.transform.position;
                Vector3 toCar = car.transform.position - p; toCar.y = 0f; toCar.Normalize();
                Shot(p + toCar * 3.1f + Vector3.up * 1.35f, p + Vector3.up * 1.15f, 36f);
            }
            Save("pass46_wave");

            // ---- getting in: camera behind and beside the door ----
            car.transform.position = home; Physics.SyncTransforms();
            actor.transform.position = new Vector3(2.9f, 0f, seat.seatLocal.z - 0.9f);
            Vector3 view = new Vector3(4.2f, 2.0f, -3.6f), aim = new Vector3(1.0f, 0.75f, seat.seatLocal.z);
            phase = JobPhase.Boarding;
            Advance(0.3f); Shot(view, aim, 38f);
            for (int guard = 0; guard < 300 && actor.DoorOpen < 0.45f; guard++) Advance(Dt); Shot(view, aim, 38f);
            for (int guard = 0; guard < 300 && actor.DoorOpen < 1f; guard++) Advance(Dt); Shot(view, aim, 38f);
            Advance(0.18f); Shot(view, aim, 38f);
            for (int guard = 0; guard < 300 && !actor.Seated; guard++) Advance(Dt); Advance(0.12f); Shot(view, aim, 38f);
            phase = JobPhase.Riding; Advance(0.4f); Shot(view, aim, 38f);
            Save("door46_in");

            // ---- getting out ----
            target = new Vector3(14f, 0f, seat.seatLocal.z + 3f);
            completed = true;
            foreach (float step in new[] { 0.2f, 0.25f, 0.15f, 0.3f, 0.4f, 0.45f }) { Advance(step); Shot(view, aim, 46f); }
            Save("door46_out");

            // ---- fade: the last 0.4 s of the walk ----
            for (int guard = 0; guard < 600 && PassengerActor.ExitWalkMetres > 0f && !actor.ExitDone; guard++)
            {
                Advance(Dt);
                var mat = actor.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial;
                if (mat.shader.name == "RealDrive/CharacterDitherFade") break;
            }
            for (int i = 0; i < 6; i++)
            {
                var p = actor.Model.position;
                Shot(p + new Vector3(0.6f, 1.3f, -3.4f), p + Vector3.up * 0.95f, 36f);
                Advance(0.065f);
            }
            Save("pass46_fade");
            Object.DestroyImmediate(actor.gameObject);
            restore();
        }
    }
}

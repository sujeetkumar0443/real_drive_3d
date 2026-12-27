using System.IO;
using System.Reflection;
using System.Text;
using RealDrive.Levels;
using RealDrive.Passengers;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_36 stills (no play mode): opens World_Test WITHOUT saving, puts a car and a passenger at a pickup stop and renders waiting / wave / boarding / seated / exit / name tag
    /// to Logs/pax_*_m.png (male) and pax_*_f.png (female). The animator is stepped by hand. Batch: -executeMethod RealDrive.EditorTools.PassengerStills.RenderBatch (needs a graphics device).
    /// RD_PAX_CAR=id picks another car (default urban), RD_PAX_SUFFIX appends to the file names.
    /// </summary>
    public static class PassengerStills
    {
        public static void RenderBatch()
        {
            try { Render(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] PassengerStills failed: " + e); File.WriteAllText("Logs/pax_stills_error.txt", e.ToString()); EditorApplication.Exit(1); }
        }

        static void Call(object o, string method) { o.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance)?.Invoke(o, null); }

        static Animator Anim;
        static void Step(PassengerActor a, float seconds, JobPhase phase, bool done, float progress, Transform car, in CarSeatFit seat, Vector3 target)
        {
            var anim = Anim;
            float dt = 1f / 30f;
            for (float t = 0; t < seconds; t += dt) { a.Tick(dt, phase, false, progress, false, car, seat, target); anim.Update(dt); a.PostAnimate(); }
        }

        [MenuItem("Real Drive/Diagnostics/Render passenger stills (PROMPT_36)")]
        public static void Render()
        {
            Directory.CreateDirectory("Logs");
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/World_Test.unity", OpenSceneMode.Single);
            var tod = Object.FindAnyObjectByType<TimeOfDaySystem>();
            var cloud = Object.FindAnyObjectByType<CloudLayer>();
            var instancer = Object.FindAnyObjectByType<PropInstancer>();
            var root = Object.FindAnyObjectByType<MapRoot>();
            var cam = Camera.main;
            if (tod == null || cam == null || root == null) throw new System.Exception("TimeOfDaySystem, main camera or MapRoot missing");
            Call(tod, "Awake"); if (cloud != null) Call(cloud, "Awake");
            tod.SetHours(12f);
            var cat = ScriptableObject.CreateInstance<DestinationCatalog>(); cat.entries = root.Destinations;
            string carId = System.Environment.GetEnvironmentVariable("RD_PAX_CAR"); if (string.IsNullOrEmpty(carId)) carId = "urban";
            string suffixEnv = System.Environment.GetEnvironmentVariable("RD_PAX_SUFFIX") ?? "";
            string pickupId = null; foreach (var p in cat.Pickups) { pickupId = p.id; break; }
            if (!cat.TryFind(pickupId, out var stop)) throw new System.Exception("no pickup stop");
            var carPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/PlayerCars/{carId}.prefab");
            var log = new StringBuilder();
            foreach (int slot in new[] { 7, 14 })
            {
                string sfx = (PassengerNames.IsFemale(slot) ? "_f" : "_m") + suffixEnv;
                float h = stop.heading;
                var fwd = PassengerGeometry.Forward(h); var right = PassengerGeometry.Right(h);
                Vector3 lane = stop.drop;
                float kerb = PassengerGeometry.KerbOffset(root.Network, stop.roadSegment);
                var car = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab);
                foreach (var b in car.GetComponentsInChildren<Behaviour>()) if (b is MonoBehaviour) b.enabled = false;
                car.transform.SetPositionAndRotation(lane + Vector3.up * 0.0f, Quaternion.Euler(0, h, 0));
                // ground under the car
                if (Physics.Raycast(lane + Vector3.up * 20f, Vector3.down, out var hit, 40f, ~0, QueryTriggerInteraction.Ignore)) car.transform.position = new Vector3(lane.x, hit.point.y + 0.05f, lane.z);
                CarBounds.Compute(car.transform, out var cb);
                var seat = CarSeatFit.For(car.transform, 1f);
                log.AppendLine($"slot {slot} car {carId} bounds {cb.center} size {cb.size} seat {seat.seatLocal} fit {seat.fit:0.00} lean {seat.leanDeg:0.0} headTopY {seat.HeadTopY:0.00} roof {cb.max.y:0.00}");

                Vector3 spawn = PassengerGeometry.SidewalkPoint(stop.drop, h, kerb);
                // the waiting views have the car 30 m back along the lane
                var carFar = car.transform.position - fwd * 30f;
                var actor = PassengerActor.Spawn(slot, spawn, h, null);
                if (actor == null) throw new System.Exception("passenger prefab missing for slot " + slot);
                actor.PlaceOnGround(); Anim = actor.GetComponentInChildren<Animator>(); Anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // edit mode: nothing is "visible", so culling would freeze the pose
                Vector3 ap = actor.transform.position;
                var carTf = car.transform; var carHome = carTf.position;

                JobPhase curPhase = JobPhase.ToPickup;
                void Shot(string name, Vector3 camPos, Vector3 look, float fov = 45f, int w = 1200, int hgt = 900)
                {
                    cam.transform.position = camPos; cam.transform.LookAt(look); cam.fieldOfView = fov; cam.nearClipPlane = 0.1f; cam.farClipPlane = 1500f;
                    if (actor.State != PassengerState.Exiting) actor.Tick(0f, curPhase, false, 0.4f, false, carTf, seat, Vector3.zero);   // refresh tag / cost control for this camera
                    foreach (var smr in actor.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { smr.enabled = false; smr.enabled = true; smr.forceMatrixRecalculationPerRender = true; }   // edit mode runs no frames: force the skin to follow the bones
                    for (int pass = 0; pass < 2; pass++)
                    {
                        if (instancer != null) instancer.Draw(cam);
                        var tex = Shoot(cam, w, hgt);
                        if (pass == 1) File.WriteAllBytes($"Logs/pax_{name}{sfx}.png", tex.EncodeToPNG());
                        Object.DestroyImmediate(tex);
                    }
                }

                // waiting: idle, car far away; camera in front of the passenger on the road side
                carTf.position = carFar - fwd * 80f;
                cam.transform.position = ap - right * 4.5f + Vector3.up * 1.5f;   // the passenger's cost control looks at the camera distance
                Step(actor, 2.0f, JobPhase.ToPickup, false, 0f, carTf, seat, Vector3.zero);
                { var m0 = actor.Model; Vector3 L0(HumanBodyBones b) => m0.InverseTransformPoint(Anim.GetBoneTransform(b).position);
                  log.AppendLine($"WAITING pose: hips {L0(HumanBodyBones.Hips)} head {L0(HumanBodyBones.Head)} footL {L0(HumanBodyBones.LeftFoot)} kneeL {L0(HumanBodyBones.LeftLowerLeg)} layers {Anim.layerCount} w1 {Anim.GetLayerWeight(1)}"); }
                {
                    var m1 = actor.Model; Vector3 L1(HumanBodyBones b) => m1.InverseTransformPoint(Anim.GetBoneTransform(b).position);
                    Anim.SetLayerWeight(1, 0f); Anim.Update(0.1f); Anim.Update(0.5f);
                    log.AppendLine($"PROBE layer1=0 idle: hips {L1(HumanBodyBones.Hips)} head {L1(HumanBodyBones.Head)}");
                    Anim.SetFloat("Speed", 1f); for (int i = 0; i < 20; i++) Anim.Update(0.05f);
                    var ci1 = Anim.GetCurrentAnimatorClipInfo(0);
                    log.AppendLine($"PROBE walk: clips {ci1.Length} {(ci1.Length > 0 ? ci1[0].clip.name + ci1[0].clip.length : "")} hips {L1(HumanBodyBones.Hips)} head {L1(HumanBodyBones.Head)} footL {L1(HumanBodyBones.LeftFoot)}");
                    Anim.SetFloat("Speed", 0f); for (int i = 0; i < 20; i++) Anim.Update(0.05f); Anim.SetLayerWeight(1, 1f);
                    log.AppendLine($"PROBE back idle: hips {L1(HumanBodyBones.Hips)} head {L1(HumanBodyBones.Head)}");
                }
                { var ci = Anim.GetCurrentAnimatorClipInfo(0); log.AppendLine("waiting clip: " + (ci.Length > 0 ? ci[0].clip.name + " len " + ci[0].clip.length : "none") + " seatedParam " + Anim.GetBool("Seated") + " state hash idle " + Anim.GetCurrentAnimatorStateInfo(0).IsName("Idle")); }
                Shot("waiting", ap - right * 4.5f + fwd * 1.2f + Vector3.up * 1.5f, ap + Vector3.up * 1.0f);
                // the car comes within 40 m: wave
                carTf.position = carFar;
                Step(actor, 1.3f, JobPhase.ToPickup, false, 0f, carTf, seat, Vector3.zero);
                { var st1 = Anim.GetCurrentAnimatorStateInfo(1); var ci2 = Anim.GetCurrentAnimatorClipInfo(1); var hand = Anim.GetBoneTransform(HumanBodyBones.RightHand);
                  log.AppendLine($"WAVE probe: layer1 isWave {st1.IsName("Wave")} isNone {st1.IsName("None")} t {st1.normalizedTime:0.00} clips {ci2.Length} hand local {actor.Model.InverseTransformPoint(hand.position)} trans {Anim.IsInTransition(1)}"); }
                Shot("wave", ap + actor.transform.forward * 2.8f + Vector3.up * 1.4f, ap + Vector3.up * 1.3f, 40f);   // from the front   // from the front: the passenger turns toward the car
                // name tag at about 40 m
                Shot("name_tag", ap - fwd * 40f - right * 1.5f + Vector3.up * 1.7f, ap + Vector3.up * 1.5f, 40f);
                // boarding: the car stands at the pickup; the passenger walks to the door
                carTf.position = carHome;
                curPhase = JobPhase.Boarding;
                Step(actor, 1.2f, JobPhase.Boarding, false, 0.4f, carTf, seat, Vector3.zero);
                Shot("boarding", carHome - fwd * 6.5f - right * 2.0f + Vector3.up * 1.8f, actor.transform.position + Vector3.up * 0.9f, 45f);
                // seated
                curPhase = JobPhase.Riding;
                Step(actor, 1.2f, JobPhase.Riding, false, 1f, carTf, seat, Vector3.zero);
                { var m = actor.Model; var A = actor.Animator; Vector3 L(HumanBodyBones b) => m.InverseTransformPoint(A.GetBoneTransform(b).position) / seat.fit;
                  log.AppendLine($"seated pose (model space, unscaled): hips {L(HumanBodyBones.Hips)} head {L(HumanBodyBones.Head)} footL {L(HumanBodyBones.LeftFoot)} footR {L(HumanBodyBones.RightFoot)} handL {L(HumanBodyBones.LeftHand)} kneeL {L(HumanBodyBones.LeftLowerLeg)} chest {L(HumanBodyBones.Chest)}"); }
                Shot("seated_side", carHome + right * 5.5f + Vector3.up * 1.4f, carTf.TransformPoint(seat.seatLocal) + Vector3.up * 0.7f, 38f);
                Shot("seated_rear", carHome - fwd * 6f + Vector3.up * 2.4f, carTf.TransformPoint(seat.seatLocal) + Vector3.up * 0.7f, 38f);
                Shot("seated_top", carHome + Vector3.up * 7f - fwd * 1.2f, carTf.TransformPoint(seat.seatLocal), 38f);
                // exit: out on the kerb side, walking toward the building
                Vector3 bt = stop.drop + right * 20f;   // the pickup entries have no building: walk away on the kerb side
                var anim = Anim;
                float dt = 1f / 30f;
                try { actor.Tick(0f, JobPhase.Riding, true, 1f, false, carTf, seat, bt); } catch (System.Exception e) { throw new System.Exception("exit tick: " + e); }
                log.AppendLine("after exit tick: anim " + (anim != null) + " state " + actor.State + " modelParent " + (actor.transform.childCount) + " seated " + actor.Seated);
                File.WriteAllText("Logs/pax_stills.txt", log.ToString());
                for (float t = 0; t < 1.3f; t += dt) { actor.Tick(dt, JobPhase.Riding, false, 1f, false, carTf, seat, bt); anim.Update(dt); actor.PostAnimate(); }
                Shot("exit", carHome + right * 6f - fwd * 3f + Vector3.up * 1.6f, actor.transform.position + Vector3.up * 0.9f, 45f);
                log.AppendLine($"exit state {actor.State} exitDone {actor.ExitDone}");
                Object.DestroyImmediate(actor.gameObject);
                Object.DestroyImmediate(car);
            }
            File.WriteAllText("Logs/pax_stills.txt", log.ToString());
            Debug.Log("[RealDrive] passenger stills\n" + log);
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/World_Test.unity", OpenSceneMode.Single);
        }

        static Texture2D Shoot(Camera cam, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, request)) RenderPipeline.SubmitRenderRequest(cam, request);
            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = prev; rt.Release(); Object.DestroyImmediate(rt);
            return tex;
        }
    }
}

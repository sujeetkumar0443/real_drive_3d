using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Passengers;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_64 part 0: finds the rear seat of every player car from the real shape of its roof (not from the bounding box), so that no passenger, hair included, sticks out. The result is a few numbers on <see cref="CarDoors"/>; no car mesh is changed.
    /// The people are measured seated, with the real animation. Batch: -executeMethod RealDrive.EditorTools.PassengerSeatFitter.BakeBatch, report Logs/p64_seats.txt.
    /// </summary>
    public static class PassengerSeatFitter
    {
        public const float Cell = 0.02f, Gap = 0.03f;

        public static void BakeBatch()
        {
            try { Bake(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] seat fitter failed: " + e); File.WriteAllText("Logs/p64_seats.txt", "FAILED " + e); EditorApplication.Exit(1); }
        }

        // ------------------------------------------------------------------ the roof
        /// <summary>The outside of a car from above: the highest body surface over every point (car space). Outside the car: far down, so nothing may be there.</summary>
        public sealed class Roof
        {
            public readonly Bounds bounds; readonly float[] _h; readonly int _nx, _nz; public const float Nothing = -100f;
            public Roof(Transform car)
            {
                CarBounds.Compute(car, out bounds); _nx = Mathf.CeilToInt(bounds.size.x / Cell) + 1; _nz = Mathf.CeilToInt(bounds.size.z / Cell) + 1; _h = Enumerable.Repeat(Nothing, _nx * _nz).ToArray();
                foreach (var f in car.GetComponentsInChildren<MeshFilter>(true))
                {
                    var r = f.GetComponent<MeshRenderer>(); if (f.sharedMesh == null || r == null || !CarBounds.Counts(car, r)) continue;
                    var (v, _, _, tris) = CityMeshBaker<int>.Read(f.sharedMesh); var m = car.worldToLocalMatrix * f.transform.localToWorldMatrix; for (int i = 0; i < v.Length; i++) v[i] = m.MultiplyPoint3x4(v[i]);
                    foreach (var t in tris) for (int i = 0; i + 2 < t.Length; i += 3) Add(v[t[i]], v[t[i + 1]], v[t[i + 2]]);
                }
            }
            void Add(Vector3 a, Vector3 b, Vector3 c)
            {
                float d = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z); if (Mathf.Abs(d) < 1e-9f) return;
                int x0 = Ix(Mathf.Min(a.x, Mathf.Min(b.x, c.x))), x1 = Ix(Mathf.Max(a.x, Mathf.Max(b.x, c.x))) + 1, z0 = Iz(Mathf.Min(a.z, Mathf.Min(b.z, c.z))), z1 = Iz(Mathf.Max(a.z, Mathf.Max(b.z, c.z))) + 1;
                for (int z = Mathf.Max(0, z0); z <= Mathf.Min(_nz - 1, z1); z++) for (int x = Mathf.Max(0, x0); x <= Mathf.Min(_nx - 1, x1); x++)
                    {
                        float px = bounds.min.x + x * Cell, pz = bounds.min.z + z * Cell, s = ((px - a.x) * (c.z - a.z) - (c.x - a.x) * (pz - a.z)) / d, t = ((b.x - a.x) * (pz - a.z) - (px - a.x) * (b.z - a.z)) / d;
                        if (s < -1e-3f || t < -1e-3f || s + t > 1.001f) continue; float y = a.y + (b.y - a.y) * s + (c.y - a.y) * t; int i = z * _nx + x; if (y > _h[i]) _h[i] = y;
                    }
            }
            int Ix(float x) => Mathf.FloorToInt((x - bounds.min.x) / Cell);
            int Iz(float z) => Mathf.FloorToInt((z - bounds.min.z) / Cell);
            /// <summary>The lowest of the four samples around the point (careful side).</summary>
            public float At(float px, float pz)
            {
                int x = Ix(px), z = Iz(pz); if (x < 0 || z < 0 || x >= _nx - 1 || z >= _nz - 1) return Nothing; int i = z * _nx + x;
                return Mathf.Min(Mathf.Min(_h[i], _h[i + 1]), Mathf.Min(_h[i + _nx], _h[i + _nx + 1]));
            }
        }

        // ------------------------------------------------------------------ the people
        /// <summary>One seated person, all skinned vertices in the space of the model root, over some seconds of the seated animation.</summary>
        public static List<Vector3> Seated(int slot)
        {
            var a = PassengerActor.Spawn(slot, new Vector3(0f, -500f, 0f), 0f, null); if (a == null) throw new System.Exception("passenger prefab missing: " + slot);
            var pts = new List<Vector3>(); var baked = new Mesh();
            try
            {
                var anim = a.Animator; anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; anim.SetFloat("Speed", 0f); anim.SetBool("Seated", true); for (int i = 0; i < 60; i++) anim.Update(1f / 30f);
                for (int k = 0; k < 4; k++)
                {
                    for (int i = 0; i < 24; i++) anim.Update(1f / 30f); a.SeatedLegs(); pts.AddRange(Skin(a, a.Model, baked));
                }
            }
            finally { Object.DestroyImmediate(baked); Object.DestroyImmediate(a.gameObject); }
            return pts;
        }

        public static IEnumerable<Vector3> Skin(PassengerActor a, Transform space, Mesh baked)
        {
            foreach (var s in a.GetComponentsInChildren<SkinnedMeshRenderer>(true).Concat(space != a.Model ? space.GetComponentsInChildren<SkinnedMeshRenderer>(true) : new SkinnedMeshRenderer[0]).Distinct())
            {
                s.BakeMesh(baked, true); var m = space.worldToLocalMatrix * s.transform.localToWorldMatrix; foreach (var v in baked.vertices) yield return m.MultiplyPoint3x4(v);
            }
        }

        /// <summary>Only the outer points of all people together (the ones that can touch a roof first), mirrored too, as both sides of the car are used.</summary>
        static Vector3[] Envelope(IEnumerable<Vector3> all)
        {
            const float g = 0.025f; var top = new Dictionary<(int, int), Vector3>(); var back = new Dictionary<(int, int), Vector3>(); var front = new Dictionary<(int, int), Vector3>();
            foreach (var q in all) { if (q.y < CarSeatFit.HipsRoot + 0.05f) continue; for (int k = 0; k < 2; k++) { var p = k == 0 ? q : new Vector3(-q.x, q.y, q.z); var a = (Mathf.RoundToInt(p.x / g), Mathf.RoundToInt(p.z / g)); if (!top.TryGetValue(a, out var o) || p.y > o.y) top[a] = p; var b = (Mathf.RoundToInt(p.x / g), Mathf.RoundToInt(p.y / g)); if (!back.TryGetValue(b, out o) || p.z < o.z) back[b] = p; if (!front.TryGetValue(b, out o) || p.z > o.z) front[b] = p; } }
            return top.Values.Concat(back.Values).Concat(front.Values).Distinct().ToArray();
        }

        // ------------------------------------------------------------------ the seat
        /// <summary>The best seat (right side): the person as large as possible, as upright as possible and as near to the old rear seat as possible, and every point of the upper body under the outer skin of the car.</summary>
        static bool Find(Roof roof, Vector3[] body, out Vector3 seat, out float fitBest, out float leanBest)
        {
            var b = roof.bounds; float half = b.extents.x, len = b.size.z, floorMin = b.min.y - CarSeatFit.MaxSink, floorNormal = b.min.y + Mathf.Clamp(b.size.y * 0.12f, 0.1f, 0.3f); float best = float.MaxValue; seat = default; fitBest = 0f; leanBest = 0f; var q = new Vector3[body.Length];
            for (float fit = 1f; fit >= CarSeatFit.AbsoluteMinFit - 1e-3f; fit -= 0.03f) for (float lean = 0f; lean <= CarSeatFit.MaxLean; lean += 5f)
                {
                    float basic = (1f - fit) * 6f + lean / 40f * 0.8f; if (basic >= best) continue; var turn = Quaternion.Euler(-lean, 0f, 0f);
                    for (int i = 0; i < q.Length; i++) q[i] = turn * ((body[i] - new Vector3(0f, CarSeatFit.HipsRoot, 0f)) * fit) + new Vector3(0f, CarSeatFit.HipsUp * fit, 0f);
                    for (float dz = -0.12f; dz <= 0.06f; dz += 0.01f) for (float dx = 0.55f; dx >= 0.28f; dx -= 0.03f)
                        {
                            float cost = basic + Mathf.Abs(dz + 0.12f) * 4f + (0.55f - dx) * 1.2f; if (cost >= best) continue; float x = half * dx, z = b.center.z + len * dz, floor = floorNormal;
                            for (int i = 0; i < q.Length && floor >= floorMin; i++) { float room = Mathf.Min(roof.At(x + q[i].x, z + q[i].z), roof.At(-x - q[i].x, z + q[i].z)) - Gap - q[i].y;   /* both sides: a car body is not always symmetric */ if (room < floor) floor = room; }
                            if (floor < floorMin) continue; best = cost; seat = new Vector3(x, floor, z); fitBest = fit; leanBest = lean;
                        }
                }
            return best < float.MaxValue;
        }

        [MenuItem("Real Drive/Vehicles/Fit passenger seats to the car roofs (PROMPT_64)")]
        public static void Bake()
        {
            var log = new StringBuilder(); var people = new List<Vector3>(); float tallM = 0f, tallF = 0f; string nameM = "", nameF = "";
            for (int s = 0; s < PassengerNames.Slots; s++) { var p = Seated(s); float top = p.Max(q => q.y); people.AddRange(p); if (PassengerNames.IsFemale(s)) { if (top > tallF) { tallF = top; nameF = PassengerNames.PrefabName(s); } } else if (top > tallM) { tallM = top; nameM = PassengerNames.PrefabName(s); } }
            log.AppendLine($"tallest seated: male {nameM} {tallM:0.000} m, female {nameF} {tallF:0.000} m above the model root (the old seat maths used {CarSeatFit.HeadTopRoot} m)"); var body = Envelope(people); log.AppendLine($"points of the outer shape of all {PassengerNames.Slots} people: {body.Length}\ncar | seat x, floor, z | size | lean | old size | old lean | out of the car before (cm) | now (cm)");
            foreach (var path in Cars())
            {
                var car = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var roof = new Roof(car.transform); var doors = car.GetComponent<CarDoors>(); var old = CarSeatFit.Compute(roof.bounds, 1f); string id = Path.GetFileNameWithoutExtension(path);
                    if (!Find(roof, body, out var seat, out float fit, out float lean)) { doors.seatBaked = false; log.AppendLine($"{id} | NO SEAT FOUND, the old seat stays"); }
                    else { doors.seatBaked = true; doors.seat = seat; doors.seatFit = fit; doors.seatLean = lean; }
                    var now = CarSeatFit.For(car.transform, 1f); log.AppendLine($"{id} | {now.seatLocal.x:0.00}, {now.seatLocal.y:0.00}, {now.seatLocal.z:0.00} | {now.fit:0.00} | {now.leanDeg:0} | {old.fit:0.00} | {old.leanDeg:0} | {Out(roof, body, old) * 100f:0.0} | {Out(roof, body, now) * 100f:0.0}");
                    PrefabUtility.SaveAsPrefabAsset(car, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(car); }
            }
            AssetDatabase.SaveAssets(); File.WriteAllText("Logs/p64_seats.txt", log.ToString());
        }

        public static string[] Cars() => Directory.GetFiles(CarDoorBuilder.CarDir, "*.prefab").Select(p => p.Replace('\\', '/')).OrderBy(p => p).ToArray();

        /// <summary>How far the upper body reaches through the car's skin (m, 0 or less = inside).</summary>
        static float Out(Roof roof, Vector3[] body, in CarSeatFit s)
        {
            float worst = -10f; var turn = Quaternion.Euler(-s.leanDeg, 0f, 0f);
            foreach (var p in body) { var q = s.seatLocal + new Vector3(0f, CarSeatFit.HipsUp * s.fit, 0f) + turn * ((p - new Vector3(0f, CarSeatFit.HipsRoot, 0f)) * s.fit); worst = Mathf.Max(worst, q.y - Mathf.Max(Mathf.Min(roof.At(q.x, q.z), roof.At(-q.x, q.z)), roof.bounds.min.y)); }
            return worst;
        }

        /// <summary>The same check with a real passenger that was put on the seat by the game's own code: the highest point of the head above the car's skin (m).</summary>
        public static float HeadOut(Roof roof, Transform car, int slot, float side)
        {
            var a = PassengerActor.Spawn(slot, car.position, 0f, null); var baked = new Mesh();
            try
            {
                // like in the game: the person comes walking, the animator is left as the game sets it, and the head is measured in the first frame on the seat, after a moment and after some seconds
                a.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; a.Animator.SetFloat("Speed", 1f); for (int i = 0; i < 20; i++) a.Animator.Update(1f / 30f); a.Animator.cullingMode = AnimatorCullingMode.CullCompletely; a.AttachSeated(car, CarSeatFit.For(car, side)); float worst = -10f;
                if (a.Animator.cullingMode != AnimatorCullingMode.AlwaysAnimate) return 1f;   // out of the picture the person would stay in the old pose
                foreach (int frames in new[] { 0, 5, 70 })
                {
                    for (int i = 0; i < frames; i++) a.Animator.Update(1f / 30f); a.PostAnimate(); var hips = a.Animator.GetBoneTransform(HumanBodyBones.Chest) ?? a.Animator.GetBoneTransform(HumanBodyBones.Spine); float from = car.InverseTransformPoint(hips.position).y;
                    foreach (var q in Skin(a, car, baked)) if (q.y > from) worst = Mathf.Max(worst, q.y - Mathf.Max(roof.At(q.x, q.z), roof.bounds.min.y));
                }
                return worst;
            }
            finally { Object.DestroyImmediate(baked); a.Remove(); }
        }

        // ------------------------------------------------------------------ stills
        /// <summary>Logs/p64_seats_m.png and _f.png: every car from behind and above with the tallest passenger, 4 x 9 pictures. Needs a graphics device.</summary>
        public static void StillsBatch()
        {
            try { Stills(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] seat stills failed: " + e); EditorApplication.Exit(1); }
        }
        public static void Stills() { foreach (int slot in new[] { Tallest(false), Tallest(true) }) Sheet(slot, PassengerNames.IsFemale(slot) ? "f" : "m"); }
        public static int Tallest(bool female) => Enumerable.Range(female ? 10 : 0, 10).OrderByDescending(s => Seated(s).Max(p => p.y)).First();

        static void Sheet(int slot, string name)
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.DefaultGameObjects); const int W = 480, H = 300, Cols = 6; var cars = Cars(); var sheet = new Texture2D(W * Cols, H * ((cars.Length + Cols - 1) / Cols), TextureFormat.RGB24, false); var rt = new RenderTexture(W, H, 24); var cam = Camera.main; cam.targetTexture = rt; cam.fieldOfView = 32f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.65f, 0.75f); cam.nearClipPlane = 0.05f;
            for (int i = 0; i < cars.Length; i++)
            {
                var car = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(cars[i])); var a = PassengerActor.Spawn(slot, Vector3.zero, 0f, null); a.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; a.AttachSeated(car.transform, CarSeatFit.For(car.transform, 1f)); for (int k = 0; k < 75; k++) a.Animator.Update(1f / 30f); a.PostAnimate();
                CarBounds.Compute(car.transform, out var b); cam.transform.position = b.center + new Vector3(2.6f, 1.9f, -4.6f); cam.transform.LookAt(b.center + new Vector3(0.1f, 0.35f, -0.2f)); cam.Render(); RenderTexture.active = rt; sheet.ReadPixels(new Rect(0, 0, W, H), i % Cols * W, sheet.height - H * (i / Cols + 1)); RenderTexture.active = null; a.Remove(); Object.DestroyImmediate(car);
            }
            sheet.Apply(); File.WriteAllBytes($"Logs/p64_seats_{name}.png", sheet.EncodeToPNG()); cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(sheet);
        }
    }
}

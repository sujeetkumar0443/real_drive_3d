using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Crowd;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_40: foot pose measures of the crowd walk (pitch, step length, width, leg extension, slide) through the real CrowdPerson step, with and without the foot lock.
    /// Batch: -executeMethod RealDrive.EditorTools.WalkFootDiagnostic.RunBatch ; RD_WALK=before|after names Logs/walk40_diag_*.txt.
    /// </summary>
    public static class WalkFootDiagnostic
    {
        const float Frame = 1f / 60f;

        public static void RunBatch()
        {
            try { Run(); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogError("[RealDrive] WalkFootDiagnostic failed: " + e); File.WriteAllText("Logs/walk40_error.txt", e.ToString()); EditorApplication.Exit(1); }
        }

        static void Run()
        {
            string tag = System.Environment.GetEnvironmentVariable("RD_WALK"); if (string.IsNullOrEmpty(tag)) tag = "before";
            var paths = WalkDiagnostic.LoadPaths();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sb = new StringBuilder($"PROMPT_40 foot diagnostic ({tag}), 1.35 m/s, LOD0, sampled every 1/30 s over one cycle\n");
            foreach (int model in new[] { 0, 10 })
                foreach (bool locked in new[] { false, true })
                {
                    var r = WalkFootProbe.Measure(paths, model, 1.35f, locked);
                    sb.AppendLine().AppendLine($"== {(model < 10 ? "man" : "woman")} (model {model}), foot lock {(locked ? "ON" : "OFF")}");
                    sb.Append(r.Text());
                }
            float slow = 9f, fast = 0f, low = 9f, high = 0f;
            for (int i = 0; i < CrowdRules.ModelCount; i++)
            {
                float clip = AssetDatabase.LoadAssetAtPath<GameObject>(CrowdBuilder.PrefabPath(i)).GetComponent<CrowdPerson>().ClipSpeed;
                foreach (float u in new[] { 0f, 1f }) { float v = CrowdRules.WalkSpeedFor(u, clip); slow = Mathf.Min(slow, v); fast = Mathf.Max(fast, v); low = Mathf.Min(low, v / clip); high = Mathf.Max(high, v / clip); }
            }
            sb.AppendLine().AppendLine($"all 20 bodies: walking speed {slow:0.00} to {fast:0.00} m/s, animator.speed {low:0.00} to {high:0.00}");
            File.WriteAllText($"Logs/walk40_diag_{tag}.txt", sb.ToString());
        }
    }

    /// <summary>One person walking straight on a chain; also used by the EditMode tests.</summary>
    public static class WalkFootProbe
    {
        const float Frame = 1f / 60f, Contact = 0.015f;

        public struct Foot { public float fwd, side, ankleY, heelY, ballY, pitch, extension, weight; public Vector3 ankle, ball; }
        public sealed class Result
        {
            public float bodyHeight, hipHeight, animSpeed;
            public readonly List<Foot[]> frames = new List<Foot[]>();       // 60 Hz, one cycle plus one frame each side
            public int cycle;
            // summaries (worst of both feet)
            public float stepLength, maxSpread, stanceWidth, pitchStrike, pitchMid, pitchToeOff, minPitch, extStrike, extToeOff, extMax, minSeparation, minSeparation3d, slideAnkle, slideBall, slideAnkle90, slideBall90;
            public int lockHold;
            readonly StringBuilder _events = new StringBuilder();

            public string Text()
            {
                var sb = new StringBuilder();
                sb.AppendLine($"body height {bodyHeight:0.00} m, hip height {hipHeight:0.00} m, animator.speed {animSpeed:0.00}");
                sb.Append(_events);
                sb.AppendLine($"step length {stepLength:0.000} m = {stepLength / bodyHeight:0.00} x body height ({stepLength / hipHeight:0.00} x hip height); limit 0.45 x = {0.45f * bodyHeight:0.000} m; stance width at heel strike {stanceWidth:0.000} m");
                sb.AppendLine($"widest fore-aft gap between the ankles in the cycle {maxSpread:0.000} m = {maxSpread / bodyHeight:0.00} x body height");
                sb.AppendLine($"pitch (toe down negative): heel strike {pitchStrike:0}, mid-stance {pitchMid:0}, toe-off {pitchToeOff:0}, lowest in cycle {minPitch:0} deg");
                sb.AppendLine($"leg extension: heel strike {extStrike:0.000}, toe-off {extToeOff:0.000}, highest {extMax:0.000}");
                sb.AppendLine($"feet apart sideways, smallest in passing / double support {minSeparation:0.000} m (negative = crossed); smallest ankle-to-ankle {minSeparation3d:0.000} m");
                sb.AppendLine($"slide while on the ground, median / 90th percentile: ankle (sole flat) {slideAnkle:0.000} / {slideAnkle90:0.000} m/s, ball {slideBall:0.000} / {slideBall90:0.000} m/s");
                sb.AppendLine($"lock still held (weight > 0.5) after the heel started to rise: {lockHold} frames of 1/60 s");
                sb.AppendLine("frame(1/30) | L: fwd side ankleY heelY ballY pitch ext lock | R: the same");
                for (int i = 1; i <= cycle; i += 2)
                {
                    sb.Append($"{(i - 1) / 2,3} |");
                    foreach (var f in frames[i]) sb.Append($" {f.fwd,6:0.000} {f.side,6:0.000} {f.ankleY,5:0.000} {f.heelY,6:0.000} {f.ballY,6:0.000} {f.pitch,5:0} {f.extension,5:0.000} {f.weight,4:0.0} |");
                    sb.AppendLine();
                }
                return sb.ToString();
            }

            internal void Summarise()
            {
                int n = cycle;
                Foot At(int i, int f) => frames[1 + ((i % n) + n) % n][f];
                bool Down(Foot x) => Mathf.Min(x.heelY, x.ballY) < Contact;
                pitchStrike = 0f; extStrike = extToeOff = extMax = 0f; minPitch = 999f; minSeparation = minSeparation3d = 9f; stepLength = 0f; lockHold = 0;
                float mid = 0f, off = 999f, strike = 0f, width = 0f;
                for (int f = 0; f < 2; f++)
                {
                    // stance = the longest run on the ground (2.5 cm, so the small bounce of the clip at contact does not split it)
                    int hs = 0, len = 0;
                    for (int i = 0; i < n; i++)
                    {
                        if (Mathf.Min(At(i, f).heelY, At(i, f).ballY) >= 0.025f) continue;
                        int k = 0; while (k < n && Mathf.Min(At(i + k, f).heelY, At(i + k, f).ballY) < 0.025f) k++;
                        if (k > len) { len = k; hs = i; }
                    }
                    int to = hs + Mathf.Max(0, len - 1);
                    int ms = hs; float best = 9f; for (int i = hs; i <= to; i++) { float d = Mathf.Abs(At(i, f).fwd - At(i, 1 - f).fwd); if (d < best) { best = d; ms = i; } }
                    Foot a = At(hs, f), o = At(hs, 1 - f), m = At(ms, f), t = At(to, f);
                    _events.AppendLine($"{(f == 0 ? "left" : "right")} foot: heel strike frame {(hs + n) % n / 2} (pitch {a.pitch:0}, ext {a.extension:0.000}), mid-stance {(ms + n) % n / 2} (pitch {m.pitch:0}), toe-off {to % n / 2} (pitch {t.pitch:0}, ext {t.extension:0.000}), stance {100 * (to - hs) / n} % of the cycle");
                    strike += a.pitch * 0.5f; mid += m.pitch * 0.5f; off = Mathf.Min(off, t.pitch);
                    extStrike = Mathf.Max(extStrike, a.extension); extToeOff = Mathf.Max(extToeOff, t.extension);
                    stepLength = Mathf.Max(stepLength, a.fwd - o.fwd); width += (frames[1 + (hs + n) % n][1].side - frames[1 + (hs + n) % n][0].side) * 0.5f;
                    int rise = ms; while (rise < to && At(rise, f).heelY < 0.008f) rise++;
                    int hold = 0; while (hold < n / 2 && At(rise + hold, f).weight > 0.5f) hold++;
                    lockHold = Mathf.Max(lockHold, hold);
                }
                pitchStrike = strike; pitchMid = mid; pitchToeOff = off; stanceWidth = width;
                maxSpread = 0f; for (int i = 0; i < n; i++) maxSpread = Mathf.Max(maxSpread, Mathf.Abs(At(i, 0).fwd - At(i, 1).fwd));
                var ankle = new List<float>(); var ball = new List<float>();
                for (int i = 0; i < n; i++)
                {
                    Foot l = At(i, 0), r = At(i, 1);
                    for (int f = 0; f < 2; f++)
                    {
                        Foot x = At(i, f); minPitch = Mathf.Min(minPitch, x.pitch); extMax = Mathf.Max(extMax, x.extension);
                        Foot p = frames[i][f], q = frames[i + 2][f];         // central difference in world space
                        Vector3 da = q.ankle - p.ankle, db = q.ball - p.ball; da.y = db.y = 0f;
                        // sole flat = level within 1 degree (a rolling foot moves its ankle without slipping)
                        if (p.heelY < Contact && p.ballY < Contact && q.heelY < Contact && q.ballY < Contact && Mathf.Abs(p.pitch) < 1f && Mathf.Abs(q.pitch) < 1f) ankle.Add(da.magnitude / (2f * Frame));
                        if (p.ballY < Contact && x.ballY < Contact && q.ballY < Contact) ball.Add(db.magnitude / (2f * Frame));
                    }
                    // passing (ankles level along the walk) and double support (both feet down)
                    if (Mathf.Abs(l.fwd - r.fwd) < 0.15f || (Down(l) && Down(r)))
                    {
                        minSeparation = Mathf.Min(minSeparation, r.side - l.side);
                        minSeparation3d = Mathf.Min(minSeparation3d, Vector3.Distance(l.ankle, r.ankle));
                    }
                }
                slideAnkle = Percentile(ankle, 0.5f); slideAnkle90 = Percentile(ankle, 0.9f); slideBall = Percentile(ball, 0.5f); slideBall90 = Percentile(ball, 0.9f);
            }
        }

        static float Percentile(List<float> l, float p) { if (l.Count == 0) return float.NaN; l.Sort(); return l[Mathf.Min(l.Count - 1, (int)(l.Count * p))]; }

        public static Result Measure(CrowdPathData paths, int model, float speed, bool locked)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CrowdBuilder.PrefabPath(model)));
            try
            {
                var person = go.GetComponent<CrowdPerson>();
                int chain = WalkDiagnostic.LongestStraight(paths, out float s0);
                person.Deactivate(); person.InitOnce();
                var world = new CrowdWorld { paths = paths };
                person.Activate(paths, chain, s0, 1, speed, 0f, false, -1, -1f, 0f, 0f);
                var anim = person.Animator; var root = person.transform;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var footLock = anim.GetComponent<CrowdFootLock>();
                var res = new Result { animSpeed = speed / person.ClipSpeed };

                // the standing pose gives the flat sole: heel and ball points fixed to the foot bone
                footLock.enabled = false;
                person.gameObject.SetActive(true); anim.enabled = true; anim.Rebind(); anim.Play("Idle", 0, 0f); anim.Update(0f);
                var ankle = new[] { anim.GetBoneTransform(HumanBodyBones.LeftFoot), anim.GetBoneTransform(HumanBodyBones.RightFoot) };
                var knee = new[] { anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg), anim.GetBoneTransform(HumanBodyBones.RightLowerLeg) };
                var hip = new[] { anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg), anim.GetBoneTransform(HumanBodyBones.RightUpperLeg) };
                var toes = new[] { anim.GetBoneTransform(HumanBodyBones.LeftToes), anim.GetBoneTransform(HumanBodyBones.RightToes) };
                var heelL = new Vector3[2]; var ballL = new Vector3[2];
                for (int f = 0; f < 2; f++)
                {
                    Vector3 a = root.InverseTransformPoint(ankle[f].position);
                    float ballZ = toes[f] != null ? root.InverseTransformPoint(toes[f].position).z : a.z + 0.13f;
                    heelL[f] = ankle[f].InverseTransformPoint(root.TransformPoint(new Vector3(a.x, 0f, a.z - 0.05f)));
                    ballL[f] = ankle[f].InverseTransformPoint(root.TransformPoint(new Vector3(a.x, 0f, ballZ)));
                }
                var smr = person.Body; var baked = new Mesh(); smr.BakeMesh(baked, true);
                res.bodyHeight = baked.vertices.Max(v => root.InverseTransformPoint(smr.transform.TransformPoint(v)).y); Object.DestroyImmediate(baked);
                res.hipHeight = root.InverseTransformPoint(hip[0].position).y;

                anim.Rebind(); footLock.enabled = locked; footLock.ResetLock();
                person.Activate(paths, chain, s0, 1, speed, 0f, false, -1, -1f, 0f, 0f);
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                int frame = 0;
                void Step() { person.Step(Frame, world); person.ApplyLod(0, 10f, frame++, Frame); if (anim.enabled) anim.Update(Frame); }
                for (int i = 0; i < 120; i++) Step();
                res.cycle = Mathf.RoundToInt(person.ClipLength / Mathf.Max(0.1f, anim.speed) / Frame);     // (AnimatorStateInfo.length already contains animator.speed)
                for (int i = 0; i < res.cycle + 2; i++)
                {
                    Step();
                    var feet = new Foot[2];
                    for (int f = 0; f < 2; f++)
                    {
                        Vector3 a = ankle[f].position, l = root.InverseTransformPoint(a);
                        Vector3 heel = ankle[f].TransformPoint(heelL[f]), ball = ankle[f].TransformPoint(ballL[f]), d = ball - heel;
                        float leg = Vector3.Distance(hip[f].position, knee[f].position) + Vector3.Distance(knee[f].position, a);
                        feet[f] = new Foot
                        {
                            fwd = l.z, side = l.x, ankleY = l.y, ankle = a, ball = ball, heelY = root.InverseTransformPoint(heel).y, ballY = root.InverseTransformPoint(ball).y,
                            pitch = Mathf.Asin(Mathf.Clamp(d.y / d.magnitude, -1f, 1f)) * Mathf.Rad2Deg, extension = Vector3.Distance(hip[f].position, a) / leg,
                            weight = locked ? footLock.Weight(f) : 0f,
                        };
                    }
                    res.frames.Add(feet);
                }
                res.Summarise();
                return res;
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}

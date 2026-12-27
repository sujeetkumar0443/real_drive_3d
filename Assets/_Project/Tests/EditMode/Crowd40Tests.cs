using NUnit.Framework;
using RealDrive.Crowd;
using RealDrive.EditorTools;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_40: foot poses of the crowd walk: step length, leg extension, foot pitch, feet apart, slide, lock release, animator speed.</summary>
    public sealed class Crowd40Tests
    {
        static CrowdPathData Paths()
        {
            var p = AssetDatabase.LoadAssetAtPath<CrowdPathData>("Assets/_Project/Data/World/CrowdPaths_Default.asset");
            p.Invalidate(); p.Prepare();
            return p;
        }

        [TestCase(0)]
        [TestCase(10)]
        public void Walk_FootPoses_AreWithinLimits(int model)
        {
            var paths = Paths();
            float clip = AssetDatabase.LoadAssetAtPath<GameObject>(CrowdBuilder.PrefabPath(model)).GetComponent<CrowdPerson>().ClipSpeed;
            foreach (float u in new[] { 0f, 1f })
            {
                var r = WalkFootProbe.Measure(paths, model, CrowdRules.WalkSpeedFor(u, clip), true);
                string s = r.Text();
                Assert.LessOrEqual(r.stepLength, 0.45f * r.bodyHeight, s);
                Assert.LessOrEqual(r.maxSpread, 0.45f * r.bodyHeight, s);
                Assert.Greater(r.stepLength, 0.25f * r.bodyHeight, "still a real step\n" + s);
                Assert.Less(r.extMax, 0.985f, s);     // PROMPT_45: reach cap raised so the knees are a little straighter
                Assert.That(r.pitchStrike, Is.InRange(10f, 20f), s);
                Assert.GreaterOrEqual(r.pitchToeOff, -45.5f, s);
                Assert.GreaterOrEqual(r.minPitch, -46f, "no dangling toe anywhere in the cycle\n" + s);
                Assert.GreaterOrEqual(r.minSeparation, 0.12f, s);
                Assert.Less(r.slideAnkle, 0.05f, s);
                Assert.Less(r.slideBall, 0.05f, s);
                Assert.LessOrEqual(r.lockHold, 3, "the pin lets go within 0.05 s of the heel lifting\n" + s);
            }
        }

        [Test]
        public void EveryBody_IsBaked_AndKeepsTheAnimatorSpeedInRange()
        {
            for (int i = 0; i < CrowdRules.ModelCount; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrowdBuilder.PrefabPath(i));
                var gait = prefab.GetComponentInChildren<CrowdFootLock>(true).Gait;
                Assert.AreEqual(CrowdGait.Samples * 2, gait.hips.Length, prefab.name);
                Assert.AreEqual(CrowdGait.Samples, gait.drop.Length, prefab.name);
                Assert.Less(Mathf.Max(gait.drop), 0.08f, prefab.name + ": the hips are not pulled down into a crouch");
                float clip = prefab.GetComponent<CrowdPerson>().ClipSpeed;
                foreach (float u in new[] { 0f, 0.5f, 1f })
                {
                    float speed = CrowdRules.WalkSpeedFor(u, clip);
                    Assert.That(speed, Is.InRange(1.099f, 1.401f), prefab.name);
                    Assert.That(speed / clip, Is.InRange(0.849f, 1.201f), prefab.name);
                }
            }
        }

        [Test]
        public void GaitPath_IsContinuous_PlantedFootMovesAtWalkingSpeed_AndPinReleasesAtHeelLift()
        {
            var b = new CrowdGait.Body { ankleHeight = 0.09f, ballForward = 0.12f, legLength = 0.82f };
            CrowdGait.Foot(b, 0f, out Vector3 last, out float lastPitch);
            for (int i = 1; i <= 1000; i++)
            {
                CrowdGait.Foot(b, i / 1000f, out Vector3 a, out float p);
                Assert.Less(Vector3.Distance(a, last), 0.01f, "no jump at t " + i / 1000f);
                Assert.Less(Mathf.Abs(p - lastPitch), 2f, "no snap at t " + i / 1000f);
                last = a; lastPitch = p;
            }
            CrowdGait.Foot(b, CrowdGait.FlatFrom, out Vector3 from, out float p0);
            CrowdGait.Foot(b, CrowdGait.FlatTo, out Vector3 to, out float p1);
            Assert.AreEqual(0f, p0, 0.01f); Assert.AreEqual(0f, p1, 0.01f);
            Assert.AreEqual(b.Stride * (CrowdGait.FlatTo - CrowdGait.FlatFrom), from.z - to.z, 1e-4f);
            CrowdGait.Foot(b, CrowdGait.FlatTo + 0.05f, out Vector3 lifted, out float p2);
            Assert.Less(p2, 0f, "the heel lifts right after the flat part, which is when the pin lets go");
            Assert.Greater(lifted.y, b.ankleHeight);
        }
    }
}

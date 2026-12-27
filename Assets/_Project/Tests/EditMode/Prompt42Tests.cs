using NUnit.Framework;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_42: street lamps and traffic lights.</summary>
    public sealed class Prompt42Tests
    {
        [Test] public void LampMesh_IsUnder450Triangles_AndOnlyTheLensGlows()
        {
            var m = MapMeshBuilder.BuildLampMesh(7.5f);
            Assert.Less(m.triangles.Length / 3, 450);
            var v = m.vertices; var c = m.colors32; int lit = 0;
            for (int i = 0; i < v.Length; i++)
                if (c[i].a > 0) { lit++; Assert.AreEqual(255, c[i].a); Assert.AreEqual(MapMeshBuilder.LampLensPosition(7.5f).y, v[i].y, 1e-3f, "only the lens disc glows"); }
            Assert.Greater(lit, 0);
            Assert.Greater(m.bounds.max.z, MapMeshBuilder.LampArmReach, "the arm reaches towards +Z");
            Object.DestroyImmediate(m);
        }

        [Test] public void StreetLight_FadesOutBeforeItMovesToAnotherLamp()
        {
            Assert.AreEqual(0f, StreetLightingController.FadeWeight(40f, 40f), 1e-4f);
            Assert.AreEqual(1f, StreetLightingController.FadeWeight(20f, 40f), 1e-4f);
            Assert.AreEqual(0.5f, StreetLightingController.FadeWeight(35f, 40f), 1e-4f);
        }

        [Test] public void Scene_TrafficLights_LightOneColourPerPhase_AndClearTheRoad()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/World_Test.unity", OpenSceneMode.Single);
            var tm = Object.FindAnyObjectByType<TrafficManager>();
            Assert.Greater(tm.SignalHeadCount, 0);
            var root = tm.transform.Find("SignalHeads");
            foreach (var colour in new[] { SignalColour.Red, SignalColour.Yellow, SignalColour.Green })
            {
                tm.ForceSignals(colour);
                int lit = 0;
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                {
                    if (!r.name.StartsWith("Lens_") && !r.name.StartsWith("Glow_")) continue;
                    bool match = r.name.EndsWith(colour.ToString());
                    Assert.AreEqual(match, r.enabled, r.transform.parent.name + "/" + r.name);
                    if (match) lit++;
                }
                Assert.AreEqual(tm.SignalHeadCount * 2, lit, "one lens and one glow per phase");
            }
            // above the road: everything further than 1.5 m from a pole (towards the road) is at least 5 m up
            var junction = root.GetChild(0);
            var body = junction.GetComponent<MeshFilter>().sharedMesh;
            foreach (Transform a in junction)
            {
                if (!a.name.StartsWith("Approach_")) continue;
                foreach (var v in body.vertices)
                {
                    var p = a.InverseTransformPoint(junction.TransformPoint(v));
                    if (p.x > 1.5f && p.x < 5.6f && Mathf.Abs(p.z) < 1f) Assert.Greater(p.y, 5f);
                }
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }
    }
}

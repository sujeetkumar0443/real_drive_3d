using System.Linq;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.EditorTools;
using RealDrive.Gameplay;
using RealDrive.Traffic;
using RealDrive.UI;
using RealDrive.Vehicles;
using RealDrive.World;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_56: day view, night light, headlights and distance text of World_MegaCity.</summary>
    public class MegaCityNightTests
    {
        [OneTimeSetUp] public void Open() { EditorSceneManager.OpenScene(MegaCityBuilder.ScenePath, OpenSceneMode.Single); Physics.SyncTransforms(); }
        [OneTimeTearDown] public void Close() { WorldRules.Active = null; EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); }
        static T One<T>() where T : Component { var all = Object.FindObjectsByType<T>(FindObjectsInactive.Include); Assert.AreEqual(1, all.Length, typeof(T).Name); return all[0]; }
        static TimeOfDayProfile City => One<TimeOfDaySystem>().Profile;
        static float Clear(float density, float metres) => Mathf.Exp(-density * density * metres * metres);

        // ------------------------------------------------ day view
        [Test] public void City_HasItsOwnProfile_AndTheSharedOneKeepsItsLook()
        {
            Assert.AreEqual(MegaCityNight.ProfilePath, AssetDatabase.GetAssetPath(City)); var old = AssetDatabase.LoadAssetAtPath<TimeOfDayProfile>(MegaCityNight.SharedProfile);
            Assert.AreEqual(0.0027f, old.day.fogDensity, 1e-6f); Assert.AreEqual(0.004f, old.sunset.fogDensity, 1e-6f); Assert.AreEqual(0.0045f, old.night.fogDensity, 1e-6f); Assert.IsFalse(old.fogFollowsSky); Assert.AreEqual(Color.white, old.nightSkyTint); Assert.AreEqual(0.18f, old.moonIntensity, 1e-6f);
        }

        [Test] public void Fog_KeepsTowersClearAt600Metres_AndHillsVisible()
        {
            float d = TimeOfDayMath.Evaluate(City, 12f).FogDensity; Assert.Greater(Clear(d, 600f), 0.85f); Assert.That(Clear(d, 1000f), Is.InRange(0.6f, 0.9f)); Assert.Greater(Clear(d, 1600f), 0.25f);
            foreach (float h in new[] { 18.6f, 22f }) Assert.Greater(Clear(TimeOfDayMath.Evaluate(City, h).FogDensity, 600f), 0.7f, h.ToString());
        }

        [Test] public void FogColour_IsTheSkyAtTheHorizon_AtEveryHour()
        {
            var p = City; Assert.IsTrue(p.fogFollowsSky);
            for (float h = 0f; h < 24f; h += 0.5f)
            {
                var e = TimeOfDayMath.Evaluate(p, h); var sky = (p.dayHorizon * e.DayWeight + p.sunsetHorizon * e.SunsetWeight + p.nightHorizon * p.nightSkyTint * e.NightWeight) * e.Exposure; var fog = e.FogColor.linear;
                Assert.AreEqual(sky.r, fog.r, 0.01f, h.ToString()); Assert.AreEqual(sky.g, fog.g, 0.01f, h.ToString()); Assert.AreEqual(sky.b, fog.b, 0.01f, h.ToString());
            }
        }

        [Test] public void NothingPops_CityIsDrawnToTheEnd_AndPropsFade()
        {
            var lod = One<CityLod>(); foreach (var l in new[] { CityLayer.Building, CityLayer.Road, CityLayer.Ground }) Assert.GreaterOrEqual(lod.Distances[(int)l], 2600f, l.ToString()); Assert.GreaterOrEqual(Camera.main.farClipPlane, 3000f);
            foreach (var c in lod.Cells.Where(c => c.layer == CityLayer.Prop || c.layer == CityLayer.Tree)) Assert.AreEqual("RealDrive/CityCutout", c.renderer.sharedMaterial.shader.name, c.renderer.name);
            Assert.AreEqual(0, CityLod.FadeOf(100f, 150f, 35f)); Assert.AreEqual(255, CityLod.FadeOf(150f, 150f, 35f)); Assert.That(CityLod.FadeOf(132f, 150f, 35f), Is.InRange(100, 155));
        }

        // ------------------------------------------------ lamps
        [Test] public void LampMap_CoversEveryLamp_AndNothingFarFromOne()
        {
            var night = One<CityNightLighting>(); var lamps = One<MapRoot>().LampHeads.ToArray(); Assert.AreEqual(88, lamps.Length); Assert.IsNotNull(night.LampMap);
            var png = new Texture2D(2, 2, TextureFormat.RGB24, false, true); Assert.IsTrue(png.LoadImage(System.IO.File.ReadAllBytes(MegaCityNight.LampMapPath)));
            Color At(Vector3 p) => png.GetPixelBilinear((p.x - night.MapMin.x) / night.MapSize, (p.z - night.MapMin.y) / night.MapSize);
            foreach (var l in lamps)
            {
                bool raised = MegaCityNight.GroundUnder(l) > MegaCityNight.RaisedGround; var c = At(l); Assert.Greater(raised ? c.g : c.r, 0.9f, l.ToString());
                for (int k = 0; k < 8; k++) { var q = l + Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward * 8f; var e = At(q); Assert.Greater(raised ? e.g : e.r, 0.3f, $"8 m from {l}"); }
            }
            foreach (var l in lamps) for (int k = 0; k < 8; k++) { var q = l + Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward * 24f; if (lamps.Any(o => new Vector2(o.x - q.x, o.z - q.z).magnitude < 20f)) continue; Assert.Less(At(q).maxColorComponent, 0.02f); }
            Object.DestroyImmediate(png);
        }

        [Test] public void LampMap_StaysInsideTheMemoryLimit()
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(MegaCityNight.LampMapPath); var a = ti.GetPlatformTextureSettings("Android"); Assert.IsTrue(a.overridden); Assert.AreEqual(TextureImporterFormat.ASTC_6x6, a.format); Assert.IsFalse(ti.sRGBTexture); Assert.IsFalse(ti.mipmapEnabled);
            var t = One<CityNightLighting>().LampMap; Assert.Less(Mathf.Ceil(t.width / 6f) * Mathf.Ceil(t.height / 6f) * 16f / 1048576f, 5f);
        }

        [Test] public void LampHeads_Glow_InOneMesh()
        {
            var g = One<CityNightLighting>().LampGlow; Assert.IsNotNull(g); Assert.AreEqual("RealDrive/Glow", g.sharedMaterial.shader.name); Assert.AreEqual(88 * 2, g.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3); Assert.AreEqual(0f, g.sharedMaterial.GetFloat("_DayStrength")); Assert.Greater(g.sharedMaterial.GetFloat("_NightStrength"), 0.5f);
        }

        // ------------------------------------------------ headlights
        sealed class Clock : ITimeOfDay
        {
            public float dark; public float Hours => 0f; public bool Paused => false; public float SpeedMultiplier => 1f; public float Daylight01 => 1f - dark; public float Darkness01 => dark; public float SunElevationDeg => 0f;
            public void SetHours(float hours) { } public void SetPaused(bool paused) { } public void CycleSpeed() { } public void StepSpeed(int direction) { } public void Jump(TimeOfDayPreset preset) { }
        }

        [Test] public void Headlights_AreOnAtNight_AlsoForANewCar_OffByDay_AndTheButtonWins()
        {
            var go = new GameObject("assist"); var a = new GameObject("a").AddComponent<VehicleController>(); var b = new GameObject("b").AddComponent<VehicleController>(); var clock = new Clock();
            try
            {
                var assist = go.AddComponent<NightHeadlightAssist>(); assist.Configure(null, clock);
                assist.Step(a); Assert.IsFalse(a.HeadlightsOn, "day"); clock.dark = 1f; assist.Step(a); Assert.IsTrue(a.HeadlightsOn, "it got dark");
                assist.Step(b); Assert.IsTrue(b.HeadlightsOn, "a car that starts in the dark (mission start)"); b.SetHeadlights(false); assist.Step(b); Assert.IsFalse(b.HeadlightsOn, "switched off by the driver");
                b.SetHeadlights(true); clock.dark = 0f; assist.Step(b); Assert.IsFalse(b.HeadlightsOn, "bright again"); b.SetHeadlights(true); assist.Step(b); Assert.IsTrue(b.HeadlightsOn, "switched on by the driver by day");
            }
            finally { foreach (var o in new[] { go, a.gameObject, b.gameObject }) Object.DestroyImmediate(o); }
        }

        [Test] public void Headlights_AreWantedAtNightAndDusk_NotByDay()
        {
            Assert.Greater(TimeOfDayMath.Evaluate(City, 22f).Darkness01, 0.55f); Assert.Greater(TimeOfDayMath.Evaluate(City, 18.6f).Darkness01, 0.55f); Assert.Less(TimeOfDayMath.Evaluate(City, 12f).Darkness01, 0.2f); One<NightHeadlightAssist>();
        }

        [Test] public void Beam_LightsAbout40Metres_WithoutUsingALightSlot()
        {
            Assert.That(One<PlayerHeadlightBeam>().Reach, Is.InRange(38f, 50f)); foreach (var f in new[] { "RealDriveCityLit", "RealDriveCityCutout" }) { var s = System.IO.File.ReadAllText($"Assets/_Project/Rendering/Shaders/{f}.shader"); StringAssert.Contains("RDCityNightLight", s); StringAssert.DoesNotContain("_ADDITIONAL_LIGHTS", s); }
        }

        // ------------------------------------------------ distance text, lanes
        [Test] public void DistanceText_HasItsDarkPlateInTheSavedPrefab()
        {
            var hud = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/GameplayHud.prefab").GetComponent<GameplayHud>(); var plate = hud.routeObject.transform.Find("DistancePlate"); Assert.IsNotNull(plate); var img = plate.GetComponent<Image>();
            Assert.IsNotNull(img.sprite); Assert.Greater(img.color.a, 0.8f); Assert.AreSame(hud.routeArrow.material, img.material, "same material as the arrow: no extra SetPass"); Assert.AreSame(hud.routeArrow.sprite.texture, img.sprite.texture, "same atlas page");
            var text = hud.distanceText; Assert.AreEqual(Color.white, text.color); Rect p = Box(img.rectTransform), t = Box(text.rectTransform); Assert.AreEqual(p.center.x, t.center.x, 1f); Assert.AreEqual(p.center.y, t.center.y, 3f); foreach (var s in new[] { "450 M", "990 M", "12.8 KM" }) Assert.Less(text.GetPreferredValues(s).x, p.width - 8f, s);
        }
        static Rect Box(RectTransform r) => new Rect(r.anchoredPosition.x - r.pivot.x * r.sizeDelta.x, r.anchoredPosition.y - r.pivot.y * r.sizeDelta.y, r.sizeDelta.x, r.sizeDelta.y);

        [Test] public void Lanes_StayClearOfEveryPost_AndStayJoined()
        {
            var g = AssetDatabase.LoadAssetAtPath<LaneGraphData>(MegaCityRoads.GraphPath); g.Prepare(); CollectionAssert.IsEmpty(MegaCityRoads.TightSpots(g));
            foreach (var l in g.lanes) foreach (int n in l.next) Assert.Less(Vector2.Distance(l.PointAt(l.Length), g.lanes[n].PointAt(0f)), 0.1f, $"lane {l.id} -> {n}");
        }
    }
}

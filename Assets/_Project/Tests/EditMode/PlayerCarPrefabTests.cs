using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using RealDrive.Traffic;
using RealDrive.Vehicles;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>Checks the built player prefabs (Real Drive > Vehicles > Build player cars): 4 WheelColliders that match the wheel visuals, mass and CarDefinition set,
    /// wheels on the ground at rest, budgets. Ignored until the prefabs have been built.</summary>
    public class PlayerCarPrefabTests
    {
        const string Dir = "Assets/_Project/Prefabs/PlayerCars";

        static List<GameObject> Prefabs()
        {
            var list = new List<GameObject>();
            if (!AssetDatabase.IsValidFolder(Dir)) return list;
            foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { Dir }))
                list.Add(AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)));
            return list;
        }

        [Test] public void EveryPlayerPrefab_HasFourWheelCollidersMatchingTheVisuals_MassAndDefinition()
        {
            var prefabs = Prefabs();
            if (prefabs.Count == 0) Assert.Ignore("No player prefabs built yet (Real Drive > Vehicles > Build player cars).");
            var failures = new List<string>();
            foreach (var prefab in prefabs)
            {
                var why = new StringBuilder();
                var vc = prefab.GetComponent<VehicleController>();
                var rb = prefab.GetComponent<Rigidbody>();
                if (vc == null || rb == null) { failures.Add(prefab.name + ": no VehicleController/Rigidbody"); continue; }
                var def = vc.Definition;
                if (def == null) { failures.Add(prefab.name + ": no CarDefinition"); continue; }
                string err = def.Validate(); if (err != null) why.Append(" definition: " + err + ";");
                if (def.mass < 800f || def.mass > 3000f) why.Append($" odd mass {def.mass};");
                if (Mathf.Abs(rb.mass - def.mass) > 0.5f) why.Append($" rigidbody mass {rb.mass} != definition {def.mass};");
                var cols = prefab.GetComponentsInChildren<WheelCollider>(true);
                if (cols.Length != 4) { failures.Add($"{prefab.name}: {cols.Length} WheelColliders"); continue; }
                if (vc.Wheels.Count != 4) { failures.Add(prefab.name + ": controller has no 4 wheel slots"); continue; }
                float mean = 0f;
                for (int i = 0; i < 4; i++)
                {
                    var slot = vc.Wheels[i];
                    if (slot.collider == null || slot.visual == null) { why.Append($" wheel{i} missing collider/visual;"); continue; }
                    if ((int)slot.position != i) why.Append($" wheel{i} wrong slot order;");
                    var mf = slot.visual.GetComponentInChildren<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) { why.Append($" wheel{i} has no mesh;"); continue; }
                    float meshRadius = mf.sharedMesh.bounds.extents.y; mean += meshRadius / 4f;
                    Vector3 v = prefab.transform.InverseTransformPoint(slot.visual.position);
                    Vector3 c = prefab.transform.InverseTransformPoint(slot.collider.transform.position);
                    if (Mathf.Abs(v.x - c.x) > 0.02f || Mathf.Abs(v.z - c.z) > 0.02f) why.Append($" wheel{i} collider ({c.x:0.00},{c.z:0.00}) is not at the wheel centre ({v.x:0.00},{v.z:0.00});");
                    if (Mathf.Abs(slot.collider.radius - meshRadius) > 0.03f) why.Append($" wheel{i} collider radius {slot.collider.radius:0.000} vs mesh height/2 {meshRadius:0.000};");
                    // wheels on the ground at rest: the wheel mesh bottom is at y = 0 and the suspension origin is above the wheel centre by less than the travel
                    if (Mathf.Abs(v.y - meshRadius) > 0.03f) why.Append($" wheel{i} bottom at y={v.y - meshRadius:0.000} (should be 0);");
                    float up = c.y - v.y;
                    if (up < 0f || up > def.suspensionTravel) why.Append($" wheel{i} suspension origin {up:0.00} m above the wheel centre (travel {def.suspensionTravel:0.00});");
                    if (Mathf.Abs(slot.collider.suspensionDistance - def.suspensionTravel) > 0.001f) why.Append($" wheel{i} suspension distance != definition;");
                    if (i < 2 && c.z <= 0f || i >= 2 && c.z >= 0f) why.Append($" wheel{i} on the wrong axle;");
                }
                if (Mathf.Abs(def.wheelRadius - mean) > 0.02f) why.Append($" definition wheelRadius {def.wheelRadius:0.000} vs mesh {mean:0.000};");
                if (prefab.GetComponentsInChildren<BoxCollider>(true).Length < 1) why.Append(" no body collider;");
                if (prefab.GetComponent<VehicleLights>() == null) why.Append(" no VehicleLights;");
                var info = prefab.GetComponent<PlayerCarInfo>();
                if (info == null) why.Append(" no PlayerCarInfo;");
                else
                {
                    if (info.triangles > 40000) why.Append($" {info.triangles} triangles;");
                    if (info.drawCalls > 25) why.Append($" {info.drawCalls} draw calls;");
                }
                if (why.Length > 0) failures.Add(prefab.name + ":" + why);
            }
            Assert.IsEmpty(failures, $"{failures.Count}/{prefabs.Count} player cars fail:\n" + string.Join("\n", failures));
        }

        [Test] public void DefaultPlayerCar_Urban_IsBuilt()
        {
            if (Prefabs().Count == 0) Assert.Ignore("No player prefabs built yet.");
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "/urban.prefab"), "default car 'urban' must be built");
        }

        [Test] public void GearDisplay_ShowsROnlyWhenReallyRollingBackwards()
        {
            Assert.IsFalse(VehicleGearDisplay.ShowReverse(true, 0f, false), "brake held at a standstill must not show R");
            Assert.IsFalse(VehicleGearDisplay.ShowReverse(true, -0.2f, false));
            Assert.IsTrue(VehicleGearDisplay.ShowReverse(true, -1.0f, false), "rolling backwards shows R");
            Assert.IsTrue(VehicleGearDisplay.ShowReverse(true, -0.2f, true), "hysteresis keeps R while still creeping back");
            Assert.IsFalse(VehicleGearDisplay.ShowReverse(true, 0f, true));
            Assert.IsFalse(VehicleGearDisplay.ShowReverse(false, -5f, true), "forward gear selected never shows R");
        }

        [Test] public void BrakeLights_FollowTheBrakeInput_ButNotWhileReversing()
        {
            Assert.IsTrue(VehicleLightLogic.BrakeLightsOn(new VehicleTelemetry { BrakeInput = 1f, Gear = 1 }), "brake held at a standstill lights the brake lamps");
            Assert.IsFalse(VehicleLightLogic.BrakeLightsOn(new VehicleTelemetry { BrakeInput = 1f, Gear = -1 }), "pedal used as reverse throttle");
            Assert.IsFalse(VehicleLightLogic.BrakeLightsOn(new VehicleTelemetry { Gear = 1 }));
        }

        [Test] public void LightGroup_Emissive_SetsEmissionColourOnItsOwnMaterialCopies_NoPropertyBlock_AndToggleRenderersWorks()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var r = go.GetComponent<Renderer>();
                var original = r.sharedMaterial;
                var g = new LightGroup { renderers = new[] { r }, emissive = true, emissionOn = new Color(2f, 1f, 0f), emissionDim = new Color(0.5f, 0f, 0f), emissionOff = Color.black };
                g.Set(2); Assert.AreEqual(2f, r.sharedMaterial.GetColor("_EmissionColor").r, 0.001f);
                Assert.AreNotSame(original, r.sharedMaterial, "the lamp renderer owns a copy, the shared asset material is untouched");
                Assert.IsFalse(r.HasPropertyBlock(), "no property block: the renderer stays SRP-batcher compatible");
                g.Set(1); Assert.AreEqual(0.5f, r.sharedMaterial.GetColor("_EmissionColor").r, 0.001f);
                g.Set(0); Assert.AreEqual(0f, r.sharedMaterial.GetColor("_EmissionColor").r, 0.001f);
                var t = new LightGroup { renderers = new[] { r }, toggleRenderers = true };
                t.Set(2); Assert.IsTrue(r.enabled); t.Set(0); Assert.IsFalse(r.enabled);
                Object.DestroyImmediate(r.sharedMaterial);
            }
            finally { Object.DestroyImmediate(go); }
        }

        const string TrafficDir = "Assets/_Project/Prefabs/Traffic";

        [Test] public void EveryTrafficPrefab_KeepsTheInterior_HasColouredPaint_AndWorkingLods()
        {
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { TrafficDir });
            if (guids.Length == 0) Assert.Ignore("No traffic prefabs built yet.");
            var failures = new List<string>();
            foreach (var g in guids)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g));
                var tm = prefab.GetComponent<TrafficCarModel>();
                if (tm == null) { failures.Add(prefab.name + ": no TrafficCarModel"); continue; }
                var why = new StringBuilder();
                if (tm.insideRenderers == null || tm.insideRenderers.Length == 0) { if (tm.triangles > 5000) why.Append(" no Inside (interior) renderer;"); }   // the 2k-triangle models have no interior geometry
                else foreach (var r in tm.insideRenderers) if (r.GetComponent<MeshFilter>().sharedMesh.triangles.Length < 3 * 100) why.Append(" interior has fewer than 100 triangles;");
                var paint = tm.paint != null ? tm.paint.sharedMaterial : null;
                if (paint == null) why.Append(" no paint material;");
                else { var c = paint.GetColor("_BaseColor"); if (c.r > 0.97f && c.g > 0.97f && c.b > 0.97f) why.Append(" paint material is white;"); }
                if (tm.headLights == null && tm.brakeLights == null) why.Append(" no light renderers;");
                // LODs
                var car = Object.Instantiate(prefab); var tc = car.GetComponent<TrafficCar>(); var im = car.GetComponent<TrafficCarModel>();
                try
                {
                    // PROMPT_35: LOD0 = the full model, LOD1 = one ~3k mesh, LOD2 = one ~600 triangle mesh, 3 = nothing; wheels, lights and interior exist only on LOD0
                    bool hasLods = im.lod1 != null && im.lod2 != null;
                    if (!hasLods) why.Append(" no LOD1/LOD2 mesh renderers (run Real Drive > Traffic > Build car LODs);");
                    tc.SetShadows(false);
                    tc.SetLod(0);
                    foreach (var r in car.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r == im.lod1 || r == im.lod2) { if (r.enabled) why.Append(" LOD0 still shows a LOD mesh;"); continue; }
                        if (!r.enabled) why.Append($" LOD0 renderer {r.name} off;");
                    }
                    if (hasLods)
                    {
                        tc.SetShadows(false);
                        tc.SetLod(1);
                        if (!im.lod1.enabled || im.lod2.enabled) why.Append(" LOD1 mesh state wrong;");
                        tc.SetShadows(true);
                        if (!im.lod2.enabled || im.lod2.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) why.Append(" LOD1 near car has no shadows-only proxy;");
                        tc.SetShadows(false);
                        foreach (var r in im.lod0Renderers) if (r != null && r.enabled) why.Append($" LOD1 still draws {r.name};");
                        tc.SetLod(2);
                        if (im.lod1.enabled || !im.lod2.enabled) why.Append(" LOD2 mesh state wrong;");
                        foreach (var r in im.lod0Renderers) if (r != null && r.enabled) why.Append($" LOD2 still draws {r.name};");
                        tc.SetLod(3);
                        tc.SetShadows(false);
                        if (im.lod1.enabled || im.lod2.enabled) why.Append(" LOD3 (culled) still draws;");
                        foreach (var r in im.lod0Renderers) if (r != null && r.enabled) why.Append($" LOD3 still draws {r.name};");
                    }
                }
                finally { Object.DestroyImmediate(car); }
                if (why.Length > 0) failures.Add(prefab.name + ":" + why);
            }
            Assert.IsEmpty(failures, string.Join("\n", failures));
        }
    }
}

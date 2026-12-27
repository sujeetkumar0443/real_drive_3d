using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using RealDrive.Traffic;
using UnityEditor;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>Checks every BUILT traffic car prefab: wheels sit in the body footprint, on the ground, symmetrical, pivots on the wheel centres.</summary>
    public class TrafficCarPrefabTests
    {
        const string Dir = "Assets/_Project/Prefabs/Traffic";

        static Bounds MeshBoundsIn(GameObject root, Renderer r)
        {
            var mf = r.GetComponent<MeshFilter>();
            var m = root.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
            var b = mf.sharedMesh.bounds;
            var res = new Bounds(m.MultiplyPoint3x4(b.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                res.Encapsulate(m.MultiplyPoint3x4(b.center + new Vector3((i & 1) == 0 ? -b.extents.x : b.extents.x, (i & 2) == 0 ? -b.extents.y : b.extents.y, (i & 4) == 0 ? -b.extents.z : b.extents.z)));
            return res;
        }

        [Test]
        public void EveryBuiltCar_HasWheelsInTheRightPlace()
        {
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { Dir });
            if (guids.Length == 0) Assert.Ignore("No traffic prefabs built yet (Real Drive > Traffic > Build car prefabs).");
            var failures = new List<string>();
            foreach (var guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var model = prefab.GetComponent<TrafficCarModel>();
                string id = prefab.name; var why = new StringBuilder();
                if (model == null || model.wheels == null || model.wheels.Length != 4) { failures.Add($"{id}: no model / not 4 wheels"); continue; }

                bool any = false; Bounds body = new Bounds();
                foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.transform.parent != prefab.transform) continue;          // body-side parts only (wheels are deeper)
                    var b = MeshBoundsIn(prefab, r);
                    if (!any) { body = b; any = true; } else body.Encapsulate(b);
                }
                if (!any) { failures.Add($"{id}: no body meshes"); continue; }

                // body side vertices (everything on the root except the wheels): used for the tyre-width check
                var sideVerts = new List<Vector3>();
                foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.transform.parent != prefab.transform) continue;
                    var mesh = r.GetComponent<MeshFilter>().sharedMesh; var mtx = prefab.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                    foreach (var v in mesh.vertices) sideVerts.Add(mtx.MultiplyPoint3x4(v));
                }
                var c = new Vector3[4];
                for (int i = 0; i < 4; i++)
                {
                    var w = model.wheels[i];
                    c[i] = w.pivot.localPosition;
                    var wr = w.spin.GetComponent<MeshFilter>().sharedMesh;
                    // pivot = wheel bounds centre: the wheel mesh is centred on its own pivot
                    if (wr.bounds.center.magnitude > 0.04f) why.Append($" wheel{i} mesh off its pivot by {wr.bounds.center.magnitude:0.000};");
                    if (Mathf.Abs(w.radius - wr.bounds.extents.y) > 0.01f) why.Append($" wheel{i} radius {w.radius:0.00} != mesh extents.y {wr.bounds.extents.y:0.00};");
                    if (c[i].x < body.min.x || c[i].x > body.max.x || c[i].z < body.min.z || c[i].z > body.max.z) why.Append($" wheel{i} centre {c[i]:0.00} outside body {body.min:0.0}..{body.max:0.0};");
                    // the outer tyre face must not stick out past the body side at that z by more than 3 cm
                    float bodyHalf = 0f; foreach (var v in sideVerts) if (Mathf.Abs(v.z - c[i].z) <= w.radius) bodyHalf = Mathf.Max(bodyHalf, Mathf.Abs(v.x));
                    float outer = Mathf.Abs(c[i].x) + wr.bounds.extents.x;
                    if (bodyHalf > 0f && outer > bodyHalf + 0.03f) why.Append($" wheel{i} sticks out {(outer - bodyHalf) * 100f:0} cm (tyre outer {outer:0.00}, body {bodyHalf:0.00});");
                    if (Mathf.Abs(c[i].y - w.radius) > 0.08f) why.Append($" wheel{i} bottom at y={c[i].y - w.radius:0.000};");
                }
                // order FL, FR, RL, RR: front = +z, left = -x
                if (!(c[0].z > 0 && c[1].z > 0 && c[2].z < 0 && c[3].z < 0 && c[0].x < 0 && c[2].x < 0 && c[1].x > 0 && c[3].x > 0)) why.Append(" wheel order/sides wrong;");
                if (Mathf.Abs(c[0].z - c[1].z) > 0.06f) why.Append($" front axle skewed {c[0].z:0.00}/{c[1].z:0.00};");
                if (Mathf.Abs(c[2].z - c[3].z) > 0.06f) why.Append($" rear axle skewed {c[2].z:0.00}/{c[3].z:0.00};");
                if (Mathf.Abs(c[0].x + c[1].x) > 0.12f) why.Append($" front track not centred {c[0].x:0.00}/{c[1].x:0.00};");
                if (Mathf.Abs(c[2].x + c[3].x) > 0.12f) why.Append($" rear track not centred {c[2].x:0.00}/{c[3].x:0.00};");
                if (Mathf.Abs(c[0].x - c[2].x) > 0.15f || Mathf.Abs(c[1].x - c[3].x) > 0.25f) why.Append($" left/right x differ front vs rear ({c[0].x:0.00},{c[2].x:0.00});");
                float mx = (c[0].x + c[1].x + c[2].x + c[3].x) / 4f, mz = (c[0].z + c[1].z + c[2].z + c[3].z) / 4f;
                if (Mathf.Abs(mx) > 0.1f || Mathf.Abs(mz) > 0.1f) why.Append($" wheel middle ({mx:0.00},{mz:0.00}) not over the origin;");
                if (why.Length > 0) failures.Add(id + ":" + why);
            }
            Assert.IsEmpty(failures, $"{failures.Count}/{guids.Length} cars fail the wheel check:\n" + string.Join("\n", failures));
        }
    }
}

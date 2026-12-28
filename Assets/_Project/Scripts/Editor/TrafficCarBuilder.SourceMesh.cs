using System;
using System.Collections.Generic;
using RealDrive.World;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    public static partial class TrafficCarBuilder
    {
        /// <summary>
        /// PROMPT_79: the triangles (with UVs) of the source-model nodes whose name passes `part`, in the built car's space, as one mesh. `keep` filters by triangle centre.
        /// Hidden nodes (the steering wheel) can be asked for too; facing / scale / origin follow the same rules as Process. Null when nothing matches.
        /// </summary>
        public static Mesh SourceMesh(string id, string meshName, Predicate<string> part, Predicate<Vector3> keep = null)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{SourceDir}/{id}/{id}.fbx");
            if (asset == null) return null;
            var inst = UnityEngine.Object.Instantiate(asset);
            inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); inst.transform.localScale = Vector3.one;
            try
            {
                var all = new List<Part>(); var body = new List<Part>(); var wheels = new List<Part>();
                Matrix4x4 toRoot = inst.transform.worldToLocalMatrix;
                foreach (var mr in inst.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var p = new Part { renderer = mr, mesh = mf.sharedMesh, node = toRoot * mr.transform.localToWorldMatrix, name = mr.name };
                    if (IsWheelNode(mr.name)) { wheels.Add(p); continue; }
                    all.Add(p); if (!IsHidden(mr.name)) body.Add(p);
                }
                if (wheels.Count != 4 || body.Count == 0) return null;
                var f = CarSpace(body, wheels, out _);
                var bucket = new MeshBucket();
                foreach (var p in all)
                {
                    if (!part(p.name)) continue;
                    for (int s = 0; s < p.mesh.subMeshCount; s++) Emit(p.mesh, s, f * p.node, bucket, new Color32(255, 255, 255, 0));
                }
                if (keep != null)
                {
                    var kept = new MeshBucket(); var v = bucket.Vertices; var n = bucket.Normals; var uv = bucket.Uvs; var idx = bucket.Indices;
                    for (int i = 0; i + 2 < idx.Count; i += 3)
                    {
                        int a = idx[i], b = idx[i + 1], c = idx[i + 2];
                        if (keep((v[a] + v[b] + v[c]) / 3f)) kept.AddTriangle(v[a], v[b], v[c], n[a], n[b], n[c], uv[a], uv[b], uv[c], new Color32(255, 255, 255, 0));
                    }
                    bucket = kept;
                }
                return bucket.Indices.Count == 0 ? null : MapGeometry.ToMesh(bucket, meshName);
            }
            finally { UnityEngine.Object.DestroyImmediate(inst); }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using RealDrive.World;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    public static partial class TrafficCarBuilder
    {
        /// <summary>One sub-mesh of one source-model node, in the built car's space.</summary>
        public sealed class Piece { public string node, material; public MeshBucket mesh; }

        /// <summary>PROMPT_80: every non-wheel sub-mesh of the model (hidden ones too), with its node and material name.</summary>
        public static List<Piece> SourcePieces(string id)
        {
            var result = new List<Piece>();
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{SourceDir}/{id}/{id}.fbx");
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
                var f = CarSpace(body, wheels, out _);
                foreach (var p in all)
                {
                    var mats = p.renderer.sharedMaterials;
                    for (int s = 0; s < p.mesh.subMeshCount; s++)
                    {
                        var bucket = new MeshBucket();
                        Emit(p.mesh, s, f * p.node, bucket, new Color32(255, 255, 255, 0));
                        result.Add(new Piece { node = p.name.ToLowerInvariant(), material = s < mats.Length && mats[s] != null ? mats[s].name : "", mesh = bucket });
                    }
                }
                return result;
            }
            finally { UnityEngine.Object.DestroyImmediate(inst); }
        }

        /// <summary>The model's own diffuse file, else the shared atlas of the same name from another car's folder.</summary>
        public static string DiffuseFile(string id, string material)
        {
            var own = TextureFile(id, material);
            if (own != null) return own;
            var dirs = Directory.GetDirectories(SourceDir); Array.Sort(dirs, StringComparer.Ordinal);
            foreach (var d in dirs)
            {
                var file = TextureFile(Path.GetFileName(d), material);
                if (file != null) return file;
            }
            return null;
        }
    }
}

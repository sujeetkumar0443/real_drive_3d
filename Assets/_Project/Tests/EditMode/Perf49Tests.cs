using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RealDrive.World;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_49: the "passenger waiting" view stays under the triangle limit; the lighter terrain has no cracks; the far lamp is light.</summary>
    public class Perf49Tests
    {
        [Test]
        public void WaitingView_LastMeasurement_IsAtMost215kTriangles()
        {
            const string path = "Logs/map_stats36.txt";
            if (!File.Exists(path)) Assert.Ignore("no Logs/map_stats36.txt yet (play-mode measurement not run)");
            var m = Regex.Match(File.ReadAllText(path), @"RESULT waiting_view AFTER[^:]*: dc (\d+) sp (\d+) tris (\d+)");
            Assert.IsTrue(m.Success, "no waiting view result line");
            Assert.LessOrEqual(int.Parse(m.Groups[1].Value), 250, "draw calls");
            Assert.LessOrEqual(int.Parse(m.Groups[2].Value), 40, "SetPass calls");
            Assert.LessOrEqual(int.Parse(m.Groups[3].Value), 215000, "triangles");
        }

        [Test]
        public void LightTerrain_IsSmaller_AndHasNoCracks()
        {
            int n = MapTerrainMesh.FineCells, stride = n + 1, checkedChunks = 0;
            long fullSum = 0, lightSum = 0;
            foreach (var plan in MapTerrainMesh.Plan().Where(p => p.tier == 0 && p.collider))
            {
                var mesh = MapTerrainMesh.BuildChunk(plan);
                var full = mesh.triangles;
                var light = TerrainRenderSimplifier.Indices(mesh.vertices, mesh.colors32, full, n, false, false, false, false);
                Assert.IsNotNull(light, plan.Name);
                fullSum += full.Length / 3; lightSum += light.Count / 3; checkedChunks++;
                // without skirts every edge is shared by two triangles, except on the chunk border, which keeps every vertex
                var edges = new Dictionary<(int, int), int>();
                for (int i = 0; i < light.Count; i += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int a = light[i + k], b = light[i + (k + 1) % 3];
                        var key = a < b ? (a, b) : (b, a);
                        edges[key] = edges.TryGetValue(key, out int c) ? c + 1 : 1;
                    }
                int border = 0;
                foreach (var e in edges)
                {
                    if (e.Value == 2) continue;
                    Assert.AreEqual(1, e.Value, plan.Name + ": edge used more than twice");
                    int ax = e.Key.Item1 % stride, az = e.Key.Item1 / stride, bx = e.Key.Item2 % stride, bz = e.Key.Item2 / stride;
                    Assert.IsTrue((ax == bx && (ax == 0 || ax == n)) || (az == bz && (az == 0 || az == n)), $"{plan.Name}: open edge inside the chunk ({ax},{az})-({bx},{bz})");
                    Assert.AreEqual(1, Mathf.Abs(ax - bx) + Mathf.Abs(az - bz), plan.Name + ": a border vertex was skipped");
                    border++;
                }
                Assert.AreEqual(n * 4, border, plan.Name + ": border edges");
                Object.DestroyImmediate(mesh);

            }
            Assert.Greater(checkedChunks, 0);
            Assert.Less(lightSum, fullSum * 3 / 4, "the light terrain should save at least a quarter");
        }

        [Test]
        public void FarLamp_IsLight_AndAsTallAsTheNearLamp()
        {
            var near = MapMeshBuilder.BuildLampMesh(6f);
            var far = MapMeshBuilder.BuildFarLampMesh(6f);
            Assert.LessOrEqual(far.triangles.Length / 3, 60);
            Assert.AreEqual(near.bounds.max.y, far.bounds.max.y, 0.15f);
            Assert.AreEqual(near.bounds.max.z, far.bounds.max.z, 0.15f);
            Object.DestroyImmediate(near); Object.DestroyImmediate(far);
        }
    }
}

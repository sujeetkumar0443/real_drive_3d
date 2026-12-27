using System.IO;
using System.Linq;
using System.Text;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>PROMPT_64: facts about the city that the map model is made from (Logs/p64_city.txt). Read only.</summary>
    public static class MapBoxInspect
    {
        public static void RunBatch()
        {
            var sb = new StringBuilder(); var net = AssetDatabase.LoadAssetAtPath<RoadNetworkData>(MegaCityRoads.NetworkPath); float total = 0f;
            for (int i = 0; i < net.segments.Count; i++)
            {
                var s = net.segments[i]; float len = net.Centerline(i).Length; total += len; Vector2 A = new Vector2(s.line[0].x, s.line[0].z) - net.nodes[s.a].pos, B = new Vector2(s.line[s.line.Length - 1].x, s.line[s.line.Length - 1].z) - net.nodes[s.b].pos;
                sb.AppendLine($"seg {i} nodes {s.a}-{s.b} {len:0} m width {net.WidthOf(i):0.0} {(s.elevated ? "ELEVATED " : "")}y {s.line.Min(p => p.y):0.0}..{s.line.Max(p => p.y):0.0} ends {s.line[0].y:0.0},{s.line[s.line.Length - 1].y:0.0} points {s.line.Length} off the node {A.magnitude:0.0} / {B.magnitude:0.0}");
            }
            sb.AppendLine($"roads {net.segments.Count}, {total:0} m, nodes {net.nodes.Count}");
            var day = MegaCityBuilder.OpenDay(OpenSceneMode.Single); var items = MegaCityBuilder.Collect(day);
            foreach (var g in items.GroupBy(i => i.model + "/" + i.mesh.name).OrderBy(g => g.Key))
            {
                var f = g.First(); var mats = f.r.sharedMaterials; int tris = 0; for (int s = 0; s < f.mesh.subMeshCount; s++) tris += (int)f.mesh.GetIndexCount(s) / 3;
                sb.AppendLine($"{g.Key} x{g.Count()} tris {tris} size {f.r.bounds.size:0.0} y {g.Min(i => i.r.bounds.min.y):0.0}..{g.Max(i => i.r.bounds.max.y):0.0} at {f.r.bounds.center:0} layers {string.Join(",", mats.Where(m => m).Select(m => m.name + ":" + MegaCityBuilder.LayerOf(f.model, m.name)).Distinct().Take(9))}");
            }
            foreach (var e in AssetDatabase.LoadAssetAtPath<DestinationCatalog>("Assets/_Project/Resources/DestinationCatalog_MegaCity.asset").entries) sb.AppendLine($"place {e.id} '{e.displayName}' {e.kind} building {e.buildingCenter:0} drop {e.drop:0}");
            File.WriteAllText("Logs/p64_city.txt", sb.ToString());
        }
    }
}

using System.Collections.Generic;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.Tests
{
    public class MapTests
    {
        const int Seed = 7;

        static RoadNetworkData Net(int seed = Seed) => RoadNetworkFactory.CreateDefault(seed);

        static MapSettings Cfg() => ScriptableObject.CreateInstance<MapSettings>();

        sealed class Built { public RoadNetworkData net; public MapSettings cfg; public MapGeometry geo; public RoadGeometryResult roads; public MapLayout layout; }

        static Built Build(int seed)
        {
            var b = new Built { net = Net(seed), cfg = Cfg() };
            b.geo = new MapGeometry(b.net.mapHalfSize, b.cfg.chunkSize);
            b.roads = RoadGeometryBuilder.Build(b.net, b.cfg, b.geo);
            b.layout = MapLayoutGenerator.Generate(b.net, b.cfg, b.roads, seed);
            MapMeshBuilder.BuildStatic(b.net, b.cfg, b.layout, b.geo);
            return b;
        }

        // ------------------------------------------------------------------ road network connectivity

        [Test]
        public void DefaultNetwork_IsValid_NoProblems()
        {
            var net = Net();
            Assert.That(net.Validate(), Is.Empty, string.Join("; ", net.Validate()));
        }

        [Test]
        public void EveryRoadNodeIsReachable_FromEveryOtherNode()
        {
            var net = Net();
            Assert.That(net.UnreachableNodes(), Is.Empty);
        }

        [Test]
        public void OnlyDeadEnd_IsTheCulDeSac()
        {
            var net = Net();
            Assert.That(net.UnintendedDeadEnds(), Is.Empty);
            int deadEnds = 0, cul = 0;
            for (int i = 0; i < net.nodes.Count; i++) { if (net.Degree(i) == 1) deadEnds++; if (net.nodes[i].culDeSac) cul++; }
            Assert.AreEqual(1, deadEnds);
            Assert.AreEqual(1, cul);
        }

        [Test]
        public void Network_HasThreeWayAndFourWayJunctions_CurvesAndAHighwayStraight()
        {
            var net = Net();
            int three = 0, four = 0;
            for (int i = 0; i < net.nodes.Count; i++) { int d = net.Degree(i); if (d == 3) three++; if (d == 4) four++; }
            Assert.Greater(three, 4, "3-way junctions");
            Assert.Greater(four, 4, "4-way junctions");
            int curved = 0; float highwayLen = 0f;
            for (int i = 0; i < net.segments.Count; i++)
            {
                if (net.segments[i].curved) curved++;
                if (net.segments[i].kind == RoadKind.Highway) highwayLen += net.Centerline(i).Length;
            }
            Assert.GreaterOrEqual(curved, 4, "curved roads");
            Assert.GreaterOrEqual(highwayLen, 450f, "highway straight length");
            // the highway pieces lie on one straight line
            float z = float.NaN;
            foreach (var s in net.segments)
            {
                if (s.kind != RoadKind.Highway) continue;
                Assert.IsFalse(s.curved);
                Assert.AreEqual(net.nodes[s.a].pos.y, net.nodes[s.b].pos.y, 0.01f);
                if (float.IsNaN(z)) z = net.nodes[s.a].pos.y; else Assert.AreEqual(z, net.nodes[s.a].pos.y, 0.01f);
            }
        }

        [Test]
        public void RingRoad_IsOneClosedLoop()
        {
            var net = Net();
            var ringDegree = new Dictionary<int, int>();
            var adj = new Dictionary<int, List<int>>();
            foreach (var s in net.segments)
            {
                if (s.kind != RoadKind.Ring && s.kind != RoadKind.Highway) continue;
                foreach (int n in new[] { s.a, s.b }) { ringDegree.TryGetValue(n, out int d); ringDegree[n] = d + 1; if (!adj.ContainsKey(n)) adj[n] = new List<int>(); }
                adj[s.a].Add(s.b); adj[s.b].Add(s.a);
            }
            foreach (var kv in ringDegree) Assert.AreEqual(2, kv.Value, $"ring node {kv.Key} must have exactly 2 ring links");
            var seen = new HashSet<int>(); var stack = new Stack<int>(); int first = -1;
            foreach (var k in adj.Keys) { first = k; break; }
            stack.Push(first);
            while (stack.Count > 0) { int n = stack.Pop(); if (!seen.Add(n)) continue; foreach (int m in adj[n]) stack.Push(m); }
            // PROMPT_34: the map has two ring loops (the original inner ring + highway, and the new outer ring); each one must be a single closed loop
            int loops = 0; var all = new HashSet<int>();
            foreach (var k in adj.Keys)
            {
                if (all.Contains(k)) continue;
                loops++; var st = new Stack<int>(); st.Push(k); int size = 0;
                while (st.Count > 0) { int n = st.Pop(); if (!all.Add(n)) continue; size++; foreach (int m in adj[n]) st.Push(m); }
                Assert.GreaterOrEqual(size, 8, "a ring loop has at least 8 nodes");
            }
            Assert.AreEqual(2, loops, "inner ring + highway loop, and the outer ring loop");
        }

        [Test]
        public void RoutePlanner_CoversEveryRoad_AndStaysOnTheMap()
        {
            var net = Net();
            var route = RoadRoutePlanner.Plan(net, 0, 8f);
            Assert.AreEqual(net.segments.Count, route.covered.Count, "all roads reachable by one continuous drive");
            Assert.Greater(route.length, 8000f);
            foreach (var p in route.points) Assert.LessOrEqual(Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)), net.mapHalfSize);
        }

        [Test]
        public void NetworkValidation_DetectsADisconnectedRoad()
        {
            var net = Net();
            net.nodes.Add(new RoadNode { pos = new Vector2(10, 10) });
            net.nodes.Add(new RoadNode { pos = new Vector2(20, 10) });
            net.segments.Add(new RoadSegment { a = net.nodes.Count - 2, b = net.nodes.Count - 1, kind = RoadKind.Street });
            Assert.That(net.UnreachableNodes(), Is.Not.Empty);
            Assert.That(net.Validate(), Is.Not.Empty);
        }

        // ------------------------------------------------------------------ surfaces

        GameObject _go;

        [TearDown]
        public void TearDown() { if (_go != null) Object.DestroyImmediate(_go); _go = null; }

        [Test]
        public void SurfaceLookup_ReturnsMarkedType_AndAsphaltForUnmarked()
        {
            _go = new GameObject("surface");
            var box = _go.AddComponent<BoxCollider>();
            _go.AddComponent<SurfaceMarker>().Surface = SurfaceType.Grass;
            Assert.AreEqual(SurfaceType.Grass, SurfaceLookup.FromCollider(box));
            _go.GetComponent<SurfaceMarker>().Surface = SurfaceType.Dirt;
            Assert.AreEqual(SurfaceType.Dirt, SurfaceLookup.FromCollider(box));
            var other = new GameObject("plain"); var oc = other.AddComponent<BoxCollider>();
            Assert.AreEqual(SurfaceType.Asphalt, SurfaceLookup.FromCollider(oc));
            Object.DestroyImmediate(other);
            Assert.AreEqual(SurfaceType.Asphalt, SurfaceLookup.FromCollider(null));
        }

        [Test]
        public void SurfaceLookup_AtPosition_FindsTheSurfaceBelow()
        {
            _go = new GameObject("floor"); _go.transform.position = new Vector3(1000, 0, 1000);
            var c = _go.AddComponent<BoxCollider>(); c.size = new Vector3(20, 1, 20); c.center = new Vector3(0, -0.5f, 0);
            _go.AddComponent<SurfaceMarker>().Surface = SurfaceType.Dirt;
            Physics.SyncTransforms();
            Assert.IsTrue(SurfaceLookup.AtPosition(new Vector3(1002, 0.5f, 1003), out var s));
            Assert.AreEqual(SurfaceType.Dirt, s);
            Assert.IsFalse(SurfaceLookup.AtPosition(new Vector3(5000, 0.5f, 5000), out _));
        }

        [Test]
        public void SurfaceGrip_LooseSurfacesGripLessThanAsphalt()
        {
            Assert.AreEqual(1f, SurfaceProperties.Grip(SurfaceType.Asphalt), 1e-5f);
            Assert.Less(SurfaceProperties.Grip(SurfaceType.Grass), SurfaceProperties.Grip(SurfaceType.Dirt));
            Assert.Less(SurfaceProperties.Grip(SurfaceType.Dirt), SurfaceProperties.Grip(SurfaceType.Asphalt));
            Assert.IsTrue(SurfaceProperties.LeavesSkidMarks(SurfaceType.Asphalt));
            Assert.IsFalse(SurfaceProperties.LeavesSkidMarks(SurfaceType.Grass));
        }

        // ------------------------------------------------------------------ spawn points + layout sanity

        [Test]
        public void SpawnPoints_AreOnRoadOrDirt_InsideTheMap_AndNotInBuildings()
        {
            var b = Build(Seed);
            var clr = new RoadClearance(b.net);
            Assert.GreaterOrEqual(b.layout.spawns.Count, 5);
            bool highway = false;
            foreach (var s in b.layout.spawns)
            {
                var p = new Vector2(s.pos.x, s.pos.z);
                Assert.Less(Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)), b.net.mapHalfSize - 20f, s.name);
                bool onRoad = clr.IsOnAsphalt(p, b.net);
                bool onDirt = false;
                foreach (var d in b.layout.dirtPatches)
                    if (Mathf.Abs(p.x - d.center.x) < d.size.x * 0.5f && Mathf.Abs(p.y - d.center.y) < d.size.y * 0.5f) onDirt = true;
                Assert.IsTrue(onRoad || onDirt, $"spawn '{s.name}' at {p} is neither on asphalt nor on a dirt patch");
                foreach (var bd in b.layout.buildings)
                    Assert.Greater((bd.center - p).magnitude, Mathf.Min(bd.size.x, bd.size.y) * 0.5f + 1f, $"spawn '{s.name}' inside a building");
                if (s.name.Contains("Highway") && Mathf.Abs(s.pos.z + 400f) < 10f) highway = true;
            }
            Assert.IsTrue(highway, "there is a spawn point on the highway");
        }

        [Test]
        public void Buildings_KeepClearOfRoads_AndDoNotOverlap()
        {
            var b = Build(Seed);
            var clr = new RoadClearance(b.net);
            Assert.Greater(b.layout.buildings.Count, 150);
            var types = new HashSet<BuildingType>();
            for (int i = 0; i < b.layout.buildings.Count; i++)
            {
                var bd = b.layout.buildings[i];
                types.Add(bd.type);
                Assert.GreaterOrEqual(clr.Clearance(bd.center), b.cfg.buildingSetback, "building centre clear of roads");
                for (int j = i + 1; j < b.layout.buildings.Count; j++)
                {
                    var o = b.layout.buildings[j];
                    float r1 = bd.size.magnitude * 0.5f, r2 = o.size.magnitude * 0.5f;
                    if ((bd.center - o.center).magnitude > r1 + r2) continue;
                    Assert.Greater((bd.center - o.center).magnitude, 0.3f * (r1 + r2), "buildings not stacked");
                }
            }
            Assert.AreEqual(3, types.Count, "low, mid and tall buildings exist");
        }

        [Test]
        public void RoadSurfaceTriangles_FaceUp_AndHaveNoNaN()
        {
            var b = Build(Seed);
            int checkedTris = 0;
            foreach (int cell in b.geo.UsedCells())
                foreach (var layer in new[] { MapLayer.RoadStreet, MapLayer.RoadRing, MapLayer.Asphalt, MapLayer.Markings })
                {
                    if (!b.geo.TryGet(layer, cell, out var bucket)) continue;
                    for (int i = 0; i < bucket.Indices.Count; i += 3)
                    {
                        Vector3 v0 = bucket.Vertices[bucket.Indices[i]], v1 = bucket.Vertices[bucket.Indices[i + 1]], v2 = bucket.Vertices[bucket.Indices[i + 2]];
                        Assert.IsFalse(float.IsNaN(v0.x + v1.y + v2.z));
                        Vector3 n = Vector3.Cross(v1 - v0, v2 - v0);
                        Assert.Greater(n.y, 0f, $"{layer} triangle faces down");
                        checkedTris++;
                    }
                }
            Assert.Greater(checkedTris, 500);
        }

        // ------------------------------------------------------------------ determinism

        [Test]
        public void Generator_SameSeed_SameMap()
        {
            var a = Build(Seed); var b = Build(Seed);
            Assert.AreEqual(a.net.ContentHash(), b.net.ContentHash(), "network");
            Assert.AreEqual(a.layout.ContentHash(), b.layout.ContentHash(), "layout");
            Assert.AreEqual(a.geo.ContentHash(), b.geo.ContentHash(), "geometry");
            Assert.AreEqual(a.layout.buildings.Count, b.layout.buildings.Count);
            Assert.AreEqual(a.geo.TotalTriangles(), b.geo.TotalTriangles());
        }

        [Test]
        public void Generator_DifferentSeed_DifferentMap()
        {
            var a = Build(Seed); var b = Build(Seed + 1);
            Assert.AreNotEqual(a.layout.ContentHash(), b.layout.ContentHash());
        }

        [Test]
        public void Mesh_FromBucket_Is32BitWhenLarge()
        {
            var bucket = new MeshBucket();
            for (int i = 0; i < 25000; i++) bucket.AddFlat(new Vector3(i, 0, 0), new Vector3(i, 0, 1), new Vector3(i + 1, 0, 0), Vector3.up, Vector2.zero, Vector2.zero, Vector2.zero, Color.white);
            var mesh = MapGeometry.ToMesh(bucket, "big");
            Assert.AreEqual(UnityEngine.Rendering.IndexFormat.UInt32, mesh.indexFormat);
            Assert.AreEqual(25000, mesh.triangles.Length / 3);
            Object.DestroyImmediate(mesh);
        }

        // ------------------------------------------------------------------ generated scene (integration)

        [Test]
        public void GeneratedScene_EverySpawnHasGroundBelow_AndSurfaceMarkers()
        {
            const string path = "Assets/_Project/Scenes/World_Test.unity";
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                MapRoot root = null;
                foreach (var go in scene.GetRootGameObjects()) { root = go.GetComponentInChildren<MapRoot>(true); if (root != null) break; }
                if (root == null) Assert.Ignore($"World_Test (valid {scene.IsValid()}, loaded {scene.isLoaded}, roots {scene.rootCount}) has no generated map yet (run Real Drive > Generate Map).");
                Physics.SyncTransforms();
                Assert.GreaterOrEqual(root.Spawns.Count, 5);
                foreach (var sp in root.Spawns)
                {
                    bool hit = Physics.Raycast(sp.transform.position + Vector3.up * 5f, Vector3.down, out RaycastHit h, 20f, ~0, QueryTriggerInteraction.Ignore);
                    Assert.IsTrue(hit, $"spawn '{sp.Label}' has no collider below it");
                    var surface = SurfaceLookup.FromCollider(h.collider);
                    Assert.IsTrue(surface == SurfaceType.Asphalt || surface == SurfaceType.Dirt, $"spawn '{sp.Label}' stands on {surface}");
                }
                // grass outside the city
                Assert.IsTrue(SurfaceLookup.AtPosition(new Vector3(450f, 0f, -300f), out var grass));
                Assert.AreEqual(SurfaceType.Grass, grass);
                // dirt patch
                Assert.IsTrue(SurfaceLookup.AtPosition(new Vector3(-322f, 0.5f, 0f), out var dirt));
                Assert.AreEqual(SurfaceType.Dirt, dirt);
                // a road
                Assert.IsTrue(SurfaceLookup.AtPosition(new Vector3(2.5f, 0.5f, 60f), out var road));
                Assert.AreEqual(SurfaceType.Asphalt, road);
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }
    }
}

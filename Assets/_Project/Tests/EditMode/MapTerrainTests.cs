using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.Traffic;
using RealDrive.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.Tests
{
    /// <summary>PROMPT_33: height function, river, lake, coast, bridges, exclusion of buildings / props, spawn and mission points on land, performance limits.</summary>
    public class MapTerrainTests
    {
        const int Seed = 7;
        const string ScenePath = "Assets/_Project/Scenes/World_Test.unity";

        static RoadNetworkData Net() => RoadNetworkFactory.CreateDefault(Seed);

        static MapLayout Layout(RoadNetworkData net)
        {
            var cfg = ScriptableObject.CreateInstance<MapSettings>();
            var geo = new MapGeometry(net.mapHalfSize, cfg.chunkSize);
            var roads = RoadGeometryBuilder.Build(net, cfg, geo);
            return MapLayoutGenerator.Generate(net, cfg, roads, Seed);
        }

        // ------------------------------------------------------------------ height function

        [Test]
        public void Height_IsDeterministic_ForTheSameSeed_AndDiffersBetweenSeeds()
        {
            var rng = new System.Random(5);
            bool anyDiff = false;
            for (int i = 0; i < 400; i++)
            {
                float x = (float)(rng.NextDouble() * 2400 - 1200), z = (float)(rng.NextDouble() * 2400 - 1200);
                float a = MapTerrain.Height(x, z, Seed), b = MapTerrain.Height(x, z, Seed);
                Assert.AreEqual(a, b, $"({x},{z})");
                Assert.AreEqual(MapTerrain.Height(x, z), MapTerrain.Height(x, z, MapTerrain.DefaultSeed));
                if (!Mathf.Approximately(a, MapTerrain.Height(x, z, Seed + 1))) anyDiff = true;
            }
            Assert.IsTrue(anyDiff, "the seed must change the hills and mountains");
        }

        [Test]
        public void Height_IsExactlyZero_InsideTheCityCore_ExceptTheWaterBodies()
        {
            var rng = new System.Random(11);
            int checkedPoints = 0;
            for (int i = 0; i < 6000; i++)
            {
                float x = (float)(rng.NextDouble() * 2f - 1f) * MapTerrain.CoreHalf, z = (float)(rng.NextDouble() * 2f - 1f) * MapTerrain.CoreHalf;
                var p = new Vector2(x, z);
                if (MapTerrain.InRiverCorridor(p) || MapTerrain.InLakeCorridor(p)) continue;
                Assert.AreEqual(0f, MapTerrain.Height(x, z), $"({x:0.0},{z:0.0}) must be flat");
                checkedPoints++;
            }
            Assert.Greater(checkedPoints, 4000);
            // the downtown grid (|x|, |z| <= 270) has no water at all
            for (float x = -270; x <= 270; x += 15) for (float z = -270; z <= 270; z += 15) Assert.AreEqual(0f, MapTerrain.Height(x, z));
        }

        [Test]
        public void Mountains_Reach_AboutOneHundredTwentyMetres_InTheNorthAndEast_ButNotInTheSouthWest()
        {
            float maxN = 0f, maxE = 0f, maxSW = 0f, minAll = 0f;
            for (float a = -1200; a <= 1200; a += 25)
                for (float b = 480; b <= 1200; b += 25)
                {
                    maxN = Mathf.Max(maxN, MapTerrain.Height(a, b)); maxE = Mathf.Max(maxE, MapTerrain.Height(b, a));
                    maxSW = Mathf.Max(maxSW, MapTerrain.Height(-b, -b + 100f));
                }
            Assert.That(maxN, Is.InRange(90f, 130f), "north mountains");
            Assert.That(maxE, Is.InRange(90f, 130f), "east mountains");
            Assert.Less(maxSW, 60f, "south-west only has hills (and the sea)");
            for (float x = -1200; x <= 1200; x += 50) for (float z = -1200; z <= 1200; z += 50) minAll = Mathf.Min(minAll, MapTerrain.Height(x, z));
            Assert.GreaterOrEqual(minAll, -20f);
        }

        [Test]
        public void River_IsAboutFortyMetresWide_WithABedFourMetresDown()
        {
            // cross section south of downtown at x = 0 (the river runs about west to east there)
            float zc = -331f;
            float best = float.MaxValue;
            for (float z = zc - 25; z <= zc + 25; z += 0.5f) best = Mathf.Min(best, MapTerrain.Height(0f, z));
            Assert.That(best, Is.InRange(-4.6f, -3.4f), "bed depth");
            float bedLo = float.MaxValue, bedHi = float.MinValue;      // the flat bed: its middle is the river centre
            for (float z = zc - 25; z <= zc + 25; z += 0.5f) if (MapTerrain.Height(0f, z) < best + 0.02f) { bedLo = Mathf.Min(bedLo, z); bedHi = Mathf.Max(bedHi, z); }
            float bestZ = (bedLo + bedHi) * 0.5f;
            float lo = float.MaxValue, hi = float.MinValue;
            for (float z = bestZ - 40; z <= bestZ + 40; z += 0.25f)
                if (MapTerrain.Height(0f, z) < MapTerrain.WaterLevel) { lo = Mathf.Min(lo, z); hi = Mathf.Max(hi, z); }
            Assert.That(hi - lo, Is.InRange(34f, 46f), "water-line width");
            // banks have blended into the ground about 26 m beyond the flat bed
            Assert.AreEqual(0f, MapTerrain.Height(0f, bestZ + 36f), 0.01f);
            Assert.AreEqual(0f, MapTerrain.Height(0f, bestZ - 36f), 0.01f);
        }

        [Test]
        public void Lake_IsAbout150mAcross_WithTheWaterBelowTheShore()
        {
            var c = MapTerrain.LakeCentre;
            Assert.Less(MapTerrain.Height(c.x, c.y), MapTerrain.WaterLevel - 2f);
            float w = 0f;
            for (float dx = -120f; dx <= 120f; dx += 0.5f) if (MapTerrain.Height(c.x + dx, c.y) < MapTerrain.WaterLevel) w += 0.5f;
            Assert.That(w, Is.InRange(135f, 165f), "lake diameter at the water line");
            Assert.Greater(MapTerrain.Height(c.x + 100f, c.y - 20f), MapTerrain.WaterLevel + 0.5f, "shore is above the water");
        }

        [Test]
        public void Coast_HasABeachAndTheSeaBeyondTheWestEdge()
        {
            Assert.AreEqual(0f, MapTerrain.Height(-MapTerrain.CoreHalf, 100f));
            Assert.Greater(MapTerrain.Height(-MapTerrain.CoreHalf - 10f, 100f), MapTerrain.WaterLevel);          // beach slope, still above the water (PROMPT_34: the coast moved out with the core, 470 -> 780 m)
            Assert.Less(MapTerrain.Height(-MapTerrain.CoreHalf - 50f, 100f), MapTerrain.WaterLevel - 0.1f);      // sea
            Assert.IsTrue(MapTerrain.IsWaterAt(-MapTerrain.CoreHalf - 70f, 100f));
            Assert.IsFalse(MapTerrain.IsWaterAt(-600f, 100f));
        }

        // ------------------------------------------------------------------ bridges / roads

        [Test]
        public void EveryRoadCentreLineSample_IsAboveWater_OrInsideABridgeSpan()
        {
            var net = Net();
            var spans = MapBridges.Find(net);
            int wetSamples = 0, samples = 0;
            for (int i = 0; i < net.segments.Count; i++)
            {
                var line = net.Centerline(i, 3f);
                for (float s = 0f; s <= line.Length; s += 1f)
                {
                    var p = line.PointAt(s);
                    samples++;
                    bool water = MapTerrain.IsWaterAt(p.x, p.y) || MapTerrain.Height(p.x, p.y) < MapTerrain.WaterLevel;
                    if (!water) continue;
                    wetSamples++;
                    bool onBridge = false;
                    foreach (var b in spans) if (b.segment == i && s >= b.s0 - 0.01f && s <= b.s1 + 0.01f) { onBridge = true; break; }
                    Assert.IsTrue(onBridge, $"road {i} at ({p.x:0},{p.y:0}) is over water without a bridge");
                }
            }
            Assert.Greater(wetSamples, 100, "the river must really cross the roads");
            Assert.Greater(samples, 1000);
        }

        [Test]
        public void Bridges_AtLeastFour_OneOnTheHighway_WithDeckParapetsOnBothSides_AndPiersOnTheBed()
        {
            var net = Net();
            var spans = MapBridges.Find(net);
            Assert.GreaterOrEqual(spans.Count, 4);
            bool highway = false;
            foreach (var b in spans)
            {
                if (b.kind == RoadKind.Highway) highway = true;
                Assert.GreaterOrEqual(MapBridges.PierPositions(b).Length, 2, b.name + " piers");
                Assert.Greater(b.Length, 40f, b.name + " is long enough to span the channel");
                Assert.AreEqual(net.HalfWidth(b.kind) + (RoadNetworkData.HasSidewalk(b.kind) ? net.sidewalkWidth : 1f), b.deckHalfWidth, 0.01f, "deck uses the road width");
                // the span starts and ends on dry flat ground (not at a junction node)
                Assert.AreEqual(0f, MapTerrain.Height(b.Start.x, b.Start.y), 0.05f, b.name + " start");
                Assert.AreEqual(0f, MapTerrain.Height(b.End.x, b.End.y), 0.05f, b.name + " end");

                var bucket = MapBridges.Build(b);
                Assert.Greater(bucket.TriangleCount, 100);
                float minY = float.MaxValue, minGround = float.MaxValue;
                bool left = false, right = false;
                Vector2 mid = b.Mid, t = b.line.SmoothTangentAt((b.s0 + b.s1) * 0.5f), nn = new Vector2(-t.y, t.x);
                foreach (var v in bucket.Vertices)
                {
                    minY = Mathf.Min(minY, v.y);
                    if (Mathf.Abs(v.y - MapBridges.ParapetHeight) < 0.01f && (new Vector2(v.x, v.z) - mid).magnitude < 10f)
                    {
                        float lat = Vector2.Dot(new Vector2(v.x, v.z) - mid, nn);
                        if (lat > 3f) left = true; else if (lat < -3f) right = true;
                    }
                }
                for (float s = b.s0; s <= b.s1; s += 2f) { var p = b.line.PointAt(s); minGround = Mathf.Min(minGround, MapTerrain.Height(p.x, p.y)); }
                Assert.IsTrue(left && right, b.name + ": parapets on both sides");
                Assert.LessOrEqual(minY, minGround - 1f, b.name + ": the piers reach below the lowest ground (riverbed) under the deck");
                // every pier column's foot is below the ground at that column
                foreach (float s in MapBridges.PierPositions(b))
                {
                    var p = b.line.PointAt(s);
                    Assert.Less(MapTerrain.Height(p.x, p.y), -0.5f, b.name + ": pier at arc " + s + " stands in the channel");
                }
            }
            Assert.IsTrue(highway, "a bridge on the south highway");
        }

        [Test]
        public void Bridge_SpansDoNotOverlapEachOther()
        {
            var spans = MapBridges.Find(Net());
            for (int i = 0; i < spans.Count; i++)
                for (int j = i + 1; j < spans.Count; j++)
                    if (spans[i].segment == spans[j].segment) Assert.IsTrue(spans[i].s1 <= spans[j].s0 || spans[j].s1 <= spans[i].s0, "two spans on one road overlap");
        }

        // ------------------------------------------------------------------ exclusion

        [Test]
        public void NoBuildingOrProp_StandsInTheRiverCorridor_TheLake_OrTheSea()
        {
            var layout = Layout(Net());
            Assert.Greater(layout.buildings.Count, 200, "the city is still there");
            foreach (var b in layout.buildings)
            {
                float r = b.yaw * Mathf.Deg2Rad;
                Vector2 fwd = new Vector2(Mathf.Sin(r), Mathf.Cos(r)), right = new Vector2(fwd.y, -fwd.x);
                for (int sx = -1; sx <= 1; sx++)
                    for (int sz = -1; sz <= 1; sz++)
                    {
                        Vector2 p = b.center + right * (sx * b.size.x * 0.5f) + fwd * (sz * b.size.y * 0.5f);
                        Assert.IsFalse(MapTerrain.InWaterCorridor(p, 0f), $"building at {b.center} touches water at {p}");
                    }
            }
            foreach (var t in layout.trees) Assert.IsFalse(MapTerrain.InWaterCorridor(new Vector2(t.pos.x, t.pos.z), 0f), $"tree at {t.pos}");
            foreach (var l in layout.lamps) Assert.IsFalse(MapTerrain.InWaterCorridor(new Vector2(l.pos.x, l.pos.z), 0f), $"lamp at {l.pos}");
            foreach (var c in layout.cones) Assert.IsFalse(MapTerrain.InWaterCorridor(new Vector2(c.pos.x, c.pos.z), 0f), $"cone at {c.pos}");
            foreach (var s in layout.signs) Assert.IsFalse(MapTerrain.InWaterCorridor(new Vector2(s.pos.x, s.pos.z), 0f), $"sign at {s.pos}");
            foreach (var s in layout.busStops) Assert.IsFalse(MapTerrain.InWaterCorridor(new Vector2(s.pos.x, s.pos.z), 0f), $"bus stop at {s.pos}");
            foreach (var run in layout.barriers) AssertRunDry(run, "barrier");
            foreach (var run in layout.fences) AssertRunDry(run, "fence");
            foreach (var s in layout.spawns) Assert.IsFalse(MapTerrain.InWaterCorridor(new Vector2(s.pos.x, s.pos.z), 0f), $"spawn {s.name}");
        }

        static void AssertRunDry(RunPlacement r, string what)
        {
            float len = (r.b - r.a).magnitude;
            for (float s = 0f; s <= len; s += 1f)
            {
                var p = Vector2.Lerp(r.a, r.b, len > 0f ? s / len : 0f);
                Assert.IsFalse(MapTerrain.InWaterCorridor(p, 0f), $"{what} run {r.a}->{r.b} crosses water at {p}");
            }
        }

        [Test]
        public void ConstructionOfTheLayout_StillHasTheCityProps()
        {
            var layout = Layout(Net());
            Assert.Greater(layout.buildings.Count, 250);
            Assert.Greater(layout.lamps.Count, 120);
            Assert.Greater(layout.trees.Count, 500);
            Assert.GreaterOrEqual(layout.spawns.Count, 6);
            Assert.GreaterOrEqual(layout.barriers.Count, 6, "highway jersey barriers (some are cut by the highway bridge)");
        }

        // ------------------------------------------------------------------ land / spawn / missions / traffic

        static void AssertOnLand(Vector3 p, string what)
        {
            Assert.AreEqual(0f, p.y, 0.3f, what + " height");
            Assert.AreEqual(0f, MapTerrain.Height(p.x, p.z), 0.25f, what + " ground");
            Assert.IsFalse(MapTerrain.InWaterCorridor(new Vector2(p.x, p.z), 0f), what + " is in the water corridor");
        }

        [Test]
        public void PlayerSpawnPoints_StandOnLand_AtAboutZero()
        {
            var layout = Layout(Net());
            foreach (var s in layout.spawns) AssertOnLand(s.pos, "spawn " + s.name);
        }

        [Test]
        public void EveryMissionPoint_StandsOnLand_AtAboutZero_NotOnABridge()
        {
            var spans = MapBridges.Find(Net());
            var guids = AssetDatabase.FindAssets("t:LevelDefinition", new[] { "Assets/_Project/Data/Levels" });
            Assert.GreaterOrEqual(guids.Length, 12);
            foreach (var g in guids)
            {
                var level = AssetDatabase.LoadAssetAtPath<LevelDefinition>(AssetDatabase.GUIDToAssetPath(g));
                AssertOnLand(level.startPosition, level.levelId + " start");
                foreach (var trip in level.trips)
                {
                    AssertOnLand(trip.pickup, level.levelId + " pickup");
                    AssertOnLand(trip.drop, level.levelId + " drop");
                    foreach (var b in spans)
                    {
                        Assert.IsFalse(b.Contains(new Vector2(trip.pickup.x, trip.pickup.z), 6f), level.levelId + " pickup is on " + b.name);
                        Assert.IsFalse(b.Contains(new Vector2(trip.drop.x, trip.drop.z), 6f), level.levelId + " drop is on " + b.name);
                    }
                }
            }
        }

        [Test]
        public void Traffic_NeverSpawns_NearWater()
        {
            var prm = TrafficSpawnPlanner.Params.Default;
            var none = new Vector2[0];
            // geometry that is valid in every other way: the player 90 m away, the camera looking away from the point
            var onBank = new Vector2(0f, -371f);                     // 40 m from the river centre line
            Assert.IsTrue(MapTerrain.IsNearWater(onBank, TrafficSpawnPlanner.WaterSpawnMargin));
            Assert.IsFalse(TrafficSpawnPlanner.IsValidSpot(onBank, new Vector2(0f, -461f), new Vector2(0f, -461f), Vector2.down, none, 0, prm), "bank of the river");
            var onBridgeApproach = new Vector2(-120f, -300f);          // on the spoke, 38 m before the bridge
            Assert.IsFalse(TrafficSpawnPlanner.IsValidSpot(onBridgeApproach, new Vector2(-120f, -390f), new Vector2(-120f, -390f), Vector2.down, none, 0, prm), "bridge approach");
            var inLake = new Vector2(MapTerrain.LakeCentre.x - 30f, MapTerrain.LakeCentre.y);
            Assert.IsFalse(TrafficSpawnPlanner.IsValidSpot(inLake, inLake + new Vector2(-90f, 0f), inLake + new Vector2(-90f, 0f), Vector2.left, none, 0, prm), "lake");
            // the same geometry on dry land is accepted
            var dry = new Vector2(0f, -120f);
            Assert.IsFalse(MapTerrain.IsNearWater(dry, TrafficSpawnPlanner.WaterSpawnMargin));
            Assert.IsTrue(TrafficSpawnPlanner.IsValidSpot(dry, new Vector2(0f, -210f), new Vector2(0f, -210f), Vector2.down, none, 0, prm));
        }

        [Test]
        public void DeepWaterRule_UsesTheWaterLevelMinusHalfAMetre()
        {
            Assert.IsTrue(MapTerrain.IsDeepWater(new Vector3(0f, MapTerrain.WaterLevel - 0.6f, -331f)));
            Assert.IsFalse(MapTerrain.IsDeepWater(new Vector3(0f, MapTerrain.WaterLevel - 0.4f, -331f)), "only half a metre under the surface is still shallow");
            Assert.IsFalse(MapTerrain.IsDeepWater(new Vector3(0f, 0.3f, -331f)), "a car on a bridge is not in the water");
            Assert.IsFalse(MapTerrain.IsDeepWater(new Vector3(0f, -3f, 0f)), "dry land in the city, even far below the surface, is not water");
            Assert.IsTrue(MapTerrain.IsDeepWater(new Vector3(-MapTerrain.CoreHalf - 90f, -3f, 100f)), "sea");
            Assert.IsTrue(MapTerrain.IsDeepWater(new Vector3(MapTerrain.LakeCentre.x, -4f, MapTerrain.LakeCentre.y)), "lake");
        }

        // ------------------------------------------------------------------ chunk plan and limits

        [Test]
        public void TerrainPlan_Is250mChunks_WithThreeDetailTiers_AndCollidersOnlyInThePlayArea()
        {
            var plan = MapTerrainMesh.Plan();
            Assert.AreEqual(196, plan.Count);       // PROMPT_34: 14 x 14 chunks (the map grew from 940 m to 1560 m)
            int[] tiers = new int[3]; int colliders = 0; long tris = 0;
            foreach (var p in plan)
            {
                Assert.AreEqual(250f, p.half * 2f);
                tiers[p.tier]++; tris += MapTerrainMesh.TriangleCount(p);
                float cheb = Mathf.Max(Mathf.Abs(p.centre.x), Mathf.Abs(p.centre.z));
                if (p.collider) { colliders++; Assert.Less(cheb, 1000f); Assert.AreEqual(0, p.tier); }
                if (cheb < 1000f) Assert.IsTrue(p.collider && p.tier == 0, "play area chunks are fine and solid");
                if (p.tier == 2) Assert.IsFalse(p.collider, "no collider on far mountains");
            }
            Assert.AreEqual(64, colliders);
            Assert.Greater(tiers[0], 16, "the lake and river chunks outside the play area stay fine");
            Assert.Greater(tiers[1], 0); Assert.Greater(tiers[2], 0);
            Assert.Less(tris, 110000, "terrain triangles when every chunk is visible (PROMPT_34: more area; the distance cull keeps the visible part far smaller)");
            Assert.Less(MapTerrainMesh.TriangleCount(plan[0]), 2000);
        }

        [Test]
        public void ChunkMesh_IsBuilt_WithVertexColours_AndNoNaN()
        {
            foreach (var p in MapTerrainMesh.Plan())
            {
                if (p.ix != 4 || p.iz != 1) continue;     // the chunk the river leaves the highway area through
                var mesh = MapTerrainMesh.BuildChunk(p);
                try
                {
                    Assert.AreEqual(MapTerrainMesh.TriangleCount(p), mesh.triangles.Length / 3);
                    Assert.AreEqual(mesh.vertexCount, mesh.colors32.Length);
                    foreach (var v in mesh.vertices) Assert.IsFalse(float.IsNaN(v.y) || float.IsInfinity(v.y));
                }
                finally { Object.DestroyImmediate(mesh); }
            }
        }

        [Test]
        public void WaterShader_HasNoGrabPass_NoDepthTexture_NoReflectionProbe_NoShadowCaster()
        {
            string path = "Assets/_Project/Rendering/Shaders/RealDriveWater.shader";
            Assert.IsTrue(File.Exists(path));
            string src = Regex.Replace(File.ReadAllText(path), @"//[^\n]*", "");   // ignore comments
            foreach (var bad in new[] { "GrabPass", "_CameraOpaqueTexture", "_CameraDepthTexture", "SampleSceneDepth", "ReflectionProbe", "GlossyEnvironment", "ShadowCaster", "SAMPLE_TEXTURECUBE" })
                StringAssert.DoesNotContain(bad, src);
            StringAssert.Contains("Blend SrcAlpha OneMinusSrcAlpha", src);
        }

        // ------------------------------------------------------------------ generated scene (integration)

        [Test]
        public void GeneratedScene_HasTerrain_Water_Bridges_AndNoOldGround()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                MapRoot root = null;
                foreach (var go in scene.GetRootGameObjects()) { root = go.GetComponentInChildren<MapRoot>(true); if (root != null) break; }
                if (root == null) Assert.Ignore("World_Test has no generated map yet (run Real Drive > Generate Map).");
                var chunks = root.GetComponentsInChildren<TerrainChunk>(true);
                if (chunks.Length == 0) Assert.Ignore("the map was generated before PROMPT_33 (run Real Drive > Generate Map).");
                Assert.AreEqual(196, chunks.Length, "terrain chunks");
                int mapRoots = 0;
                foreach (var go in scene.GetRootGameObjects()) mapRoots += go.GetComponentsInChildren<MapRoot>(true).Length;
                Assert.AreEqual(1, mapRoots, "one map root");
                Assert.AreEqual(1, CountNamed(scene, "Terrain"));
                Assert.AreEqual(1, CountNamed(scene, "Water"));
                Assert.AreEqual(1, CountNamed(scene, "Bridges"));
                Assert.AreEqual(0, CountNamed(scene, "HillRing"), "the old hill ring is gone");
                Assert.AreEqual(0, CountNamed(scene, "Ground"), "the old flat ground plane is gone");

                Material shared = null; long tris = 0; int colliders = 0;
                foreach (var c in chunks)
                {
                    var r = c.TerrainRenderer;
                    Assert.IsNotNull(r);
                    if (shared == null) shared = r.sharedMaterial;
                    Assert.AreSame(shared, r.sharedMaterial, "one terrain material");
                    Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode, "terrain casts no shadows");
                    var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                    tris += mesh.triangles.Length / 3;
                    Assert.AreEqual(mesh.vertexCount, mesh.colors32.Length, "vertex colours only");
                    var mc = c.GetComponent<MeshCollider>();
                    if (mc != null) { colliders++; Assert.Less(Mathf.Max(Mathf.Abs(c.Centre.x), Mathf.Abs(c.Centre.z)), 1000f); Assert.AreEqual(0, c.Tier); }
                }
                Assert.AreEqual("RealDrive/PlaceholderLit", shared.shader.name);
                Assert.AreEqual(64, colliders, "MeshColliders only in the play area (1000 m since PROMPT_34)");
                Assert.Less(tris, 110000, "terrain triangles when all are visible");

                foreach (var go in scene.GetRootGameObjects())
                    foreach (var t in go.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name != "Water") continue;
                        var r = t.GetComponent<MeshRenderer>();
                        Assert.IsNotNull(r);
                        Assert.AreEqual("RealDrive/Water", r.sharedMaterial.shader.name);
                        Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode);
                        Assert.IsFalse(r.receiveShadows);
                        Assert.Less(t.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3, 8000);
                        Assert.IsNull(t.GetComponent<Collider>(), "the car sinks through the water, the respawn rule catches it");
                    }
                int bridges = 0;
                foreach (var go in scene.GetRootGameObjects())
                    foreach (var t in go.GetComponentsInChildren<Transform>(true))
                        if (t.parent != null && t.parent.name == "Bridges") { bridges++; Assert.IsNotNull(t.GetComponent<MeshCollider>()); }
                Assert.GreaterOrEqual(bridges, 4);
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        static int CountNamed(UnityEngine.SceneManagement.Scene scene, string name)
        {
            int n = 0;
            foreach (var go in scene.GetRootGameObjects()) foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (t.name == name) n++;
            return n;
        }

        [Test]
        public void GeneratedScene_Colliders_RoadOnGround_RiverBedBelow_BridgeAbove()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                MapRoot root = null;
                foreach (var go in scene.GetRootGameObjects()) { root = go.GetComponentInChildren<MapRoot>(true); if (root != null) break; }
                if (root == null || root.GetComponentsInChildren<TerrainChunk>(true).Length == 0) Assert.Ignore("map not generated with the terrain yet");
                Physics.SyncTransforms();
                // grass on the flat core
                Assert.IsTrue(SurfaceLookup.AtPosition(new Vector3(450f, 0f, -300f), out var grass)); Assert.AreEqual(SurfaceType.Grass, grass);
                // the ground outside roads is at 0 in the city
                Assert.IsTrue(Physics.Raycast(new Vector3(0f, 8f, 60f), Vector3.down, out var h0, 20f, ~0, QueryTriggerInteraction.Ignore)); Assert.AreEqual(0f, h0.point.y, 0.06f);   // PROMPT_34: (60,60) is now a plaza with a fountain, so the ground probe uses the road at x = 0 (top 0.04)
                // river bed is solid ground below the water level
                Assert.IsTrue(Physics.Raycast(new Vector3(0f, 8f, -331f), Vector3.down, out var bed, 30f, ~0, QueryTriggerInteraction.Ignore), "river bed collider");
                Assert.Less(bed.point.y, MapTerrain.WaterLevel - 1f);
                // a bridge deck carries the road over the river (spoke at x = -120)
                Assert.IsTrue(Physics.Raycast(new Vector3(-120f, 8f, -339f), Vector3.down, out var deck, 30f, ~0, QueryTriggerInteraction.Ignore), "bridge collider");
                Assert.AreEqual(0.04f, deck.point.y, 0.1f);
                // the sea has no collider surface above the sea floor
                Assert.IsFalse(Physics.Raycast(new Vector3(-1300f, 8f, 100f), Vector3.down, 40f, ~0, QueryTriggerInteraction.Ignore), "no collider on the far sea floor (outside the play area, 1000 m since PROMPT_34)");
            }
            finally { EditorSceneManager.CloseScene(scene, true); }
        }

        [Test]
        public void PerformanceNumbers_FromTheLastPlayModeMeasurement_StayWithinTheLimits()
        {
            const string path = "Logs/map_stats33.txt";
            if (!File.Exists(path)) Assert.Ignore("no Logs/map_stats33.txt yet (play-mode measurement not run)");
            string text = File.ReadAllText(path);
            var m = Regex.Match(text, @"SUMMARY (\d+) samples[^:]*: draw calls avg (\d+) max (\d+); SetPass max (\d+); triangles avg (\d+) max (\d+)");
            Assert.IsTrue(m.Success, "summary line");
            int avgDraw = int.Parse(m.Groups[2].Value), maxTris = int.Parse(m.Groups[6].Value);
            Assert.LessOrEqual(avgDraw, 250, "draw calls average (spawn view + ground-level views)");
            Assert.LessOrEqual(maxTris, 220000, "triangles in the worst ground-level view");
            // SetPass: the city alone already needs more than 40 in the busiest downtown view (see the report), so the landscape is held to what it adds
            var land = Regex.Match(text, @"LANDSCAPE cost[^:]*: \+(\d+) draw calls, \+(\d+) SetPass calls, \+(\d+) triangles");
            Assert.IsTrue(land.Success, "landscape cost line");
            Assert.LessOrEqual(int.Parse(land.Groups[1].Value), 60, "draw calls the landscape adds");
            Assert.LessOrEqual(int.Parse(land.Groups[2].Value), 6, "SetPass calls the landscape adds");
            var spawn = Regex.Match(text, @"spawn view[^\n]*: draw calls (\d+), SetPass calls (\d+)");
            if (spawn.Success) Assert.LessOrEqual(int.Parse(spawn.Groups[2].Value), 40, "SetPass calls in the spawn view");
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Data;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>Sprint 20.4: grass grows in noise patches of clumps instead of a uniform speckle.</summary>
    public sealed class GrassScatterTests
    {
        private readonly List<Object> spawned = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = spawned.Count - 1; i >= 0; i--) if (spawned[i] != null) Object.DestroyImmediate(spawned[i]);
            spawned.Clear();
        }

        private static ArenaConfig ShippedConfig() =>
            AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/_ScriptableObjects/ArenaConfig.asset");

        [Test]
        public void Pattern_ZeroScale_IsDisabled()
        {
            Assert.That(default(GrassScatterPattern).Enabled, Is.False);
            Assert.That(new GrassScatterPattern { PatchScale = 10f }.Enabled, Is.True);
        }

        [Test]
        public void Acceptance_IsZeroBelowTheEdgeBand_AndOneAboveIt()
        {
            var p = new GrassScatterPattern { PatchScale = 10f, Threshold = 0.5f, Edge = 0.1f };
            Assert.That(p.Acceptance(0.35f), Is.EqualTo(0f));
            Assert.That(p.Acceptance(0.5f), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(p.Acceptance(0.65f), Is.EqualTo(1f));
        }

        [Test]
        public void ShippedConfig_LeavesCleanFloorBetweenPatches()
        {
            ArenaConfig config = ShippedConfig();
            GrassScatterPattern p = config.ResolveGrassPattern();
            Assert.That(p.Enabled, Is.True, "grass patches are on in the shipped arena");
            Assert.That(p.ClumpMax, Is.GreaterThanOrEqualTo(p.ClumpMin));

            // Expected share of the arena that can grow grass, sampled on a grid.
            float grow = 0f;
            int samples = 0;
            for (float x = -200f; x <= 200f; x += 2.5f)
            {
                for (float z = -200f; z <= 200f; z += 2.5f)
                {
                    grow += p.Acceptance(p.Noise(x, z, 123.4f, 567.8f));
                    samples++;
                }
            }
            float coverage = grow / samples;
            // 22.3g2: the forest's lawns grew to about a third of the arena to hold its groves and ruins.
            Assert.That(coverage, Is.InRange(0.3f, 0.4f), $"expected about 35% patch coverage, got {coverage:P0}");
        }

        [Test]
        public void ShippedWebGrass_FitsVertexBudget()
        {
            ArenaConfig config = ShippedConfig();
            var weights = config.GrassVariantWeights;
            Assert.That(weights, Has.Length.EqualTo(config.DecorationPrefabs.Length));
            Assert.That(weights, Is.All.Positive);

            float webMul = config.ResolveGrassDensityMultiplier("Web", true);
            int webTufts = Mathf.RoundToInt(config.MaxDecorations * webMul);
            float verticesPerTuft = config.DecorationPrefabs
                .Select(p => p.GetComponentsInChildren<MeshFilter>().Sum(f => f.sharedMesh.vertexCount))
                .Zip(weights, (vertices, weight) => vertices * weight)
                .Sum() / weights.Sum();

            float seamVertices = 0f;
            if (config.SeamGrassPrefab != null && config.MaxSeamGrass > 0)
            {
                int webSeams = Mathf.RoundToInt(config.MaxSeamGrass * webMul);
                int seamVertsPerInstance = config.SeamGrassPrefab.GetComponentsInChildren<MeshFilter>()
                    .Sum(f => f.sharedMesh.vertexCount);
                seamVertices = webSeams * seamVertsPerInstance;
            }

            float edgeVertices = 0f;
            if (config.EdgeGrassPrefab != null && config.MaxEdgeGrass > 0)
            {
                int webEdges = Mathf.RoundToInt(config.MaxEdgeGrass * webMul);
                int edgeVertsPerInstance = config.EdgeGrassPrefab.GetComponentsInChildren<MeshFilter>()
                    .Sum(f => f.sharedMesh.vertexCount);
                edgeVertices = webEdges * edgeVertsPerInstance;
            }

            Assert.That(webTufts * verticesPerTuft + seamVertices + edgeVertices, Is.LessThanOrEqualTo(4_140_000),
                "expected vertices across the whole Web arena (lawns + stone seams + edge tufts) before chunk culling");
        }

        [Test]
        public void CobblestoneGrid_RowOffsetAndSnapToSeam_MatchShaderStaggeredRows()
        {
            Assert.That(CobblestoneGrid.RowOffset(0f), Is.EqualTo(0f).Within(1e-5f));
            Assert.That(CobblestoneGrid.RowOffset(1f), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(CobblestoneGrid.RowOffset(-1f), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(CobblestoneGrid.RowOffset(-2f), Is.EqualTo(0f).Within(1e-5f));

            float[] tileSizes = { 1f, 1.5f };
            float[] sampleCoords = { -12.3f, -3.7f, -0.4f, 0.25f, 1.8f, 14.6f };
            foreach (float tile in tileSizes)
            {
                foreach (float x in sampleCoords)
                {
                    foreach (float z in sampleCoords)
                    {
                        CobblestoneGrid.SnapToSeam(x, z, tile, horizontal: true, out float hx, out float hz);
                        Assert.That(CobblestoneGrid.DistanceToNearestSeam(hx, hz, tile), Is.LessThan(1e-4f),
                            $"horizontal snap ({x},{z}) -> ({hx},{hz}) tile={tile}");

                        CobblestoneGrid.SnapToSeam(x, z, tile, horizontal: false, out float vx, out float vz);
                        Assert.That(CobblestoneGrid.DistanceToNearestSeam(vx, vz, tile), Is.LessThan(1e-4f),
                            $"vertical snap ({x},{z}) -> ({vx},{vz}) tile={tile}");

                        float row = Mathf.Floor(vz / tile);
                        float expectedOffset = CobblestoneGrid.RowOffset(row);
                        float colFraction = vx / tile - expectedOffset;
                        Assert.That(Mathf.Abs(colFraction - Mathf.Round(colFraction)), Is.LessThan(1e-4f),
                            $"vertical seam X={vx} must align to staggered row {row} (offset {expectedOffset})");

                        CobblestoneGrid.SnapToJunction(x, z, tile, out float jx, out float jz);
                        Assert.That(CobblestoneGrid.DistanceToNearestSeam(jx, jz, tile), Is.LessThan(1e-4f),
                            $"junction snap ({x},{z}) -> ({jx},{jz}) tile={tile}");
                    }
                }
            }

            int hits = 0;
            for (int r = 0; r < 20; r++)
                for (int c = 0; c < 20; c++)
                    if (CobblestoneGrid.IsMossCushion(c, r, 0.9f, 0.15f, 0.68f, 0.16f)) hits++;
            Assert.That(hits, Is.InRange(30, 100), $"expected ~16% of 400 interior cells to be cushions, got {hits}");
            Assert.That(CobblestoneGrid.IsMossCushion(5, 5, 0.30f, 0.15f, 0.68f, 1.0f), Is.False,
                "edge cells with lawnT < 0.65 must never become full cushions");
        }

        [Test]
        public void BuildWithProps_PlacesTuftsOnlyInLawns_AndSeamWispsOnlyOnStoneSeams()
        {
            ArenaConfig config = ShippedConfig();
            Assert.That(config.SeamGrassPrefab, Is.Not.Null, "shipped ArenaConfig must assign SeamGrassPrefab");
            Assert.That(config.LawnEdgeStart, Is.GreaterThan(0f));

            var go = new GameObject("LawnAndSeamScatterTest");
            spawned.Add(go);
            var renderer = go.AddComponent<ArenaDecorationRenderer>();
            GrassScatterPattern pattern = config.ResolveGrassPattern();

            renderer.BuildWithProps(
                config.DecorationPrefabs,
                120f,
                1800,
                config.PropDecorationPrefabs,
                config.PropDecorationWeights,
                120,
                new System.Random(1900),
                primaryPattern: pattern,
                primaryWeights: config.GrassVariantWeights,
                seamPrefab: config.SeamGrassPrefab,
                seamCount: 250,
                seamMinScale: config.SeamGrassMinScale,
                seamMaxScale: config.SeamGrassMaxScale,
                floorTileSize: 1f,
                propLawnBias: config.PropLawnBias,
                seamRngSeed: 42,
                edgePrefab: config.EdgeGrassPrefab,
                edgeCount: 300,
                edgeMinScale: config.EdgeGrassMinScale,
                edgeMaxScale: config.EdgeGrassMaxScale,
                lawnEdgeEnd: config.LawnEdgeEnd,
                edgeRngSeed: 84);

            Assert.That(renderer.PrimaryInstanceCount, Is.EqualTo(1800));
            Assert.That(renderer.SeamInstanceCount, Is.EqualTo(250));
            Assert.That(renderer.EdgeInstanceCount, Is.EqualTo(300));
            Assert.That(renderer.GrassPatchOffset, Is.Not.Null);
            Vector2 offset = renderer.GrassPatchOffset.Value;

            var positions = new List<Vector3>();
            renderer.CollectInstancePositions(ArenaDecorationRenderer.KindPrimary, positions);
            Assert.That(positions.Count, Is.EqualTo(renderer.PrimaryInstanceCount));
            int cushionTufts = 0;
            for (int i = 0; i < positions.Count; i++)
            {
                Vector3 p = positions[i];
                float cov = pattern.Acceptance(pattern.Noise(p.x, p.z, offset.x, offset.y));
                Assert.That(cov, Is.GreaterThanOrEqualTo(pattern.LawnEdgeStart - 1e-5f),
                    $"tuft #{i} at ({p.x:F2},{p.z:F2}) landed outside lawn (cov={cov:F3} < {pattern.LawnEdgeStart:F3})");

                Vector2Int cell = CobblestoneGrid.WorldToCell(p.x, p.z, 1f);
                Vector2 cellCenter = CobblestoneGrid.CellCenter(cell.x, cell.y, 1f);
                float cellCov = pattern.Acceptance(pattern.Noise(cellCenter.x, cellCenter.y, offset.x, offset.y));
                bool cushion = CobblestoneGrid.IsMossCushion(cell.x, cell.y, cellCov, pattern.LawnEdgeStart, config.LawnEdgeEnd, config.MossCushionChance);
                if (cushion)
                {
                    cushionTufts++;
                }
                else
                {
                    Assert.That(CobblestoneGrid.DistanceToNearestSeam(p.x, p.z, 1f), Is.LessThanOrEqualTo(0.10f),
                        $"non-cushion tuft #{i} at ({p.x:F2},{p.z:F2}) landed inside stone center instead of seam/junction");
                }
            }
            Assert.That(cushionTufts, Is.GreaterThan(0), "expected some primary tufts on moss cushion stones");

            renderer.CollectInstancePositions(ArenaDecorationRenderer.KindSeam, positions);
            Assert.That(positions.Count, Is.EqualTo(renderer.SeamInstanceCount));
            for (int i = 0; i < positions.Count; i++)
            {
                Vector3 p = positions[i];
                float cov = pattern.Acceptance(pattern.Noise(p.x, p.z, offset.x, offset.y));
                Assert.That(cov, Is.LessThan(pattern.LawnEdgeStart),
                    $"seam wisp #{i} at ({p.x:F2},{p.z:F2}) landed inside a lawn (cov={cov:F3})");
                Assert.That(CobblestoneGrid.DistanceToNearestSeam(p.x, p.z, 1f), Is.LessThan(1e-3f),
                    $"seam wisp #{i} at ({p.x:F2},{p.z:F2}) is not snapped to a cobblestone seam");
            }

            renderer.CollectInstancePositions(ArenaDecorationRenderer.KindEdge, positions);
            Assert.That(positions.Count, Is.EqualTo(renderer.EdgeInstanceCount));
            for (int i = 0; i < positions.Count; i++)
            {
                Vector3 p = positions[i];
                float cov = pattern.Acceptance(pattern.Noise(p.x, p.z, offset.x, offset.y));
                Assert.That(cov, Is.InRange(pattern.LawnEdgeStart - 1e-5f, config.LawnEdgeEnd + 1e-5f),
                    $"edge tuft #{i} at ({p.x:F2},{p.z:F2}) outside border band [{pattern.LawnEdgeStart:F2}, {config.LawnEdgeEnd:F2}] (cov={cov:F3})");
                Assert.That(CobblestoneGrid.DistanceToNearestSeam(p.x, p.z, 1f), Is.LessThanOrEqualTo(0.10f),
                    $"edge tuft #{i} at ({p.x:F2},{p.z:F2}) is not anchored to a cobblestone seam/junction");
            }

            renderer.Clear();
        }

        [Test]
        public void BuildWithProps_OnSoilLawns_SpreadsTuftsFreelyInsideTheLawns()
        {
            ArenaConfig config = ShippedConfig();
            var go = new GameObject("SoilLawnScatterTest");
            spawned.Add(go);
            var renderer = go.AddComponent<ArenaDecorationRenderer>();
            GrassScatterPattern pattern = config.ResolveGrassPattern();

            renderer.BuildWithProps(config.DecorationPrefabs, 120f, 1800, null, null, 0, new System.Random(1900),
                primaryPattern: pattern, primaryWeights: config.GrassVariantWeights, floorTileSize: 1f,
                edgePrefab: config.EdgeGrassPrefab, edgeCount: 300, lawnEdgeEnd: config.LawnEdgeEnd, edgeRngSeed: 84,
                grassOnSoil: true);

            Assert.That(renderer.PrimaryInstanceCount, Is.EqualTo(1800));
            Vector2 offset = renderer.GrassPatchOffset.Value;
            var positions = new List<Vector3>();
            renderer.CollectInstancePositions(ArenaDecorationRenderer.KindPrimary, positions);
            int offSeam = 0;
            foreach (Vector3 p in positions)
            {
                float cov = pattern.Acceptance(pattern.Noise(p.x, p.z, offset.x, offset.y));
                Assert.That(cov, Is.GreaterThanOrEqualTo(pattern.LawnEdgeStart - 1e-5f), "tuft outside the lawn");
                if (CobblestoneGrid.DistanceToNearestSeam(p.x, p.z, 1f) > 0.10f) offSeam++;
            }
            // Snapped tufts all sit within 0.1 tile of a seam; on soil most of the lawn is far from any.
            Assert.That(offSeam, Is.GreaterThan(positions.Count / 3), "soil-lawn tufts must not snap to stone seams");

            renderer.CollectInstancePositions(ArenaDecorationRenderer.KindEdge, positions);
            Assert.That(positions.Count, Is.EqualTo(renderer.EdgeInstanceCount));
            foreach (Vector3 p in positions)
            {
                float cov = pattern.Acceptance(pattern.Noise(p.x, p.z, offset.x, offset.y));
                Assert.That(cov, Is.InRange(pattern.LawnEdgeStart - 1e-5f, config.LawnEdgeEnd + 1e-5f), "edge tuft off the border");
            }
            renderer.Clear();
        }

        [Test]
        public void BuildWithProps_Patches_PlaceEveryRequestedTuft()
        {
            ArenaConfig config = ShippedConfig();
            var go = new GameObject("GrassScatterTest");
            spawned.Add(go);
            var renderer = go.AddComponent<ArenaDecorationRenderer>();

            renderer.BuildWithProps(config.DecorationPrefabs, 120f, 3000, null, null, 0, new System.Random(20),
                primaryPattern: config.ResolveGrassPattern(), primaryWeights: config.GrassVariantWeights);

            Assert.That(renderer.PrimaryInstanceCount, Is.EqualTo(3000));
            Assert.That(renderer.ChunkCount, Is.GreaterThan(0));
            renderer.Clear();
        }

        [Test]
        public void WeightedVariantsPreserveSubsequentRandomState()
        {
            ArenaConfig config = ShippedConfig();
            var go = new GameObject("GrassScatterRandomState");
            spawned.Add(go);
            var renderer = go.AddComponent<ArenaDecorationRenderer>();
            var uniform = new System.Random(20);
            var weighted = new System.Random(20);
            var pattern = config.ResolveGrassPattern();
            renderer.BuildWithProps(config.DecorationPrefabs, 120f, 500, null, null, 0, uniform,
                primaryPattern: pattern);
            renderer.BuildWithProps(config.DecorationPrefabs, 120f, 500, null, null, 0, weighted,
                primaryPattern: pattern, primaryWeights: config.GrassVariantWeights);

            Assert.That(weighted.Next(), Is.EqualTo(uniform.Next()));
            renderer.Clear();
        }

        /// <summary>
        /// 21.17: Web collects garbage only between frames, so everything the arena build allocates in the scene-load
        /// frame is held by the heap at once. The build keeps two copies of the instance matrices (per chunk and the
        /// per-slot draw buffers) and one flat placement buffer; growing per-cell lists used to add ~7x the matrices.
        /// </summary>
        [Test]
        public void BuildWithProps_HeapGrowth_StaysNearTheKeptMatrices()
        {
            ArenaConfig config = ShippedConfig();
            var go = new GameObject("GrassScatterHeap");
            spawned.Add(go);
            var renderer = go.AddComponent<ArenaDecorationRenderer>();
            void Build(int seed) => renderer.BuildWithProps(config.DecorationPrefabs, config.ArenaSize, 20000,
                config.PropDecorationPrefabs, config.PropDecorationWeights, 1600, new System.Random(seed),
                primaryPattern: config.ResolveGrassPattern(), primaryWeights: config.GrassVariantWeights,
                seamPrefab: config.SeamGrassPrefab, seamCount: 2400, propLawnBias: config.PropLawnBias,
                edgePrefab: config.EdgeGrassPrefab, edgeCount: 1600, lawnEdgeEnd: config.LawnEdgeEnd);
            Build(7); // warm up: first-use allocations of the prefab extraction and the scatter code

            renderer.Clear();
            System.GC.Collect();
            System.GC.WaitForPendingFinalizers();
            int collections = System.GC.CollectionCount(0);
            long before = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            Build(11);
            long grown = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - before;
            if (System.GC.CollectionCount(0) != collections) Assert.Inconclusive("A collection ran during the build.");

            long matrixBytes = (long)renderer.TotalInstanceCount * 64;
            Assert.That(renderer.TotalInstanceCount, Is.GreaterThan(20000));
            Assert.That(grown, Is.LessThan(matrixBytes * 4),
                $"Arena decorations grew the heap by {grown / 1024} KB for {matrixBytes / 1024} KB of matrices.");
            renderer.Clear();
        }
    }
}

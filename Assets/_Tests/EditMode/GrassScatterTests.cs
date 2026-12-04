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
            Assert.That(coverage, Is.InRange(0.25f, 0.35f), $"expected about 30% patch coverage, got {coverage:P0}");
        }

        [Test]
        public void ShippedWebGrass_FitsVertexBudget()
        {
            ArenaConfig config = ShippedConfig();
            var weights = config.GrassVariantWeights;
            Assert.That(weights, Has.Length.EqualTo(config.DecorationPrefabs.Length));
            Assert.That(weights, Is.All.Positive);

            int webTufts = Mathf.RoundToInt(config.MaxDecorations * config.ResolveGrassDensityMultiplier("Web", true));
            float verticesPerTuft = config.DecorationPrefabs
                .Select(p => p.GetComponentsInChildren<MeshFilter>().Sum(f => f.sharedMesh.vertexCount))
                .Zip(weights, (vertices, weight) => vertices * weight)
                .Sum() / weights.Sum();

            Assert.That(webTufts * verticesPerTuft, Is.LessThanOrEqualTo(4_140_000),
                "expected vertices across the whole Web arena before chunk culling");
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
    }
}

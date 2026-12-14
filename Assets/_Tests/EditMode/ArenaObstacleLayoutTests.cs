using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Data;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Where the arena puts its obstacles (22.5a4): the swamp's ruins and trees keep to the lawns the grass and the soil
    /// floor share, leave the paths and the ground before each bridge open and come in the proportions of the mockup;
    /// the forest keeps its uniform scatter.
    /// </summary>
    public sealed class ArenaObstacleLayoutTests
    {
        private const int Seed = 4242;
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        [Test]
        public void NearBridgeApproach_CoversTheDeckAndTheGroundBeyondItsEnds_NotItsSides()
        {
            ArenaConfig arena = LoadArena("ArenaConfig_Swamp");
            CanalLayout layout = CanalLayout.Generate(arena.Canals, arena.ArenaSize, Seed);
            Assert.Greater(layout.Bridges.Count, 0);
            const float approach = 3f;
            foreach (CanalBridge bridge in layout.Bridges)
            {
                Vector3 c = bridge.Center;
                Vector3 along = bridge.AlongX ? Vector3.right : Vector3.forward;
                Vector3 across = bridge.AlongX ? Vector3.forward : Vector3.right;
                float halfSpan = bridge.Span * 0.5f;
                float halfWidth = bridge.Width * 0.5f;
                Assert.IsTrue(Near(layout, c, 0f, approach), "the deck");
                Assert.IsTrue(Near(layout, c + along * (halfSpan + approach - 0.25f), 0f, approach), "ground before one end");
                Assert.IsTrue(Near(layout, c - along * (halfSpan + approach - 0.25f), 0f, approach), "and the other");
                Assert.IsTrue(Near(layout, c + along * (halfSpan + approach + 0.5f), 1f, approach), "a circle touching it");
                if (!NearAnyOther(layout, bridge, c + along * (halfSpan + approach + 1f), 3f))
                    Assert.IsFalse(Near(layout, c + along * (halfSpan + approach + 1f), 0.5f, approach), "beyond the approach");
                if (!NearAnyOther(layout, bridge, c + across * (halfWidth + 1f), 3f))
                    Assert.IsFalse(Near(layout, c + across * (halfWidth + 1f), 0.5f, approach), "beside the deck");
            }
        }

        [Test]
        public void SwampObstacles_KeepToTheLawns_AndOffTheBridgeApproaches()
        {
            ArenaGenerator gen = Generate("ArenaConfig_Swamp");
            ArenaConfig cfg = gen.Config;
            Assert.IsTrue(gen.LawnOffset.HasValue, "the swamp picks the lawn offset before its obstacles");
            Assert.AreEqual(cfg.ObstaclePrefabs.Length, cfg.ObstaclePrefabWeights.Length, "a weight per obstacle");

            GrassScatterPattern lawns = cfg.ResolveGrassPattern();
            Vector2 offset = gen.LawnOffset.Value;
            Transform obstacles = gen.transform.Find("Obstacles");
            Assert.IsNotNull(obstacles);
            Assert.GreaterOrEqual(obstacles.childCount, cfg.MinObstacles * 3 / 4, "the swamp is dense with ruins and trees");

            int inLawn = 0;
            foreach (Transform t in obstacles)
            {
                Vector3 p = t.position;
                if (lawns.Acceptance(lawns.Noise(p.x, p.z, offset.x, offset.y)) > 0.5f) inLawn++;
                Assert.IsFalse(gen.Canals.NearBridgeApproach(p.x, p.z, 0.3f, cfg.Canals.BridgeApproach),
                    $"{t.name} at {p} blocks the way onto a bridge");
            }
            float share = inLawn / (float)obstacles.childCount;
            Assert.Greater(share, 0.7f, "most obstacles stand in the lawns, the paths stay open");

            Transform lights = gen.transform.Find("ArenaLights");
            if (lights != null)
            {
                foreach (Transform t in lights)
                {
                    Vector3 p = t.position;
                    Assert.IsFalse(gen.Canals.NearBridgeApproach(p.x, p.z, 0.3f, cfg.Canals.BridgeApproach),
                        $"{t.name} at {p} blocks the way onto a bridge");
                }
            }
        }

        [Test]
        public void ForestObstacles_IgnoreTheLawns()
        {
            ArenaConfig forest = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/_ScriptableObjects/ArenaConfig.asset");
            Assert.IsNotNull(forest);
            Assert.AreEqual(0f, forest.ObstacleLawnBias, "the forest scatters its obstacles anywhere");
            Assert.IsTrue(forest.ObstaclePrefabWeights == null || forest.ObstaclePrefabWeights.Length == 0,
                "and picks them equally");
        }

        private static bool Near(CanalLayout layout, Vector3 p, float radius, float approach) =>
            layout.NearBridgeApproach(p.x, p.z, radius, approach);

        /// <summary>True when another bridge or its approach lies within <paramref name="reach"/> of the point.</summary>
        private static bool NearAnyOther(CanalLayout layout, CanalBridge self, Vector3 p, float reach)
        {
            foreach (CanalBridge other in layout.Bridges)
            {
                if (other.Rect.Equals(self.Rect)) continue;
                if ((other.Center - p).magnitude < other.Span + other.Width + reach + 3f) return true;
            }
            return false;
        }

        private static ArenaConfig LoadArena(string name)
        {
            var arena = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/Resources/Maps/" + name + ".asset");
            Assert.IsNotNull(arena, name);
            return arena;
        }

        private ArenaGenerator Generate(string name)
        {
            ArenaConfig cfg = Track(Object.Instantiate(LoadArena(name)));
            cfg.MinDecorations = cfg.MaxDecorations = 0;
            cfg.MinSeamGrass = cfg.MaxSeamGrass = 0;
            cfg.MinEdgeGrass = cfg.MaxEdgeGrass = 0;
            cfg.MinPropDecorations = cfg.MaxPropDecorations = 0;
            cfg.MinExplosiveBarrels = cfg.MaxExplosiveBarrels = 0;
            cfg.ChallengeShrinePrefab = null;

            var go = Track(new GameObject("TestObstacleLayoutArena"));
            var gen = go.AddComponent<ArenaGenerator>();
            var so = new SerializedObject(gen);
            so.FindProperty("_config").objectReferenceValue = cfg;
            so.FindProperty("_generateOnStart").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
            gen.GenerateArena(overrideSeed: Seed);
            return gen;
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }
    }
}

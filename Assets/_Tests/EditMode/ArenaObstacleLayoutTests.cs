using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Data;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Where the arena puts its obstacles (22.5a4, 22.3g2): the swamp's ruins and trees and the forest's groves and ruins
    /// keep to the lawns the grass and the soil floor share, leave the paths and the ground before each bridge open and
    /// come in the proportions of the mockups; the forest's groves and ruins take turns over the arena.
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
        public void ForestObstacles_KeepToTheLawns_InGrovesAndRuins()
        {
            ArenaGenerator gen = Generate(LoadForest());
            ArenaConfig cfg = gen.Config;
            Assert.IsTrue(gen.LawnOffset.HasValue, "the forest picks the lawn offset before its obstacles");
            Assert.AreEqual(cfg.ObstaclePrefabs.Length, cfg.ObstaclePrefabWeights.Length, "a weight per obstacle");
            Assert.AreEqual(cfg.ObstaclePrefabs.Length, cfg.ObstaclePrefabThemes.Length, "a theme per obstacle");

            GrassScatterPattern lawns = cfg.ResolveGrassPattern();
            Vector2 offset = gen.LawnOffset.Value;
            Transform obstacles = gen.transform.Find("Obstacles");
            Assert.IsNotNull(obstacles);
            Assert.GreaterOrEqual(obstacles.childCount, cfg.MinObstacles * 3 / 4, "the forest is dense with props");

            var themeOf = new Dictionary<string, int>();
            for (int i = 0; i < cfg.ObstaclePrefabs.Length; i++)
                themeOf[cfg.ObstaclePrefabs[i].name + "(Clone)"] = cfg.ObstaclePrefabThemes[i];
            ObstacleThemeField field = ObstacleThemeField.Create(cfg.ObstaclePrefabThemes, cfg.ObstaclePrefabs.Length,
                cfg.ObstacleThemeScale, cfg.ObstacleThemeLeak, Seed);
            Assert.IsTrue(field.Enabled);

            int inLawn = 0, inGroves = 0, ruinsInGroves = 0, inRuins = 0, grovesInRuins = 0;
            foreach (Transform t in obstacles)
            {
                Vector3 p = t.position;
                if (lawns.Acceptance(lawns.Noise(p.x, p.z, offset.x, offset.y)) > 0.5f) inLawn++;
                Assert.IsTrue(themeOf.TryGetValue(t.name, out int theme), t.name);
                float value = field.Theme(p.x, p.z);
                if (value > 0.95f)
                {
                    inGroves++;
                    if (theme == 2) ruinsInGroves++;
                }
                else if (value < 0.05f)
                {
                    inRuins++;
                    if (theme == 1) grovesInRuins++;
                }
            }
            Assert.Greater(inLawn / (float)obstacles.childCount, 0.7f, "most props stand in the lawns, the paths stay open");
            Assert.Greater(inGroves, 100, "groves cover a good part of the arena");
            Assert.Greater(inRuins, 100, "and so do ruins");
            Assert.Less(ruinsInGroves / (float)inGroves, 0.25f, "a grove is mostly trees, stumps and logs");
            Assert.Less(grovesInRuins / (float)inRuins, 0.25f, "ruins are mostly stone");
        }

        [Test]
        public void IceWaste_GeneratesDryGroundBetweenWalkableLakesAndClearsItsMask()
        {
            ArenaGenerator gen = Generate("ArenaConfig_Ice");
            int maskId = Shader.PropertyToID("_FrozenLakes");
            Texture mask = Shader.GetGlobalTexture(maskId);
            Assert.IsNotNull(mask, "the arena binds its lake shores");
            Assert.LessOrEqual(mask.width, 2048);
            Assert.IsTrue(gen.Canals.IsEmpty);
            Assert.IsFalse(gen.ObstacleGrid.IsBlocked(Vector3.zero));
            Assert.GreaterOrEqual(gen.SpawnedObstacles.Count, gen.Config.MinObstacles * 3 / 4,
                "the lake mask must leave room for the arena's props");
            gen.ClearArena();
            Assert.IsNull(Shader.GetGlobalTexture(maskId), "the next arena must not inherit the lake mask");
        }

        [Test]
        public void ThemeField_IsOffWithoutThemes()
        {
            Assert.IsFalse(ObstacleThemeField.Create(null, 3, 32f, 0.1f, Seed).Enabled, "no themes");
            Assert.IsFalse(ObstacleThemeField.Create(new[] { 1, 2 }, 3, 32f, 0.1f, Seed).Enabled, "a theme short");
            Assert.IsFalse(ObstacleThemeField.Create(new[] { 0, 0, 0 }, 3, 32f, 0.1f, Seed).Enabled, "all anywhere");
            Assert.IsTrue(ObstacleThemeField.Create(new[] { 0, 1, 0 }, 3, 32f, 0.1f, Seed).Enabled, "one themed");
        }

        [Test]
        public void ThemeField_SplitsTheArena_AndRepeatsPerSeed()
        {
            int[] themes = { 1, 2, 0 };
            ObstacleThemeField a = ObstacleThemeField.Create(themes, 3, 32f, 0.12f, Seed);
            ObstacleThemeField same = ObstacleThemeField.Create(themes, 3, 32f, 0.12f, Seed);
            ObstacleThemeField other = ObstacleThemeField.Create(themes, 3, 32f, 0.12f, Seed + 1);
            int one = 0, two = 0, blend = 0, differ = 0, total = 0;
            for (float x = -240f; x <= 240f; x += 4f)
            {
                for (float z = -240f; z <= 240f; z += 4f)
                {
                    float v = a.Theme(x, z);
                    Assert.AreEqual(v, same.Theme(x, z), 1e-6f);
                    if (Mathf.Abs(v - other.Theme(x, z)) > 0.5f) differ++;
                    if (v > 0.95f) one++;
                    else if (v < 0.05f) two++;
                    else blend++;
                    total++;
                }
            }
            Assert.Greater(one / (float)total, 0.25f, "theme 1 rules a good part of the arena");
            Assert.Greater(two / (float)total, 0.25f, "and so does theme 2");
            Assert.Less(blend / (float)total, 0.35f, "the blend between them is a short band");
            Assert.Greater(differ / (float)total, 0.2f, "another seed lays the themes out elsewhere");
        }

        [Test]
        public void ThemeField_WeightFactor_FavoursTheRulingTheme()
        {
            ObstacleThemeField field = ObstacleThemeField.Create(new[] { 1, 2 }, 2, 32f, 0.12f, Seed);
            Assert.AreEqual(1f, field.WeightFactor(1, 1f), 1e-6f);
            Assert.AreEqual(0.12f, field.WeightFactor(1, 0f), 1e-6f, "theme 1 leaks into theme 2's ground");
            Assert.AreEqual(0.12f, field.WeightFactor(2, 1f), 1e-6f);
            Assert.AreEqual(1f, field.WeightFactor(2, 0f), 1e-6f);
            Assert.AreEqual(1f, field.WeightFactor(0, 0.3f), 1e-6f, "theme 0 stands anywhere");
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

        private static ArenaConfig LoadForest()
        {
            var forest = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/_ScriptableObjects/ArenaConfig.asset");
            Assert.IsNotNull(forest);
            return forest;
        }

        private ArenaGenerator Generate(string name) => Generate(LoadArena(name));

        private ArenaGenerator Generate(ArenaConfig source)
        {
            ArenaConfig cfg = Track(Object.Instantiate(source));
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

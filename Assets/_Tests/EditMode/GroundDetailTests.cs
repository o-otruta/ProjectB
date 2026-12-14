using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Arena;
using ProjectB.Data;
using UnityEditor;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// The small things painted into the ground around props (22.5a4, 22.3g3): the halo ink of the detail map, the
    /// forest's roots, ruin rubble and glows, and the braziers that burn without a light slot, lighting only the ground
    /// around them through their halo.
    /// </summary>
    public sealed class GroundDetailTests
    {
        private const int Seed = 4242;
        private const string ForestDetailsPath = "Assets/Resources/Maps/ArenaGroundDetails_Forest.asset";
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
        public void HaloInk_KeepsEachColourInItsOwnRange_AndRoundTrips()
        {
            Assert.AreEqual(0, GroundHaloInk.Encode(GroundDetailConfig.HaloTint.Main, 0f), "no glow, no ink");
            Assert.AreEqual(0, GroundHaloInk.Encode(GroundDetailConfig.HaloTint.Second, 0.001f));

            for (int i = 1; i <= 20; i++)
            {
                float glow = i / 20f;
                byte main = GroundHaloInk.Encode(GroundDetailConfig.HaloTint.Main, glow);
                byte second = GroundHaloInk.Encode(GroundDetailConfig.HaloTint.Second, glow);
                Assert.That(main, Is.InRange(9, 131), "the main colour sits above the stamps (1-4) and below the second");
                Assert.That(second, Is.InRange(132, 254), "the second colour fits a byte and leaves 255 unused");

                Assert.AreEqual(glow, GroundHaloInk.Decode(main, out GroundDetailConfig.HaloTint mainTint), 0.5f / GroundHaloInk.Levels);
                Assert.AreEqual(GroundDetailConfig.HaloTint.Main, mainTint);
                Assert.AreEqual(glow, GroundHaloInk.Decode(second, out GroundDetailConfig.HaloTint secondTint), 0.5f / GroundHaloInk.Levels);
                Assert.AreEqual(GroundDetailConfig.HaloTint.Second, secondTint);
            }
            Assert.AreEqual(254, GroundHaloInk.Encode(GroundDetailConfig.HaloTint.Second, 5f), "glow is clamped to 1");
            Assert.AreEqual(0f, GroundHaloInk.Decode(3, out _), "a stamp holds no glow");
        }

        [Test]
        public void HaloInk_Merge_KeepsStamps_AndTheBrighterHalo()
        {
            byte dimMain = GroundHaloInk.Encode(GroundDetailConfig.HaloTint.Main, 0.3f);
            byte brightMain = GroundHaloInk.Encode(GroundDetailConfig.HaloTint.Main, 0.8f);
            byte dimSecond = GroundHaloInk.Encode(GroundDetailConfig.HaloTint.Second, 0.3f);
            byte brightSecond = GroundHaloInk.Encode(GroundDetailConfig.HaloTint.Second, 0.8f);

            Assert.AreEqual(dimMain, GroundHaloInk.Merge(0, dimMain), "an empty cell takes the halo");
            Assert.AreEqual(dimMain, GroundHaloInk.Merge(dimMain, 0), "no ink changes nothing");
            for (byte stamp = 1; stamp <= 4; stamp++)
                Assert.AreEqual(stamp, GroundHaloInk.Merge(stamp, brightSecond), "bones and stones stay over a glow");

            Assert.AreEqual(brightMain, GroundHaloInk.Merge(dimMain, brightMain));
            Assert.AreEqual(brightMain, GroundHaloInk.Merge(brightMain, dimMain), "a dim halo does not dim a bright one");
            // The level decides across colours, so the second colour (blue crystals) is not always on top of the main.
            Assert.AreEqual(brightMain, GroundHaloInk.Merge(brightMain, dimSecond));
            Assert.AreEqual(brightSecond, GroundHaloInk.Merge(dimMain, brightSecond));
        }

        [Test]
        public void ForestGroundDetails_CoverRuinsTreesGlowsAndBraziers()
        {
            var details = AssetDatabase.LoadAssetAtPath<GroundDetailConfig>(ForestDetailsPath);
            Assert.IsNotNull(details, ForestDetailsPath);
            ArenaConfig forest = LoadForest();
            var attract = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/_ScriptableObjects/Attract/AttractArenaConfig.asset");
            Assert.AreSame(details, forest.GroundDetails, "the run's forest paints the details");
            Assert.AreSame(details, attract.GroundDetails, "and so does the menu's forest");

            var placed = new HashSet<GameObject>();
            foreach (ArenaConfig arena in new[] { forest, attract })
            {
                placed.UnionWith(arena.ObstaclePrefabs);
                placed.UnionWith(arena.LightPrefabs);
                placed.UnionWith(arena.PropDecorationPrefabs);
            }

            var stamped = new HashSet<string>();
            foreach (GroundDetailConfig.Stamp stamp in details.Stamps)
            {
                Assert.IsNotEmpty(stamp.Rows);
                foreach (string row in stamp.Rows)
                {
                    Assert.AreEqual(stamp.Rows[0].Length, row.Length, "rows of one stamp are one width");
                    foreach (char c in row) Assert.That(".34".IndexOf(c), Is.GreaterThanOrEqualTo(0), "ruins drop stones only");
                }
                foreach (GameObject prefab in stamp.Prefabs)
                {
                    Assert.IsTrue(placed.Contains(prefab), $"{prefab.name} is placed in the forest");
                    stamped.Add(prefab.name);
                }
            }
            CollectionAssert.IsSupersetOf(stamped, new[] { "ForestArch", "ForestRuinWall", "ForestPillar", "ForestRubble" });

            var rooted = new HashSet<string>();
            foreach (GroundDetailConfig.RootSource source in details.Roots)
            {
                Assert.Greater(source.Chance, 0f);
                foreach (GameObject prefab in source.Prefabs)
                {
                    Assert.IsTrue(placed.Contains(prefab), $"{prefab.name} is placed in the forest");
                    rooted.Add(prefab.name);
                }
            }
            CollectionAssert.IsSupersetOf(rooted, new[] { "ForestTree", "ForestTreeSmall", "ForestStump" });
            Assert.IsNotEmpty(details.Sticks);

            var halos = new Dictionary<string, GroundDetailConfig.MushroomHalo>();
            foreach (GroundDetailConfig.MushroomHalo halo in details.MushroomHalos)
            {
                Assert.IsTrue(placed.Contains(halo.Prefab), $"{halo.Prefab.name} is placed in the forest");
                halos[halo.Prefab.name] = halo;
            }
            Assert.AreEqual(GroundDetailConfig.HaloTint.Main, halos["ForestGlowMushrooms"].Tint, "yellow mushrooms glow warm");
            Assert.AreEqual(GroundDetailConfig.HaloTint.Second, halos["ForestCrystals"].Tint, "crystals glow blue");
            GroundDetailConfig.MushroomHalo fire = halos["ForestBrazier"];
            Assert.AreEqual(GroundDetailConfig.HaloTint.Main, fire.Tint);
            ArenaLightSource light = fire.Prefab.GetComponent<ArenaLightSource>();
            Assert.IsNotNull(light);
            Assert.GreaterOrEqual(fire.Radius, light.range * 0.75f, "a brazier without a light slot lights about as wide a pool");

            var floor = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/FloorMat.mat");
            var swampFloor = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/FloorMat_Swamp.mat");
            Assert.Greater(floor.GetFloat("_HaloLight"), 0f, "the forest's halos light the ground");
            Assert.AreEqual(0f, swampFloor.GetFloat("_HaloLight"), "the swamp keeps its painted glow");
            Assert.AreEqual(1f, swampFloor.GetFloat("_HaloPaint"));
        }

        [Test]
        public void ForestBraziers_FrameTheLawns_AndHalfBurnWithoutALightSlot()
        {
            ArenaGenerator gen = Generate(LoadForest());
            ArenaConfig cfg = gen.Config;
            Transform lights = gen.transform.Find("ArenaLights");
            Assert.IsNotNull(lights);
            Assert.GreaterOrEqual(lights.childCount, cfg.MinLights * 9 / 10, "the forest places its many braziers");
            Assert.LessOrEqual(lights.childCount, cfg.MaxLights);

            var real = new HashSet<Transform>();
            foreach (ArenaLightSource source in gen.ArenaLights) real.Add(source.transform);
            GrassScatterPattern lawns = cfg.ResolveGrassPattern();
            Vector2 offset = gen.LawnOffset.Value;
            int onBorder = 0;
            foreach (Transform t in lights)
            {
                bool hasSlot = t.GetComponent<ArenaLightSource>() != null;
                Assert.AreEqual(real.Contains(t), hasSlot, $"{t.name} at {t.position}: a light slot only for the real lights");
                float cover = lawns.Acceptance(lawns.Noise(t.position.x, t.position.z, offset.x, offset.y));
                if (cover >= cfg.LightLawnBand.x && cover <= cfg.LightLawnBand.y) onBorder++;
            }
            float share = real.Count / (float)lights.childCount;
            Assert.That(share, Is.InRange(cfg.LightHaloShare - 0.15f, cfg.LightHaloShare + 0.15f),
                "about half the braziers take a light slot, the rest light the ground with their halo");
            Assert.Greater(onBorder / (float)lights.childCount, 0.6f, "braziers stand around the clearings");
        }

        [Test]
        public void SwampLights_AllKeepTheirLightSlots()
        {
            var swamp = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/Resources/Maps/ArenaConfig_Swamp.asset");
            Assert.IsNotNull(swamp);
            Assert.AreEqual(0f, swamp.LightHaloShare);
            Assert.AreEqual(0f, swamp.LightLawnEdgeBias);
            ArenaGenerator gen = Generate(swamp);
            Transform lights = gen.transform.Find("ArenaLights");
            Assert.IsNotNull(lights);
            Assert.AreEqual(lights.childCount, gen.ArenaLights.Count, "every swamp lantern is a real light");
        }

        private static ArenaConfig LoadForest()
        {
            var forest = AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/_ScriptableObjects/ArenaConfig.asset");
            Assert.IsNotNull(forest);
            return forest;
        }

        private ArenaGenerator Generate(ArenaConfig source)
        {
            ArenaConfig cfg = Track(Object.Instantiate(source));
            cfg.MinDecorations = cfg.MaxDecorations = 0;
            cfg.MinSeamGrass = cfg.MaxSeamGrass = 0;
            cfg.MinEdgeGrass = cfg.MaxEdgeGrass = 0;
            cfg.MinPropDecorations = cfg.MaxPropDecorations = 0;
            cfg.MinExplosiveBarrels = cfg.MaxExplosiveBarrels = 0;
            cfg.ChallengeShrinePrefab = null;

            var go = Track(new GameObject("TestGroundDetailArena"));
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

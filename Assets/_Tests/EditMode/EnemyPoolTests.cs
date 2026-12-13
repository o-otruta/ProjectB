using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.Player;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Enemy pools come from the map's run schedule (22.3a1): every enemy of the roster, the formations' own enemies,
    /// the event enemies and what they make in the fight (split children, summons) gets its pool and one ready
    /// instance before the first spawn, so no new enemy type is instantiated in the middle of a fight.
    /// </summary>
    public class EnemyPoolTests
    {
        private const string EnemyRulesPath = "Assets/_ScriptableObjects/EnemyRulesConfig.asset";
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
            GameObject container = GameObject.Find("EnemyContainer");
            while (container != null)
            {
                Object.DestroyImmediate(container);
                container = GameObject.Find("EnemyContainer");
            }
        }

        private T Track<T>(T obj) where T : Object
        {
            if (obj != null) created.Add(obj);
            return obj;
        }

        private EnemyData Enemy<T>(string name) where T : EnemyData
        {
            var data = Track(ScriptableObject.CreateInstance<T>());
            data.name = name;
            return data;
        }

        [Test]
        public void Roster_TakesScheduleFormationsEventsAndChildren_EachOnce_WithoutBosses()
        {
            EnemyData walker = Enemy<EnemyData>("Walker");
            var slimelet = Enemy<EnemyData>("Slimelet");
            var splitter = (SplitterEnemyData)Enemy<SplitterEnemyData>("Splitter");
            splitter.splitChildData = slimelet;
            var minion = Enemy<EnemyData>("Minion");
            var summoner = (SummonerEnemyData)Enemy<SummonerEnemyData>("Summoner");
            summoner.minionData = minion;
            EnemyData ringBat = Enemy<EnemyData>("RingBat");
            EnemyData goldGoblin = Enemy<FleeingLootEnemyData>("GoldGoblin");
            var boss = Track(ScriptableObject.CreateInstance<BossData>());

            var schedule = Track(ScriptableObject.CreateInstance<RunScheduleConfig>());
            schedule.enemies = new[]
            {
                new RunEnemyEntry { enemy = walker, spawnWeight = 1f },
                new RunEnemyEntry { enemy = splitter, debutSeconds = 300f, spawnWeight = 1f },
                new RunEnemyEntry { enemy = summoner, debutSeconds = 400f, spawnWeight = 1f },
                new RunEnemyEntry { enemy = walker, debutSeconds = 500f, spawnWeight = 2f },
                new RunEnemyEntry { enemy = boss, spawnWeight = 1f },
                new RunEnemyEntry { enemy = null }
            };
            var ring = Track(ScriptableObject.CreateInstance<SpawnPatternData>());
            ring.overrideEnemy = ringBat;
            var cluster = Track(ScriptableObject.CreateInstance<SpawnPatternData>());
            var density = Track(ScriptableObject.CreateInstance<DensityCurveConfig>());
            density.patterns = new List<SpawnPatternData> { ring, cluster, null };
            var waves = Track(ScriptableObject.CreateInstance<EnemyRulesConfig>());
            waves.goldGoblinData = (FleeingLootEnemyData)goldGoblin;

            var types = new List<EnemyData> { boss };
            EnemyPoolRoster.Collect(schedule, density, waves, types);

            CollectionAssert.AreEquivalent(
                new[] { walker, splitter, summoner, ringBat, goldGoblin, slimelet, minion }, types,
                "Roster, formation enemy, event enemy, split child and summon — each once, the boss and the old list out");
        }

        [Test]
        public void ForestRun_PoolOfEveryRosterFormationAndChildEnemy_ExistsAndHoldsAnInstance_BeforeTheFirstSpawn()
        {
            var (waves, schedule, density, _) = CreateForestWaves();

            waves.EnsurePoolsInitialized();
            waves.WarmEnemyPools();

            var expected = new List<EnemyData>();
            EnemyPoolRoster.Collect(schedule, density, waves.Config, expected);
            Assert.GreaterOrEqual(expected.Count, schedule.enemies.Length, "The forest roster and its children");
            foreach (RunEnemyEntry entry in schedule.enemies)
            {
                Assert.IsTrue(waves.HasEnemyPool(entry.enemy), $"{entry.enemy.name}: no pool before the first spawn");
            }
            foreach (EnemyData data in expected)
            {
                Assert.IsTrue(waves.HasEnemyPool(data), $"{data.name}: no pool before the first spawn");
                EnemyData child = EnemyPoolRoster.ChildOf(data);
                if (child != null) Assert.IsTrue(waves.HasEnemyPool(child), $"{child.name} (made by {data.name}): no pool");
            }
            foreach (SpawnPatternData pattern in density.patterns)
            {
                if (pattern != null && pattern.overrideEnemy != null)
                    Assert.IsTrue(waves.HasEnemyPool(pattern.overrideEnemy), $"{pattern.name}: no pool for its enemy");
            }

            Assert.AreEqual(0, waves.Registry.TotalSpawned, "Nothing spawned yet");
            // Boss minions have pools too (bosses keep theirs), so the container may hold a few more.
            Assert.GreaterOrEqual(EnemyContainer(waves).childCount, expected.Count,
                "One ready instance of every enemy type, made before the fight");
        }

        [Test]
        public void ForestRun_FormationEnemiesArePooled_AndEnemiesThatLeftTheForestAreNot()
        {
            var (waves, schedule, density, _) = CreateForestWaves();
            waves.EnsurePoolsInitialized();
            var types = new List<EnemyData>();
            EnemyPoolRoster.Collect(schedule, density, waves.Config, types);

            // The bat ring and the goblin corridor (22.3b) bring their own enemies.
            foreach (string name in new[] { "BatData", "GoblinRaiderData" })
            {
                EnemyData data = LoadEnemy(name);
                CollectionAssert.Contains(types, data, name);
                Assert.IsTrue(waves.HasEnemyPool(data), $"{name}: no pool before the first spawn");
            }

            // Skeleton, Void Summoner and Frost Wisp left the first map (decision 23). The skeleton keeps a pool only as
            // a minion of the other maps' bosses, which still sit in the wave config's boss list.
            foreach (string name in new[] { "SkeletonData", "VoidSummonerData", "FrostWispData" })
            {
                CollectionAssert.DoesNotContain(types, LoadEnemy(name), $"{name} is not a forest enemy any more");
            }
            Assert.IsFalse(waves.HasEnemyPool(LoadEnemy("VoidSummonerData")), "No pool for the Void Summoner in the forest");
            Assert.IsFalse(waves.HasEnemyPool(LoadEnemy("FrostWispData")), "No pool for the Frost Wisp in the forest");
        }

        private static EnemyData LoadEnemy(string name)
        {
            var data = AssetDatabase.LoadAssetAtPath<EnemyData>($"Assets/_ScriptableObjects/Enemies/{name}.asset");
            Assert.IsNotNull(data, name);
            return data;
        }

        [Test]
        public void ForestRun_SpawningEveryEnemyType_InstantiatesNothing_AndAllocatesNothing()
        {
            var (waves, schedule, density, _) = CreateForestWaves();
            waves.EnsurePoolsInitialized();
            waves.WarmEnemyPools();
            var types = new List<EnemyData>();
            EnemyPoolRoster.Collect(schedule, density, waves.Config, types);
            Transform container = EnemyContainer(waves);
            int instances = container.childCount;

            // The first spawn of each instance runs its one-time setup; after it a spawn only reuses the pool.

            Assert.AreEqual(types.Count, SpawnAndDespawnEach(waves, types), "Every type spawned");

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            int spawned = SpawnAndDespawnEach(waves, types);
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted

            Assert.AreEqual(types.Count, spawned, "Every type spawned");
            Assert.AreEqual(0, allocations, $"Spawning {types.Count} pooled enemy types allocated {allocations} times");
            Assert.AreEqual(instances, container.childCount, "A spawn of a pooled type must not instantiate");
        }

        /// <summary>Spawns and removes one enemy of each type; returns how many spawned (no Assert inside: it allocates).</summary>
        private static int SpawnAndDespawnEach(EnemySpawner waves, List<EnemyData> types)
        {
            int spawned = 0;
            for (int i = 0; i < types.Count; i++)
            {
                EnemyBase enemy = waves.SpawnEventEnemy(types[i], new Vector3(8f + i, 0f, 8f));
                if (enemy == null) continue;
                spawned++;
                waves.DespawnTrackedEnemy(enemy);
            }
            return spawned;
        }

        private (EnemySpawner waves, RunScheduleConfig schedule, DensityCurveConfig density, GameEventBus bus) CreateForestWaves()
        {
            var config = AssetDatabase.LoadAssetAtPath<EnemyRulesConfig>(EnemyRulesPath);
            Assert.IsNotNull(config, EnemyRulesPath);
            var schedule = Resources.Load<RunScheduleConfig>(RunScheduleConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(schedule, RunScheduleConfig.DEFAULT_RESOURCE_PATH);
            var density = Resources.Load<DensityCurveConfig>(DensityCurveConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(density, DensityCurveConfig.DEFAULT_RESOURCE_PATH);

            var bus = new GameEventBus();
            var heroGo = Track(new GameObject("EnemyPoolTestHero"));
            var hero = heroGo.AddComponent<HeroHealth>();
            hero.Construct(new HeroRuntimeStats(), bus, null);

            var go = Track(new GameObject("EnemyPoolTestWaves", typeof(EnemySpawner)));
            var waves = go.GetComponent<EnemySpawner>();
            typeof(EnemySpawner).GetField("enemyRules", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(waves, config);
            waves.Construct(hero, null, bus, null, densityCurveConfig: density);
            waves.SetRunSchedule(schedule);
            return (waves, schedule, density, bus);
        }

        private static Transform EnemyContainer(EnemySpawner waves)
        {
            var container = typeof(EnemySpawner).GetField("enemyContainer", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(waves) as Transform;
            Assert.IsNotNull(container, "EnemySpawner.enemyContainer");
            return container;
        }
    }
}

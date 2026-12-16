using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Player;

namespace ProjectB.Tests.EditMode
{
    public class WaveAndPickupLimitsTests
    {
        private readonly List<Object> spawned = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = spawned.Count - 1; i >= 0; i--)
            {
                if (spawned[i] != null)
                {
                    Object.DestroyImmediate(spawned[i]);
                }
            }
            spawned.Clear();
            Physics.SyncTransforms();
        }

        private T Track<T>(T obj) where T : Object
        {
            if (obj != null) spawned.Add(obj);
            return obj;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Field {fieldName} not found on {target.GetType().Name}");
            field.SetValue(target, value);
        }

        [Test]
        public void Configs_WaveConfigHas300MaxActiveEnemies_AndPickupConfigLoadsFromResources()
        {
            EnemyRulesConfig enemyRules = AssetDatabase.LoadAssetAtPath<EnemyRulesConfig>("Assets/_ScriptableObjects/EnemyRulesConfig.asset");
            Assert.IsNotNull(enemyRules);
            Assert.AreEqual(300, enemyRules.maxActiveEnemies);

            PickupConfig pickupConfig = Resources.Load<PickupConfig>(PickupConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(pickupConfig, "Resources/PickupConfig.asset must exist");
            Assert.AreEqual(300, pickupConfig.maxActiveXpCrystals);
            Assert.AreEqual(300, pickupConfig.maxActiveCoins);
        }

        [Test]
        public void EnemySpawner_TwentyWavesWithoutKills_NeverExceedsMaxActiveEnemies_AndDrainsDebtOnKills()
        {
            EnemyRulesConfig assetConfig = AssetDatabase.LoadAssetAtPath<EnemyRulesConfig>("Assets/_ScriptableObjects/EnemyRulesConfig.asset");
            Assert.IsNotNull(assetConfig);

            EnemyRulesConfig testConfig = Track(Object.Instantiate(assetConfig));
            testConfig.maxActiveEnemies = 300;

            EnemyData dummyEnemy = Track(ScriptableObject.CreateInstance<EnemyData>());
            dummyEnemy.name = "LimitTestEnemy";
            dummyEnemy.hp = 100;
            dummyEnemy.speed = 2f;
            dummyEnemy.contactDamage = 5;

            var bus = new GameEventBus();
            var heroGo = Track(new GameObject("LimitTestHero"));
            var heroHealth = heroGo.AddComponent<HeroHealth>();
            heroHealth.Construct(new HeroRuntimeStats(), bus, null);

            var waveGo = Track(new GameObject("LimitTestSpawner", typeof(EnemySpawner)));
            var waveMgr = waveGo.GetComponent<EnemySpawner>();
            SetPrivateField(waveMgr, "enemyRules", testConfig);
            waveMgr.Construct(heroHealth, null, bus, null, null);
            waveMgr.EnsurePoolsInitialized();

            var density = Track(ScriptableObject.CreateInstance<DensityCurveConfig>());
            density.initialStartDelay = 0f;
            density.targetAliveByMinute = new AnimationCurve(new Keyframe(0f, 300f), new Keyframe(10f, 300f));
            density.spawnRateGainK = 2f;
            density.maxSpawnRate = 120f;
            density.fodderPackMin = 6;
            density.fodderPackMax = 12;
            density.regularPackMin = 1;
            density.regularPackMax = 3;
            density.patterns = new List<SpawnPatternData>();
            waveMgr.SetDensityCurveConfig(density);

            var director = new SpawnDirector(waveMgr, density);
            director.Initialize();

            for (int step = 0; step < 300; step++)
            {
                director.TickWithDeltaTime(0.1f);
                Assert.LessOrEqual(waveMgr.Registry.Count, testConfig.maxActiveEnemies,
                    $"Active enemies exceeded cap at step {step}");
                if (waveMgr.Registry.Count >= 300) break;
            }

            // Without kills, SpawnDirector saturates cleanly at the 300 global cap
            Assert.AreEqual(300, waveMgr.Registry.Count);

            // Event, elite, and summon paths must also refuse spawning past the global cap
            Assert.IsNull(waveMgr.SpawnEventEnemy(dummyEnemy, Vector3.right * 5f));
            Assert.IsNull(waveMgr.SpawnChallengeElite(Vector3.left * 5f));
            MethodInfo summonMethod = typeof(EnemySpawner).GetMethod("SpawnSummonedMinion", BindingFlags.Instance | BindingFlags.NonPublic);
            summonMethod.Invoke(waveMgr, new object[] { dummyEnemy, Vector3.forward * 5f });
            Assert.AreEqual(300, waveMgr.Registry.Count);

            // Despawning 10 enemies frees slots; stepping SpawnDirector refills freed slots back to 300
            var toDespawn = new List<EnemyBase>(10);
            foreach (EnemyBase active in waveMgr.Registry.Enemies)
            {
                toDespawn.Add(active);
                if (toDespawn.Count == 10) break;
            }
            for (int i = 0; i < toDespawn.Count; i++)
            {
                waveMgr.DespawnTrackedEnemy(toDespawn[i]);
            }
            Assert.AreEqual(290, waveMgr.Registry.Count);

            for (int step = 0; step < 30 && waveMgr.Registry.Count < 300; step++)
            {
                director.TickWithDeltaTime(0.1f);
            }

            Assert.AreEqual(300, waveMgr.Registry.Count, "SpawnDirector should refill freed slots up to maxActiveEnemies");
        }

        [Test]
        public void EnemySpawner_GetValidPositionNear_FallbackPlacesPointOnMinRadRing()
        {
            int obsLayer = LayerMask.NameToLayer("Obstacles");
            Assert.GreaterOrEqual(obsLayer, 0, "Obstacles layer must exist");

            var blocker = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            blocker.layer = obsLayer;
            blocker.transform.position = Vector3.zero;
            blocker.transform.localScale = new Vector3(80f, 10f, 80f);
            Physics.SyncTransforms();

            var waveGo = Track(new GameObject("FallbackSpawner", typeof(EnemySpawner)));
            var waveMgr = waveGo.GetComponent<EnemySpawner>();
            waveMgr.EnsurePoolsInitialized();

            const float minRad = 12f;
            for (int i = 0; i < 50; i++)
            {
                Vector3 pos = waveMgr.GetValidPositionNear(Vector3.zero, minRad, 18f);
                Assert.AreEqual(0f, pos.y, 0.001f);
                float dist = new Vector2(pos.x, pos.z).magnitude;
                Assert.AreEqual(minRad, dist, 0.01f, "Fallback spawn must sit on the minRad ring, not inside the center circle");
            }
        }

        private static XpCrystal CrystalAtX(XpManager xpMgr, float x)
        {
            foreach (XpCrystal c in xpMgr.ActiveCrystals)
            {
                if (Mathf.Abs(c.transform.position.x - x) < 0.001f) return c;
            }
            return null;
        }

        [Test]
        public void XpManager_ExceedingLimit_DropLandsAtTheKill_FarthestCrystalFoldsIntoItsNeighbour_AndResetsScaleOnReuse()
        {
            var smallCfg = Track(ScriptableObject.CreateInstance<PickupConfig>());
            smallCfg.maxActiveXpCrystals = 10;
            smallCfg.maxMergedScaleMultiplier = 2.0f;
            smallCfg.mergeScaleStep = 0.2f;

            var heroGo = Track(new GameObject("XpLimitHero"));
            var heroHealth = heroGo.AddComponent<HeroHealth>();
            var heroExp = heroGo.AddComponent<HeroExperience>();

            var xpGo = Track(new GameObject("LimitXpManager", typeof(XpManager)));
            var xpMgr = xpGo.GetComponent<XpManager>();
            xpMgr.Construct(heroHealth, heroExp);
            xpMgr.SetConfig(smallCfg);
            xpMgr.EnsureInitialized();

            // The hero stands at the origin; nine crystals lie up to 40 m away and one was left behind at 100 m.
            for (int i = 0; i < 9; i++)
            {
                xpMgr.SpawnXp(new Vector3(i * 5f, 0f, 0f), 10);
            }
            xpMgr.SpawnXp(new Vector3(100f, 0f, 0f), 10);
            Assert.AreEqual(10, xpMgr.ActiveCount);

            XpCrystal leftBehind = CrystalAtX(xpMgr, 100f);
            XpCrystal neighbour = CrystalAtX(xpMgr, 40f);
            Assert.IsNotNull(leftBehind);
            Assert.IsNotNull(neighbour);
            float baseScaleX = neighbour.transform.localScale.x;

            // A kill next to the hero at the cap: the drop appears there, the 100 m crystal folds into the 40 m one.
            xpMgr.SpawnXp(new Vector3(2f, 0f, 1f), 4);

            Assert.AreEqual(10, xpMgr.ActiveCount, "Active crystals must not exceed configured limit");
            Assert.IsNull(CrystalAtX(xpMgr, 100f), "The crystal farthest from the hero frees its slot");
            XpCrystal drop = CrystalAtX(xpMgr, 2f);
            Assert.IsNotNull(drop, "The drop lands where the enemy died");
            Assert.AreEqual(4, drop.XpAmount);
            Assert.AreEqual(0, drop.MergeCount, "A reused crystal starts unmerged");
            Assert.AreEqual(20, neighbour.XpAmount, "The folded XP stays in the neighbour, where the hero left it");
            Assert.AreEqual(1, neighbour.MergeCount);
            Assert.Greater(neighbour.transform.localScale.x, baseScaleX, "Merged crystal must grow visually");

            int totalXp = 0;
            foreach (XpCrystal c in xpMgr.ActiveCrystals) totalXp += c.XpAmount;
            Assert.AreEqual(104, totalXp, "No XP is lost");

            // Every crystal already flies to the hero: nothing to fold, the drop merges into the nearest as before.
            xpMgr.MagnetizeAll();
            xpMgr.SpawnXp(new Vector3(2f, 0f, 1.2f), 3);
            Assert.AreEqual(10, xpMgr.ActiveCount);
            Assert.AreEqual(7, drop.XpAmount);

            // Returning merged crystal to pool and reusing it resets scale and merge count
            MethodInfo returnMethod = typeof(XpCrystal).GetMethod("ReturnToPool", BindingFlags.Instance | BindingFlags.NonPublic);
            returnMethod.Invoke(neighbour, null);
            Assert.AreEqual(9, xpMgr.ActiveCount);

            xpMgr.SpawnXp(new Vector3(50f, 0f, 0f), 7);
            Assert.AreEqual(10, xpMgr.ActiveCount);
            Assert.AreEqual(0, neighbour.MergeCount);
            Assert.AreEqual(baseScaleX, neighbour.transform.localScale.x, 0.001f);

            // Default Resources/PickupConfig test (350 drops -> 300 active, total XP preserved)
            var xpGo2 = Track(new GameObject("DefaultLimitXpManager", typeof(XpManager)));
            var xpMgr2 = xpGo2.GetComponent<XpManager>();
            xpMgr2.Construct(heroHealth, heroExp);
            xpMgr2.EnsureInitialized();

            for (int i = 0; i < 350; i++)
            {
                xpMgr2.SpawnXp(new Vector3((i % 20) * 1.5f, 0f, (i / 20) * 1.5f), 3);
            }

            Assert.AreEqual(300, xpMgr2.ActiveCount);
            int totalDefaultXp = 0;
            foreach (XpCrystal c in xpMgr2.ActiveCrystals) totalDefaultXp += c.XpAmount;
            Assert.AreEqual(1050, totalDefaultXp);
        }

        [Test]
        public void CoinManager_ExceedingLimit_MergesIntoNearestCoin_PreservesTotalCoins_AndResetsScaleOnReuse()
        {
            var smallCfg = Track(ScriptableObject.CreateInstance<PickupConfig>());
            smallCfg.maxActiveCoins = 10;
            smallCfg.maxMergedScaleMultiplier = 2.0f;
            smallCfg.mergeScaleStep = 0.2f;

            var heroGo = Track(new GameObject("CoinLimitHero"));
            var heroHealth = heroGo.AddComponent<HeroHealth>();
            var heroEcon = heroGo.AddComponent<HeroEconomy>();

            var coinGo = Track(new GameObject("LimitCoinManager", typeof(CoinManager)));
            var coinMgr = coinGo.GetComponent<CoinManager>();
            coinMgr.Construct(heroHealth, heroEcon);
            coinMgr.SetConfig(smallCfg);
            coinMgr.EnsureInitialized();

            for (int i = 0; i < 9; i++)
            {
                coinMgr.SpawnCoin(new Vector3(i * 5f, 0f, 0f), 5);
            }
            coinMgr.SpawnCoin(new Vector3(100f, 0f, 0f), 5);
            Assert.AreEqual(10, coinMgr.ActiveCount);

            CoinPickup targetCoin = null;
            foreach (CoinPickup c in coinMgr.ActiveCoins)
            {
                if (Mathf.Approximately(c.transform.position.x, 100f))
                {
                    targetCoin = c;
                    break;
                }
            }
            Assert.IsNotNull(targetCoin);
            float baseScaleX = targetCoin.transform.localScale.x;

            for (int i = 0; i < 5; i++)
            {
                coinMgr.SpawnCoin(new Vector3(100.4f, 0f, 0.2f * i), 2);
            }

            Assert.AreEqual(10, coinMgr.ActiveCount);
            Assert.AreEqual(5, targetCoin.MergeCount);
            Assert.AreEqual(15, targetCoin.CoinAmount);
            Assert.Greater(targetCoin.transform.localScale.x, baseScaleX);

            int totalCoins = 0;
            foreach (CoinPickup c in coinMgr.ActiveCoins) totalCoins += c.CoinAmount;
            Assert.AreEqual(60, totalCoins);

            MethodInfo returnMethod = typeof(CoinPickup).GetMethod("ReturnToPool", BindingFlags.Instance | BindingFlags.NonPublic);
            returnMethod.Invoke(targetCoin, null);
            Assert.AreEqual(9, coinMgr.ActiveCount);

            coinMgr.SpawnCoin(new Vector3(50f, 0f, 0f), 3);
            Assert.AreEqual(10, coinMgr.ActiveCount);
            Assert.AreEqual(0, targetCoin.MergeCount);
            Assert.AreEqual(baseScaleX, targetCoin.transform.localScale.x, 0.001f);

            var coinGo2 = Track(new GameObject("DefaultLimitCoinManager", typeof(CoinManager)));
            var coinMgr2 = coinGo2.GetComponent<CoinManager>();
            coinMgr2.Construct(heroHealth, heroEcon);
            coinMgr2.EnsureInitialized();

            for (int i = 0; i < 350; i++)
            {
                coinMgr2.SpawnCoin(new Vector3((i % 20) * 1.5f, 0f, (i / 20) * 1.5f), 2);
            }

            Assert.AreEqual(300, coinMgr2.ActiveCount);
            int totalDefaultCoins = 0;
            foreach (CoinPickup c in coinMgr2.ActiveCoins) totalDefaultCoins += c.CoinAmount;
            Assert.AreEqual(700, totalDefaultCoins);
        }
    }
}

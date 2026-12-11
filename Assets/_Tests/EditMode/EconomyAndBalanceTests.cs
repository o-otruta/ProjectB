using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.EditorScripts;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;

namespace ProjectB.Tests.EditMode
{
    public class EconomyAndBalanceTests
    {
        private readonly System.Collections.Generic.List<Object> trackedObjects = new System.Collections.Generic.List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = trackedObjects.Count - 1; i >= 0; i--)
            {
                if (trackedObjects[i] != null)
                {
                    Object.DestroyImmediate(trackedObjects[i]);
                }
            }
            trackedObjects.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            trackedObjects.Add(obj);
            return obj;
        }

        [Test]
        public void WaveConfig_CoinMultiplier_IsOneOnWaveOne_ScalesAndClampsAtCap()
        {
            var config = AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/_ScriptableObjects/WaveConfig.asset");
            Assert.IsNotNull(config, "WaveConfig.asset must exist");

            Assert.AreEqual(1f, config.GetCoinMultiplier(0), 0.0001f);
            Assert.AreEqual(1f, config.GetCoinMultiplier(1), 0.0001f);

            float w25 = config.GetCoinMultiplier(25);
            float w50 = config.GetCoinMultiplier(50);
            float w200 = config.GetCoinMultiplier(200);

            Assert.Greater(w25, 1f);
            Assert.Greater(w50, w25);
            Assert.LessOrEqual(w200, config.maxCoinMultiplier + 0.0001f);
            Assert.AreEqual(config.maxCoinMultiplier, w200, 0.0001f);

            // Verify EnemyDeathHandler applies waveCoinMult on wave 50 while preserving exact drop on wave 1
            var bus = new GameEventBus();
            var runStats = new RunStatistics();

            var heroGo = Track(new GameObject("CoinScaleHero"));
            var heroHealth = heroGo.AddComponent<HeroHealth>();
            var heroEcon = heroGo.AddComponent<HeroEconomy>();
            heroEcon.Construct(runStats, bus);

            var coinMgrGo = Track(new GameObject("CoinScaleMgr"));
            var coinMgr = coinMgrGo.AddComponent<CoinManager>();
            coinMgr.Construct(heroHealth, heroEcon);
            coinMgr.EnsureInitialized();

            var xpMgrGo = Track(new GameObject("XpScaleMgr"));
            var xpMgr = xpMgrGo.AddComponent<XpManager>();
            xpMgr.Construct(heroHealth, null);
            xpMgr.EnsureInitialized();

            var waveGo = Track(new GameObject("CoinScaleWaveMgr"));
            var waveMgr = waveGo.AddComponent<WaveManager>();
            typeof(WaveManager).GetField("waveConfig", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(waveMgr, config);
            FieldInfo waveField = typeof(WaveManager).GetField("currentWave", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(waveField);

            var deathHandler = new EnemyDeathHandler(xpMgr, coinMgr, runStats, null, bus, waveMgr);
            deathHandler.Start();

            try
            {
                var enemy = Track(ScriptableObject.CreateInstance<EnemyData>());
                enemy.xpDrop = 0;
                enemy.coinDrop = 1;
                enemy.coinDropChance = 1f;

                waveField.SetValue(waveMgr, 1);
                bus.Publish(new EnemyDiedEvent(Vector3.zero, enemy, wasElite: false));
                FlushAllCoins();
                Assert.AreEqual(1, runStats.CoinsEarned, "Wave 1 must award exact coinDrop (1.0x multiplier)");

                // Probabilistic rounding check on Wave 25 (coinDrop = 1 * 1.36 = 1.36 expected coins/kill)
                Random.InitState(12345);
                const int sampleKills = 500;
                float expectedMult25 = config.GetCoinMultiplier(25);
                waveField.SetValue(waveMgr, 25);
                // The coin multiplier follows run time since 22.1c: put the run at the start of W25.
                var density = Resources.Load<DensityCurveConfig>(DensityCurveConfig.DEFAULT_RESOURCE_PATH);
                waveMgr.Scaling.PinSeconds(density.EvaluateWaveStartSeconds(25));

                int beforeW25 = runStats.CoinsEarned;
                for (int i = 0; i < sampleKills; i++)
                {
                    bus.Publish(new EnemyDiedEvent(Vector3.zero, enemy, wasElite: false));
                    if ((i + 1) % 50 == 0)
                    {
                        FlushAllCoins();
                    }
                }
                FlushAllCoins();

                float avgPerKill = (float)(runStats.CoinsEarned - beforeW25) / sampleKills;
                float expectedPerKill = enemy.coinDrop * expectedMult25;
                Assert.AreEqual(expectedPerKill, avgPerKill, 0.08f,
                    $"Average coin drop on Wave 25 should match probabilistic expectation {expectedPerKill:F2}");

                // Mini-boss burst drop also uses probabilistic rounding per coin
                const int miniBossKills = 40;
                int beforeMiniBoss = runStats.CoinsEarned;
                for (int i = 0; i < miniBossKills; i++)
                {
                    bus.Publish(new EnemyDiedEvent(Vector3.zero, enemy, wasElite: false, wasMiniBoss: true));
                    FlushAllCoins();
                }

                float avgPerBurst = (float)(runStats.CoinsEarned - beforeMiniBoss) / miniBossKills;
                float expectedPerBurst = config.miniBossCoinBurstCount * expectedPerKill;
                Assert.AreEqual(expectedPerBurst, avgPerBurst, 0.45f,
                    $"Mini-boss burst coins on Wave 25 should match expectation {expectedPerBurst:F2}");
            }
            finally
            {
                deathHandler.Dispose();
            }
        }

        [Test]
        public void ConstellationRoundStars_Economy_MeetsAllTargetMetrics()
        {
            var tree = Resources.Load<TalentTreeData>(TalentTreeData.RESOURCE_PATH);
            Assert.IsNotNull(tree);
            var leveled = new System.Collections.Generic.List<TalentNodeData>();
            foreach (var n in tree.nodes) if (n != null && n.IsLeveled) leveled.Add(n);
            TalentNodeData[] metaUpgrades = leveled.ToArray();

            int totalCoins = 0;
            for (int i = 0; i < metaUpgrades.Length; i++)
            {
                TalentNodeData upg = metaUpgrades[i];
                Assert.GreaterOrEqual(upg.coinCostMultiplier, 1.2f, upg.id);
                for (int lvl = 0; lvl < upg.MaxLevel; lvl++)
                {
                    totalCoins += upg.GetCostForLevel(lvl);
                }
            }

            Assert.Greater(totalCoins, 50000);
            Assert.Less(totalCoins, 200000);

            WaveConfig config = BalanceCurveSimulator.LoadDefaultWaveConfig();
            Assert.IsNotNull(config);

            EconomySimulationSummary summary = BalanceCurveSimulator.SimulateEconomy(config, metaUpgrades);

            Assert.AreEqual(totalCoins, summary.TotalMetaCoins);
            Assert.GreaterOrEqual(summary.FirstFiveRunsPurchases, 3, "First 5 runs should allow at least 3 meta purchases");
            Assert.LessOrEqual(summary.FirstFiveRunsPurchases, 6, "First 5 runs should remain paced around 3-5 purchases");
            Assert.GreaterOrEqual(summary.EstimatedHoursToHalfMeta, 5f);
            Assert.LessOrEqual(summary.EstimatedHoursToHalfMeta, 14f);
            // Sprint 21.6: all round stars cost ~50.6k coins (old Upgrades: far more), so the full map takes ~18 h.
            // The brief keeps asset prices as-is; a price multiplier is the author's call.
            Assert.GreaterOrEqual(summary.EstimatedHoursToFullMeta, 12f);
            Assert.LessOrEqual(summary.EstimatedHoursToFullMeta, 80f);
        }

        [Test]
        public void HeroExperience_RebalancedXpCurve_KeepsLateGameLevelUpsAtOrAbove15Seconds()
        {
            var heroPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Hero.prefab");
            Assert.IsNotNull(heroPrefab);
            var heroExp = heroPrefab.GetComponent<HeroExperience>();
            Assert.IsNotNull(heroExp);

            Assert.That(heroExp.BaseXP, Is.InRange(5, 15));
            Assert.That(heroExp.XpExponent, Is.InRange(1.05f, 1.30f));

            WaveConfig config = BalanceCurveSimulator.LoadDefaultWaveConfig();
            Assert.IsNotNull(config);

            XpSimulationSummary baseSummary = BalanceCurveSimulator.SimulateXpCurve(config, 1.0f, heroExp.BaseXP, heroExp.XpExponent);
            Assert.GreaterOrEqual(baseSummary.LevelAtMinute1_5, 4, "1:30 of run time (the old end of W5) should feel active with >= 4 levels");

            float[] multipliers = { 1.0f, 1.8f, 2.5f, 3.0f };
            for (int i = 0; i < multipliers.Length; i++)
            {
                XpSimulationSummary s = BalanceCurveSimulator.SimulateXpCurve(config, multipliers[i], heroExp.BaseXP, heroExp.XpExponent);
                Assert.GreaterOrEqual(s.MinSecondsPerLevelUpAfter9Min, 15f, $"After 9:00 (the old W30+) min LU interval too fast at {multipliers[i]}x XP");
                Assert.GreaterOrEqual(s.AvgSecondsPerLevelUpAfter9Min, 15f, $"After 9:00 (the old W30+) avg LU interval too fast at {multipliers[i]}x XP");
            }
        }

        [Test]
        public void BuildDpsModel_AndBossScaling_ProgressMonotonicallyFromRun1ToDemonLord()
        {
            var golem = AssetDatabase.LoadAssetAtPath<BossData>("Assets/_ScriptableObjects/Bosses/GolemBossData.asset");
            var necro = AssetDatabase.LoadAssetAtPath<BossData>("Assets/_ScriptableObjects/Bosses/NecromancerBossData.asset");
            var lich = AssetDatabase.LoadAssetAtPath<BossData>("Assets/_ScriptableObjects/Bosses/FrostLichBossData.asset");
            var demon = AssetDatabase.LoadAssetAtPath<BossData>("Assets/_ScriptableObjects/Bosses/DemonLordBossData.asset");

            Assert.IsNotNull(golem);
            Assert.IsNotNull(necro);
            Assert.IsNotNull(lich);
            Assert.IsNotNull(demon);

            Assert.Less(golem.hp, necro.hp);
            Assert.Less(necro.hp, lich.hp);
            Assert.Less(lich.hp, demon.hp);

            WaveConfig config = BalanceCurveSimulator.LoadDefaultWaveConfig();
            DpsSimulationSummary dps = BalanceCurveSimulator.SimulateBuildDps(config);

            Assert.IsNotNull(dps.Archetypes);
            Assert.AreEqual(5, dps.Archetypes.Length);

            Assert.Less(dps.GolemHp, dps.NecromancerHp);
            Assert.Less(dps.NecromancerHp, dps.FrostLichHp);
            Assert.Less(dps.FrostLichHp, dps.DemonLordHp);

            for (int i = 1; i < dps.Archetypes.Length; i++)
            {
                Assert.GreaterOrEqual(dps.Archetypes[i].WallMinutes, dps.Archetypes[i - 1].WallMinutes);
            }
            Assert.GreaterOrEqual(dps.Archetypes[dps.Archetypes.Length - 1].WallMinutes, dps.Archetypes[0].WallMinutes);
        }

        [Test]
        public void BalanceCurveSimulator_GeneratesAllExtendedReports()
        {
            WaveConfig config = BalanceCurveSimulator.LoadDefaultWaveConfig();
            Assert.IsNotNull(config);

            string waveReport = BalanceCurveSimulator.BuildSimulationReport(config);
            string econReport = BalanceCurveSimulator.BuildEconomyReport(config);
            string dpsReport = BalanceCurveSimulator.BuildDpsReport(config);
            string xpReport = BalanceCurveSimulator.BuildXpReport(config);
            string fullReport = BalanceCurveSimulator.BuildFullReport(config);

            Assert.IsTrue(waveReport.Contains("Coin x"));
            Assert.IsTrue(econReport.Contains("Total Meta Coins:"));
            Assert.IsTrue(dpsReport.Contains("Build DPS & Wall Minute Model"));
            Assert.IsTrue(xpReport.Contains("XP & LevelUp Frequency Model"));
            Assert.IsTrue(fullReport.Contains("Economy & Meta Progression Simulation"));
        }

        [Test]
        public void BalanceCurveSimulator_SamplesRunMinutes_AndPlacesWavesOnTheRunClock()
        {
            WaveConfig config = BalanceCurveSimulator.LoadDefaultWaveConfig();
            Assert.IsNotNull(config);

            // 22.1b: reports sample run minutes {1, 3, 5, 8, 10, 12, 15}; waves only stand in for the schedule until 22.1c.
            CollectionAssert.AreEqual(new[] { 1f, 3f, 5f, 8f, 10f, 12f, 15f }, BalanceCurveSimulator.DefaultSampleMinutes);
            string report = BalanceCurveSimulator.BuildSimulationReport(config);
            foreach (string clock in new[] { "t  1:00", "t  3:00", "t  5:00", "t  8:00", "t 10:00", "t 12:00", "t 15:00" })
            {
                StringAssert.Contains(clock, report);
            }

            // Stone Golem arrives at W25, 7:28 of run time (brief 22.1, section 2), the 15:00 sample reads ~W54.
            DpsSimulationSummary dps = BalanceCurveSimulator.SimulateBuildDps(config);
            Assert.That(dps.GolemArrivalMinutes, Is.InRange(7.2f, 7.7f));
            Assert.Less(dps.GolemArrivalMinutes, dps.NecromancerArrivalMinutes);
            StringAssert.Contains("t  1:30 | W  5 |", BalanceCurveSimulator.BuildSimulationReport(config, new[] { 1.5f }), "1:30 falls in W5 (1:14–1:33)");

            // Level is non-decreasing over the sampled minutes.
            XpSimulationSummary xp = BalanceCurveSimulator.SimulateXpCurve(config, 1f);
            Assert.AreEqual(BalanceCurveSimulator.DefaultSampleMinutes.Length, xp.LevelsAtSampleMinutes.Length);
            for (int i = 1; i < xp.LevelsAtSampleMinutes.Length; i++)
            {
                Assert.GreaterOrEqual(xp.LevelsAtSampleMinutes[i], xp.LevelsAtSampleMinutes[i - 1]);
            }
        }

        [Test]
        public void SummonedMinions_GiveReducedXp_NoCoins_AndKillCountingFollowsConfig()
        {
            var bus = new GameEventBus();
            var runStats = new RunStatistics();
            var combo = new RunComboTracker(bus, runStats);

            var heroGo = Track(new GameObject("SummonDropHero"));
            var heroHealth = heroGo.AddComponent<HeroHealth>();
            heroHealth.Construct(new HeroRuntimeStats(), bus, null);
            var heroEcon = heroGo.AddComponent<HeroEconomy>();
            heroEcon.Construct(runStats, bus);

            var coinMgr = Track(new GameObject("SummonDropCoinMgr")).AddComponent<CoinManager>();
            coinMgr.Construct(heroHealth, heroEcon);
            coinMgr.EnsureInitialized();

            var xpMgr = Track(new GameObject("SummonDropXpMgr")).AddComponent<XpManager>();
            xpMgr.Construct(heroHealth, null);
            xpMgr.EnsureInitialized();

            var rules = Track(ScriptableObject.CreateInstance<RunRulesConfig>());
            Assert.AreEqual(RunRulesConfig.DEFAULT_SUMMONED_XP_MULTIPLIER, rules.summonedXpMultiplier, 0.0001f);
            Assert.AreEqual(0f, rules.summonedCoinChanceMultiplier, 0.0001f);
            Assert.IsTrue(rules.summonedCountsAsKill, "Summoned minions count as kills by default (author decision)");
            rules.summonedCountsAsKill = false; // checked first: the switch must exclude them from kills and combo

            var deathHandler = new EnemyDeathHandler(xpMgr, coinMgr, runStats, null, bus,
                comboTracker: combo, runRulesConfig: rules);
            deathHandler.Start();

            try
            {
                var minion = Track(ScriptableObject.CreateInstance<EnemyData>());
                minion.xpDrop = 10;
                minion.coinDrop = 1;
                minion.coinDropChance = 1f;

                // Baseline: a regular kill of the same enemy pays full XP, a coin and counts as a kill
                int xpBefore = SumActiveXp(xpMgr);
                bus.Publish(new EnemyDiedEvent(Vector3.zero, minion, wasElite: false));
                FlushAllCoins();
                Assert.AreEqual(10, SumActiveXp(xpMgr) - xpBefore);
                Assert.AreEqual(1, runStats.CoinsEarned);
                Assert.AreEqual(1, runStats.EnemiesKilled);
                Assert.AreEqual(1, combo.CurrentCombo);

                // Summoned kills with the switch off: <= 20% XP on average, never coins, no kills or combo
                Random.InitState(4242);
                const int summonedKills = 200;
                xpBefore = SumActiveXp(xpMgr);
                for (int i = 0; i < summonedKills; i++)
                {
                    bus.Publish(new EnemyDiedEvent(Vector3.zero, minion, wasElite: false, wasSummoned: true));
                }
                FlushAllCoins();

                float avgXp = (float)(SumActiveXp(xpMgr) - xpBefore) / summonedKills;
                Assert.LessOrEqual(avgXp, minion.xpDrop * 0.2f + 0.0001f, "Summoned minion must give at most 20% of normal XP");
                Assert.Greater(avgXp, 0f, "Summoned minion should still drop some XP at x0.2");
                Assert.AreEqual(1, runStats.CoinsEarned, "Summoned minions must not drop coins");
                Assert.AreEqual(1, runStats.EnemiesKilled, "Summoned minions must not count as kills");
                Assert.AreEqual(1, combo.CurrentCombo, "Summoned minions must not extend the combo");

                // Fractional XP is rolled probabilistically: a 2 XP minion at x0.2 averages ~0.4, not a floor of 1
                minion.xpDrop = 2;
                Random.InitState(777);
                xpBefore = SumActiveXp(xpMgr);
                for (int i = 0; i < summonedKills; i++)
                {
                    bus.Publish(new EnemyDiedEvent(Vector3.zero, minion, wasElite: false, wasSummoned: true));
                }
                float avgSmallXp = (float)(SumActiveXp(xpMgr) - xpBefore) / summonedKills;
                Assert.AreEqual(0.4f, avgSmallXp, 0.12f);

                // Default: summoned kills count as kills and extend the combo, but still drop no coins
                rules.summonedCountsAsKill = true;
                int coinsBefore = runStats.CoinsEarned;
                bus.Publish(new EnemyDiedEvent(Vector3.zero, minion, wasElite: false, wasSummoned: true));
                FlushAllCoins();
                Assert.AreEqual(2, runStats.EnemiesKilled);
                Assert.AreEqual(coinsBefore, runStats.CoinsEarned);
            }
            finally
            {
                deathHandler.Dispose();
            }
        }

        [Test]
        public void WaveManager_SpawnSummonedMinion_MarksMinion_AndFlagResetsOnPoolReuse()
        {
            var bus = new GameEventBus();
            var heroGo = Track(new GameObject("SummonFlagHero"));
            var heroHealth = heroGo.AddComponent<HeroHealth>();
            heroHealth.Construct(new HeroRuntimeStats(), bus, null);

            var waveMgr = Track(new GameObject("SummonFlagWaveMgr", typeof(WaveManager))).GetComponent<WaveManager>();
            waveMgr.Construct(heroHealth, null, bus, null, null);
            waveMgr.EnsurePoolsInitialized();

            EnemyData minionData = Track(ScriptableObject.CreateInstance<EnemyData>());
            minionData.name = "SummonFlagMinion";
            minionData.hp = 5;
            minionData.speed = 1f;
            minionData.contactDamage = 1;

            bool sawSummonedDeath = false;
            System.Action<EnemyDiedEvent> onDied = evt => sawSummonedDeath |= evt.WasSummoned;
            bus.Subscribe(onDied);

            try
            {
                MethodInfo summonMethod = typeof(WaveManager).GetMethod("SpawnSummonedMinion", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(summonMethod);
                summonMethod.Invoke(waveMgr, new object[] { minionData, Vector3.forward * 5f });
                Assert.AreEqual(1, waveMgr.EnemiesAlive);

                EnemyBase minion = null;
                foreach (EnemyBase e in waveMgr.ActiveEnemies) { minion = e; break; }
                Assert.IsNotNull(minion);
                Assert.IsTrue(minion.IsSummoned);

                minion.TakeDamage(1000);
                Assert.IsTrue(sawSummonedDeath, "EnemyDiedEvent must carry WasSummoned for summoned minions");

                // The pooled instance is reused as a regular enemy: Initialize must clear the flag
                minion.Initialize(minionData, heroGo.transform, null, bus);
                Assert.IsFalse(minion.IsSummoned);
            }
            finally
            {
                bus.Unsubscribe(onDied);
            }
        }

        private static int SumActiveXp(XpManager xpMgr)
        {
            int sum = 0;
            foreach (XpCrystal crystal in xpMgr.ActiveCrystals)
            {
                sum += crystal.XpAmount;
            }
            return sum;
        }

        private static void FlushAllCoins()
        {
            foreach (CoinPickup coin in Object.FindObjectsByType<CoinPickup>(FindObjectsInactive.Exclude))
            {
                coin.Magnetize(1000f);
                coin.Tick(1f);
            }
        }
    }
}

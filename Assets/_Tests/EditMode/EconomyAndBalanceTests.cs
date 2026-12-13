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
        public void RunSchedule_CoinMultiplier_IsOneAtTheStart_GrowsAndFlattensAfterTheBoss()
        {
            var config = AssetDatabase.LoadAssetAtPath<EnemyRulesConfig>("Assets/_ScriptableObjects/EnemyRulesConfig.asset");
            Assert.IsNotNull(config, "EnemyRulesConfig.asset must exist");
            var schedule = Resources.Load<RunScheduleConfig>(RunScheduleConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(schedule);

            Assert.AreEqual(1f, schedule.EvaluateCoin(0f), 0.0001f);
            float at7 = schedule.EvaluateCoin(420f);
            float at15 = schedule.EvaluateCoin(900f);
            Assert.Greater(at7, 1f);
            Assert.Greater(at15, at7);
            Assert.LessOrEqual(schedule.EvaluateCoin(3000f), at15 * 1.5f, "The coin curve stays bounded past the boss");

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
            var waveMgr = waveGo.AddComponent<EnemySpawner>();
            typeof(EnemySpawner).GetField("enemyRules", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(waveMgr, config);

            var deathHandler = new EnemyDeathHandler(xpMgr, coinMgr, runStats, null, bus, waveMgr);
            deathHandler.Start();

            try
            {
                var enemy = Track(ScriptableObject.CreateInstance<EnemyData>());
                enemy.xpDrop = 0;
                enemy.coinDrop = 1;
                enemy.coinDropChance = 1f;

                waveMgr.Scaling.PinSeconds(0f);
                bus.Publish(new EnemyDiedEvent(Vector3.zero, enemy, wasElite: false));
                FlushAllCoins();
                Assert.AreEqual(1, runStats.CoinsEarned, "The run start must award exact coinDrop (1.0x multiplier)");

                // Probabilistic rounding check at 15:00 (the coin multiplier follows run time since 22.1c).
                Random.InitState(12345);
                const int sampleKills = 500;
                float expectedMult25 = schedule.EvaluateCoin(900f);
                waveMgr.Scaling.PinSeconds(900f);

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
                    $"Average coin drop at 15:00 should match probabilistic expectation {expectedPerKill:F2}");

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
                    $"Mini-boss burst coins at 15:00 should match expectation {expectedPerBurst:F2}");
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

            EnemyRulesConfig config = BalanceCurveSimulator.LoadDefaultEnemyRules();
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

            EnemyRulesConfig config = BalanceCurveSimulator.LoadDefaultEnemyRules();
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

            EnemyRulesConfig config = BalanceCurveSimulator.LoadDefaultEnemyRules();
            DpsSimulationSummary dps = BalanceCurveSimulator.SimulateBuildDps(config);

            Assert.IsNotNull(dps.Archetypes);
            Assert.AreEqual(5, dps.Archetypes.Length);

            // The map's boss (22.1d2): its base HP times the run schedule's own multiplier.
            RunScheduleConfig schedule = BalanceCurveSimulator.LoadDefaultRunSchedule();
            Assert.AreSame(golem, schedule.boss);
            Assert.AreEqual(Mathf.RoundToInt(golem.hp * schedule.bossHpMultiplier), dps.MapBossHp);

            for (int i = 1; i < dps.Archetypes.Length; i++)
            {
                Assert.GreaterOrEqual(dps.Archetypes[i].WallMinutes, dps.Archetypes[i - 1].WallMinutes);
            }
            Assert.GreaterOrEqual(dps.Archetypes[dps.Archetypes.Length - 1].WallMinutes, dps.Archetypes[0].WallMinutes);
        }

        [Test]
        public void BalanceCurveSimulator_GeneratesAllExtendedReports()
        {
            EnemyRulesConfig config = BalanceCurveSimulator.LoadDefaultEnemyRules();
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
        public void BalanceCurveSimulator_SamplesRunMinutes_OnTheRunClock()
        {
            EnemyRulesConfig config = BalanceCurveSimulator.LoadDefaultEnemyRules();
            Assert.IsNotNull(config);

            // 22.1b: reports sample run minutes {1, 3, 5, 8, 10, 12, 15}; 22.1h: the run has no wave numbers.
            CollectionAssert.AreEqual(new[] { 1f, 3f, 5f, 8f, 10f, 12f, 15f }, BalanceCurveSimulator.DefaultSampleMinutes);
            string report = BalanceCurveSimulator.BuildSimulationReport(config);
            foreach (string clock in new[] { "t  1:00", "t  3:00", "t  5:00", "t  8:00", "t 10:00", "t 12:00", "t 15:00" })
            {
                StringAssert.Contains(clock, report);
            }

            // The map's boss arrives at its run-schedule moment, 15:00 (22.1d2).
            DpsSimulationSummary dps = BalanceCurveSimulator.SimulateBuildDps(config);
            Assert.AreEqual(15f, dps.MapBossArrivalMinutes, 1e-3f);
            StringAssert.Contains("| BOSS", BalanceCurveSimulator.BuildSimulationReport(config, new[] { 15f }));
            // The boss row starts at its moment, not with the step before it (22.1h review).
            foreach (float beforeBoss in new[] { 14f + 50f / 60f, 14f + 59f / 60f })
            {
                string beforeReport = BalanceCurveSimulator.BuildSimulationReport(config, new[] { beforeBoss });
                StringAssert.DoesNotContain("| BOSS", beforeReport, $"no boss yet at {beforeBoss * 60f:F0} s");
                StringAssert.DoesNotContain("# BOSS", beforeReport, $"no boss yet at {beforeBoss * 60f:F0} s");
            }
            string at130 = BalanceCurveSimulator.BuildSimulationReport(config, new[] { 1.5f });
            StringAssert.Contains("t  1:30 | HP x", at130, "a sampled minute is a row of run time");
            StringAssert.DoesNotContain("| W", at130, "no wave numbers in the report");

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
        public void EnemySpawner_SpawnSummonedMinion_MarksMinion_AndFlagResetsOnPoolReuse()
        {
            var bus = new GameEventBus();
            var heroGo = Track(new GameObject("SummonFlagHero"));
            var heroHealth = heroGo.AddComponent<HeroHealth>();
            heroHealth.Construct(new HeroRuntimeStats(), bus, null);

            var waveMgr = Track(new GameObject("SummonFlagWaveMgr", typeof(EnemySpawner))).GetComponent<EnemySpawner>();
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
                MethodInfo summonMethod = typeof(EnemySpawner).GetMethod("SpawnSummonedMinion", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(summonMethod);
                summonMethod.Invoke(waveMgr, new object[] { minionData, Vector3.forward * 5f });
                Assert.AreEqual(1, waveMgr.Registry.Count);

                EnemyBase minion = null;
                foreach (EnemyBase e in waveMgr.Registry.Enemies) { minion = e; break; }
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

        [Test]
        public void EnemySpawner_SummonCap_StillCountsLivingMinions_AfterRunEndAndRevive()
        {
            var bus = new GameEventBus();
            var heroGo = Track(new GameObject("SummonCapHero"));
            var heroHealth = heroGo.AddComponent<HeroHealth>();
            heroHealth.Construct(new HeroRuntimeStats(), bus, null);

            var spawner = Track(new GameObject("SummonCapSpawner", typeof(EnemySpawner))).GetComponent<EnemySpawner>();
            spawner.Construct(heroHealth, null, bus, null, null);
            spawner.EnsurePoolsInitialized();

            EnemyData minionData = Track(ScriptableObject.CreateInstance<EnemyData>());
            minionData.name = "SummonCapMinion";
            minionData.hp = 5;
            minionData.speed = 1f;
            minionData.contactDamage = 1;

            const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
            MethodInfo summon = typeof(EnemySpawner).GetMethod("SpawnSummonedMinion", Private);
            MethodInfo runEnded = typeof(EnemySpawner).GetMethod("OnRunEnded", Private);
            Assert.IsNotNull(summon);
            Assert.IsNotNull(runEnded);

            summon.Invoke(spawner, new object[] { minionData, Vector3.forward * 5f });
            summon.Invoke(spawner, new object[] { minionData, Vector3.back * 5f });
            Assert.AreEqual(2, spawner.Registry.SummonedCount);

            // The hero falls while the minions live: they stay on the arena, so they stay counted.
            runEnded.Invoke(spawner, new object[] { new RunEndedEvent(0) });
            Assert.AreEqual(2, spawner.Registry.SummonedCount, "The run end must not forget living summons");

            spawner.ResumeAfterRevive();
            Assert.AreEqual(2, spawner.Registry.SummonedCount, "After the revive the cap still sees both minions");

            EnemyBase first = null;
            foreach (EnemyBase e in spawner.Registry.Enemies) { first = e; break; }
            first.TakeDamage(1000);
            Assert.AreEqual(1, spawner.Registry.SummonedCount, "A minion killed after the revive leaves the count");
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

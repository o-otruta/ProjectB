using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using ProjectB.Data;
using ProjectB.Data.Combat;
using ProjectB.Data.Enemies;
using ProjectB.Data.Meta;
using ProjectB.Enemies;
using ProjectB.LevelUp;

namespace ProjectB.EditorScripts
{
    public struct EconomySimulationSummary
    {
        public int TotalMetaCoins;
        public int TotalMetaLevels;
        public int InnerConstellationCoins;
        public int TotalConstellationShards;
        public int HalfLevelsCount;
        public int HalfLevelsCoinCost;
        public float FirstFiveRunsCoins;
        public int FirstFiveRunsPurchases;
        public float EstimatedHoursToHalfMeta;
        public float EstimatedHoursToFullMeta;
        public float EstimatedHoursToHalfMetaWithDaily;
        public float EstimatedHoursToFullMetaWithDaily;
        /// <summary>
        /// Coins per real hour of runs that last 2:30 / 4:45 / 8:00 / 15:00 / 26:30 of run time (plan 22.1b), the ends of the
        /// old W8 / W15 / W25 (Golem) / W50 / W100 stages; see <see cref="BalanceCurveSimulator.EconomyStageMinutes"/>.
        /// </summary>
        public float CoinsPerHourStage2_5Min;
        public float CoinsPerHourStage4_75Min;
        public float CoinsPerHourStage8Min;
        public float CoinsPerHourStage15Min;
        public float CoinsPerHourStage26_5Min;
        public float ShardsPerHourStage8Min;
    }

    public struct BuildDpsWallEntry
    {
        public string ArchetypeName;
        public float AoeDps;
        public float SingleTargetDps;
        /// <summary>Run minute the build stops keeping up (the start of the wave it fails), plan 22.1b.</summary>
        public float WallMinutes;
        public float RequiredDpsAtWall;
        /// <summary>The build keeps up through the whole simulated horizon (<see cref="BalanceCurveSimulator.SIMULATION_HORIZON_MINUTES"/>).</summary>
        public bool ClearsHorizon;
    }

    public struct DpsSimulationSummary
    {
        public BuildDpsWallEntry[] Archetypes;
        /// <summary>Scaled HP of each boss when it arrives (wave 25 / 50 / 75 / 100 while waves exist).</summary>
        public int GolemHp;
        public int NecromancerHp;
        public int FrostLichHp;
        public int DemonLordHp;
        /// <summary>Run minute each boss arrives in the simulation (−1 past the simulated waves).</summary>
        public float GolemArrivalMinutes;
        public float NecromancerArrivalMinutes;
        public float FrostLichArrivalMinutes;
        public float DemonLordArrivalMinutes;
    }

    public struct XpSimulationSummary
    {
        public float XpMultiplier;
        public int BaseXp;
        public float XpExponent;
        /// <summary>Hero level at 1:30 / 8:00 / 15:00 of run time (the old W5 / W25 / W54 checkpoints).</summary>
        public int LevelAtMinute1_5;
        public int LevelAtMinute8;
        public int LevelAtMinute15;
        /// <summary>Hero level at each of <see cref="BalanceCurveSimulator.DefaultSampleMinutes"/>.</summary>
        public int[] LevelsAtSampleMinutes;
        /// <summary>Level-ups per minute and seconds per level-up after 9:00 (the old W30+), boss fights excluded.</summary>
        public float AvgLevelUpsPerMinuteAfter9Min;
        public float AvgSecondsPerLevelUpAfter9Min;
        public float MinSecondsPerLevelUpAfter9Min;
    }

    public class BalanceCurveSimulator : EditorWindow
    {
        /// <summary>
        /// Run minutes the reports sample (plan 22.1b). While waves still time mini-bosses, bosses and events the
        /// simulation steps wave by wave; scaling, roster and drops come from the run schedule by run time (22.1c).
        /// </summary>
        public static readonly float[] DefaultSampleMinutes = { 1f, 3f, 5f, 8f, 10f, 12f, 15f };
        public static readonly float[] ExtendedSampleMinutes = { 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f, 9f, 10f, 11f, 12f, 13f, 14f, 15f, 17.5f, 20f };

        /// <summary>Run lengths of the economy stages: the ends of the old W8 / W15 / W25 / W50 / W100 stages (2:29 / 4:41 / 7:53 / 14:39 / 26:11).</summary>
        public static readonly float[] EconomyStageMinutes = { 2.5f, 4.75f, 8f, 15f, 26.5f };

        /// <summary>The first five runs of a new player (the old W5 / W6 / W7 / W8 / W8 runs, 1:33–2:29).</summary>
        public static readonly float[] FirstFiveRunMinutes = { 1.5f, 2f, 2f, 2.5f, 2.5f };

        /// <summary>DPS walls are searched up to this run minute (the bot's run limit; a 22.1 run ends at the boss near 15:00).</summary>
        public const float SIMULATION_HORIZON_MINUTES = 20f;

        /// <summary>Level-up pace is checked after this run time (the old W30+, which began at 9:04).</summary>
        public const float LATE_LEVEL_UP_FROM_SECONDS = 540f;

        private enum ReportTab
        {
            FullReport = 0,
            WavesAndHp = 1,
            EconomyAndMeta = 2,
            DpsAndWalls = 3,
            XpAndLevelUp = 4
        }

        private const float COIN_PICKUP_EFFICIENCY = 0.85f;
        private const float XP_PICKUP_EFFICIENCY = 0.90f;
        private const float MENU_OVERHEAD_MULTIPLIER = 1.25f;
        private const float SLAYER_ACHIEVEMENT_COINS = 200f;
        private const float DAILY_BONUS_COINS_PER_HOUR = 300f;
        private const float BOSS_TARGET_FIGHT_SECONDS = 40f;
        private const float BOSS_WAVE_SECONDS = 25f;
        private const int TARGET_ALIVE_SAMPLES_PER_WAVE = 8;

        /// <summary>
        /// Kill rate model (21.10): SpawnDirector keeps the alive population near
        /// <see cref="DensityCurveConfig.EvaluateTargetAlive"/>, and kills per second grow slower than the crowd:
        /// kills/s = KILLS_PER_SECOND_AT_REFERENCE_ALIVE x (alive / REFERENCE_ALIVE) ^ KILL_RATE_DENSITY_EXPONENT.
        /// Calibrated on BalanceBot telemetry of Knight Random + Elemental, Fresh / Mid / Full, before and after the 21.10
        /// density curve (BalanceReports/sprint21_10_before, sprint21_10_after1; 675 non-boss, non-event waves): halving the
        /// crowd cuts kills by ~0.55-0.70 in the same waves (elasticity 0.6-0.95), so a linear turnover overstated the drop.
        /// </summary>
        private const float KILLS_PER_SECOND_AT_REFERENCE_ALIVE = 11f;
        private const float REFERENCE_ALIVE = 100f;
        private const float KILL_RATE_DENSITY_EXPONENT = 0.75f;
        private const string KILL_MODEL_LABEL = "Kills/s = 11 x (alive/100)^0.75";

        private static readonly string[] TabLabels =
        {
            "Full Report",
            "Waves & HP",
            "Economy & Meta",
            "DPS & Walls",
            "XP & LevelUp"
        };

        private WaveConfig waveConfig;
        private ReportTab activeTab = ReportTab.FullReport;
        private Vector2 scrollPosition;
        private string cachedReport = string.Empty;

        [MenuItem("ProjectB/Debug/Balance Curve Simulator")]
        public static void OpenWindow()
        {
            var window = GetWindow<BalanceCurveSimulator>("Balance Curve Simulator");
            window.minSize = new Vector2(760f, 560f);
            window.RefreshReport();
            window.Show();
        }

        [MenuItem("ProjectB/Debug/Log Balance Curve Report")]
        public static void LogReportToConsole()
        {
            var config = LoadDefaultWaveConfig();
            Debug.Log(BuildFullReport(config));
        }

        private void OnEnable()
        {
            if (waveConfig == null)
            {
                waveConfig = LoadDefaultWaveConfig();
            }
            RefreshReport();
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(6f);
            EditorGUI.BeginChangeCheck();
            waveConfig = (WaveConfig)EditorGUILayout.ObjectField("Wave Config", waveConfig, typeof(WaveConfig), false);
            activeTab = (ReportTab)GUILayout.Toolbar((int)activeTab, TabLabels);
            if (EditorGUI.EndChangeCheck())
            {
                RefreshReport();
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Refresh", GUILayout.Height(26f)))
            {
                RefreshReport();
            }
            if (GUILayout.Button("Log to Console", GUILayout.Height(26f)))
            {
                RefreshReport();
                Debug.Log(cachedReport);
            }
            if (GUILayout.Button("Copy Report", GUILayout.Height(26f)))
            {
                RefreshReport();
                EditorGUIUtility.systemCopyBuffer = cachedReport;
            }
            if (GUILayout.Button("Export Snapshot (.txt)", GUILayout.Height(26f)))
            {
                RefreshReport();
                ExportSnapshot();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(6f);
            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
            EditorGUILayout.TextArea(cachedReport, EditorStyles.textArea, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
        }

        private void RefreshReport()
        {
            cachedReport = activeTab switch
            {
                ReportTab.WavesAndHp => BuildSimulationReport(waveConfig),
                ReportTab.EconomyAndMeta => BuildEconomyReport(waveConfig),
                ReportTab.DpsAndWalls => BuildDpsReport(waveConfig),
                ReportTab.XpAndLevelUp => BuildXpReport(waveConfig),
                _ => BuildFullReport(waveConfig)
            };
        }

        private void ExportSnapshot()
        {
            string dir = Path.Combine(Application.dataPath, "..", "Docs", "Balance");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "SimulatorSnapshot.txt");
            File.WriteAllText(path, BuildFullReport(waveConfig), Encoding.UTF8);
            Debug.Log($"[BalanceCurveSimulator] Exported snapshot to {Path.GetFullPath(path)}");
        }

        public static WaveConfig LoadDefaultWaveConfig()
        {
            return AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/_ScriptableObjects/WaveConfig.asset");
        }

        public static DensityCurveConfig LoadDefaultDensityConfig()
        {
            return Resources.Load<DensityCurveConfig>(DensityCurveConfig.DEFAULT_RESOURCE_PATH);
        }

        /// <summary>The run schedule the simulation reads scaling, roster and drops from (22.1c); never null.</summary>
        public static RunScheduleConfig LoadDefaultRunSchedule()
        {
            RunScheduleConfig schedule = Resources.Load<RunScheduleConfig>(RunScheduleConfig.DEFAULT_RESOURCE_PATH);
            return schedule != null ? schedule : ScriptableObject.CreateInstance<RunScheduleConfig>();
        }

        public static void GetDefaultXpCurveParameters(out int baseXp, out float xpExponent)
        {
            baseXp = 9;
            xpExponent = 1.12f;

            var heroPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Hero.prefab");
            if (heroPrefab != null && heroPrefab.TryGetComponent<HeroExperience>(out var exp))
            {
                baseXp = Mathf.Max(1, exp.BaseXP);
                xpExponent = exp.XpExponent > 0f ? exp.XpExponent : 1.12f;
            }
        }

        public static string BuildFullReport(WaveConfig config)
        {
            if (config == null)
            {
                return "WaveConfig is not assigned.";
            }

            var sb = new StringBuilder(6144);
            sb.AppendLine(BuildSimulationReport(config, ExtendedSampleMinutes));
            sb.AppendLine();
            sb.AppendLine(BuildEconomyReport(config));
            sb.AppendLine();
            sb.AppendLine(BuildDpsReport(config));
            sb.AppendLine();
            sb.AppendLine(BuildXpReport(config));
            return sb.ToString();
        }

        public static string BuildSimulationReport(WaveConfig config, float[] minutes = null)
        {
            if (config == null)
            {
                return "WaveConfig is not assigned.";
            }

            float[] sampleMinutes = (minutes != null && minutes.Length > 0) ? minutes : DefaultSampleMinutes;
            float maxSampleMinutes = 1f;
            for (int i = 0; i < sampleMinutes.Length; i++)
            {
                maxSampleMinutes = Mathf.Max(maxSampleMinutes, sampleMinutes[i]);
            }

            DensityCurveConfig density = LoadDefaultDensityConfig();
            GetDefaultXpCurveParameters(out int baseXp, out float xpExp);
            List<WaveSimRow> rows = SimulateRowsCovering(config, maxSampleMinutes * 60f, 1f, 1f, false, 0f, baseXp, xpExp);

            var sb = new StringBuilder(2048);
            sb.AppendLine("=== ProjectB Balance Curve Simulation (by run time) ===");
            if (density != null)
            {
                sb.AppendLine(
                    $"Density: TargetAlive 1m={density.EvaluateTargetAlive(1f):F0} / 3m={density.EvaluateTargetAlive(3f):F0} / " +
                    $"5m={density.EvaluateTargetAlive(5f):F0} / 10m={density.EvaluateTargetAlive(10f):F0} (cap {config.maxActiveEnemies}), " +
                    $"Phase W1={density.EvaluateWavePhaseDuration(1, false):F1}s / W25={density.EvaluateWavePhaseDuration(25, false):F1}s / " +
                    $"W50={density.EvaluateWavePhaseDuration(50, false):F1}s, {KILL_MODEL_LABEL}");
            }
            else
            {
                sb.AppendLine(
                    $"Density: {DensityCurveConfig.DEFAULT_RESOURCE_PATH} not found, SpawnDirector fallback target (12 + 24/min, max 230), " +
                    $"{KILL_MODEL_LABEL}");
            }
            RunScheduleConfig schedule = LoadDefaultRunSchedule();
            sb.AppendLine($"Scaling, roster and drops: run schedule '{schedule.name}' by run time (22.1c); " +
                "mini-bosses and event slots by run time (22.1d1); waves still time the boss.");
            sb.AppendLine();

            for (int i = 0; i < sampleMinutes.Length; i++)
            {
                float sampleSeconds = Mathf.Max(0f, sampleMinutes[i] * 60f);
                WaveSimRow row = rows[FindRowAt(rows, sampleSeconds)];
                int wave = row.Wave;
                float hpMult = schedule.EvaluateHp(sampleSeconds);
                float dmgMult = schedule.EvaluateDamage(sampleSeconds);
                float coinMult = schedule.EvaluateCoin(sampleSeconds);
                float elitePct = schedule.EvaluateEliteChance(sampleSeconds) * 100f;
                int clock = Mathf.RoundToInt(sampleSeconds);
                float killsPerMinute = row.DurationSeconds > 0f ? row.Kills * 60f / row.DurationSeconds : 0f;

                bool isBoss = row.IsBoss;
                bool isMiniBoss = row.MiniBosses > 0;

                sb.Append(
                    $"t {clock / 60,2}:{clock % 60:00} | W{wave,3} | HP x{hpMult:F2} | Dmg x{dmgMult:F2} | Coin x{coinMult:F2} | " +
                    $"Alive {row.AvgTargetAlive,3:F0} | Kills/min {killsPerMinute,4:F0} | Lv {LevelAtSeconds(rows, sampleSeconds, baseXp, xpExp),2} | Elite {elitePct,2:F0}%");
                if (isMiniBoss) sb.Append(" | MINI-BOSS");
                if (isBoss) sb.Append(" | BOSS");
                sb.AppendLine();

                EnemyData highestNonExploder = null;
                if (schedule.enemies != null)
                {
                    for (int e = 0; e < schedule.enemies.Length; e++)
                    {
                        RunEnemyEntry entry = schedule.enemies[e];
                        if (entry == null || !entry.IsAvailableAt(sampleSeconds)) continue;

                        EnemyData ed = entry.enemy;
                        int scaledHp = Mathf.Max(1, Mathf.RoundToInt(ed.hp * hpMult));
                        int scaledDmg = Mathf.Max(1, Mathf.RoundToInt(ed.contactDamage * dmgMult));
                        sb.AppendLine($"    - {ed.name,-18}: HP {scaledHp,6} | ContactDmg {scaledDmg,4}");

                        if (!(ed is ExploderEnemyData) &&
                            (highestNonExploder == null || ed.hp > highestNonExploder.hp))
                        {
                            highestNonExploder = ed;
                        }
                    }
                }

                if (elitePct > 0f && highestNonExploder != null)
                {
                    int berserkerHp = Mathf.Max(1, Mathf.RoundToInt(highestNonExploder.hp * hpMult * config.eliteHpMultiplier));
                    int berserkerDmg = Mathf.Max(1, Mathf.RoundToInt(highestNonExploder.contactDamage * dmgMult * config.eliteDamageMultiplier));
                    int juggHp = Mathf.Max(1, Mathf.RoundToInt(highestNonExploder.hp * hpMult * config.juggernautHpMultiplier));
                    int juggDmg = Mathf.Max(1, Mathf.RoundToInt(highestNonExploder.contactDamage * dmgMult * config.juggernautDamageMultiplier));
                    sb.AppendLine($"    * Elite ({highestNonExploder.name}): Berserker HP {berserkerHp} / Dmg {berserkerDmg} | Juggernaut HP {juggHp} / Dmg {juggDmg}");
                }

                if (isMiniBoss && highestNonExploder != null)
                {
                    int mbHp = Mathf.Max(1, Mathf.RoundToInt(highestNonExploder.hp * hpMult * config.miniBossHpMultiplier));
                    int mbDmg = Mathf.Max(1, Mathf.RoundToInt(highestNonExploder.contactDamage * dmgMult * config.miniBossDamageMultiplier));
                    sb.AppendLine($"    * Mini-Boss ({highestNonExploder.name}): HP {mbHp} | Dmg {mbDmg}");
                }

                if (isBoss)
                {
                    int bossIdx = WaveManager.GetBossIndexForWave(wave, config.bossInterval, config.bosses.Count);
                    BossData boss = config.bosses[bossIdx];
                    if (boss != null)
                    {
                        int bossHp = Mathf.Max(1, Mathf.RoundToInt(boss.hp * hpMult));
                        int bossDmg = Mathf.Max(1, Mathf.RoundToInt(boss.contactDamage * dmgMult));
                        sb.AppendLine($"    # BOSS [{boss.bossDisplayName}]: HP {bossHp} | ContactDmg {bossDmg}");
                    }
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// Coin economy vs. the Constellation (Sprint 21.6): every level of every round star is a coin purchase,
        /// key stars cost Boss Shards.
        /// </summary>
        public static EconomySimulationSummary SimulateEconomy(
            WaveConfig config,
            TalentNodeData[] talents = null,
            DailyBonusRewardData dailyBonus = null,
            ComboConfig comboConfig = null)
        {
            if (config == null) config = LoadDefaultWaveConfig();
            if (talents == null || talents.Length == 0)
            {
                var tree = Resources.Load<TalentTreeData>("TalentTree");
                talents = tree != null && tree.nodes != null ? tree.nodes.ToArray() : Array.Empty<TalentNodeData>();
            }
            if (dailyBonus == null)
            {
                dailyBonus = Resources.Load<DailyBonusRewardData>("DailyBonusRewardData");
            }
            if (comboConfig == null)
            {
                comboConfig = Resources.Load<ComboConfig>(ComboConfig.DEFAULT_RESOURCE_PATH);
            }

            var allBuyCosts = new List<int>(128);
            int totalMetaCoins = 0;
            int totalMetaLevels = 0;
            int totalShards = 0;
            int innerCoins = 0;

            for (int i = 0; i < talents.Length; i++)
            {
                TalentNodeData node = talents[i];
                if (node == null || node.IsOrigin) continue;
                if (node.IsLeveled)
                {
                    for (int lvl = 0; lvl < node.MaxLevel; lvl++)
                    {
                        int cost = Mathf.Max(0, node.GetCostForLevel(lvl));
                        allBuyCosts.Add(cost);
                        totalMetaCoins += cost;
                        totalMetaLevels++;
                    }
                }
                else if (node.shardCost > 0)
                {
                    totalShards += node.shardCost;
                }
            }

            allBuyCosts.Sort();
            int halfLevels = totalMetaLevels / 2;
            int halfCost = 0;
            for (int i = 0; i < halfLevels && i < allBuyCosts.Count; i++)
            {
                halfCost += allBuyCosts[i];
            }

            GetDefaultXpCurveParameters(out int baseXp, out float xpExp);

            float first5Coins = SLAYER_ACHIEVEMENT_COINS;
            for (int i = 0; i < FirstFiveRunMinutes.Length; i++)
            {
                first5Coins += SimulateRunToMinutes(config, FirstFiveRunMinutes[i], 1f, 1f, true, 0f, baseXp, xpExp).CumulativeCoins;
            }

            int first5Purchases = 0;
            float remainingBudget = first5Coins;
            for (int i = 0; i < allBuyCosts.Count; i++)
            {
                if (remainingBudget >= allBuyCosts[i])
                {
                    remainingBudget -= allBuyCosts[i];
                    first5Purchases++;
                }
                else
                {
                    break;
                }
            }

            // Stage runs by run time (plan 22.1b), meta bonuses growing as before (XP, coins, Altar clears).
            RunAggregate stage1 = SimulateRunToMinutes(config, EconomyStageMinutes[0], 1.0f, 1.00f, true, 0.00f, baseXp, xpExp);
            RunAggregate stage2 = SimulateRunToMinutes(config, EconomyStageMinutes[1], 1.2f, 1.05f, true, 0.15f, baseXp, xpExp);
            RunAggregate stage3 = SimulateRunToMinutes(config, EconomyStageMinutes[2], 1.4f, 1.15f, true, 0.30f, baseXp, xpExp);
            RunAggregate stage4 = SimulateRunToMinutes(config, EconomyStageMinutes[3], 1.8f, 1.30f, true, 0.50f, baseXp, xpExp);
            RunAggregate stage5 = SimulateRunToMinutes(config, EconomyStageMinutes[4], 2.2f, 1.45f, true, 0.65f, baseXp, xpExp);

            float cph1 = CoinsPerHour(stage1);
            float cph2 = CoinsPerHour(stage2);
            float cph3 = CoinsPerHour(stage3);
            float cph4 = CoinsPerHour(stage4);
            float cph5 = CoinsPerHour(stage5);
            float sph3 = stage3.TotalMinutes > 0f ? stage3.CumulativeShards / (stage3.TotalMinutes * MENU_OVERHEAD_MULTIPLIER / 60f) : 0f;

            float dailyPerHour = EstimateDailyCoinsPerHour(dailyBonus);
            int fullCoinTarget = totalMetaCoins + innerCoins;

            SimulateCareerHours(halfCost, fullCoinTarget, cph1, cph2, cph3, cph4, cph5, 0f, out float halfNoDaily, out float fullNoDaily);
            SimulateCareerHours(halfCost, fullCoinTarget, cph1, cph2, cph3, cph4, cph5, dailyPerHour, out float halfWithDaily, out float fullWithDaily);

            return new EconomySimulationSummary
            {
                TotalMetaCoins = totalMetaCoins,
                TotalMetaLevels = totalMetaLevels,
                InnerConstellationCoins = innerCoins,
                TotalConstellationShards = totalShards,
                HalfLevelsCount = halfLevels,
                HalfLevelsCoinCost = halfCost,
                FirstFiveRunsCoins = first5Coins,
                FirstFiveRunsPurchases = first5Purchases,
                EstimatedHoursToHalfMeta = halfNoDaily,
                EstimatedHoursToFullMeta = fullNoDaily,
                EstimatedHoursToHalfMetaWithDaily = halfWithDaily,
                EstimatedHoursToFullMetaWithDaily = fullWithDaily,
                CoinsPerHourStage2_5Min = cph1,
                CoinsPerHourStage4_75Min = cph2,
                CoinsPerHourStage8Min = cph3,
                CoinsPerHourStage15Min = cph4,
                CoinsPerHourStage26_5Min = cph5,
                ShardsPerHourStage8Min = sph3
            };
        }

        public static DpsSimulationSummary SimulateBuildDps(WaveConfig config)
        {
            if (config == null) config = LoadDefaultWaveConfig();
            GetDefaultXpCurveParameters(out int baseXp, out float xpExp);

            var rows = SimulateWavesDetailed(config, 100, 1f, 1f, false, 0f, baseXp, xpExp);
            float horizonSeconds = SIMULATION_HORIZON_MINUTES * 60f;

            // ASSUMPTION: Archetype AoE and Single-Target DPS values below are analytical estimates
            // (not measured from live combat simulation) and MUST be validated/calibrated via playtesting.
            var specs = new (string Name, float AoeDps, float SingleTargetDps)[]
            {
                ("Run 1 Fresh (3 active Lv 2, 0% meta)", 110f, 55f),
                ("Early Meta (3 active Lv 5, 20% meta)", 385f, 180f),
                ("Mid Meta (3-4 active Lv 10 Overdrive, 40% meta)", 950f, 420f),
                ("Late-Mid (6 active Lv 10 + Reactions, 65% meta)", 2400f, 1050f),
                ("Endgame (6 active Lv 20 Awakened + Reactions, 100% meta)", 7500f, 3500f)
            };

            var entries = new BuildDpsWallEntry[specs.Length];
            for (int a = 0; a < specs.Length; a++)
            {
                float wallMinutes = SIMULATION_HORIZON_MINUTES;
                bool clears = true;
                float reqAtWall = 0f;

                for (int i = 0; i < rows.Count; i++)
                {
                    WaveSimRow row = rows[i];
                    if (row.StartSeconds >= horizonSeconds) break;
                    float required = row.IsBoss
                        ? row.TotalHp / BOSS_TARGET_FIGHT_SECONDS
                        : row.RequiredAoeDps;
                    float buildDps = row.IsBoss ? specs[a].SingleTargetDps : specs[a].AoeDps;

                    if (buildDps < required)
                    {
                        wallMinutes = row.StartSeconds / 60f;
                        reqAtWall = required;
                        clears = false;
                        break;
                    }
                    reqAtWall = required;
                }

                entries[a] = new BuildDpsWallEntry
                {
                    ArchetypeName = specs[a].Name,
                    AoeDps = specs[a].AoeDps,
                    SingleTargetDps = specs[a].SingleTargetDps,
                    WallMinutes = wallMinutes,
                    RequiredDpsAtWall = reqAtWall,
                    ClearsHorizon = clears
                };
            }

            return new DpsSimulationSummary
            {
                Archetypes = entries,
                GolemHp = GetBossScaledHp(config, rows, 25),
                NecromancerHp = GetBossScaledHp(config, rows, 50),
                FrostLichHp = GetBossScaledHp(config, rows, 75),
                DemonLordHp = GetBossScaledHp(config, rows, 100),
                GolemArrivalMinutes = WaveStartMinutes(rows, 25),
                NecromancerArrivalMinutes = WaveStartMinutes(rows, 50),
                FrostLichArrivalMinutes = WaveStartMinutes(rows, 75),
                DemonLordArrivalMinutes = WaveStartMinutes(rows, 100)
            };
        }

        /// <summary>"7:28" for 7.47 minutes; "-" for a negative value.</summary>
        public static string FormatClock(float minutes)
        {
            if (minutes < 0f) return "-";
            int total = Mathf.RoundToInt(minutes * 60f);
            return $"{total / 60}:{total % 60:00}";
        }

        public static XpSimulationSummary SimulateXpCurve(
            WaveConfig config,
            float xpMultiplier = 1f,
            int baseXp = 0,
            float xpExponent = 0f)
        {
            if (config == null) config = LoadDefaultWaveConfig();
            if (baseXp <= 0 || xpExponent <= 0f)
            {
                GetDefaultXpCurveParameters(out int defaultBase, out float defaultExp);
                if (baseXp <= 0) baseXp = defaultBase;
                if (xpExponent <= 0f) xpExponent = defaultExp;
            }

            var rows = SimulateWavesDetailed(config, 100, xpMultiplier, 1f, true, 0f, baseXp, xpExponent);
            var levels = new int[DefaultSampleMinutes.Length];
            for (int i = 0; i < levels.Length; i++)
            {
                levels[i] = LevelAtSeconds(rows, DefaultSampleMinutes[i] * 60f, baseXp, xpExponent);
            }

            int lateLevelUps = 0;
            float lateSeconds = 0f;

            for (int i = 0; i < rows.Count; i++)
            {
                WaveSimRow row = rows[i];
                if (row.StartSeconds < LATE_LEVEL_UP_FROM_SECONDS || row.IsBoss) continue;
                lateLevelUps += row.LevelUps;
                lateSeconds += row.DurationSeconds;
            }

            // Shortest real gap between two level-ups after 9:00 (the old W30+). Wave phases are shorter than 15 s late in the run,
            // so "phase length / level-ups in the phase" would cap at the phase length; time each level-up instead:
            // a regular wave's XP arrives evenly over its phase, a boss wave pays out when the boss dies.
            float minSecPerLu = float.MaxValue;
            int level = 1;
            float xpBuffer = 0f;
            float lastLevelUpSeconds = -1f;
            for (int i = 0; i < rows.Count; i++)
            {
                WaveSimRow row = rows[i];
                float gain = row.XpGained;
                float consumed = 0f;
                int xpForLevel = HeroExperience.CalculateXPForLevel(level, baseXp, xpExponent);
                while (xpBuffer + gain - consumed >= xpForLevel)
                {
                    consumed += xpForLevel - xpBuffer;
                    xpBuffer = 0f;
                    level++;
                    float levelUpSeconds = row.IsBoss || gain <= 0f
                        ? row.StartSeconds + row.DurationSeconds
                        : row.StartSeconds + row.DurationSeconds * Mathf.Clamp01(consumed / gain);
                    if (lastLevelUpSeconds >= 0f && row.StartSeconds >= LATE_LEVEL_UP_FROM_SECONDS && !row.IsBoss)
                    {
                        minSecPerLu = Mathf.Min(minSecPerLu, levelUpSeconds - lastLevelUpSeconds);
                    }
                    lastLevelUpSeconds = levelUpSeconds;
                    xpForLevel = HeroExperience.CalculateXPForLevel(level, baseXp, xpExponent);
                }
                xpBuffer = Mathf.Max(0f, xpBuffer + gain - consumed);
            }

            float avgLuPerMinute = lateSeconds > 0f ? lateLevelUps * 60f / lateSeconds : 0f;
            float avgSecPerLu = lateLevelUps > 0 ? lateSeconds / lateLevelUps : 999f;
            if (minSecPerLu == float.MaxValue) minSecPerLu = 999f;

            return new XpSimulationSummary
            {
                XpMultiplier = xpMultiplier,
                BaseXp = baseXp,
                XpExponent = xpExponent,
                LevelAtMinute1_5 = LevelAtSeconds(rows, 90f, baseXp, xpExponent),
                LevelAtMinute8 = LevelAtSeconds(rows, 480f, baseXp, xpExponent),
                LevelAtMinute15 = LevelAtSeconds(rows, 900f, baseXp, xpExponent),
                LevelsAtSampleMinutes = levels,
                AvgLevelUpsPerMinuteAfter9Min = avgLuPerMinute,
                AvgSecondsPerLevelUpAfter9Min = avgSecPerLu,
                MinSecondsPerLevelUpAfter9Min = minSecPerLu
            };
        }

        public static string BuildEconomyReport(WaveConfig config)
        {
            if (config == null) return "WaveConfig is not assigned.";

            var tree = Resources.Load<TalentTreeData>("TalentTree");
            TalentNodeData[] talents = tree != null && tree.nodes != null ? tree.nodes.ToArray() : Array.Empty<TalentNodeData>();
            EconomySimulationSummary summary = SimulateEconomy(config, talents);

            var sb = new StringBuilder(2048);
            sb.AppendLine("=== Economy & Meta Progression Simulation ===");
            sb.AppendLine("Round Constellation stars (coins):");
            for (int i = 0; i < talents.Length; i++)
            {
                TalentNodeData node = talents[i];
                if (node == null || !node.IsLeveled) continue;
                int sum = 0;
                for (int lvl = 0; lvl < node.MaxLevel; lvl++) sum += node.GetCostForLevel(lvl);
                int first = node.GetCostForLevel(0);
                int last = node.GetCostForLevel(Mathf.Max(0, node.MaxLevel - 1));
                sb.AppendLine($"  - {node.id,-20} ({node.MaxLevel,2} lvls): base={node.coinBaseCost,4} x{node.coinCostMultiplier:F2} | L0={first,4} .. Lmax={last,5} | Total={sum,6}");
            }

            sb.AppendLine();
            sb.AppendLine($"Total Meta Coins: {summary.TotalMetaCoins} ({summary.TotalMetaLevels} levels) + Inner Constellation {summary.InnerConstellationCoins} = {summary.TotalMetaCoins + summary.InnerConstellationCoins}");
            sb.AppendLine($"Constellation Total Shards: {summary.TotalConstellationShards}");
            sb.AppendLine($"50% Levels Threshold ({summary.HalfLevelsCount} cheapest buys): {summary.HalfLevelsCoinCost} coins");
            sb.AppendLine($"First 5 Runs (1:30, 2:00, 2:00, 2:30, 2:30 of run time + Slayer 200): {summary.FirstFiveRunsCoins:F0} coins -> {summary.FirstFiveRunsPurchases} meta purchases (target: 3-5)");
            sb.AppendLine();
            sb.AppendLine("Stage Income Rates by run length (85% pickup eff, 1.25x menu/LU overhead):");
            sb.AppendLine($"  - 2:30  runs (Run 2-5, old W8):    {summary.CoinsPerHourStage2_5Min,6:F0} coins/hr");
            sb.AppendLine($"  - 4:45  runs (Early, old W15):     {summary.CoinsPerHourStage4_75Min,6:F0} coins/hr");
            sb.AppendLine($"  - 8:00  runs (Golem, old W25):     {summary.CoinsPerHourStage8Min,6:F0} coins/hr | {summary.ShardsPerHourStage8Min:F1} shards/hr");
            sb.AppendLine($"  - 15:00 runs (Mid-Late, old W50):  {summary.CoinsPerHourStage15Min,6:F0} coins/hr");
            sb.AppendLine($"  - 26:30 runs (Endgame, old W100):  {summary.CoinsPerHourStage26_5Min,6:F0} coins/hr");
            sb.AppendLine();
            sb.AppendLine($"Estimated Hours (Pure F2P, 0 daily):     50% = {summary.EstimatedHoursToHalfMeta:F1}h | 100% = {summary.EstimatedHoursToFullMeta:F1}h");
            sb.AppendLine($"Estimated Hours (F2P + ~300/h daily):    50% = {summary.EstimatedHoursToHalfMetaWithDaily:F1}h | 100% = {summary.EstimatedHoursToFullMetaWithDaily:F1}h");
            return sb.ToString();
        }

        public static string BuildDpsReport(WaveConfig config)
        {
            if (config == null) return "WaveConfig is not assigned.";

            DpsSimulationSummary summary = SimulateBuildDps(config);
            var sb = new StringBuilder(1024);
            sb.AppendLine("=== Build DPS & Wall Minute Model (by run time) ===");
            sb.AppendLine("NOTE: Archetype DPS figures are analytical assumptions to be verified in playtests.");
            sb.AppendLine(
                $"Boss Scaled HP at arrival: Golem {FormatClock(summary.GolemArrivalMinutes)}={summary.GolemHp} | " +
                $"Necro {FormatClock(summary.NecromancerArrivalMinutes)}={summary.NecromancerHp} | " +
                $"Lich {FormatClock(summary.FrostLichArrivalMinutes)}={summary.FrostLichHp} | " +
                $"DemonLord {FormatClock(summary.DemonLordArrivalMinutes)}={summary.DemonLordHp}");
            sb.AppendLine();
            if (summary.Archetypes != null)
            {
                for (int i = 0; i < summary.Archetypes.Length; i++)
                {
                    BuildDpsWallEntry e = summary.Archetypes[i];
                    string status = e.ClearsHorizon ? $"CLEARS {FormatClock(SIMULATION_HORIZON_MINUTES)}" : $"Wall @ {FormatClock(e.WallMinutes)}";
                    sb.AppendLine($"  - {e.ArchetypeName,-56} | AoE {e.AoeDps,4:F0} / ST {e.SingleTargetDps,4:F0} | {status} (ReqDPS {e.RequiredDpsAtWall:F0})");
                }
            }
            return sb.ToString();
        }

        public static string BuildXpReport(WaveConfig config)
        {
            if (config == null) return "WaveConfig is not assigned.";

            GetDefaultXpCurveParameters(out int baseXp, out float xpExp);
            var sb = new StringBuilder(1024);
            sb.AppendLine($"=== XP & LevelUp Frequency Model (Formula: {baseXp} * level^{xpExp:F2}) ===");

            float[] mults = { 1.0f, 1.8f, 2.5f, 3.0f };
            for (int i = 0; i < mults.Length; i++)
            {
                XpSimulationSummary s = SimulateXpCurve(config, mults[i], baseXp, xpExp);
                sb.AppendLine(
                    $"  - XP x{s.XpMultiplier:F1}: 1:30 Lv={s.LevelAtMinute1_5,2} | 8:00 Lv={s.LevelAtMinute8,2} | 15:00 Lv={s.LevelAtMinute15,2} | " +
                    $"after 9:00 avg {s.AvgLevelUpsPerMinuteAfter9Min:F2} LU/min (~{s.AvgSecondsPerLevelUpAfter9Min:F1}s/LU, min={s.MinSecondsPerLevelUpAfter9Min:F1}s)");
            }
            return sb.ToString();
        }

        /// <summary>Moments of a run-schedule block in [from, to).</summary>
        private static int CountMoments(float[] moments, float from, float to)
        {
            if (moments == null) return 0;
            int count = 0;
            for (int i = 0; i < moments.Length; i++)
            {
                if (moments[i] >= from && moments[i] < to) count++;
            }
            return count;
        }

        /// <summary>Event-stream slots (events and mutators) whose nominal moment lies in [from, to).</summary>
        private static int CountEventSlots(RunScheduleConfig schedule, float from, float to)
        {
            if (schedule == null || schedule.eventSlots == null) return 0;
            int count = 0;
            for (int i = 0; i < schedule.eventSlots.Length; i++)
            {
                float t = schedule.eventSlots[i].seconds;
                if (t >= from && t < to) count++;
            }
            return count;
        }

        private struct WaveSimRow
        {
            public int Wave;
            public bool IsBoss;
            /// <summary>Mini-bosses whose run-schedule moment falls in this wave (22.1d1).</summary>
            public int MiniBosses;
            public float TotalHp;
            public float RequiredAoeDps;
            public float DurationSeconds;
            public float StartSeconds;
            public float AvgTargetAlive;
            public float Kills;
            public float XpGained;
            public int HeroLevel;
            public int LevelUps;
            public float CumulativeCoins;
            public float CumulativeShards;
            /// <summary>Coins and shards this wave paid (after pickup efficiency and the coin bonus).</summary>
            public float Coins;
            public float Shards;
        }

        private struct RunAggregate
        {
            public float CumulativeCoins;
            public float CumulativeShards;
            public float TotalMinutes;
        }

        /// <summary>Boss HP at its arrival: the run schedule's HP multiplier at the start of its wave (22.1c).</summary>
        private static int GetBossScaledHp(WaveConfig config, List<WaveSimRow> rows, int wave)
        {
            if (config == null || config.bosses == null || config.bosses.Count == 0) return 0;
            int idx = WaveManager.GetBossIndexForWave(wave, config.bossInterval, config.bosses.Count);
            BossData boss = config.bosses[idx];
            if (boss == null) return 0;
            float arrivalSeconds = wave >= 1 && wave <= rows.Count ? rows[wave - 1].StartSeconds : rows[rows.Count - 1].StartSeconds;
            return Mathf.Max(1, Mathf.RoundToInt(boss.hp * LoadDefaultRunSchedule().EvaluateHp(arrivalSeconds)));
        }

        private static float CoinsPerHour(RunAggregate run)
        {
            float realMinutes = run.TotalMinutes * MENU_OVERHEAD_MULTIPLIER;
            return realMinutes > 0f ? run.CumulativeCoins / (realMinutes / 60f) : 0f;
        }

        private static float EstimateDailyCoinsPerHour(DailyBonusRewardData daily)
        {
            if (daily == null || daily.rewards == null || daily.rewards.Length == 0) return DAILY_BONUS_COINS_PER_HOUR;
            float sum = 0f;
            int count = 0;
            for (int i = 0; i < daily.rewards.Length; i++)
            {
                if (daily.rewards[i].coinsAmount > 0)
                {
                    sum += daily.rewards[i].coinsAmount;
                    count++;
                }
            }
            if (count == 0) return DAILY_BONUS_COINS_PER_HOUR;
            float avgDay = sum / count;
            // Assume ~1.33 hours played per day -> ~0.75 daily bonus claims per play-hour
            return avgDay * 0.75f;
        }

        private static void SimulateCareerHours(
            float halfTarget,
            float fullTarget,
            float cph8,
            float cph15,
            float cph25,
            float cph50,
            float cph100,
            float dailyPerHour,
            out float hoursToHalf,
            out float hoursToFull)
        {
            float coins = 0f;
            hoursToHalf = -1f;
            hoursToFull = -1f;

            for (int hr = 1; hr <= 200; hr++)
            {
                float cph = hr <= 1 ? cph8
                    : hr <= 5 ? cph15
                    : hr <= 15 ? cph25
                    : hr <= 40 ? cph50
                    : 0.5f * cph50 + 0.5f * cph100;

                float prevCoins = coins;
                coins += cph + dailyPerHour;
                if (hr == 1) coins += SLAYER_ACHIEVEMENT_COINS;
                if (hr == 8) coins += 400f;
                if (hr == 25) coins += 800f;

                float gained = Mathf.Max(1f, coins - prevCoins);
                if (hoursToHalf < 0f && coins >= halfTarget)
                {
                    float frac = Mathf.Clamp01((halfTarget - prevCoins) / gained);
                    hoursToHalf = (hr - 1) + frac;
                }
                if (hoursToFull < 0f && coins >= fullTarget)
                {
                    float frac = Mathf.Clamp01((fullTarget - prevCoins) / gained);
                    hoursToFull = (hr - 1) + frac;
                    break;
                }
            }

            if (hoursToHalf < 0f) hoursToHalf = 200f;
            if (hoursToFull < 0f) hoursToFull = 200f;
        }

        /// <summary>
        /// A run that lasts <paramref name="minutes"/> of run time (plan 22.1b). While waves exist it runs wave by wave:
        /// the waves that ended by then pay in full; the wave in progress pays its horde coins in proportion to the time
        /// spent in it, a boss wave and the wave's shards only once the wave has ended.
        /// </summary>
        private static RunAggregate SimulateRunToMinutes(
            WaveConfig config,
            float minutes,
            float xpMult,
            float coinBonusMult,
            bool includeEvents,
            float shrineClearRate,
            int baseXp,
            float xpExponent)
        {
            float endSeconds = Mathf.Max(0f, minutes * 60f);
            var rows = SimulateRowsCovering(config, endSeconds, xpMult, coinBonusMult, includeEvents, shrineClearRate, baseXp, xpExponent);
            float coins = 0f;
            float shards = 0f;
            for (int i = 0; i < rows.Count; i++)
            {
                WaveSimRow row = rows[i];
                float rowEnd = row.StartSeconds + row.DurationSeconds;
                if (rowEnd <= endSeconds + 0.001f)
                {
                    coins += row.Coins;
                    shards += row.Shards;
                    continue;
                }
                if (row.StartSeconds < endSeconds && !row.IsBoss && row.DurationSeconds > 0f)
                {
                    coins += row.Coins * (endSeconds - row.StartSeconds) / row.DurationSeconds;
                }
                break;
            }

            return new RunAggregate
            {
                CumulativeCoins = coins,
                CumulativeShards = shards,
                TotalMinutes = endSeconds / 60f
            };
        }

        /// <summary>Simulated waves that cover at least <paramref name="seconds"/> of run time.</summary>
        private static List<WaveSimRow> SimulateRowsCovering(
            WaveConfig config,
            float seconds,
            float xpMult,
            float coinBonusMult,
            bool includeEvents,
            float shrineClearRate,
            int baseXp,
            float xpExponent)
        {
            int maxWave = 100;
            while (true)
            {
                var rows = SimulateWavesDetailed(config, maxWave, xpMult, coinBonusMult, includeEvents, shrineClearRate, baseXp, xpExponent);
                if (rows.Count == 0) return rows;
                WaveSimRow last = rows[rows.Count - 1];
                if (last.StartSeconds + last.DurationSeconds >= seconds || maxWave >= 1600) return rows;
                maxWave *= 2;
            }
        }

        /// <summary>Index of the wave active at <paramref name="seconds"/> of run time (the last wave past the end).</summary>
        private static int FindRowAt(List<WaveSimRow> rows, float seconds)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (seconds < rows[i].StartSeconds + rows[i].DurationSeconds) return i;
            }
            return Mathf.Max(0, rows.Count - 1);
        }

        /// <summary>Run minute wave <paramref name="wave"/> starts at in <paramref name="rows"/>; −1 past them.</summary>
        private static float WaveStartMinutes(List<WaveSimRow> rows, int wave)
        {
            return wave >= 1 && wave <= rows.Count ? rows[wave - 1].StartSeconds / 60f : -1f;
        }

        /// <summary>
        /// Hero level at <paramref name="seconds"/> of run time: a regular wave's XP arrives evenly over its phase,
        /// a boss wave pays out when the boss dies (as in <see cref="SimulateXpCurve"/>).
        /// </summary>
        private static int LevelAtSeconds(List<WaveSimRow> rows, float seconds, int baseXp, float xpExponent)
        {
            float xp = 0f;
            for (int i = 0; i < rows.Count; i++)
            {
                WaveSimRow row = rows[i];
                float rowEnd = row.StartSeconds + row.DurationSeconds;
                if (rowEnd <= seconds + 0.001f)
                {
                    xp += row.XpGained;
                    continue;
                }
                if (row.StartSeconds < seconds && !row.IsBoss && row.DurationSeconds > 0f)
                {
                    xp += row.XpGained * (seconds - row.StartSeconds) / row.DurationSeconds;
                }
                break;
            }

            int level = 1;
            int need = HeroExperience.CalculateXPForLevel(level, baseXp, xpExponent);
            while (need > 0 && xp >= need)
            {
                xp -= need;
                level++;
                need = HeroExperience.CalculateXPForLevel(level, baseXp, xpExponent);
            }
            return level;
        }

        private static List<WaveSimRow> SimulateWavesDetailed(
            WaveConfig config,
            int maxWave,
            float xpMult,
            float coinBonusMult,
            bool includeEvents,
            float shrineClearRate,
            int baseXp,
            float xpExponent)
        {
            var rows = new List<WaveSimRow>(Mathf.Max(0, maxWave));
            if (config == null || maxWave <= 0) return rows;

            DensityCurveConfig density = LoadDefaultDensityConfig();
            RunScheduleConfig schedule = LoadDefaultRunSchedule();
            // The game's run clock runs from the first frame, the wave clock after the start delay.
            float startDelay = density != null ? Mathf.Max(0f, density.initialStartDelay) : 0f;

            float cumCoins = 0f;
            float cumShards = 0f;
            float runSeconds = 0f;
            int level = 1;
            float xpBuffer = 0f;

            float avgEliteHpMult = (config.eliteHpMultiplier + config.juggernautHpMultiplier + config.hasteAuraHpMultiplier) / 3f;
            bool hasBosses = config.bosses != null && config.bosses.Count > 0;

            for (int wave = 1; wave <= maxWave; wave++)
            {
                bool isBoss = hasBosses && WaveManager.IsBossWave(wave, config.bossInterval);

                float waveStartSeconds = runSeconds;
                // Scaling by run time (22.1c): bosses and mini-bosses at their arrival, the horde below at mid-wave.
                float arrivalSeconds = waveStartSeconds + startDelay;
                int miniBosses = 0;
                int eventSlots = 0;
                float hpMult = schedule.EvaluateHp(arrivalSeconds);
                float coinMult = schedule.EvaluateCoin(arrivalSeconds);
                float shardsBefore = cumShards;
                float waveHp;
                float waveXp;
                float waveCoins;
                float waveDuration;
                float avgTargetAlive = 0f;
                float kills;

                if (isBoss)
                {
                    int bossIdx = WaveManager.GetBossIndexForWave(wave, config.bossInterval, config.bosses.Count);
                    BossData boss = config.bosses[bossIdx];
                    float bossBaseHp = boss != null ? boss.hp : 1000f;
                    int bossXp = boss != null ? boss.xpDrop : 6;
                    int bossCoin = boss != null ? boss.coinDrop : 3;

                    waveHp = bossBaseHp * hpMult;
                    waveXp = bossXp * Mathf.Max(1, config.bossXpBurstCount);
                    // Matches probabilistic rounding in EnemyDeathHandler: E[coins] = bossCoin * coinMult
                    waveCoins = Mathf.Max(1, config.bossCoinBurstCount) * (bossCoin * coinMult);
                    cumShards += config.bossShardReward;
                    waveDuration = BOSS_WAVE_SECONDS;
                    kills = 1f;
                }
                else
                {
                    waveDuration = EvaluateWavePhaseSeconds(config, density, wave);
                    // Mini-bosses and event slots by run time (22.1d1): the ones whose moment falls in this wave.
                    miniBosses = CountMoments(schedule.miniBossSeconds, arrivalSeconds, arrivalSeconds + waveDuration);
                    eventSlots = CountEventSlots(schedule, arrivalSeconds, arrivalSeconds + waveDuration);
                    avgTargetAlive = AverageTargetAlive(config, density, waveStartSeconds, waveDuration);
                    kills = EstimateKillsPerSecond(avgTargetAlive) * waveDuration;

                    // The curves rise linearly through a wave: mid-wave is the wave's mean.
                    float midSeconds = arrivalSeconds + waveDuration * 0.5f;
                    float miniBossHpMult = hpMult;
                    float miniBossCoinMult = coinMult;
                    hpMult = schedule.EvaluateHp(midSeconds);
                    coinMult = schedule.EvaluateCoin(midSeconds);
                    WaveKillProfile profile = BuildKillProfile(schedule, density, midSeconds, coinMult, miniBossCoinMult);
                    float eliteChance = schedule.EvaluateEliteChance(midSeconds);
                    float effectiveHpMult = hpMult * (1f - eliteChance + eliteChance * avgEliteHpMult);

                    // HP the build must chew through to keep up with the turnover.
                    waveHp = kills * profile.AvgHp * effectiveHpMult;
                    waveXp = kills * profile.XpPerKill;
                    waveCoins = kills * profile.CoinsPerKill;

                    if (miniBosses > 0)
                    {
                        // Mini-bosses skip tier drop scaling: burst count x full xpDrop / coinDrop (EnemyDeathHandler).
                        waveHp += miniBosses * profile.MiniBossBaseHp * miniBossHpMult * config.miniBossHpMultiplier;
                        waveXp += miniBosses * config.miniBossXpBurstCount * profile.MiniBossXpPerCrystal;
                        waveCoins += miniBosses * config.miniBossCoinBurstCount * profile.MiniBossCoinsPerDrop;
                        cumShards += miniBosses * config.miniBossShardReward;
                    }

                    if (includeEvents && config.waveEventsEnabled && eventSlots > 0)
                    {
                        float swarmAvgCount = (config.swarmRushMinCount + config.swarmRushMaxCount) * 0.5f;
                        GetEnemyDropsPerKill(config.swarmRushEnemyData, density, schedule, midSeconds, coinMult, profile,
                            out float swarmXpPerKill, out float swarmCoinsPerKill);
                        float swarmCoins = swarmAvgCount * swarmCoinsPerKill;
                        float goblinCoins = config.goldGoblinData != null
                            ? (config.goldGoblinData.deathCoinMin + config.goldGoblinData.deathCoinMax) * 0.4f
                            : 45f;
                        float bloodMoonExtraCoins = waveCoins * Mathf.Max(0f, config.bloodMoonCoinMultiplier - 1f);
                        float ambushCoins = config.eliteAmbushCoinReward;

                        float avgEventCoins = (swarmCoins + goblinCoins + bloodMoonExtraCoins + ambushCoins) * 0.25f;
                        float avgEventXp = (swarmAvgCount * swarmXpPerKill + 8f + waveXp * Mathf.Max(0f, config.bloodMoonXpMultiplier - 1f) + 12f) * 0.25f;

                        // Mutator slots are counted as events: their XP / coin bonus is of the same order.
                        waveCoins += avgEventCoins * eventSlots;
                        waveXp += avgEventXp * eventSlots;
                    }

                    if (shrineClearRate > 0f
                        && CountMoments(schedule.livingArenaSeconds, arrivalSeconds, arrivalSeconds + waveDuration) > 0)
                    {
                        waveCoins += 100f * shrineClearRate;
                        cumShards += config.shrineShardReward * shrineClearRate;
                    }
                }

                runSeconds += waveDuration;

                float finalWaveCoins = waveCoins * coinBonusMult * COIN_PICKUP_EFFICIENCY;
                float finalWaveXp = waveXp * xpMult * XP_PICKUP_EFFICIENCY;

                cumCoins += finalWaveCoins;
                xpBuffer += finalWaveXp;

                int levelUps = 0;
                while (xpBuffer >= HeroExperience.CalculateXPForLevel(level, baseXp, xpExponent))
                {
                    xpBuffer -= HeroExperience.CalculateXPForLevel(level, baseXp, xpExponent);
                    level++;
                    levelUps++;
                }

                rows.Add(new WaveSimRow
                {
                    Wave = wave,
                    IsBoss = isBoss,
                    MiniBosses = miniBosses,
                    TotalHp = waveHp,
                    RequiredAoeDps = waveHp / Mathf.Max(1f, waveDuration),
                    DurationSeconds = waveDuration,
                    StartSeconds = waveStartSeconds,
                    AvgTargetAlive = avgTargetAlive,
                    Kills = kills,
                    XpGained = finalWaveXp,
                    HeroLevel = level,
                    LevelUps = levelUps,
                    CumulativeCoins = cumCoins,
                    CumulativeShards = cumShards,
                    Coins = finalWaveCoins,
                    Shards = cumShards - shardsBefore
                });
            }

            return rows;
        }

        /// <summary>Per-kill averages for one wave, weighted by the SpawnDirector enemy mix.</summary>
        private struct WaveKillProfile
        {
            public float AvgHp;
            public float XpPerKill;
            public float CoinsPerKill;
            public float MiniBossBaseHp;
            public float MiniBossXpPerCrystal;
            public float MiniBossCoinsPerDrop;
        }

        /// <summary>Average kills per second for a crowd of <paramref name="alive"/> enemies (see the kill rate model above).</summary>
        private static float EstimateKillsPerSecond(float alive)
        {
            if (alive <= 0f) return 0f;
            return KILLS_PER_SECOND_AT_REFERENCE_ALIVE * Mathf.Pow(alive / REFERENCE_ALIVE, KILL_RATE_DENSITY_EXPONENT);
        }

        /// <summary>Mirrors <c>WaveManager.GetCurrentWavePhaseDuration</c> for a regular (non-FTUE) wave.</summary>
        private static float EvaluateWavePhaseSeconds(WaveConfig config, DensityCurveConfig density, int wave)
        {
            if (density != null) return density.EvaluateWavePhaseDuration(wave, false);
            return config.maxWaveDuration > 0f ? config.maxWaveDuration : 18f;
        }

        /// <summary>Mean SpawnDirector target over the wave; play time drives the curve, the global cap clamps it.</summary>
        private static float AverageTargetAlive(WaveConfig config, DensityCurveConfig density, float startSeconds, float durationSeconds)
        {
            float cap = Mathf.Max(1, config.maxActiveEnemies);
            float sum = 0f;
            for (int i = 0; i < TARGET_ALIVE_SAMPLES_PER_WAVE; i++)
            {
                float minutes = (startSeconds + durationSeconds * (i + 0.5f) / TARGET_ALIVE_SAMPLES_PER_WAVE) / 60f;
                // Same fallback as SpawnDirector.EvaluateTargetAliveForState when no DensityCurveConfig is bound.
                float target = density != null
                    ? density.EvaluateTargetAlive(minutes)
                    : Mathf.Clamp(12f + minutes * 24f, 12f, 230f);
                sum += Mathf.Clamp(target, 0f, cap);
            }
            return sum / TARGET_ALIVE_SAMPLES_PER_WAVE;
        }

        /// <summary>
        /// Share of spawned enemies per schedule entry: SpawnDirector picks packs by spawnWeight x tier weight,
        /// and each pick spawns a tier-sized pack.
        /// </summary>
        private static float GetEnemyShareWeight(DensityCurveConfig density, RunEnemyEntry entry)
        {
            float pickWeight = Mathf.Max(0f, entry.spawnWeight);
            if (density == null)
            {
                return pickWeight;
            }

            density.GetPackSizeRange(entry.enemy.tier, out int packMin, out int packMax);
            return pickWeight * density.GetSpawnWeightMultiplier(entry.enemy.tier) * (packMin + packMax) * 0.5f;
        }

        private static WaveKillProfile BuildKillProfile(
            RunScheduleConfig schedule, DensityCurveConfig density, float seconds, float coinMult, float miniBossCoinMult)
        {
            float shareSum = 0f;
            float hpSum = 0f;
            float xpSum = 0f;
            float coinSum = 0f;
            float miniWeightSum = 0f;
            float miniHpSum = 0f;
            float miniXpSum = 0f;
            float miniCoinSum = 0f;

            if (schedule.enemies != null)
            {
                for (int i = 0; i < schedule.enemies.Length; i++)
                {
                    RunEnemyEntry entry = schedule.enemies[i];
                    if (entry == null || !entry.IsAvailableAt(seconds)) continue;

                    EnemyData enemy = entry.enemy;
                    bool tierScaled = density != null && !enemy.bypassTierScaling;
                    float share = GetEnemyShareWeight(density, entry);
                    float hp = enemy.hp * (tierScaled ? density.GetHpMultiplier(enemy.tier) : 1f);
                    GetEnemyDropsPerKill(enemy, density, schedule, seconds, coinMult, default, out float xpPerKill, out float coinsPerKill);

                    shareSum += share;
                    hpSum += share * hp;
                    xpSum += share * xpPerKill;
                    coinSum += share * coinsPerKill;

                    // EnemyRoster.SelectMiniBossEnemy: raw spawnWeight, exploders excluded.
                    if (enemy is ExploderEnemyData) continue;
                    float w = Mathf.Max(0f, entry.spawnWeight);
                    miniWeightSum += w;
                    miniHpSum += w * enemy.hp;
                    miniXpSum += w * Mathf.Max(0, enemy.xpDrop);
                    miniCoinSum += w * (enemy.coinDrop > 0 ? enemy.coinDrop * miniBossCoinMult : 0f);
                }
            }

            return new WaveKillProfile
            {
                AvgHp = shareSum > 0f ? hpSum / shareSum : 20f,
                XpPerKill = shareSum > 0f ? xpSum / shareSum : 0.5f,
                CoinsPerKill = shareSum > 0f ? coinSum / shareSum : 0.07f,
                MiniBossBaseHp = miniWeightSum > 0f ? miniHpSum / miniWeightSum : 20f,
                MiniBossXpPerCrystal = miniWeightSum > 0f ? miniXpSum / miniWeightSum : 2f,
                MiniBossCoinsPerDrop = miniWeightSum > 0f ? miniCoinSum / miniWeightSum : miniBossCoinMult
            };
        }

        /// <summary>
        /// Expected drops of one regular kill, as in <c>EnemyDeathHandler</c>: XP = xpDrop x tier XP multiplier;
        /// coins = clamp01(coinDropChance x tier coin-chance multiplier) x coinDrop x coin multiplier, the run-time parts
        /// from the run schedule at <paramref name="seconds"/>.
        /// Falls back to <paramref name="fallback"/> when <paramref name="enemy"/> is missing.
        /// </summary>
        private static void GetEnemyDropsPerKill(
            EnemyData enemy,
            DensityCurveConfig density,
            RunScheduleConfig schedule,
            float seconds,
            float coinMult,
            WaveKillProfile fallback,
            out float xpPerKill,
            out float coinsPerKill)
        {
            if (enemy == null)
            {
                xpPerKill = fallback.XpPerKill;
                coinsPerKill = fallback.CoinsPerKill;
                return;
            }

            bool tierScaled = density != null && !enemy.bypassTierScaling;
            float tierXpMult = tierScaled ? density.GetTierXpMultiplier(enemy.tier) * schedule.EvaluateXp(seconds) : 1f;
            float tierCoinChanceMult = tierScaled
                ? density.GetTierCoinChanceMultiplier(enemy.tier) * schedule.EvaluateCoinChance(seconds)
                : 1f;
            xpPerKill = Mathf.Max(0, enemy.xpDrop) * tierXpMult;
            float coinChance = Mathf.Clamp01(enemy.coinDropChance * tierCoinChanceMult);
            coinsPerKill = enemy.coinDrop > 0 ? coinChance * enemy.coinDrop * coinMult : 0f;
        }
    }
}

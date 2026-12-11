using System;
using UnityEngine;
using Unity.Profiling;
using VContainer;
using VContainer.Unity;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;

namespace ProjectB.Enemies
{
    public class EnemyDeathHandler : IStartable, IDisposable
    {
        private static readonly ProfilerMarker DeathMarker = new("EnemyDeath.Handler");
        private readonly XpManager _xpManager;
        private readonly CoinManager _coinManager;
        private readonly RunStatistics _runStatistics;
        private readonly AchievementManager _achievementManager;
        private readonly GameEventBus _eventBus;
        private readonly WaveManager _waveManager;
        private readonly VacuumMagnetSpawner _vacuumMagnetSpawner;
        private readonly RunComboTracker _comboTracker;
        private readonly WaveEventManager _waveEventManager;
        private readonly RunRulesConfig _runRulesConfig;
        private readonly DensityCurveConfig _densityConfig;
        private readonly BossEncounterConfig _bossEncounterConfig;
        private EnemyScaling _scaling;
        private readonly bool _isAttract;

        [Inject]
        public EnemyDeathHandler(
            XpManager xpManager,
            CoinManager coinManager,
            RunStatistics runStatistics,
            AchievementManager achievementManager,
            GameEventBus eventBus,
            WaveManager waveManager = null,
            VacuumMagnetSpawner vacuumMagnetSpawner = null,
            RunComboTracker comboTracker = null,
            WaveEventManager waveEventManager = null,
            RunRulesConfig runRulesConfig = null,
            DensityCurveConfig densityConfig = null,
            BossEncounterConfig bossEncounterConfig = null,
            RunLaunchContext launchContext = null,
            EnemyScaling scaling = null)
        {
            _scaling = scaling;
            _runRulesConfig = runRulesConfig;
            _densityConfig = densityConfig;
            _bossEncounterConfig = bossEncounterConfig;
            _isAttract = launchContext != null && launchContext.IsAttract;
            _xpManager = xpManager;
            _coinManager = coinManager;
            _runStatistics = runStatistics;
            _achievementManager = achievementManager;
            _eventBus = eventBus;
            _waveManager = waveManager;
            _vacuumMagnetSpawner = vacuumMagnetSpawner;
            _comboTracker = comboTracker;
            _waveEventManager = waveEventManager;
        }

        public void Start()
        {
            _eventBus?.Subscribe<EnemyDiedEvent>(OnEnemyDied);
        }

        public void Dispose()
        {
            _eventBus?.Unsubscribe<EnemyDiedEvent>(OnEnemyDied);
        }

        private void OnEnemyDied(EnemyDiedEvent evt)
        {
            using var sample = DeathMarker.Auto();
            // G1: minions summoned by bosses / Void Summoner must not become an endless XP, coin and kill farm.
            bool summoned = evt.WasSummoned && !evt.WasBoss && !evt.WasMiniBoss;

            if (evt.EnemyData != null)
            {
                float xpMult = _waveEventManager != null ? _waveEventManager.ActiveXpMultiplier : 1f;
                float coinMult = _waveEventManager != null ? _waveEventManager.ActiveCoinMultiplier : 1f;
                // Drops grow with run time (22.1c): the run schedule's curves at the moment of death.
                EnemyScaling scaling = _scaling ??= _waveManager != null ? _waveManager.Scaling : null;
                float waveCoinMult = scaling != null ? scaling.CoinMultiplier : 1f;
                bool applyTierDropScaling = _densityConfig != null
                    && !evt.WasBoss
                    && !evt.WasMiniBoss
                    && !evt.EnemyData.bypassTierScaling;
                float tierXpMult = applyTierDropScaling
                    ? _densityConfig.GetTierXpMultiplier(evt.EnemyData.tier) * (scaling != null ? scaling.XpMultiplier : 1f)
                    : 1f;
                float tierCoinChanceMult = applyTierDropScaling
                    ? _densityConfig.GetTierCoinChanceMultiplier(evt.EnemyData.tier) * (scaling != null ? scaling.CoinChanceMultiplier : 1f)
                    : 1f;

                int xpAmount;
                if (evt.EnemyData.xpDrop <= 0)
                {
                    xpAmount = 0;
                }
                else if (summoned)
                {
                    // Fractional XP rolls probabilistically so a 2 XP minion at x0.2 averages 0.4 XP, not a floor of 1.
                    xpAmount = RollProbabilisticAmount(evt.EnemyData.xpDrop * xpMult * RunRulesConfig.GetSummonedXpMultiplier(_runRulesConfig));
                }
                else if (applyTierDropScaling)
                {
                    xpAmount = RollProbabilisticAmount(evt.EnemyData.xpDrop * xpMult * tierXpMult);
                }
                else
                {
                    xpAmount = Mathf.Max(1, Mathf.RoundToInt(evt.EnemyData.xpDrop * xpMult));
                }

                float exactCoinAmount = evt.EnemyData.coinDrop > 0 ? evt.EnemyData.coinDrop * coinMult * waveCoinMult : 0f;
                float coinChance = Mathf.Clamp01(evt.EnemyData.coinDropChance * coinMult * tierCoinChanceMult);
                if (summoned)
                {
                    coinChance *= RunRulesConfig.GetSummonedCoinChanceMultiplier(_runRulesConfig);
                }

                if (evt.WasBoss)
                {
                    int xpBursts = _waveManager?.Config != null ? _waveManager.Config.bossXpBurstCount : 12;
                    int coinBursts = _waveManager?.Config != null ? _waveManager.Config.bossCoinBurstCount : 15;
                    SpawnBurstDrops(evt.Position, xpAmount, xpBursts, exactCoinAmount, coinBursts,
                        GetBossLootOuterRadius(evt.BodyRadius), GetBossLootInnerRadius(evt.BodyRadius));
                }
                else if (evt.WasMiniBoss)
                {
                    int xpBursts = _waveManager?.Config != null ? _waveManager.Config.miniBossXpBurstCount : 5;
                    int coinBursts = _waveManager?.Config != null ? _waveManager.Config.miniBossCoinBurstCount : 5;
                    SpawnBurstDrops(evt.Position, xpAmount, xpBursts, exactCoinAmount, coinBursts, 1.4f);
                }
                else
                {
                    bool dropXp = _xpManager != null && xpAmount > 0;
                    bool dropCoin = _coinManager != null && exactCoinAmount > 0f && coinChance > 0f && UnityEngine.Random.value < coinChance;
                    int coinAmount = dropCoin ? RollProbabilisticAmount(exactCoinAmount) : 0;
                    dropCoin = dropCoin && coinAmount > 0;

                    if (dropXp && dropCoin)
                    {
                        float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                        float radius = UnityEngine.Random.Range(0.4f, 0.55f);
                        Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;

                        _xpManager.SpawnXp(evt.Position + offset, xpAmount);
                        _coinManager.SpawnCoin(evt.Position - offset, coinAmount);
                    }
                    else if (dropXp)
                    {
                        Vector2 rand = UnityEngine.Random.insideUnitCircle * 0.4f;
                        _xpManager.SpawnXp(evt.Position + new Vector3(rand.x, 0f, rand.y), xpAmount);
                    }
                    else if (dropCoin)
                    {
                        Vector2 rand = UnityEngine.Random.insideUnitCircle * 0.4f;
                        _coinManager.SpawnCoin(evt.Position + new Vector3(rand.x, 0f, rand.y), coinAmount);
                    }
                }
            }

            if (evt.WasBoss || evt.WasMiniBoss)
            {
                _vacuumMagnetSpawner?.TryDropFromEnemyDeath(
                    evt.WasBoss ? evt.Position + RollBurstOffset(GetBossLootOuterRadius(evt.BodyRadius),
                        GetBossLootInnerRadius(evt.BodyRadius)) : evt.Position,
                    evt.WasBoss,
                    evt.WasMiniBoss,
                    UnityEngine.Random.value);
            }

            if (summoned && !RunRulesConfig.GetSummonedCountsAsKill(_runRulesConfig)) return;

            if (_runStatistics != null)
            {
                _runStatistics.AddKill();
            }

            _comboTracker?.RegisterKill();

            if (!_isAttract && _achievementManager != null)
            {
                _achievementManager.OnEnemyKilled();
                if (evt.WasBoss && !string.IsNullOrEmpty(evt.BossId))
                {
                    _achievementManager.OnBossDefeated(evt.BossId);
                }
            }
        }

        private static int RollProbabilisticAmount(float exactAmount)
        {
            if (exactAmount <= 0f) return 0;
            int floor = Mathf.FloorToInt(exactAmount);
            float frac = exactAmount - floor;
            if (frac > 0f && UnityEngine.Random.value < frac)
            {
                floor++;
            }
            return floor;
        }

        private float GetBossLootInnerRadius(float radius) => radius *
            (_bossEncounterConfig != null ? _bossEncounterConfig.deathLootInnerFraction : BossEncounterConfig.DefaultLootInnerFraction);

        private float GetBossLootOuterRadius(float radius) => radius +
            (_bossEncounterConfig != null ? _bossEncounterConfig.deathLootOuterPadding : BossEncounterConfig.DefaultLootOuterPadding);

        private static Vector3 RollBurstOffset(float outerRadius, float innerRadius)
        {
            if (innerRadius <= 0f)
            {
                Vector2 disk = UnityEngine.Random.insideUnitCircle * outerRadius;
                return new Vector3(disk.x, 0f, disk.y);
            }

            float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
            float radius = Mathf.Sqrt(UnityEngine.Random.Range(innerRadius * innerRadius, outerRadius * outerRadius));
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
        }

        private void SpawnBurstDrops(Vector3 center, int xpAmountPerCrystal, int xpCount,
            float exactCoinAmountPerDrop, int coinCount, float spreadRadius, float innerRadius = 0f)
        {
            if (_xpManager != null && xpAmountPerCrystal > 0)
            {
                for (int i = 0; i < xpCount; i++)
                {
                    _xpManager.SpawnXp(center + RollBurstOffset(spreadRadius, innerRadius), xpAmountPerCrystal);
                }
            }

            if (_coinManager != null && exactCoinAmountPerDrop > 0f)
            {
                for (int i = 0; i < coinCount; i++)
                {
                    int coinAmount = RollProbabilisticAmount(exactCoinAmountPerDrop);
                    if (coinAmount <= 0) continue;
                    _coinManager.SpawnCoin(center + RollBurstOffset(spreadRadius, innerRadius), coinAmount);
                }
            }
        }
    }
}

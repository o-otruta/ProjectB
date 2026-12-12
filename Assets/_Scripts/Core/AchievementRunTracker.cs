using System;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using ProjectB.Abilities;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Meta;
using ProjectB.Player;

namespace ProjectB.Core
{
    /// <summary>
    /// Run-scoped bridge from the gameplay event bus to <see cref="AchievementManager"/>.
    /// Keeps per-run state (kills, rerolls, distinct reactions, boss enrage) and builds the
    /// <see cref="AchievementRunContext"/> used by constrained "reach wave" achievements.
    /// Zero allocations per event: all buffers are created once per run.
    /// </summary>
    public sealed class AchievementRunTracker : IStartable, IDisposable
    {
        private const int KILL_REPORT_STEP = 10;

        private readonly GameEventBus eventBus;
        private readonly AchievementManager achievementManager;
        private readonly RunStatistics runStatistics;
        private readonly SaveManager saveManager;
        private readonly HeroAbilities heroAbilities;
        private readonly HeroHealth heroHealth;
        private readonly RunRulesConfig runRulesConfig;

        // One flag per reaction kind: a HashSet of ids grew (allocated) on the first reactions of every run.
        private readonly bool[] reactionSeenThisRun = new bool[ProjectB.Elements.ReactionIds.Count];
        private int distinctReactionsThisRun;
        private bool started;
        private int killsThisRun;
        private bool usedReroll;
        private string enragedBossId;
        // Waves in a row without hero damage (moved from WaveManager in 22.1d2: waves follow run time now).
        private bool tookDamageThisWave;
        private int noDamageWaveStreak;
        private Action<int, HeroDamageKind> cachedOnHeroDamaged;

        public int KillsThisRun => killsThisRun;
        public bool UsedReroll => usedReroll;
        public int DistinctReactionsThisRun => distinctReactionsThisRun;

        [Inject]
        public AchievementRunTracker(
            GameEventBus eventBus,
            AchievementManager achievementManager,
            RunStatistics runStatistics = null,
            SaveManager saveManager = null,
            HeroAbilities heroAbilities = null,
            HeroHealth heroHealth = null,
            RunRulesConfig runRulesConfig = null)
        {
            this.eventBus = eventBus;
            this.achievementManager = achievementManager;
            this.runStatistics = runStatistics;
            this.saveManager = saveManager;
            this.heroAbilities = heroAbilities;
            this.heroHealth = heroHealth;
            this.runRulesConfig = runRulesConfig;
        }

        public void Start()
        {
            if (started || eventBus == null || achievementManager == null) return;
            started = true;

            eventBus.Subscribe<EnemyDiedEvent>(OnEnemyDied);
            eventBus.Subscribe<BossSpawnedEvent>(OnBossSpawned);
            eventBus.Subscribe<BossEnragedEvent>(OnBossEnraged);
            eventBus.Subscribe<WaveCompletedEvent>(OnWaveCompleted);
            eventBus.Subscribe<CardOfferShownEvent>(OnCardOfferShown);
            eventBus.Subscribe<BarrelExplodedEvent>(OnBarrelExploded);
            eventBus.Subscribe<SiegeShellBrokenEvent>(OnSiegeShellBroken);
            eventBus.Subscribe<VacuumMagnetCollectedEvent>(OnVacuumMagnet);
            eventBus.Subscribe<UltimateActivatedEvent>(OnUltimateActivated);
            eventBus.Subscribe<WaveEventEndedEvent>(OnWaveEventEnded);
            eventBus.Subscribe<WaveMutatorEndedEvent>(OnMutatorEnded);
            eventBus.Subscribe<SecondWindTriggeredEvent>(OnSecondWind);
            eventBus.Subscribe<GameOverEvent>(OnGameOver);
            eventBus.Subscribe<ReactionTriggeredEvent>(OnReactionTriggered);
            if (heroHealth != null)
            {
                cachedOnHeroDamaged ??= OnHeroDamaged;
                heroHealth.OnDamageTaken += cachedOnHeroDamaged;
            }

            // Reaction set keys are built here, at run start, not on the first reaction of each kind mid-fight.
            var reactions = ProjectB.Elements.ReactionIds.All;
            for (int i = 0; i < reactions.Length; i++)
            {
                achievementManager.PrepareSetMember(AchievementConditionType.UniqueReactions,
                    ProjectB.Elements.ReactionIds.Id(reactions[i]));
            }
        }

        public void Dispose()
        {
            if (!started) return;
            started = false;

            eventBus.Unsubscribe<EnemyDiedEvent>(OnEnemyDied);
            eventBus.Unsubscribe<BossSpawnedEvent>(OnBossSpawned);
            eventBus.Unsubscribe<BossEnragedEvent>(OnBossEnraged);
            eventBus.Unsubscribe<WaveCompletedEvent>(OnWaveCompleted);
            eventBus.Unsubscribe<CardOfferShownEvent>(OnCardOfferShown);
            eventBus.Unsubscribe<BarrelExplodedEvent>(OnBarrelExploded);
            eventBus.Unsubscribe<SiegeShellBrokenEvent>(OnSiegeShellBroken);
            eventBus.Unsubscribe<VacuumMagnetCollectedEvent>(OnVacuumMagnet);
            eventBus.Unsubscribe<UltimateActivatedEvent>(OnUltimateActivated);
            eventBus.Unsubscribe<WaveEventEndedEvent>(OnWaveEventEnded);
            eventBus.Unsubscribe<WaveMutatorEndedEvent>(OnMutatorEnded);
            eventBus.Unsubscribe<SecondWindTriggeredEvent>(OnSecondWind);
            eventBus.Unsubscribe<GameOverEvent>(OnGameOver);
            eventBus.Unsubscribe<ReactionTriggeredEvent>(OnReactionTriggered);
            if (heroHealth != null && cachedOnHeroDamaged != null) heroHealth.OnDamageTaken -= cachedOnHeroDamaged;
        }

        /// <summary>Snapshot of the current run for constrained achievements.</summary>
        public AchievementRunContext BuildContext()
        {
            string heroId = saveManager?.Data != null ? saveManager.Data.selectedHeroId : null;
            int active = heroAbilities != null ? heroAbilities.ActiveAbilities.Count : 0;
            int passive = heroAbilities != null ? heroAbilities.PassiveAbilities.Count : 0;
            float seconds = runStatistics != null ? runStatistics.PlayTime : 0f;
            return new AchievementRunContext(heroId, active, passive, usedReroll, seconds);
        }

        private void OnEnemyDied(EnemyDiedEvent evt)
        {
            if (evt.WasSummoned && !RunRulesConfig.GetSummonedCountsAsKill(runRulesConfig)) return;

            killsThisRun++;
            if (killsThisRun % KILL_REPORT_STEP == 0)
            {
                achievementManager.OnKillsInRun(killsThisRun);
            }

            if (evt.WasElite) achievementManager.OnEliteKilled();
            if (evt.WasMiniBoss) achievementManager.OnMiniBossDefeated();

            if (evt.WasBoss)
            {
                bool beforeEnrage = string.IsNullOrEmpty(enragedBossId) ||
                                    !string.Equals(enragedBossId, evt.BossId, StringComparison.Ordinal);
                float hpPercent = heroHealth != null && heroHealth.MaxHp > 0
                    ? 100f * heroHealth.CurrentHp / heroHealth.MaxHp
                    : 0f;
                achievementManager.OnBigBossKilled(beforeEnrage, hpPercent);
                enragedBossId = null;
            }
        }

        private void OnBossSpawned(BossSpawnedEvent evt)
        {
            if (!evt.IsMiniBoss) enragedBossId = null;
        }

        private void OnBossEnraged(BossEnragedEvent evt)
        {
            enragedBossId = evt.BossId;
        }

        private void OnWaveCompleted(WaveCompletedEvent evt)
        {
            // A played wave (not a clock jump) without hero damage extends the no-damage streak.
            if (evt.NextWave == evt.CompletedWave + 1 && !tookDamageThisWave)
            {
                noDamageWaveStreak++;
                achievementManager.OnNoDamageWaves(noDamageWaveStreak);
            }
            tookDamageThisWave = false;

            achievementManager.OnWaveReached(evt.NextWave, BuildContext());
            ReportDuration();
        }

        /// <summary>Any damage breaks a "no damage" streak, quiet status ticks too (22.4d): <paramref name="kind"/> is ignored.</summary>
        private void OnHeroDamaged(int amount, HeroDamageKind kind)
        {
            if (amount <= 0) return;
            tookDamageThisWave = true;
            noDamageWaveStreak = 0;
        }

        private void OnCardOfferShown(CardOfferShownEvent evt)
        {
            if (evt.IsReroll) usedReroll = true;
        }

        private void OnBarrelExploded(BarrelExplodedEvent evt)
        {
            achievementManager.OnBarrelExploded(evt.EnemiesHit);
        }

        private void OnSiegeShellBroken(SiegeShellBrokenEvent evt)
        {
            achievementManager.OnSiegeShellBroken();
        }

        private void OnVacuumMagnet(VacuumMagnetCollectedEvent evt)
        {
            achievementManager.OnVacuumMagnetCollected(evt.XpMagnetized);
        }

        private void OnUltimateActivated(UltimateActivatedEvent evt)
        {
            achievementManager.OnUltimateUsed();
        }

        private void OnWaveEventEnded(WaveEventEndedEvent evt)
        {
            if (evt.Completed) achievementManager.OnWaveEventCompleted(evt.EventType);
        }

        private void OnMutatorEnded(WaveMutatorEndedEvent evt)
        {
            if (evt.Completed) achievementManager.OnMutatorSurvived(evt.MutatorType);
        }

        private void OnSecondWind(SecondWindTriggeredEvent evt)
        {
            achievementManager.OnSecondWindTriggered();
        }

        /// <summary>Sprint 21.7: a labelled reaction happened. Only the first of each kind per run reaches the manager.</summary>
        private void OnReactionTriggered(ReactionTriggeredEvent evt)
        {
            int kind = (int)evt.Reaction;
            if (kind <= 0 || kind >= reactionSeenThisRun.Length || reactionSeenThisRun[kind]) return;
            string id = ProjectB.Elements.ReactionIds.Id(evt.Reaction);
            if (string.IsNullOrEmpty(id)) return;
            reactionSeenThisRun[kind] = true;
            distinctReactionsThisRun++;
            achievementManager.OnReactionTriggered(id, distinctReactionsThisRun);
        }

        private void OnGameOver(GameOverEvent evt)
        {
            achievementManager.OnKillsInRun(killsThisRun);
            ReportDuration();
        }

        /// <summary>Run length and best combo (combo milestones stop at x100, so higher targets read the run best).</summary>
        private void ReportDuration()
        {
            if (runStatistics == null) return;
            achievementManager.OnRunDuration(Mathf.FloorToInt(runStatistics.PlayTime / 60f));
            achievementManager.OnComboReached(runStatistics.BestCombo);
        }
    }
}

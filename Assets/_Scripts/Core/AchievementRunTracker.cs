using System;
using System.Collections.Generic;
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
    /// Run-scoped bridge from the gameplay event bus and <see cref="RunClock"/> to <see cref="AchievementManager"/>.
    /// Keeps per-run state (kills, rerolls, distinct reactions, boss enrage, no-damage stretch) and builds the
    /// <see cref="AchievementRunContext"/> used by constrained <see cref="AchievementConditionType.SurviveSeconds"/> achievements.
    /// Zero allocations per tick and per event: all buffers and keys are prepared once per run.
    /// </summary>
    public sealed class AchievementRunTracker : IStartable, ITickable, IDisposable
    {
        private const int KILL_REPORT_STEP = 10;

        private readonly GameEventBus eventBus;
        private readonly AchievementManager achievementManager;
        private readonly RunStatistics runStatistics;
        private readonly SaveManager saveManager;
        private readonly HeroAbilities heroAbilities;
        private readonly HeroHealth heroHealth;
        private readonly RunRulesConfig runRulesConfig;
        private readonly RunClock runClock;

        // One flag per reaction kind: a HashSet of ids grew (allocated) on the first reactions of every run.
        private readonly bool[] reactionSeenThisRun = new bool[ProjectB.Elements.ReactionIds.Count];
        private int distinctReactionsThisRun;
        private bool started;
        private int killsThisRun;
        private bool usedReroll;
        private string enragedBossId;
        private int lastReportedSecond;
        private int seenJumpCount;
        private float noDamageStartSeconds;
        private int lastReportedNoDamageSecond;
        private int lastReportedBestCombo;
        private IReadOnlyList<AchievementData> heroSurvivedAchievements;
        private bool[] heroThresholdReported;
        private Action<int, HeroDamageKind> cachedOnHeroDamaged;

        public int KillsThisRun => killsThisRun;
        public bool UsedReroll => usedReroll;
        public int DistinctReactionsThisRun => distinctReactionsThisRun;
        public int NoDamageSeconds => runClock != null ? Mathf.Max(0, Mathf.FloorToInt(runClock.Seconds - noDamageStartSeconds)) : 0;

        [Inject]
        public AchievementRunTracker(
            GameEventBus eventBus,
            AchievementManager achievementManager,
            RunStatistics runStatistics = null,
            SaveManager saveManager = null,
            HeroAbilities heroAbilities = null,
            HeroHealth heroHealth = null,
            RunRulesConfig runRulesConfig = null,
            RunClock runClock = null)
        {
            this.eventBus = eventBus;
            this.achievementManager = achievementManager;
            this.runStatistics = runStatistics;
            this.saveManager = saveManager;
            this.heroAbilities = heroAbilities;
            this.heroHealth = heroHealth;
            this.runRulesConfig = runRulesConfig;
            this.runClock = runClock ?? runStatistics?.Clock;
        }

        public void Start()
        {
            if (started || eventBus == null || achievementManager == null) return;
            started = true;

            eventBus.Subscribe<EnemyDiedEvent>(OnEnemyDied);
            eventBus.Subscribe<BossSpawnedEvent>(OnBossSpawned);
            eventBus.Subscribe<BossEnragedEvent>(OnBossEnraged);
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

            achievementManager.PrepareRunProgressEntries();

            // Reaction and hero set keys are built here, at run start, not mid-fight.
            var reactions = ProjectB.Elements.ReactionIds.All;
            for (int i = 0; i < reactions.Length; i++)
            {
                achievementManager.PrepareSetMember(AchievementConditionType.UniqueReactions,
                    ProjectB.Elements.ReactionIds.Id(reactions[i]));
            }

            heroSurvivedAchievements = achievementManager.GetHeroesSurvivedAchievements();
            heroThresholdReported = heroSurvivedAchievements != null && heroSurvivedAchievements.Count > 0
                ? new bool[heroSurvivedAchievements.Count]
                : null;
            string heroId = saveManager?.Data != null ? saveManager.Data.selectedHeroId : null;
            if (!string.IsNullOrEmpty(heroId))
            {
                achievementManager.PrepareSetMember(AchievementConditionType.HeroesSurvivedSeconds, heroId);
            }

            if (runClock != null)
            {
                seenJumpCount = runClock.JumpCount;
                noDamageStartSeconds = runClock.Seconds;
                lastReportedSecond = Mathf.FloorToInt(runClock.Seconds);
                lastReportedNoDamageSecond = 0;
            }
            lastReportedBestCombo = 0;
        }

        public void Tick()
        {
            if (!started || achievementManager == null || runClock == null) return;
            PollRunClock();
        }

        public void Dispose()
        {
            if (!started) return;
            started = false;

            eventBus.Unsubscribe<EnemyDiedEvent>(OnEnemyDied);
            eventBus.Unsubscribe<BossSpawnedEvent>(OnBossSpawned);
            eventBus.Unsubscribe<BossEnragedEvent>(OnBossEnraged);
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
            return new AchievementRunContext(heroId, active, passive, usedReroll);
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

        private void PollRunClock()
        {
            float now = runClock.Seconds;
            int wholeSeconds = Mathf.FloorToInt(now);

            if (runClock.JumpCount != seenJumpCount)
            {
                seenJumpCount = runClock.JumpCount;
                noDamageStartSeconds = now;
                lastReportedNoDamageSecond = 0;
                if (wholeSeconds < lastReportedSecond)
                {
                    lastReportedSecond = wholeSeconds;
                    if (wholeSeconds == 0 && heroThresholdReported != null)
                    {
                        Array.Clear(heroThresholdReported, 0, heroThresholdReported.Length);
                    }
                    return;
                }
            }

            if (wholeSeconds <= lastReportedSecond) return;
            lastReportedSecond = wholeSeconds;

            AchievementRunContext context = BuildContext();
            achievementManager.OnRunTimeSurvived(wholeSeconds, context, includeHeroSet: false);

            int noDamageSeconds = Mathf.Max(0, Mathf.FloorToInt(now - noDamageStartSeconds));
            if (noDamageSeconds > lastReportedNoDamageSecond)
            {
                lastReportedNoDamageSecond = noDamageSeconds;
                achievementManager.OnNoDamageSeconds(noDamageSeconds);
            }

            if (heroThresholdReported != null && !string.IsNullOrEmpty(context.HeroId))
            {
                for (int i = 0; i < heroThresholdReported.Length; i++)
                {
                    if (heroThresholdReported[i]) continue;
                    AchievementData ach = heroSurvivedAchievements[i];
                    if (ach != null && wholeSeconds >= ach.conditionParam)
                    {
                        heroThresholdReported[i] = true;
                        achievementManager.RecordHeroSurvivedThreshold(ach, context.HeroId);
                    }
                }
            }

            ReportBestCombo();
        }

        /// <summary>Any damage breaks a "no damage" stretch, quiet status ticks too (22.4d): <paramref name="kind"/> is ignored.</summary>
        private void OnHeroDamaged(int amount, HeroDamageKind kind)
        {
            if (amount <= 0) return;
            noDamageStartSeconds = runClock != null ? runClock.Seconds : 0f;
            lastReportedNoDamageSecond = 0;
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
            if (runClock != null) PollRunClock();
            achievementManager.OnKillsInRun(killsThisRun);
            ReportBestCombo();
        }

        /// <summary>Best combo (combo milestones stop at x100, so higher targets read the run best).</summary>
        private void ReportBestCombo()
        {
            if (runStatistics == null) return;
            int bestCombo = runStatistics.BestCombo;
            if (bestCombo > lastReportedBestCombo)
            {
                lastReportedBestCombo = bestCombo;
                achievementManager.OnComboReached(bestCombo);
            }
        }
    }
}

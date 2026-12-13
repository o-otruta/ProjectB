using System;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.LevelUp;
using ProjectB.Meta;

namespace ProjectB.Core
{
    /// <summary>
    /// Plan 22.7d: run-scoped bridge from the gameplay event bus and <see cref="RunClock"/> to <see cref="QuestService"/>:
    /// kills, elites, mini-bosses, reactions, barrels and coins as they happen; run time, the hero's level and the best
    /// combo once per whole second. Registered for real runs only, never for the attract fight. Allocates nothing per
    /// event or tick: the handlers are subscribed once, the quest service only changes numbers.
    /// </summary>
    public sealed class QuestRunTracker : IStartable, ITickable, IDisposable
    {
        /// <summary>A clock step longer than this is a jump (DEV menu, benchmark), not play.</summary>
        private const int MAX_SECONDS_PER_STEP = 5;

        private readonly GameEventBus eventBus;
        private readonly QuestService quests;
        private readonly RunClock runClock;
        private readonly RunStatistics runStatistics;
        private readonly HeroExperience heroExperience;
        private readonly RunRulesConfig runRulesConfig;

        private bool started;
        private int lastSecond;
        private int seenJumpCount;

        [Inject]
        public QuestRunTracker(GameEventBus eventBus, QuestService quests, RunClock runClock, RunStatistics runStatistics,
            HeroExperience heroExperience, RunRulesConfig runRulesConfig)
        {
            this.eventBus = eventBus;
            this.quests = quests;
            this.runClock = runClock ?? runStatistics?.Clock;
            this.runStatistics = runStatistics;
            this.heroExperience = heroExperience;
            this.runRulesConfig = runRulesConfig;
        }

        public void Start()
        {
            if (started || eventBus == null || quests == null) return;
            started = true;
            eventBus.Subscribe<EnemyDiedEvent>(OnEnemyDied);
            eventBus.Subscribe<ReactionTriggeredEvent>(OnReaction);
            eventBus.Subscribe<BarrelExplodedEvent>(OnBarrelExploded);
            eventBus.Subscribe<CoinCollectedEvent>(OnCoinCollected);
            eventBus.Subscribe<HeroLeveledUpEvent>(OnHeroLeveledUp);
            eventBus.Subscribe<RunEndedEvent>(OnRunEnded);
            quests.BeginRun();
            if (runClock != null)
            {
                lastSecond = Mathf.FloorToInt(runClock.Seconds);
                seenJumpCount = runClock.JumpCount;
            }
        }

        public void Tick()
        {
            if (started) Poll();
        }

        public void Dispose()
        {
            if (!started) return;
            started = false;
            eventBus.Unsubscribe<EnemyDiedEvent>(OnEnemyDied);
            eventBus.Unsubscribe<ReactionTriggeredEvent>(OnReaction);
            eventBus.Unsubscribe<BarrelExplodedEvent>(OnBarrelExploded);
            eventBus.Unsubscribe<CoinCollectedEvent>(OnCoinCollected);
            eventBus.Unsubscribe<HeroLeveledUpEvent>(OnHeroLeveledUp);
            eventBus.Unsubscribe<RunEndedEvent>(OnRunEnded);
        }

        /// <summary>Run time in whole seconds, the hero's level and the best combo.</summary>
        private void Poll()
        {
            if (runClock == null) return;
            int second = Mathf.FloorToInt(runClock.Seconds);
            if (runClock.JumpCount != seenJumpCount)
            {
                seenJumpCount = runClock.JumpCount;
                lastSecond = second;
                return;
            }
            if (second <= lastSecond)
            {
                lastSecond = Mathf.Min(lastSecond, second);
                return;
            }
            int step = second - lastSecond;
            lastSecond = second;
            if (step <= MAX_SECONDS_PER_STEP) quests.AddProgress(QuestKind.SurviveMinutes, step);
            if (runStatistics != null) quests.ReportRunValue(QuestKind.ReachCombo, runStatistics.BestCombo);
            if (heroExperience != null) quests.ReportRunValue(QuestKind.ReachHeroLevel, heroExperience.CurrentLevel);
        }

        private void OnEnemyDied(EnemyDiedEvent evt)
        {
            if (evt.WasSummoned && !RunRulesConfig.GetSummonedCountsAsKill(runRulesConfig)) return;
            quests.AddProgress(QuestKind.KillEnemies, 1);
            if (evt.WasElite) quests.AddProgress(QuestKind.KillElites, 1);
            if (evt.WasMiniBoss) quests.AddProgress(QuestKind.KillMiniBosses, 1);
        }

        private void OnReaction(ReactionTriggeredEvent evt) => quests.AddProgress(QuestKind.TriggerReactions, 1);

        private void OnBarrelExploded(BarrelExplodedEvent evt) => quests.AddProgress(QuestKind.ExplodeBarrels, 1);

        private void OnCoinCollected(CoinCollectedEvent evt) => quests.AddProgress(QuestKind.CollectCoins, evt.Amount);

        private void OnHeroLeveledUp(HeroLeveledUpEvent evt) => quests.ReportRunValue(QuestKind.ReachHeroLevel, evt.NewLevel);

        private void OnRunEnded(RunEndedEvent evt) => Poll();
    }
}

using System;
using VContainer;
using VContainer.Unity;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;

namespace ProjectB.Enemies
{
    /// <summary>
    /// The map's boss (plan 22.1d2): one per run, at the run schedule's <see cref="RunScheduleConfig.bossTimeSeconds"/>,
    /// with the schedule's own HP and damage multipliers instead of the horde's curve. It leads the run's phase
    /// <see cref="RunPhase.Horde"/> → <see cref="RunPhase.Boss"/> and publishes <see cref="RunPhaseChangedEvent"/>.
    /// In the boss phase the horde keeps <see cref="RunScheduleConfig.bossFodderShare"/> of the alive target (fodder only)
    /// and no mini-boss, event or mutator starts. When the boss dies from damage the run is won (22.1e): the phase becomes
    /// <see cref="RunPhase.Victory"/> and <see cref="RunVictoryEvent"/> goes out once (<c>RunVictoryService</c> ends the
    /// run). A victory waits for Playing (a LevelUp or a pause in the same frame) and loses to the hero's death. A boss
    /// gone without dying (DEV clock jump, scene unload) is no victory: the phase returns to the horde.
    /// A clock jump clears the arena (DEV menu, staged scenes, a new run), so after it the boss is due again: at its
    /// moment, or at once when the jump lands on or past it.
    /// The boss waits while the hero is dead, outside Playing and while the wave flow is frozen (DEV, staged scenes).
    /// The attract fight registers this director too (SpawnDirector asks for it) and never gets a boss. Zero-GC per tick.
    /// </summary>
    public sealed class MapBossDirector : ITickable
    {
        private readonly EnemySpawner enemySpawner;
        private readonly RunScheduleProvider provider;
        private readonly RunClock clock;
        private readonly GameEventBus eventBus;
        private readonly GameManager gameManager;

        private RunPhase phase = RunPhase.Horde;
        private EnemyBase activeBoss;
        private bool bossKilled;
        private float bossSpawnSeconds;
        private readonly Action<EnemyBase> handleBossDied;
        private int seenJumpCount;

        [Inject]
        public MapBossDirector(
            EnemySpawner enemySpawner,
            RunScheduleProvider provider,
            RunClock clock,
            GameEventBus eventBus = null,
            GameManager gameManager = null)
        {
            this.enemySpawner = enemySpawner;
            this.provider = provider ?? new RunScheduleProvider();
            this.clock = clock ?? new RunClock();
            this.eventBus = eventBus;
            this.gameManager = gameManager;
            seenJumpCount = this.clock.JumpCount;
            handleBossDied = HandleBossDied;
        }

        public RunPhase Phase => phase;
        public bool IsBossPhase => phase == RunPhase.Boss;
        /// <summary>The map's boss was killed: the run is won (22.1e).</summary>
        public bool IsVictory => phase == RunPhase.Victory;
        /// <summary>No mini-boss, event or mutator starts: in the boss fight and after the victory.</summary>
        public bool HoldsRunMoments => phase != RunPhase.Horde;
        public RunScheduleConfig Schedule => provider.Schedule;

        /// <summary>Run second the map's boss is due at (-1 without a boss in the schedule).</summary>
        public float BossSeconds => Schedule.boss != null ? Math.Max(0f, Schedule.bossTimeSeconds) : -1f;

        /// <summary>True once this run's boss has been put on the arena (one per run).</summary>
        public bool HasSpawnedBoss { get; private set; }

        /// <summary>The boss on the arena in the boss phase, or null.</summary>
        public EnemyBase ActiveBoss => activeBoss;

        /// <summary>Share of the alive target the horde keeps now: the schedule's fodder share in the boss phase, none after the victory, else 1.</summary>
        public float HordeTargetShare => phase == RunPhase.Victory ? 0f
            : phase == RunPhase.Boss ? Math.Max(0f, Math.Min(1f, Schedule.bossFodderShare)) : 1f;

        public void Tick()
        {
            Advance();
        }

        /// <summary>
        /// One step: wins the run when the boss was killed, ends the boss phase when the boss is gone, or brings the
        /// boss when it is due. Nothing after the victory. Zero-GC.
        /// </summary>
        public void Advance()
        {
            if (phase == RunPhase.Victory) return;
            bool jumped = clock.JumpCount != seenJumpCount;
            seenJumpCount = clock.JumpCount;
            if (phase == RunPhase.Boss)
            {
                if (bossKilled)
                {
                    if (IsRunLost())
                    {
                        ReleaseBoss();
                        SetPhase(RunPhase.Horde);
                    }
                    else if (gameManager == null || gameManager.CurrentState == GameState.Playing)
                    {
                        Win();
                    }
                    return;
                }
                // A boss still on the arena keeps its fight, even across a bare clock change (tests).
                if (activeBoss != null && !activeBoss.IsDead && activeBoss.gameObject.activeInHierarchy) return;
                ReleaseBoss();
                SetPhase(RunPhase.Horde);
                if (!jumped) return;
            }

            float now = clock.Seconds;
            float bossSeconds = BossSeconds;
            // The jump cleared the arena: the boss is due again, at once when the jump landed on or past its moment.
            if (jumped && bossSeconds >= 0f) HasSpawnedBoss = false;

            if (HasSpawnedBoss || bossSeconds < 0f || now < bossSeconds || !CanSpawnNow()) return;

            RunScheduleConfig schedule = Schedule;
            EnemyBase boss = enemySpawner.SpawnMapBoss(schedule.boss, schedule.bossHpMultiplier, schedule.bossDamageMultiplier);
            if (boss == null) return;

            HasSpawnedBoss = true;
            activeBoss = boss;
            bossKilled = false;
            bossSpawnSeconds = now;
            // Only a death from damage raises OnDied; Despawn (clock jump, scene unload) does not.
            boss.OnDied += handleBossDied;
            SetPhase(RunPhase.Boss);
        }

        private void HandleBossDied(EnemyBase boss)
        {
            if (!ReferenceEquals(boss, activeBoss)) return;
            boss.OnDied -= handleBossDied;
            bossKilled = true;
        }

        private bool IsRunLost()
        {
            if (enemySpawner != null && enemySpawner.IsHeroDead) return true;
            return gameManager != null && gameManager.IsGameOver;
        }

        private void Win()
        {
            BossData boss = Schedule.boss;
            float now = clock.Seconds;
            ReleaseBoss();
            SetPhase(RunPhase.Victory);
            eventBus?.Publish(new RunVictoryEvent(boss, now, Math.Max(0f, now - bossSpawnSeconds)));
        }

        private void ReleaseBoss()
        {
            if (!ReferenceEquals(activeBoss, null)) activeBoss.OnDied -= handleBossDied;
            activeBoss = null;
            bossKilled = false;
        }

        private bool CanSpawnNow()
        {
            if (enemySpawner == null || enemySpawner.IsHeroDead || !enemySpawner.HasHeroTarget) return false;
            if (enemySpawner.IsAttractMode || enemySpawner.IsSpawnFrozen) return false;
            return gameManager == null || gameManager.CurrentState == GameState.Playing;
        }

        private void SetPhase(RunPhase next)
        {
            if (phase == next) return;
            RunPhase previous = phase;
            phase = next;
            eventBus?.Publish(new RunPhaseChangedEvent(previous, next, clock.Seconds));
        }
    }
}

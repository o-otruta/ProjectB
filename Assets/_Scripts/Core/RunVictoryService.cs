using System;
using System.Collections.Generic;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Player;
using ProjectB.Visuals;
using UnityEngine;
using VContainer.Unity;

namespace ProjectB.Core
{
    /// <summary>
    /// Plan 22.1e: the map's boss is dead (<see cref="RunVictoryEvent"/> from <see cref="MapBossDirector"/>), so the run
    /// is won. At that moment the hero becomes invulnerable, every other enemy crumbles into voxels without XP, coins,
    /// kills or combo, the coins on the arena are credited and fly to the hero, the crystals fly to the hero without XP,
    /// the run gets its victory reward (<see cref="RunScheduleConfig.victoryCoinMultiplier"/>, once, before the save),
    /// and <see cref="GameManager.EndRun"/> ends the run as <see cref="RunOutcome.Victory"/>: GameOver state, save,
    /// <see cref="GameOverEvent"/>, achievements, telemetry. The run clock stops with the GameOver state. The slow
    /// motion and the delay before the victory screen are <see cref="RunVictoryBeat"/>'s.
    /// Registered for real runs only (the attract fight never gets a boss).
    /// </summary>
    public sealed class RunVictoryService : IInitializable, IDisposable
    {
        private const int SweepCapacity = 320;

        private readonly GameEventBus events;
        private readonly GameManager game;
        private readonly WaveManager waves;
        private readonly HeroHealth hero;
        private readonly RunStatistics statistics;
        private readonly RunScheduleProvider schedules;
        private readonly RunVictoryConfig config;
        private readonly CoinManager coins;
        private readonly XpManager crystals;
        private readonly DeathDebrisSystem debris;
        private readonly CameraController cameraController;
        private readonly List<EnemyBase> sweep = new List<EnemyBase>(SweepCapacity);
        private readonly Action<RunVictoryEvent> handleVictory;

        public RunVictoryService(GameEventBus events, GameManager game, WaveManager waves, HeroHealth hero,
            RunStatistics statistics, RunScheduleProvider schedules, RunVictoryConfig config, CoinManager coins,
            XpManager crystals, DeathDebrisSystem debris, CameraController cameraController)
        {
            this.events = events;
            this.game = game;
            this.waves = waves;
            this.hero = hero;
            this.statistics = statistics;
            this.schedules = schedules;
            this.config = config != null ? config : RunVictoryConfig.CreateRuntimeDefault();
            this.coins = coins;
            this.crystals = crystals;
            this.debris = debris;
            this.cameraController = cameraController;
            handleVictory = HandleVictory;
        }

        /// <summary>Enemies the last victory swept off the arena.</summary>
        public int LastSweptCount { get; private set; }

        public void Initialize()
        {
            events?.Subscribe(handleVictory);
        }

        public void Dispose()
        {
            events?.Unsubscribe(handleVictory);
        }

        private void HandleVictory(RunVictoryEvent evt)
        {
            Win(evt.Boss, evt.FightSeconds);
        }

        /// <summary>Ends the run as a victory. False when the run is already over, the hero is dead or it is the attract fight.</summary>
        public bool Win(BossData boss, float fightSeconds)
        {
            if (game == null || game.IsAttractMode || game.IsGameOver) return false;
            if (hero != null && hero.IsDead) return false;

            hero?.SetInvulnerable(true);
            LastSweptCount = SweepEnemies();
            coins?.AwardAllAndMagnetize(config.pickupPullSpeed);
            crystals?.MagnetizeAllWithoutReward(config.pickupPullSpeed);

            RunScheduleConfig schedule = schedules?.Schedule;
            statistics?.RecordVictory(boss, fightSeconds, schedule != null ? schedule.victoryCoinMultiplier : 1f);
            return game.EndRun(RunOutcome.Victory);
        }

        /// <summary>
        /// Every enemy left on the arena crumbles into voxels and leaves it: no <see cref="EnemyDiedEvent"/>, so no XP,
        /// coins, kills, combo or achievements. Zero-GC (the list is preallocated).
        /// </summary>
        private int SweepEnemies()
        {
            if (waves == null) return 0;
            sweep.Clear();
            HashSet<EnemyBase>.Enumerator enumerator = waves.GetActiveEnemyEnumerator();
            while (enumerator.MoveNext())
            {
                EnemyBase enemy = enumerator.Current;
                if (enemy != null && !enemy.IsDead) sweep.Add(enemy);
            }
            enumerator.Dispose();

            Camera view = cameraController != null ? cameraController.GetComponent<Camera>() : null;
            if (view == null) view = Camera.main;
            if (debris != null && view != null)
            {
                for (int i = 0; i < sweep.Count; i++) debris.Enqueue(Crumble(sweep[i]), view);
            }

            int count = sweep.Count;
            // Play mode removes them in one pass (and the Frost Wisp ice); edit-mode tests one by one.
            if (waves.DespawnAllActiveEnemies() == 0)
            {
                for (int i = 0; i < sweep.Count; i++)
                {
                    if (sweep[i] != null && !sweep[i].IsDead) waves.DespawnTrackedEnemy(sweep[i]);
                }
            }
            sweep.Clear();
            return count;
        }

        /// <summary>The look of the enemy's death for the debris system only; never published.</summary>
        private static EnemyDiedEvent Crumble(EnemyBase enemy) => new EnemyDiedEvent(
            enemy.transform.position,
            enemy.EnemyData,
            enemy.IsElite,
            wasMiniBoss: enemy.IsMiniBoss,
            wasBoss: false,
            bossId: null,
            eliteArchetype: enemy.EliteType,
            shardMultiplier: 0,
            wasSummoned: enemy.IsSummoned,
            bodyRadius: enemy.BodyRadius,
            bodyHeight: 0f);
    }
}

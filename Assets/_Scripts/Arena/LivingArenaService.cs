using System;
using VContainer;
using VContainer.Unity;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Player;

namespace ProjectB.Arena
{
    /// <summary>
    /// The living arena (22.13): when a mini-boss dies, new barrels and a Challenge Shrine appear near the hero
    /// (<see cref="ArenaGenerator.RespawnInteractablesNearHero"/>), with no banner; a cleared shrine also drops a Vacuum
    /// Magnet. Summoned minions and the map's boss do not count. Zero-GC per event.
    /// </summary>
    public sealed class LivingArenaService : IInitializable, IDisposable
    {
        private readonly GameEventBus eventBus;
        private readonly ArenaGenerator arena;
        private readonly VacuumMagnetSpawner magnets;
        private readonly HeroHealth hero;
        private readonly RunLaunchContext launch;
        private readonly Action<EnemyDiedEvent> onEnemyDied;
        private readonly Action<ChallengeShrineEvent> onShrine;
        private bool isSubscribed;

        [Inject]
        public LivingArenaService(GameEventBus eventBus, ArenaGenerator arena, VacuumMagnetSpawner magnets = null,
            HeroHealth hero = null, RunLaunchContext launch = null)
        {
            this.eventBus = eventBus;
            this.arena = arena;
            this.magnets = magnets;
            this.hero = hero;
            this.launch = launch;
            onEnemyDied = OnEnemyDied;
            onShrine = OnShrine;
        }

        /// <summary>Times the arena came alive this run.</summary>
        public int RespawnCount { get; private set; }

        public void Initialize()
        {
            if (isSubscribed || eventBus == null || (launch != null && launch.IsAttract)) return;
            eventBus.Subscribe(onEnemyDied);
            eventBus.Subscribe(onShrine);
            isSubscribed = true;
        }

        public void Dispose()
        {
            if (!isSubscribed) return;
            eventBus.Unsubscribe(onEnemyDied);
            eventBus.Unsubscribe(onShrine);
            isSubscribed = false;
        }

        private void OnEnemyDied(EnemyDiedEvent evt)
        {
            if (!evt.WasMiniBoss || evt.WasBoss || evt.WasSummoned || arena == null) return;
            if (hero != null && hero.IsDead) return;
            arena.RespawnInteractablesNearHero(null, out _);
            RespawnCount++;
        }

        private void OnShrine(ChallengeShrineEvent evt)
        {
            if (evt.EventType != ShrineEventType.Completed || magnets == null) return;
            magnets.SpawnVacuumMagnet(evt.Position);
        }
    }
}

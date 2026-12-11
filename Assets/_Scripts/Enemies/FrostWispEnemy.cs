using System;
using UnityEngine;
using UnityEngine.Pool;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Frost Wisp: a flying crystalline enemy that glides over ground obstacles (<see cref="FlyingEnemy"/>)
    /// and leaves behind a slowing frost zone when killed.
    /// </summary>
    public class FrostWispEnemy : FlyingEnemy
    {
        private FrostWispEnemyData wispData;
        private Action<Vector3, FrostWispEnemyData> frostZoneCallback;

        public void SetFrostZoneCallback(Action<Vector3, FrostWispEnemyData> callback)
        {
            frostZoneCallback = callback;
        }

        public override void Initialize(
            EnemyData data,
            Transform heroTarget,
            IObjectPool<EnemyBase> enemyPool,
            GameEventBus bus,
            float difficultyMultiplier = 1f,
            float damageDifficultyMultiplier = -1f)
        {
            base.Initialize(data, heroTarget, enemyPool, bus, difficultyMultiplier, damageDifficultyMultiplier);
            wispData = data as FrostWispEnemyData;
        }

        protected override void OnBeforeDeathBroadcast()
        {
            if (wispData == null) return;
            frostZoneCallback?.Invoke(transform.position, wispData);
            eventBus?.Publish(new FrostWispZoneSpawnedEvent(transform.position, wispData.frostZoneRadius));
        }
    }
}

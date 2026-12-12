using UnityEngine;
using UnityEngine.Pool;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Elements;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Oil Slime (22.3a2): walks and bites like a Slime; when it dies it leaves a small enemy oil puddle (the tar
    /// surface) under it. The oil slows the hero; the hero's fire turns it into the hero's Wildfire, an enemy blast into
    /// an enemy one. Only a real death leaves oil: a sweep or despawn (<see cref="EnemyBase.Despawn"/>) skips
    /// <see cref="OnBeforeDeathBroadcast"/>.
    /// </summary>
    public class OilSlimeEnemy : EnemyBase
    {
        private OilSlimeEnemyData oilData;

        /// <summary>Radius of the puddle this slime would leave now (grows with the body when the data says so).</summary>
        public float PuddleRadius
        {
            get
            {
                if (oilData == null) return 0f;
                float radius = oilData.puddleRadius;
                if (oilData.puddleScalesWithBody) radius *= Mathf.Max(1f, activeScaleMultiplier);
                return radius;
            }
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
            oilData = data as OilSlimeEnemyData;
        }

        protected override void OnBeforeDeathBroadcast()
        {
            if (oilData == null || Elemental == null) return;
            Elemental.Surfaces.Create(SurfaceType.Tar, transform.position, PuddleRadius, oilData.puddleDuration,
                ElementOwner.Enemy, HeroDamageSourceId);
        }
    }
}

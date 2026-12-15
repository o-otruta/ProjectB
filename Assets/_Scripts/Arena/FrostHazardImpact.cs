using System.Collections.Generic;
using ProjectB.Enemies;
using ProjectB.Elements;
using UnityEngine;

namespace ProjectB.Arena
{
    /// <summary>Resolves one cold impact against both sides using the elemental power table.</summary>
    public sealed class FrostHazardImpact
    {
        private readonly ElementalSystem elemental;
        private readonly HeroElementStatus heroStatus;
        private readonly EnemyRegistry enemies;
        private readonly List<EnemyBase> targets = new(300);

        public FrostHazardImpact(ElementalSystem elemental, HeroElementStatus heroStatus, EnemyRegistry enemies)
        {
            this.elemental = elemental;
            this.heroStatus = heroStatus;
            this.enemies = enemies;
        }

        public void Hit(Vector3 center, float radius, bool freeze, string sourceId)
        {
            float radiusSq = radius * radius;
            int damage = HeroElementStatus.RoundDamage(elemental.Power.ColdHazardDamage(freeze, ElementOwner.Hero));
            foreach (EnemyBase enemy in enemies)
            {
                if (enemy == null || enemy.IsDead ||
                    IceGeyserLayout.DistanceSquared(center, enemy.transform.position) > radiusSq) continue;
                targets.Add(enemy);
            }

            // A kill can remove the enemy from the registry or spawn its replacement.
            for (int i = 0; i < targets.Count; i++)
            {
                EnemyBase enemy = targets[i];
                if (enemy == null || enemy.IsDead) continue;
                if (freeze)
                {
                    var cfg = elemental.ElementConfig;
                    enemy.ApplyFreeze(enemy.ElementClass == EnemyClass.Elite ? cfg.eliteFrozenDuration : cfg.frozenDuration);
                    enemy.TakeDamageFrom(damage, false, center, isAoE: true, knockbackScale: 0f);
                }
                else
                {
                    enemy.TakeDamageFrom(damage, false, center, isAoE: true, knockbackScale: 0f,
                        element: Element.Frost, elementSource: ElementSource.Enemy, owner: ElementOwner.Enemy);
                }
            }

            targets.Clear();
            if (heroStatus.Enabled && !heroStatus.Hero.IsDead &&
                IceGeyserLayout.DistanceSquared(center, heroStatus.Hero.transform.position) <= radiusSq)
            {
                float baseDamage = elemental.Power.ColdHazardDamage(freeze, ElementOwner.Enemy);
                heroStatus.ApplyColdHazard(baseDamage, freeze, sourceId);
            }
        }
    }
}

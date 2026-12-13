using ProjectB.Combat;
using ProjectB.Data.Combat;
using ProjectB.Data.Enemies;
using ProjectB.Elements;

namespace ProjectB.Enemies
{
    /// <summary>
    /// Readies the projectiles of the enemy types of a run before the fight (22.3a4), so the first shot of a kind comes
    /// from its pool instead of an Instantiate (and a material copy per element) in the middle of the fight. A shooter
    /// gets shots of its weapon's element; the goblin shaman, who casts the element of the puddle under it, gets
    /// <see cref="GoblinShamanEnemyData.prewarmShotsPerElement"/> of each of the six puddle elements and as many plain
    /// bolts, which it throws away from puddles.
    /// </summary>
    public static class EnemyShotWarmup
    {
        /// <summary>Shots readied for a shooter with one element (two or three are in the air at once per shooter type).</summary>
        public const int ShotsPerShooter = 4;

        /// <summary>The elements a puddle can give a shaman (fire, water, ice → frost, electrified water → lightning, poison, tar).</summary>
        public static readonly Element[] PuddleElements =
        {
            Element.Fire, Element.Water, Element.Frost, Element.Lightning, Element.Poison, Element.Tar
        };

        /// <summary>Readies the shots of <paramref name="enemy"/>; nothing for enemies that do not shoot.</summary>
        public static void Warm(EnemyProjectilePool pool, EnemyData enemy)
        {
            if (pool == null || !(enemy is ShootingEnemyData shooter) || shooter.weaponData == null) return;
            WeaponData weapon = shooter.weaponData;
            if (shooter is GoblinShamanEnemyData shaman)
            {
                if (shaman.prewarmShotsPerElement <= 0) return;
                for (int i = 0; i < PuddleElements.Length; i++)
                    pool.Prewarm(weapon, PuddleElements[i], shaman.prewarmShotsPerElement);
                pool.Prewarm(weapon, Element.None, shaman.prewarmShotsPerElement);
                return;
            }
            pool.Prewarm(weapon, ShotsPerShooter);
        }

        /// <summary>Readies a map boss's elemental volley and its materials before the fight.</summary>
        public static void WarmMapBoss(EnemyProjectilePool pool, BossData boss)
        {
            if (pool == null || boss == null || EnemyWeaponData.ElementOf(boss.volleyWeaponData) == Element.None) return;
            pool.Prewarm(boss.volleyWeaponData, boss.volleyProjectileCount);
        }
    }
}

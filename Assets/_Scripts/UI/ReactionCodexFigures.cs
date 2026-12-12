using ProjectB.Core;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using UnityEngine;

namespace ProjectB.UI
{
    /// <summary>
    /// Plan 22.4b: the numbers the reaction codex shows next to the rules. In the pause they are the run's own — the
    /// element power of the hero's level and damage bonuses (<see cref="ElementPower"/>) and what puddles do to the hero
    /// at this minute, with his elemental protection (<see cref="HeroElementStatus"/>); in the menu they are those of a
    /// run's start (hero level 1, 0:00, no protection). What puddles do to the hero grows only with run time, up to the
    /// enemy damage at the map boss's moment. Built when the codex opens, never per frame.
    /// </summary>
    public readonly struct ReactionCodexFigures
    {
        /// <summary>True in a run (pause): numbers of the current hero level and minute.</summary>
        public readonly bool Live;
        /// <summary>The hero side of the table (reactions and statuses on enemies).</summary>
        public readonly ElementPower Power;
        /// <summary>Run time of the "on you" numbers.</summary>
        public readonly float RunSeconds;
        public readonly float HeroBurningPerSecond;
        public readonly float HeroPoisonedPerSecond;
        public readonly int HeroCurrentPerTick;
        public readonly int HeroExplosionDamage;
        /// <summary>Share of element damage and of Freeze / Stun time the hero takes (1 − elemental protection).</summary>
        public readonly float HeroTakenMultiplier;
        /// <summary>Whether the hero's own puddles hurt him (22.4e, <c>ReactionConfig.ownSurfacesHurtHero</c>).</summary>
        public readonly bool OwnPuddlesHurtHero;
        public readonly HeroStatusConfig HeroConfig;
        /// <summary>The map boss's moment and the enemy damage then: where the "on you" numbers stop growing.</summary>
        public readonly float BossSeconds;
        public readonly float EnemyFactorAtBoss;

        private ReactionCodexFigures(bool live, ElementPower power, float runSeconds, float burning, float poisoned,
            int current, int explosion, float taken, bool ownPuddlesHurtHero, HeroStatusConfig heroConfig,
            float bossSeconds, float bossFactor)
        {
            Live = live;
            Power = power ?? ElementPower.Default;
            RunSeconds = Mathf.Max(0f, runSeconds);
            HeroBurningPerSecond = burning;
            HeroPoisonedPerSecond = poisoned;
            HeroCurrentPerTick = current;
            HeroExplosionDamage = explosion;
            HeroTakenMultiplier = Mathf.Max(0f, taken);
            OwnPuddlesHurtHero = ownPuddlesHurtHero;
            HeroConfig = heroConfig != null ? heroConfig : HeroStatusConfig.Default;
            BossSeconds = Mathf.Max(0f, bossSeconds);
            EnemyFactorAtBoss = Mathf.Max(0f, bossFactor);
        }

        /// <summary>Elemental protection of the hero: the share of element damage he does not take.</summary>
        public float HeroProtection => 1f - Mathf.Clamp01(HeroTakenMultiplier);

        /// <summary>The menu: hero level 1 without bonuses, run time 0:00 of the default map, no protection.</summary>
        public static ReactionCodexFigures AtRunStart() =>
            At(ElementPower.Default, 0f, RunScheduleProvider.LoadDefault(), HeroStatusConfig.Default, 1f,
                ReactionConfig.Default.ownSurfacesHurtHero, live: false);

        /// <summary>
        /// The pause: the run's table and the hero's own numbers now. Without a hero (tests) the "on you" numbers come
        /// from the defaults at the run time of <paramref name="scaling"/>.
        /// </summary>
        public static ReactionCodexFigures InRun(ElementPower power, HeroElementStatus hero, EnemyScaling scaling)
        {
            float seconds = scaling != null ? scaling.Seconds : 0f;
            RunScheduleConfig schedule = scaling != null ? scaling.Schedule : RunScheduleProvider.LoadDefault();
            if (hero == null || !hero.Enabled)
            {
                return At(power, seconds, schedule, HeroStatusConfig.Default, 1f,
                    ReactionConfig.Default.ownSurfacesHurtHero, live: true);
            }
            BossMoment(schedule, out float bossSeconds, out float bossFactor);
            return new ReactionCodexFigures(true, power, seconds, hero.BurningPerSecond, hero.PoisonedPerSecond,
                hero.CurrentPerTick, hero.ExplosionDamage, hero.TakenMultiplier, hero.Hurts(ElementOwner.Hero),
                hero.Config, bossSeconds, bossFactor);
        }

        /// <summary>
        /// Numbers at a given run time: the enemy damage of <paramref name="schedule"/> then × the share the hero takes,
        /// by the same rule as <see cref="HeroElementStatus"/>.
        /// </summary>
        public static ReactionCodexFigures At(ElementPower power, float runSeconds, RunScheduleConfig schedule,
            HeroStatusConfig heroConfig, float takenMultiplier, bool ownPuddlesHurtHero, bool live)
        {
            heroConfig = heroConfig != null ? heroConfig : HeroStatusConfig.Default;
            float factor = schedule != null ? Mathf.Max(0f, schedule.EvaluateDamage(Mathf.Max(0f, runSeconds))) : 1f;
            BossMoment(schedule, out float bossSeconds, out float bossFactor);
            return new ReactionCodexFigures(live, power, runSeconds,
                HeroElementStatus.HealthDamage(heroConfig.burningPerSecond, factor, takenMultiplier),
                HeroElementStatus.HealthDamage(heroConfig.poisonedPerSecond, factor, takenMultiplier),
                HeroElementStatus.RoundDamage(HeroElementStatus.HealthDamage(heroConfig.currentPerTick, factor, takenMultiplier)),
                HeroElementStatus.RoundDamage(HeroElementStatus.HealthDamage(heroConfig.explosionDamage, factor, takenMultiplier)),
                takenMultiplier, ownPuddlesHurtHero, heroConfig, bossSeconds, bossFactor);
        }

        private static void BossMoment(RunScheduleConfig schedule, out float seconds, out float factor)
        {
            seconds = schedule != null ? schedule.bossTimeSeconds : 0f;
            factor = schedule != null ? Mathf.Max(0f, schedule.EvaluateDamage(seconds)) : 1f;
        }
    }
}

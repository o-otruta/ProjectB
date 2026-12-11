using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Player;
using UnityEngine;
using VContainer;

namespace ProjectB.Elements
{
    /// <summary>
    /// Plan 22.4a: how hard puddles, statuses and reactions hit, from one table (<see cref="ElementPowerConfig"/>).
    /// A puddle or a status does not remember the hit that made it, as in Divinity: Original Sin 2. Power is the
    /// number of its kind times the owner's factor:
    /// <list type="bullet">
    /// <item>hero — (1 + growth × (hero level − 1)) × <see cref="HeroRuntimeStats.AbilityDamageMultiplier"/> ×
    /// <see cref="HeroRuntimeStats.ElementalDamageMultiplier"/>, read when the effect lands, so a puddle made at
    /// level 1 burns an enemy at level 11 one and a half times as hard;</item>
    /// <item>enemy — the run schedule's enemy damage at <see cref="EnemyScaling.Seconds"/>.</item>
    /// </list>
    /// Hit reactions (Thermal Shock, Shatter, the Wet bonus) still multiply the hit itself and do not come here.
    /// The attract fight, Visual Benchmark and the DEV menu pin the hero level (<see cref="PinHeroLevel"/>).
    /// No allocations.
    /// </summary>
    public sealed class ElementPower
    {
        private readonly ElementPowerConfig config;
        private readonly ReactionConfig reactionConfig;
        private readonly HeroRuntimeStats stats;
        private readonly HeroExperience experience;
        private readonly EnemyScaling scaling;
        private readonly bool isDefault;
        private int pinnedLevel;
        private float cachedEnemySeconds = float.NaN;
        private float cachedEnemyFactor = 1f;

        private static ElementPower fallback;

        /// <summary>The table alone: hero level 1, no bonuses, enemy factor 1 (tests and enemies outside a run).</summary>
        public static ElementPower Default => fallback ??= new ElementPower(null, null, null, null, null, true);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState() => fallback = null;

        [Inject]
        public ElementPower(ElementPowerConfig config, ReactionConfig reactionConfig, HeroRuntimeStats stats,
            HeroExperience experience, EnemyScaling scaling)
            : this(config, reactionConfig, stats, experience, scaling, false)
        {
        }

        private ElementPower(ElementPowerConfig config, ReactionConfig reactionConfig, HeroRuntimeStats stats,
            HeroExperience experience, EnemyScaling scaling, bool isDefault)
        {
            this.config = config;
            this.reactionConfig = reactionConfig;
            this.stats = stats;
            this.experience = experience;
            this.scaling = scaling;
            this.isDefault = isDefault;
        }

        private ElementPowerConfig Config => config != null ? config : ElementPowerConfig.Default;
        private ReactionConfig Reactions => reactionConfig != null ? reactionConfig : ReactionConfig.Default;

        /// <summary>The pinned hero level, or 0 when the level follows the hero.</summary>
        public int PinnedHeroLevel => pinnedLevel;

        /// <summary>The hero level the table uses now: the pinned one, else the hero's, else 1.</summary>
        public int HeroLevel
        {
            get
            {
                if (pinnedLevel > 0) return pinnedLevel;
                return experience != null ? Mathf.Max(1, experience.CurrentLevel) : 1;
            }
        }

        /// <summary>
        /// Fixes the hero level of the table (attract fight, Visual Benchmark, DEV menu); 0 or less follows the hero
        /// again. Ignored on <see cref="Default"/>, which is shared.
        /// </summary>
        public void PinHeroLevel(int level)
        {
            if (isDefault) return;
            pinnedLevel = Mathf.Max(0, level);
        }

        /// <summary>The level part of the hero factor: 1 + growth × (level − 1).</summary>
        public float LevelFactor(int level) =>
            1f + Mathf.Max(0f, Config.growthPerHeroLevel) * (Mathf.Max(1, level) - 1);

        /// <summary>What the table is multiplied by for this side now.</summary>
        public float Factor(ElementOwner owner)
        {
            if (owner == ElementOwner.Enemy) return EnemyFactor();
            float factor = LevelFactor(HeroLevel);
            if (stats != null) factor *= stats.AbilityDamageMultiplier * stats.ElementalDamageMultiplier;
            return Mathf.Max(0f, factor);
        }

        /// <summary>Damage per second of the Burning or Poisoned an element lights; 0 for statuses without damage.</summary>
        public float StatusDps(Element element, ElementOwner owner) => element switch
        {
            Element.Fire => BurningPerSecond(owner),
            Element.Poison => PoisonedPerSecond(owner),
            _ => 0f
        };

        public float BurningPerSecond(ElementOwner owner) => Mathf.Max(0f, Config.burningPerSecond) * Factor(owner);

        public float PoisonedPerSecond(ElementOwner owner) => Mathf.Max(0f, Config.poisonedPerSecond) * Factor(owner);

        public float CurrentPerSecond(ElementOwner owner) => Mathf.Max(0f, Config.currentPerSecond) * Factor(owner);

        /// <summary>Lightning damage of water or steam under current on each surface tick; at least 1 when it has power.</summary>
        public int CurrentPerTick(ElementOwner owner)
        {
            float raw = CurrentPerSecond(owner) * Mathf.Max(0.05f, Reactions.surfaceTickInterval);
            return raw > 0f ? Mathf.Max(1, Mathf.RoundToInt(raw)) : 0;
        }

        /// <summary>Damage of one Explosion hit (once per enemy per front); at least 1 when it has power.</summary>
        public int ExplosionDamage(ElementOwner owner)
        {
            float raw = Mathf.Max(0f, Config.explosionDamage) * Factor(owner);
            return raw > 0f ? Mathf.Max(1, Mathf.RoundToInt(raw)) : 0;
        }

        /// <summary>
        /// Damage per second a surface deals while standing in it: fire and poison through their status, current
        /// directly; 0 for water, ice, tar and steam.
        /// </summary>
        public float SurfacePerSecond(SurfaceType type, ElementOwner owner) => type switch
        {
            SurfaceType.Fire => BurningPerSecond(owner),
            SurfaceType.Poison => PoisonedPerSecond(owner),
            SurfaceType.ElectrifiedWater => CurrentPerSecond(owner),
            _ => 0f
        };

        private float EnemyFactor()
        {
            if (scaling == null) return 1f;
            float seconds = scaling.Seconds;
            // The schedule curve is evaluated once per run second value, not on every query of a crowded frame.
            if (seconds != cachedEnemySeconds)
            {
                cachedEnemySeconds = seconds;
                RunScheduleConfig schedule = scaling.Schedule;
                cachedEnemyFactor = schedule != null ? Mathf.Max(0f, schedule.EvaluateDamage(seconds)) : 1f;
            }
            return cachedEnemyFactor;
        }
    }
}

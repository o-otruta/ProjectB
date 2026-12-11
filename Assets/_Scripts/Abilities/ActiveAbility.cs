using UnityEngine;
using ProjectB.Visuals;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.Player;

namespace ProjectB.Abilities
{
    public abstract class ActiveAbility : AbilityBase
    {
        public const int OVERDRIVE_LEVEL_INTERVAL = 10;

        public ActiveAbilityData ActiveData => Data as ActiveAbilityData;
        protected HeroRuntimeStats runtimeStats;
        protected GameEventBus eventBus;
        protected HeroAbilities heroAbilities;
        protected RunStatistics runStatistics;
        protected GroundFxSystem groundFx;
        private AbilityVisualConfig visualConfig;
        private float nextActivationTime;
        private float cooldownDuration;
        protected AbilityVisualConfig VisualConfig => visualConfig != null ? visualConfig : AbilityVisualConfig.Default;

        internal void SetVisualConfig(AbilityVisualConfig config) => visualConfig = config;

        public void SetGroundFx(GroundFxSystem system) => groundFx = system;
        protected string cachedAbilityId;

        /// <summary>Sprint 21.7c: the run's element system — surfaces, clouds and reactions. Null outside a run.</summary>
        protected ElementalSystem elemental;
        public void SetElementalSystem(ElementalSystem system) => elemental = system;
        protected SurfaceSystem Surfaces => elemental?.Surfaces;

        /// <summary>Sprint 21.7: element of this ability's hits (<see cref="AbilityData.element"/>).</summary>
        public Element Element => Data != null ? Data.element : Element.None;

        /// <summary>
        /// Sprint 21.7: this ability as an element source. Escalation (second Chill → Freeze, second Shock → Stun)
        /// needs hits from two different sources.
        /// </summary>
        public int ElementSourceId { get; private set; } = ElementSource.FromId(null);

        public int OverdriveTier { get; private set; }
        public float OverdriveSizeMultiplier { get; private set; } = 1f;
        public float VisualScaleMultiplier => VisualConfig.EvaluateScale(OverdriveSizeMultiplier);
        public float OverdriveDamageMultiplier { get; private set; } = 1f;
        public virtual AbilityReadout Readout => default;
        public float CooldownRemainingFraction => cooldownDuration > 0f
            ? Mathf.Clamp01((nextActivationTime - Time.time) / cooldownDuration)
            : 0f;

        protected bool IsCooldownReady => Time.time >= nextActivationTime;

        public static int CalculateOverdriveTier(int level)
        {
            return level >= OVERDRIVE_LEVEL_INTERVAL ? level / OVERDRIVE_LEVEL_INTERVAL : 0;
        }

        public static string GetOverdriveTierLabel(int tier)
        {
            return tier switch
            {
                <= 0 => string.Empty,
                1 => "OVERDRIVE!",
                2 => "AWAKENED!",
                3 => "MYTHIC!",
                _ => $"MYTHIC +{tier - 2}!"
            };
        }

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);
            cachedAbilityId = data != null ? data.id : string.Empty;
            ElementSourceId = ElementSource.FromId(cachedAbilityId);
            OverdriveTier = 0;
            OverdriveSizeMultiplier = 1f;
            OverdriveDamageMultiplier = 1f;
            nextActivationTime = 0f;
            cooldownDuration = 0f;
        }

        public void SetRuntimeStats(HeroRuntimeStats stats)
        {
            runtimeStats = stats;
        }

        public void SetEventBus(GameEventBus bus)
        {
            eventBus = bus;
        }

        public void SetHeroAbilities(HeroAbilities abilities)
        {
            heroAbilities = abilities;
        }

        public void SetRunStatistics(RunStatistics stats)
        {
            runStatistics = stats;
        }

        public override void IncrementLevel()
        {
            base.IncrementLevel();

            int targetTier = CalculateOverdriveTier(Level);
            while (OverdriveTier < targetTier)
            {
                OverdriveTier++;
                if (OverdriveTier == 1)
                {
                    OverdriveSizeMultiplier = 1.15f;
                }
                else if (OverdriveTier == 2)
                {
                    OverdriveSizeMultiplier = 1.25f;
                }
                else
                {
                    OverdriveDamageMultiplier += 0.25f;
                }

                OnOverdriveTierReached(OverdriveTier);
                string abilityName = Data != null && !string.IsNullOrEmpty(Data.abilityName) ? Data.abilityName : name;
                eventBus?.Publish(new AbilityOverdriveEvent(
                    cachedAbilityId,
                    abilityName,
                    Level,
                    OverdriveTier,
                    GetOverdriveTierLabel(OverdriveTier)));
            }
        }

        protected virtual void OnOverdriveTierReached(int tier)
        {
        }

        public virtual void PrewarmPools(int count = 0)
        {
        }

        public virtual void SimulateFrameTick()
        {
        }

        protected void StartCooldown(float duration)
        {
            nextActivationTime = Time.time + duration;
            cooldownDuration = duration;
        }

        protected void DelayActivationRetry(float delay)
        {
            nextActivationTime = Time.time + delay;
            cooldownDuration = 0f;
        }

        protected float GetScaledDamage(float rawDamage)
        {
            float multiplier = runtimeStats != null ? runtimeStats.AbilityDamageMultiplier : 1f;
            return rawDamage * multiplier * OverdriveDamageMultiplier;
        }

        /// <summary>Global radius/area multiplier (Area Tome, Constellation nodes).</summary>
        public float AreaMultiplier => runtimeStats != null ? runtimeStats.GlobalAreaMultiplier : 1f;

        protected float ScaleArea(float baseRadius) => baseRadius * AreaMultiplier;

        /// <summary>
        /// Sprint 21.7d: a totem (Laser Turret, Shadow Decoy) steps onto a hero puddle near <paramref name="usual"/>, so it can take the
        /// puddle's element; otherwise it stays where it would be. Sprint 21.18: the nearest puddle cell is its near edge, and edge cells dry
        /// and change first, so the totem walks on into the same puddle by up to <see cref="ReactionConfig.totemPuddleInset"/>.
        /// </summary>
        public Vector3 TotemSpot(Vector3 usual)
        {
            SurfaceSystem surfaces = Surfaces;
            if (surfaces == null || surfaces.ActiveCount == 0) return usual;
            if (surfaces.TryGetNewestAt(usual, out _, out ElementOwner under) && under == ElementOwner.Hero) return usual;
            ReactionConfig config = elemental.ReactionConfig;
            if (!surfaces.TryFindNearest(usual, config.totemPuddleSearchRadius, ElementOwner.Hero, out var puddle)) return usual;

            Vector3 spot = puddle.Center;
            Vector3 inward = puddle.Center - usual;
            inward.y = 0f;
            if (inward.sqrMagnitude > 0.0001f)
            {
                inward.Normalize();
                int steps = Mathf.FloorToInt(config.totemPuddleInset / SurfaceCellMap.CellSize);
                for (int i = 1; i <= steps; i++)
                {
                    Vector3 next = puddle.Center + inward * (i * SurfaceCellMap.CellSize);
                    if (!surfaces.TryGetNewestAt(next, out SurfaceType type, out ElementOwner owner)
                        || type != puddle.Type || owner != ElementOwner.Hero) break;
                    spot = next;
                }
            }
            spot.y = usual.y;
            return spot;
        }

        protected float GetEffectiveCooldown(float baseCooldown, float minCooldown = 0.1f)
        {
            return runtimeStats != null
                ? runtimeStats.GetEffectiveCooldown(baseCooldown, minCooldown)
                : Mathf.Max(minCooldown, baseCooldown);
        }

        protected int RollScaledDamage(float rawDamage, out bool isCrit)
        {
            float scaled = GetScaledDamage(rawDamage);
            if (runtimeStats != null)
            {
                return runtimeStats.RollDamage(scaled, out isCrit);
            }

            isCrit = false;
            return scaled > 0f ? Mathf.Max(1, Mathf.RoundToInt(scaled)) : 0;
        }

        protected void DealDamage(
            IDamageable target,
            int damage,
            bool isCrit,
            string sourceIdOverride = null,
            bool isAoE = false,
            Vector3? sourcePosition = null,
            float? knockbackScale = null,
            Element? element = null,
            HitTraits traits = HitTraits.None)
        {
            if (target == null || target.IsDead || damage <= 0) return;

            if (target is EnemyBase enemy)
            {
                Vector3 origin = sourcePosition ?? transform.position;
                int dealt = enemy.TakeDamageFrom(damage, isCrit, origin, isAoE, knockbackScale,
                    element: element ?? Element, elementSource: ElementSourceId, traits: traits);
                string sourceId = !string.IsNullOrEmpty(sourceIdOverride) ? sourceIdOverride : cachedAbilityId;
                if (!string.IsNullOrEmpty(sourceId) && dealt > 0)
                {
                    runStatistics?.RecordDamage(sourceId, dealt);
                }
            }
            else
            {
                target.TakeDamage(damage);
            }
        }
    }
}

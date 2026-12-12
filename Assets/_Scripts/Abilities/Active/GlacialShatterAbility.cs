using UnityEngine;
using ProjectB.Visuals;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Elements;
using ProjectB.Enemies;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Glacial Shatter (Rare, frost): an expanding wave counts as double frost and freezes normal enemies at once
    /// (elites are only chilled, bosses stagger). It turns fire into steam, freezes water and leaves a ring of ice
    /// round the hero (22.4f: not under him, his own ice chills him). A moment later a second wave of shards strikes every enemy that is still frozen with a physical hit:
    /// the general Shatter reaction (Sprint 21.7d) — the ability shows the reaction on its own.
    /// </summary>
    public class GlacialShatterAbility : ActiveAbility
    {
        private float FireInterval => GetEffectiveCooldown(currentCooldown, 1.0f);
        public override AbilityReadout Readout =>
            new AbilityReadout(GetScaledDamage(currentDamage), FireInterval, radius: EffectiveRadius);

        public const int MAX_TRACKED = 64;
        private const int MAX_SHATTER_VFX_PER_WAVE = 8;
        private const float WAVE_ANIM_DURATION = 0.35f;

        private GlacialShatterAbilityData GlacialData => Data as GlacialShatterAbilityData;

        private readonly Collider[] hitBuffer = new Collider[128];
        private readonly EnemyBase[] frozenTargets = new EnemyBase[MAX_TRACKED];
        private int frozenCount;
        private float shatterTimer = -1f;

        private float currentDamage;
        private float currentCooldown;
        private float currentRadius;
        private float currentIceDuration;

        private int waveHandle;

        public int FrozenTrackedCount => frozenCount;
        public bool HasPendingShatter => shatterTimer >= 0f;
        public float EffectiveRadius => ScaleArea(currentRadius);
        public float CurrentIceDuration => currentIceDuration;

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);
            var d = GlacialData;
            if (d != null)
            {
                currentDamage = d.baseDamage;
                currentCooldown = d.baseCooldown;
                currentRadius = d.waveRadius;
                currentIceDuration = d.iceDuration;
            }
        }

        private void OnDisable() => groundFx?.Release(ref waveHandle);

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Damage: currentDamage += value; break;
                case ModifierType.Cooldown: currentCooldown = Mathf.Max(1.0f, currentCooldown - value); break;
                case ModifierType.Radius:
                case ModifierType.Area: currentRadius += value; break;
                case ModifierType.Duration: currentIceDuration += value; break;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1) currentRadius *= 1.2f;
            else if (tier == 2)
            {
                currentIceDuration *= 1.25f;
                currentCooldown = Mathf.Max(1.0f, currentCooldown * 0.85f);
            }
        }

        public override void SimulateFrameTick()
        {
            Update();
        }

        private void Update()
        {
            if (Data == null || Time.deltaTime <= 0f) return;

            StepShatter(Time.deltaTime);

            if (IsCooldownReady)
            {
                TriggerFreezeWave();
                StartCooldown(FireInterval);
            }
        }

        /// <summary>Releases the frost wave. Returns enemies frozen.</summary>
        public int TriggerFreezeWave()
        {
            var d = GlacialData;
            if (d == null) return 0;

            float radius = EffectiveRadius;
            Vector3 center = transform.position;
            int found = Physics.OverlapSphereNonAlloc(center, radius, hitBuffer, d.targetLayer);
            frozenCount = 0;
            for (int i = 0; i < found; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null || !col.TryGetComponent<IDamageable>(out var damageable) || damageable.IsDead) continue;

                int dmg = RollScaledDamage(currentDamage, out bool isCrit);
                // Double frost: freezes at once, without the usual second frost from another ability.
                DealDamage(damageable, dmg, isCrit, isAoE: true, knockbackScale: ProjectB.Data.HitFeelConfig.Default.blastScale,
                    traits: HitTraits.DoubleFrost);

                if (col.TryGetComponent<EnemyBase>(out var enemy) && !enemy.IsDead && enemy.IsFrozen &&
                    frozenCount < MAX_TRACKED)
                {
                    frozenTargets[frozenCount++] = enemy;
                }
            }

            LeaveIce(center, radius);
            shatterTimer = frozenCount > 0 ? d.shatterDelay : -1f;

            groundFx?.Release(ref waveHandle);
            waveHandle = groundFx?.SpawnWave(transform.position, radius, GroundFxPalette.Ice,
                WAVE_ANIM_DURATION, transform) ?? 0;

            eventBus?.Publish(new AbilityVfxEvent(AbilityVfxType.GlacialFreeze, transform.position, radius));
            return frozenCount;
        }

        public void StepShatter(float dt)
        {
            if (shatterTimer < 0f) return;
            shatterTimer -= dt;
            if (shatterTimer <= 0f)
            {
                ShatterFrozen();
            }
        }

        /// <summary>
        /// Sprint 21.7d: the wave touches every surface in its radius with frost (fire → steam, water → ice), then
        /// leaves ice round the hero. Fire there puts that ice out instead. 22.4f: the ice shape is a ring
        /// (<see cref="SurfaceShape.innerRadius"/>), the ground under the hero stays bare.
        /// </summary>
        private void LeaveIce(Vector3 center, float radius)
        {
            var d = GlacialData;
            SurfaceSystem surfaces = Surfaces;
            if (surfaces == null || d == null) return;
            surfaces.Touch(Element.Frost, center, radius, ElementOwner.Hero);
            float iceRadius = radius * d.iceRadiusFactor;
            if (iceRadius > 0f && currentIceDuration > 0f)
            {
                // Sprint 21.18: patches round the hero; a wider wave leaves more patches, not one sheet.
                float growth = d.waveRadius > 0f ? radius / d.waveRadius : AreaMultiplier;
                SurfaceShape shape = d.iceShape.GrownFor(iceRadius, growth, out float reach);
                surfaces.Create(SurfaceType.Ice, center, reach, in shape, currentIceDuration, ElementOwner.Hero,
                    cachedAbilityId);
            }
        }

        /// <summary>
        /// The second wave: a physical hit on every tracked enemy that is still frozen — the general Shatter reaction
        /// breaks the ice, multiplies the hit and throws ice shards at neighbours. Returns enemies shattered.
        /// </summary>
        public int ShatterFrozen()
        {
            var d = GlacialData;
            shatterTimer = -1f;
            if (d == null) return 0;

            int shattered = 0;
            int vfxBudget = MAX_SHATTER_VFX_PER_WAVE;
            for (int i = 0; i < frozenCount; i++)
            {
                EnemyBase enemy = frozenTargets[i];
                frozenTargets[i] = null;
                if (enemy == null || enemy.IsDead || !enemy.IsFrozen) continue;

                Vector3 pos = enemy.transform.position;
                int dmg = RollScaledDamage(currentDamage, out bool isCrit);
                DealDamage(enemy, dmg, isCrit, isAoE: true, sourcePosition: pos,
                    knockbackScale: ProjectB.Data.HitFeelConfig.Default.blastScale, element: Element.None);
                shattered++;

                if (vfxBudget-- > 0)
                {
                    eventBus?.Publish(new AbilityVfxEvent(AbilityVfxType.GlacialShatter, pos, 1.8f));
                }
            }

            frozenCount = 0;
            return shattered;
        }
    }
}

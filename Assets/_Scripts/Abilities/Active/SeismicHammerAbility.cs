using UnityEngine;
using ProjectB.Visuals;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Elements;
using ProjectB.Enemies;

namespace ProjectB.Abilities
{
    public class SeismicHammerAbility : ActiveAbility
    {
        private float FireInterval => GetEffectiveCooldown(currentCooldown, 0.8f);
        public override AbilityReadout Readout =>
            new AbilityReadout(GetScaledDamage(currentDamage), FireInterval, radius: EffectiveRadius);

        private SeismicHammerAbilityData HammerData => Data as SeismicHammerAbilityData;

        private const float WAVE_ANIM_DURATION = 0.28f;
        private readonly Collider[] hitBuffer = new Collider[128];

        public override void SimulateFrameTick()
        {
            Update();
        }

        private float currentDamage;
        private float currentCooldown;
        private float currentRadius;
        public float EffectiveRadius => ScaleArea(currentRadius);
        private float currentSlowFactor;
        private float currentSlowDuration;

        private int waveHandle;

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);

            if (HammerData != null)
            {
                currentDamage = HammerData.baseDamage;
                currentCooldown = HammerData.baseCooldown;
                currentRadius = HammerData.slamRadius;
                currentSlowFactor = HammerData.slowFactor;
                currentSlowDuration = HammerData.slowDuration;
            }

        }

        private void OnDisable() => groundFx?.Release(ref waveHandle);

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Damage:
                    currentDamage += value;
                    break;
                case ModifierType.Radius:
                case ModifierType.Area:
                    currentRadius += value;
                    break;
                case ModifierType.Cooldown:
                    currentCooldown = Mathf.Max(0.8f, currentCooldown - value);
                    break;
                case ModifierType.Duration:
                    currentSlowDuration += value;
                    break;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1)
            {
                currentRadius *= 1.2f;
            }
            else if (tier == 2)
            {
                currentCooldown = Mathf.Max(0.8f, currentCooldown * 0.8f);
                currentRadius *= 1.15f;
            }
        }

        private void Update()
        {
            if (Data == null || Time.deltaTime <= 0f) return;

            if (IsCooldownReady)
            {
                TriggerSlam();
                StartCooldown(FireInterval);
            }
        }

        public int TriggerSlam()
        {
            if (HammerData == null) return 0;

            int found = Physics.OverlapSphereNonAlloc(transform.position, EffectiveRadius, hitBuffer, HammerData.targetLayer);
            int enemiesHit = 0;
            LastSlippedCount = 0;
            SurfaceSystem surfaces = Surfaces != null && Surfaces.CountOf(SurfaceType.Ice) > 0 ? Surfaces : null;

            for (int i = 0; i < found; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null) continue;

                if (col.TryGetComponent<IDamageable>(out var damageable) && !damageable.IsDead)
                {
                    int dmg = RollScaledDamage(currentDamage, out bool isCrit);
                    DealDamage(damageable, dmg, isCrit, isAoE: true, knockbackScale: ProjectB.Data.HitFeelConfig.Default.blastScale);
                    enemiesHit++;

                    // Sprint 21.7d: the quake knocks enemies standing on ice off their feet.
                    if (surfaces != null && HammerData.iceSlipDuration > 0f && damageable is EnemyBase enemy && !enemy.IsDead &&
                        surfaces.HasSurfaceAt(enemy.transform.position, SurfaceType.Ice) && enemy.TrySlip(HammerData.iceSlipDuration))
                    {
                        LastSlippedCount++;
                    }
                }

                if (col.TryGetComponent<ISlowable>(out var slowable))
                {
                    slowable.ApplySlow(currentSlowFactor, currentSlowDuration);
                }
            }

            groundFx?.Release(ref waveHandle);
            waveHandle = groundFx?.SpawnWave(transform.position, EffectiveRadius, GroundFxPalette.Earth,
                WAVE_ANIM_DURATION, transform) ?? 0;

            eventBus?.Publish(new SeismicSlamEvent(transform.position, EffectiveRadius));
            return enemiesHit;
        }

        /// <summary>Enemies the last slam knocked down on ice.</summary>
        public int LastSlippedCount { get; private set; }
    }
}

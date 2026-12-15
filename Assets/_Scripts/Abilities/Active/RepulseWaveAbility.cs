using System.Collections.Generic;
using ProjectB.Enemies;
using UnityEngine;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Repulse Wave (21.20f): every few seconds a dome expands from the hero and throws every enemy inside it out to
    /// its edge, clearing the circle. No damage; cards add radius, cut the cooldown and add a short slow after the
    /// push. Bosses, mini-bosses and a charging orc are not pushed.
    /// </summary>
    public sealed class RepulseWaveAbility : ActiveAbility
    {
        private static readonly int FadeId = Shader.PropertyToID("_Fade");

        private readonly Collider[] hitBuffer = new Collider[512];
        private readonly HashSet<EnemyBase> pushed = new(300);

        private RepulseWaveAbilityData WaveData => (RepulseWaveAbilityData)Data;
        private float Radius => ScaleArea(currentRadius) * OverdriveSizeMultiplier;
        private float Interval => GetEffectiveCooldown(currentCooldown, WaveData.minCooldown);

        public override AbilityReadout Readout => new AbilityReadout(null, Interval, radius: Radius);

        private float currentCooldown;
        private float currentRadius;
        private float currentSlow;
        private Renderer waveRenderer;
        private MaterialPropertyBlock waveProperties;
        private Vector3 waveCenter;
        private float waveRadius;
        private float waveAge;

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);
            currentCooldown = WaveData.baseCooldown;
            currentRadius = WaveData.radius;
            currentSlow = 0f;

            if (WaveData.wavePrefab == null) return;
            waveRenderer = Instantiate(WaveData.wavePrefab, transform, false).GetComponentInChildren<Renderer>();
            waveProperties = new MaterialPropertyBlock();
            waveRenderer.enabled = false;
        }

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Cooldown:
                    currentCooldown = Mathf.Max(WaveData.minCooldown, currentCooldown - value);
                    break;
                case ModifierType.Radius:
                    currentRadius += value;
                    break;
                case ModifierType.SlowAmount:
                    currentSlow = Mathf.Clamp(currentSlow + value, 0f, WaveData.maxSlow);
                    break;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier <= 2)
                currentCooldown = Mathf.Max(WaveData.minCooldown, currentCooldown * WaveData.overdriveCooldownFactor);
        }

        public override void SimulateFrameTick() => Update();

        private void Update()
        {
            if (Data == null || Time.deltaTime <= 0f) return;
            if (waveRenderer != null && waveRenderer.enabled) AdvanceVisual(Time.deltaTime);
            if (!IsCooldownReady) return;

            if (Cast() > 0) StartCooldown(Interval);
            else DelayActivationRetry(0.2f);
        }

        public int Cast()
        {
            Vector3 center = transform.position;
            float radius = Radius;
            float radiusSquared = radius * radius;
            int affected = 0;

            var enemies = heroAbilities?.EnemyRegistry;
            if (enemies != null)
            {
                foreach (EnemyBase enemy in enemies)
                    if (Push(enemy, center, radius, radiusSquared)) affected++;
            }
            else
            {
                int count = Physics.OverlapSphereNonAlloc(center, radius, hitBuffer, WaveData.targetLayer);
                pushed.Clear();
                for (int i = 0; i < count; i++)
                {
                    if (hitBuffer[i].TryGetComponent(out EnemyBase enemy) && pushed.Add(enemy) &&
                        Push(enemy, center, radius, radiusSquared))
                        affected++;
                }
                pushed.Clear();
            }

            if (affected > 0 && waveRenderer != null)
            {
                waveCenter = new Vector3(center.x, WaveData.visualGroundOffset, center.z);
                waveRadius = radius;
                waveAge = 0f;
                waveRenderer.enabled = true;
                AdvanceVisual(0f);
            }

            return affected;
        }

        /// <summary>Throws an enemy inside the circle out to its edge, riding the wave front.</summary>
        private bool Push(EnemyBase enemy, Vector3 center, float radius, float radiusSquared)
        {
            if (enemy == null || enemy.IsDead || !enemy.isActiveAndEnabled ||
                (WaveData.targetLayer.value & (1 << enemy.gameObject.layer)) == 0) return false;

            Vector3 delta = enemy.transform.position - center;
            delta.y = 0f;
            float distanceSquared = delta.sqrMagnitude;
            if (distanceSquared > radiusSquared) return false;
            float push = radius + WaveData.edgeMargin - Mathf.Sqrt(distanceSquared);
            if (!enemy.PushAway(center, push, WaveData.waveDuration, transform.forward)) return false;

            if (currentSlow > 0f)
                enemy.ApplySlow(1f - currentSlow, WaveData.slowDuration);
            return true;
        }

        private void AdvanceVisual(float dt)
        {
            waveAge += dt;
            float progress = Mathf.Clamp01(waveAge / WaveData.waveDuration);
            if (progress >= 1f)
            {
                waveRenderer.enabled = false;
                return;
            }

            float grow = Mathf.Lerp(0.07f, 1f, 1f - (1f - progress) * (1f - progress));
            float size = waveRadius * grow;
            Transform visual = waveRenderer.transform;
            visual.position = waveCenter;
            visual.localScale = new Vector3(size, size * WaveData.waveHeightScale, size);
            waveProperties.SetFloat(FadeId, 1f - progress * progress);
            waveRenderer.SetPropertyBlock(waveProperties);
        }

        private void OnDisable()
        {
            if (waveRenderer != null) waveRenderer.enabled = false;
        }
    }
}

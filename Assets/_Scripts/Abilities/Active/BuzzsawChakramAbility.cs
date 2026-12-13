using System.Collections.Generic;
using UnityEngine;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Elements;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Buzzsaw Chakram (Rare): fires ricocheting voxel discs that bounce between enemies.
    /// </summary>
    public class BuzzsawChakramAbility : ActiveAbility
    {
        private const float MinCooldown = 0.35f;
        private float FireInterval => GetEffectiveCooldown(currentCooldown, MinCooldown);
        public override AbilityReadout Readout =>
            new AbilityReadout(GetScaledDamage(currentDamage), FireInterval, currentDiscCount, HitRadius);

        private BuzzsawChakramAbilityData ChakramData => Data as BuzzsawChakramAbilityData;

        private readonly Collider[] hitBuffer = new Collider[96];
        private readonly List<Transform> targetBuffer = new List<Transform>(8);
        private AbilityPool<ChakramDisc> discPool;
        private Transform discContainer;

        private float currentDamage;
        private float currentCooldown;
        private int currentDiscCount;
        private int currentRicochets;
        private float currentSpeed;
        private float currentRicochetRange;

        public int CurrentRicochets => currentRicochets;
        public int CurrentDiscCount => currentDiscCount;
        public float HitRadius => ChakramData != null ? ChakramData.hitRadius : 0.55f;

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);
            var d = ChakramData;
            if (d != null)
            {
                currentDamage = d.baseDamage;
                currentCooldown = d.baseCooldown;
                currentDiscCount = d.discCount;
                currentRicochets = d.ricochets;
                currentSpeed = d.discSpeed;
                currentRicochetRange = d.ricochetRange;
            }

            discContainer = new GameObject($"Discs_{(d != null ? d.id : "Chakram")}").transform;
            discPool = new AbilityPool<ChakramDisc>(CreateDisc);
            PrewarmPools();
        }

        private ChakramDisc CreateDisc()
        {
            GameObject go;
            var d = ChakramData;
            if (d != null && d.discPrefab != null)
            {
                go = Instantiate(d.discPrefab, discContainer);
            }
            else
            {
                go = new GameObject("ChakramDisc");
                go.transform.SetParent(discContainer, false);
            }
            go.name = "ChakramDisc";
            var disc = go.GetComponent<ChakramDisc>();
            if (disc == null) disc = go.AddComponent<ChakramDisc>();
            disc.PrewarmElementTint();
            return disc;
        }

        public override void PrewarmPools(int count = 0)
        {
            AbilityPool.ReserveTargets(targetBuffer, currentDiscCount, hitBuffer.Length);
            int casts = AbilityPool.OverlappingCasts(ChakramDisc.MaxLifetime, currentCooldown, MinCooldown);
            discPool?.EnsureCapacity(Mathf.Max(count, currentDiscCount * casts));
        }

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Damage: currentDamage += value; break;
                case ModifierType.Cooldown:
                    currentCooldown = Mathf.Max(MinCooldown, currentCooldown - value);
                    PrewarmPools();
                    break;
                case ModifierType.Count:
                    currentDiscCount += Mathf.Max(1, Mathf.RoundToInt(value));
                    PrewarmPools();
                    break;
                case ModifierType.PierceCount: currentRicochets += Mathf.Max(1, Mathf.RoundToInt(value)); break;
                case ModifierType.Speed: currentSpeed += value; break;
                case ModifierType.Radius:
                case ModifierType.Area: currentRicochetRange += value; break;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1)
            {
                currentSpeed *= 1.2f;
                currentRicochetRange *= 1.2f;
            }
            else if (tier == 2)
            {
                currentDiscCount += 1;
                currentRicochets += 1;
                PrewarmPools();
            }
        }

        public override void SimulateFrameTick()
        {
            Update();
        }

        private void Update()
        {
            if (Data == null || Time.deltaTime <= 0f) return;
            if (IsCooldownReady)
            {
                if (Fire() > 0)
                {
                    StartCooldown(FireInterval);
                }
                else
                {
                    DelayActivationRetry(0.2f);
                }
            }
        }

        /// <summary>Launches a volley of discs; returns the number launched.</summary>
        public int Fire()
        {
            var d = ChakramData;
            if (d == null || discPool == null) return 0;

            int found = FindClosestTargets(d.searchRadius, d.targetLayer, currentDiscCount);
            if (found == 0) return 0;

            float damage = GetScaledDamage(currentDamage);
            Vector3 origin = transform.position + Vector3.up * 0.6f;
            for (int i = 0; i < currentDiscCount; i++)
            {
                ChakramDisc disc = discPool.Get();
                if (disc == null) continue;
                disc.Launch(this, discPool, origin, targetBuffer[i % found], damage, currentSpeed, currentRicochets, VisualScaleMultiplier);
                disc.AttachElements(elemental);
            }

            eventBus?.Publish(new AbilitySfxEvent(ProjectB.Data.SfxType.ArrowWhoosh, 0.4f));
            return currentDiscCount;
        }

        /// <summary>Called by a disc when it strikes an enemy. Returns true if the hit was critical.</summary>
        public bool HandleDiscHit(ChakramDisc disc, IDamageable victim, Vector3 hitPosition)
        {
            if (victim == null || victim.IsDead) return false;

            int dmg;
            bool isCrit = false;
            if (runtimeStats != null)
            {
                dmg = runtimeStats.RollDamage(disc.Damage, out isCrit);
            }
            else
            {
                dmg = Mathf.Max(1, Mathf.RoundToInt(disc.Damage));
            }

            DealDamage(victim, dmg, isCrit, null, isAoE: false, sourcePosition: hitPosition - disc.transform.forward,
                element: disc.Element);
            ElementImbue.TouchAtImpact(elemental, disc.Element, hitPosition);
            eventBus?.Publish(new AbilityVfxEvent(AbilityVfxType.ChakramRicochet, hitPosition, 0.6f));
            return isCrit;
        }

        /// <summary>Closest living enemy within ricochet range that this disc has not hit yet.</summary>
        public Transform FindRicochetTarget(Vector3 from, ChakramDisc disc)
        {
            var d = ChakramData;
            if (d == null) return null;

            int found = Physics.OverlapSphereNonAlloc(from, ScaleArea(currentRicochetRange), hitBuffer, d.targetLayer);
            Transform best = null;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < found; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null) continue;
                if (!col.TryGetComponent<IDamageable>(out var dmg) || dmg.IsDead) continue;
                if (!CombatTargetFilter.IsValidAutoAimTarget(col, dmg, d.targetLayer)) continue;
                if (disc != null && disc.HasHit(col.transform)) continue;

                float sqr = (col.transform.position - from).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = col.transform;
                }
            }
            return best;
        }

        private int FindClosestTargets(float radius, LayerMask layer, int max)
        {
            targetBuffer.Clear();
            int found = Physics.OverlapSphereNonAlloc(transform.position, radius, hitBuffer, layer);
            for (int pick = 0; pick < max; pick++)
            {
                Transform best = null;
                float bestSqr = float.MaxValue;
                for (int i = 0; i < found; i++)
                {
                    Collider col = hitBuffer[i];
                    if (col == null) continue;
                    if (col.TryGetComponent<IDamageable>(out var dmg) && !CombatTargetFilter.IsValidAutoAimTarget(col, dmg, layer)) continue;
                    if (targetBuffer.Contains(col.transform)) continue;
                    float sqr = (col.transform.position - transform.position).sqrMagnitude;
                    if (sqr < bestSqr)
                    {
                        bestSqr = sqr;
                        best = col.transform;
                    }
                }
                if (best == null) break;
                targetBuffer.Add(best);
            }
            return targetBuffer.Count;
        }

        private void OnDestroy()
        {
            discPool?.Clear();
            if (discContainer != null)
            {
                if (Application.isPlaying) Destroy(discContainer.gameObject);
                else DestroyImmediate(discContainer.gameObject);
            }
        }
    }
}

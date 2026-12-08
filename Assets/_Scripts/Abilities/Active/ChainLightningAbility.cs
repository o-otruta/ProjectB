using System.Collections.Generic;
using UnityEngine;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.Enemies;

namespace ProjectB.Abilities
{
    public class ChainLightningAbility : ActiveAbility
    {
        private float FireInterval => GetEffectiveCooldown(currentCooldown, 0.25f);
        public override AbilityReadout Readout =>
            new AbilityReadout(GetScaledDamage(currentDamage), FireInterval, currentBounceCount, currentBounceRadius, isBounceCount: true);

        private ChainLightningAbilityData LightningData => Data as ChainLightningAbilityData;

        private float currentDamage;
        private float currentCooldown;
        private int currentBounceCount;
        private float currentSearchRadius;
        private float currentBounceRadius;

        private float boltHideTime;
        private LineRenderer lineRenderer;

        private readonly Collider[] hitBuffer = new Collider[128];
        private readonly List<Transform> chainTargets = new List<Transform>(16);
        private Vector3[] boltPoints = new Vector3[64];

        public override void SimulateFrameTick()
        {
            Update();
        }

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);

            if (LightningData != null)
            {
                currentDamage = LightningData.baseDamage;
                currentCooldown = LightningData.baseCooldown;
                currentBounceCount = Mathf.Max(0, LightningData.bounceCount);
                currentSearchRadius = LightningData.searchRadius;
                currentBounceRadius = LightningData.bounceRadius;
            }

            EnsureLineRenderer();
        }

        private void EnsureLineRenderer()
        {
            if (lineRenderer == null)
            {
                var lrGo = new GameObject("ChainLightning_Bolt");
                lrGo.transform.SetParent(transform, false);
                lineRenderer = lrGo.AddComponent<LineRenderer>();
                lineRenderer.useWorldSpace = true;
                lineRenderer.startWidth = 0.22f * VisualScaleMultiplier;
                lineRenderer.endWidth = 0.12f * VisualScaleMultiplier;
                lineRenderer.numCornerVertices = 2;
                lineRenderer.numCapVertices = 2;
                lineRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lineRenderer.receiveShadows = false;
                lineRenderer.startColor = VisualConfig.lightningStart;
                lineRenderer.endColor = VisualConfig.lightningEnd;

                if (LightningData != null && LightningData.lineMaterial != null)
                {
                    lineRenderer.sharedMaterial = LightningData.lineMaterial;
                }

                lineRenderer.enabled = false;
            }
        }

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Damage:
                    currentDamage += value;
                    break;
                case ModifierType.Count:
                    currentBounceCount = Mathf.Max(0, currentBounceCount + Mathf.RoundToInt(value));
                    break;
                case ModifierType.Cooldown:
                    currentCooldown = Mathf.Max(0.25f, currentCooldown - value);
                    break;
                case ModifierType.Radius:
                    currentSearchRadius += value;
                    currentBounceRadius += value * 0.5f;
                    break;
                case ModifierType.Area:
                    currentBounceRadius += value;
                    break;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1)
            {
                currentSearchRadius *= 1.2f;
                currentBounceRadius *= 1.2f;
                UpdateBoltWidths();
            }
            else if (tier == 2)
            {
                currentBounceCount += 2;
                UpdateBoltWidths();
            }
        }

        private void UpdateBoltWidths()
        {
            if (lineRenderer != null)
            {
                lineRenderer.startWidth = 0.22f * VisualScaleMultiplier;
                lineRenderer.endWidth = 0.12f * VisualScaleMultiplier;
            }
        }

        private void Update()
        {
            if (Data == null || Time.deltaTime <= 0f) return;

            if (boltHideTime > 0f && Time.time >= boltHideTime)
            {
                boltHideTime = 0f;
                if (lineRenderer != null) lineRenderer.enabled = false;
            }

            if (IsCooldownReady)
            {
                TriggerChainCast();
                StartCooldown(FireInterval);
            }
        }

        public int TriggerChainCast()
        {
            if (LightningData == null) return 0;

            chainTargets.Clear();
            LastConductiveJumps = 0;
            LayerMask mask = LightningData.targetLayer;
            Transform firstTarget = FindClosestTarget(transform.position, currentSearchRadius, mask, excludeSelected: false, out IDamageable firstDamageable);
            if (firstTarget == null) return 0;
            chainTargets.Add(firstTarget);
            // Conductivity is read before the strike: a Wet enemy loses Wet when the strike stuns it.
            bool lastConductive = IsConductive(firstTarget);
            StrikeChainTarget(firstTarget, firstDamageable);
            Transform lastTarget = firstTarget;
            int bounces = currentBounceCount;
            bool bonusTaken = false;
            for (int b = 0; b < bounces; b++)
            {
                float radius = lastConductive
                    ? currentBounceRadius * LightningData.conductiveRangeMultiplier
                    : currentBounceRadius;
                Transform nextTarget = FindClosestTarget(lastTarget.position, radius, mask, excludeSelected: true, out IDamageable nextDamageable);
                if (nextTarget == null) break;
                if (lastConductive)
                {
                    LastConductiveJumps++;
                    if (!bonusTaken)
                    {
                        bonusTaken = true;
                        bounces += Mathf.Max(0, LightningData.conductiveExtraTargets);
                    }
                }
                chainTargets.Add(nextTarget);
                lastConductive = IsConductive(nextTarget);
                StrikeChainTarget(nextTarget, nextDamageable);
                lastTarget = nextTarget;
            }

            DrawBoltVisual();
            eventBus?.Publish(new AbilitySfxEvent(SfxType.LightningZap, 0.62f));
            return chainTargets.Count;
        }

        /// <summary>Jumps of the last cast that started from a Wet enemy or from water (tests).</summary>
        public int LastConductiveJumps { get; private set; }

        private void StrikeChainTarget(Transform target, IDamageable damageable)
        {
            int damage = RollScaledDamage(currentDamage, out bool isCrit);
            Vector3 point = target.position;
            DealDamage(damageable, damage, isCrit, isAoE: true);
            // Sprint 21.7d: the strike electrifies water and steam under the enemy.
            if (elemental != null && elemental.HasEnvironment)
            {
                elemental.Surfaces.Touch(Element, point, LightningData.surfaceTouchRadius, ElementOwner.Hero, damage, damage);
            }
        }

        /// <summary>Sprint 21.7d: lightning jumps further from a Wet enemy or one standing in water or steam.</summary>
        private bool IsConductive(Transform target)
        {
            if (target == null) return false;
            if (target.TryGetComponent(out EnemyBase enemy) && enemy.HasStatus(StatusFlags.Wet)) return true;
            Element under = ElementImbue.ElementAt(elemental, target.position);
            return under == Element.Water || under == Element.Lightning;
        }

        private Transform FindClosestTarget(
            Vector3 origin,
            float radius,
            LayerMask mask,
            bool excludeSelected,
            out IDamageable bestDamageable)
        {
            bestDamageable = null;
            int found = Physics.OverlapSphereNonAlloc(origin, radius, hitBuffer, mask);
            if (found == 0) return null;

            Transform best = null;
            float bestSqr = float.MaxValue;

            for (int i = 0; i < found; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null) continue;
                if (!col.TryGetComponent<IDamageable>(out var damageable) ||
                    !CombatTargetFilter.IsValidAutoAimTarget(col, damageable, mask))
                {
                    continue;
                }

                Transform candidate = col.transform;
                if (excludeSelected && ContainsTransform(chainTargets, candidate)) continue;

                float sqr = (candidate.position - origin).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = candidate;
                    bestDamageable = damageable;
                }
            }

            return best;
        }

        private static bool ContainsTransform(List<Transform> list, Transform target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == target) return true;
            }
            return false;
        }

        private void DrawBoltVisual()
        {
            EnsureLineRenderer();
            if (lineRenderer == null || chainTargets.Count == 0) return;

            int totalPoints = 1 + chainTargets.Count * 3;
            if (boltPoints.Length < totalPoints)
            {
                boltPoints = new Vector3[totalPoints];
            }

            Vector3 prev = transform.position + Vector3.up * 0.7f;
            int idx = 0;
            boltPoints[idx++] = prev;

            for (int i = 0; i < chainTargets.Count; i++)
            {
                Vector3 end = chainTargets[i].position + Vector3.up * 0.7f;
                Vector3 delta = end - prev;
                Vector3 side = new Vector3(-delta.z, 0f, delta.x);
                if (side.sqrMagnitude > 0.0001f) side.Normalize();

                float jitterAmp = Mathf.Clamp(delta.magnitude * 0.14f, 0.15f, 0.55f);
                boltPoints[idx++] = Vector3.Lerp(prev, end, 0.33f) + side * Random.Range(-jitterAmp, jitterAmp) + Vector3.up * Random.Range(0.05f, 0.3f);
                boltPoints[idx++] = Vector3.Lerp(prev, end, 0.67f) + side * Random.Range(-jitterAmp, jitterAmp) + Vector3.up * Random.Range(-0.1f, 0.2f);
                boltPoints[idx++] = end;

                prev = end;
            }

            lineRenderer.positionCount = idx;
            for (int i = 0; i < idx; i++)
            {
                lineRenderer.SetPosition(i, boltPoints[i]);
            }

            lineRenderer.enabled = true;
            float duration = LightningData != null ? LightningData.boltVisualDuration : 0.16f;
            boltHideTime = Time.time + Mathf.Max(0.05f, duration);
        }
    }
}

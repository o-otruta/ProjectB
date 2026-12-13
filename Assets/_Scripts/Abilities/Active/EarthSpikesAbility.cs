using UnityEngine;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Enemies;
using ProjectB.Visuals;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Earth Spikes (21.20g): erupts stone spikes beneath up to <see cref="CurrentSpikeCount"/> enemies around the hero,
    /// deals physical AoE damage (shattering frozen targets) and spawns a short <see cref="GroundFxPalette.Earth"/> ring.
    /// Pools expand on LevelUp (<see cref="ApplyModifier"/>, <see cref="PrewarmPools"/>, Overdrive II), never mid-combat.
    /// </summary>
    public class EarthSpikesAbility : ActiveAbility
    {
        public const float MIN_COOLDOWN = 0.6f;
        private const int INITIAL_CAPACITY = 6;
        private const int MAX_CANDIDATES = 64;
        private const int MAX_VFX_PER_BURST = 3;

        private struct SpikeState
        {
            public bool active;
            public Vector3 position;
            public float elapsed;
            public float totalDuration;
            public float eruptDuration;
            public float holdDuration;
            public float undergroundDepth;
            public float yaw;
            public float visualXZScale;
            public float visualYScale;
            public int groundHandle;
        }

        private EarthSpikesAbilityData SpikesData => Data as EarthSpikesAbilityData;

        private float FireInterval => GetEffectiveCooldown(currentCooldown, MIN_COOLDOWN);
        public float EffectiveRadius => ScaleArea(currentRadius);
        public int CurrentSpikeCount => currentSpikeCount;
        public float CurrentDamage => currentDamage;
        public float CurrentCooldown => currentCooldown;
        public int SpikeCapacity => spikes.Length;

        public int ActiveSpikeCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < spikes.Length; i++)
                {
                    if (spikes[i].active) count++;
                }
                return count;
            }
        }

        public override AbilityReadout Readout =>
            new AbilityReadout(GetScaledDamage(currentDamage), FireInterval, currentSpikeCount, EffectiveRadius);

        private readonly Collider[] hitBuffer = new Collider[128];
        private readonly Vector3[] candidatePositions = new Vector3[MAX_CANDIDATES];
        private readonly float[] candidateDistSqr = new float[MAX_CANDIDATES];
        private readonly bool[] candidateUsed = new bool[MAX_CANDIDATES];

        private SpikeState[] spikes = System.Array.Empty<SpikeState>();
        private Transform[] spikeVisuals = System.Array.Empty<Transform>();
        private Vector3[] chosenBuffer = System.Array.Empty<Vector3>();
        private Transform visualRoot;

        private float currentDamage = 18f;
        private float currentCooldown = 2.4f;
        private int currentSpikeCount = 3;
        private float currentRadius = 1.6f;

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);
            var d = SpikesData;
            if (d != null)
            {
                currentDamage = d.baseDamage;
                currentCooldown = Mathf.Max(MIN_COOLDOWN, d.baseCooldown);
                currentSpikeCount = Mathf.Max(1, d.spikeCount);
                currentRadius = Mathf.Max(0.4f, d.spikeRadius);
            }

            EnsureVisualRoot();
            EnsureSpikeCapacity(RequiredCapacity(d));
        }

        public override void PrewarmPools(int count = 0)
        {
            EnsureVisualRoot();
            EnsureSpikeCapacity(Mathf.Max(count, RequiredCapacity(SpikesData)));
        }

        private void EnsureVisualRoot()
        {
            if (visualRoot == null)
            {
                visualRoot = new GameObject("EarthSpikes_Visuals").transform;
            }
        }

        private static float TotalLifetime(EarthSpikesAbilityData d)
        {
            if (d == null) return 0.62f;
            return Mathf.Max(0.1f, d.eruptDuration + d.holdDuration + d.retractDuration);
        }

        private int RequiredCapacity(EarthSpikesAbilityData d)
        {
            int overlapping = AbilityPool.OverlappingCasts(TotalLifetime(d), currentCooldown, MIN_COOLDOWN);
            return Mathf.Max(INITIAL_CAPACITY, currentSpikeCount * overlapping);
        }

        private void EnsureSpikeCapacity(int needed)
        {
            if (needed <= spikes.Length) return;

            int oldLen = spikes.Length;
            int newLen = oldLen == 0 ? Mathf.Max(INITIAL_CAPACITY, needed) : Mathf.Max(needed, oldLen * 2);
            System.Array.Resize(ref spikes, newLen);
            System.Array.Resize(ref spikeVisuals, newLen);
            System.Array.Resize(ref chosenBuffer, newLen);

            if (visualRoot != null)
            {
                var d = SpikesData;
                GameObject prefab = d != null ? d.spikePrefab : null;
                for (int i = oldLen; i < newLen; i++)
                {
                    spikeVisuals[i] = SpawnVisual(prefab, $"Spike_{i}");
                }
            }
        }

        private Transform SpawnVisual(GameObject prefab, string visualName)
        {
            GameObject go = prefab != null ? Instantiate(prefab, visualRoot) : new GameObject(visualName);
            go.name = visualName;
            go.transform.SetParent(visualRoot, false);
            var renderers = go.GetComponentsInChildren<MeshRenderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                renderers[r].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderers[r].receiveShadows = false;
            }
            go.SetActive(false);
            return go.transform;
        }

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Damage:
                    currentDamage += value;
                    break;
                case ModifierType.Count:
                    currentSpikeCount += Mathf.Max(1, Mathf.RoundToInt(value));
                    EnsureSpikeCapacity(RequiredCapacity(SpikesData));
                    break;
                case ModifierType.Cooldown:
                    currentCooldown = Mathf.Max(MIN_COOLDOWN, currentCooldown - value);
                    EnsureSpikeCapacity(RequiredCapacity(SpikesData));
                    break;
                case ModifierType.Radius:
                case ModifierType.Area:
                    currentRadius += value;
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
                currentSpikeCount += 1;
                EnsureSpikeCapacity(RequiredCapacity(SpikesData));
            }
        }

        public override void SimulateFrameTick()
        {
            Update();
        }

        private void Update()
        {
            if (Data == null || Time.deltaTime <= 0f) return;

            StepSpikes(Time.deltaTime);

            if (IsCooldownReady)
            {
                int launched = Fire();
                if (launched > 0) StartCooldown(FireInterval);
                else DelayActivationRetry(0.25f);
            }
        }

        /// <summary>Finds living enemies around the hero and raises spikes under them. Returns spikes spawned.</summary>
        public int Fire()
        {
            var d = SpikesData;
            if (d == null) return 0;

            EnsureSpikeCapacity(RequiredCapacity(d));

            int found = Physics.OverlapSphereNonAlloc(transform.position, d.searchRadius, hitBuffer, d.targetLayer);
            int candidateCount = 0;
            for (int i = 0; i < found && candidateCount < MAX_CANDIDATES; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null || !col.TryGetComponent<IDamageable>(out var dmg) || dmg.IsDead) continue;
                if (!CombatTargetFilter.IsValidAutoAimTarget(col, dmg, d.targetLayer)) continue;
                Vector3 pos = col.transform.position;
                pos.y = 0f;
                candidatePositions[candidateCount++] = pos;
            }

            if (candidateCount == 0) return 0;

            int chosen = SelectTargetPoints(
                transform.position,
                candidatePositions,
                candidateCount,
                d.minSpikeSeparation,
                currentSpikeCount,
                chosenBuffer,
                candidateDistSqr,
                candidateUsed);

            int launched = 0;
            for (int i = 0; i < chosen; i++)
            {
                if (SpawnSpike(chosenBuffer[i], emitVfx: i < MAX_VFX_PER_BURST))
                {
                    launched++;
                }
            }
            return launched;
        }

        /// <summary>
        /// Zero-GC greedy selector: prefers the nearest enemies that are at least <paramref name="minSeparation"/> apart
        /// so spikes spread across the pack, then fills any remaining spikes under the closest remaining enemies.
        /// </summary>
        public static int SelectTargetPoints(
            Vector3 origin,
            Vector3[] candidates,
            int candidateCount,
            float minSeparation,
            int maxResults,
            Vector3[] results,
            float[] scratchDistSqr = null,
            bool[] scratchUsed = null)
        {
            if (candidates == null || results == null || candidateCount <= 0 || maxResults <= 0) return 0;

            int cap = Mathf.Min(candidateCount, candidates.Length);
            if (scratchDistSqr == null || scratchDistSqr.Length < cap) scratchDistSqr = new float[cap];
            if (scratchUsed == null || scratchUsed.Length < cap) scratchUsed = new bool[cap];

            for (int i = 0; i < cap; i++)
            {
                float dx = candidates[i].x - origin.x;
                float dz = candidates[i].z - origin.z;
                scratchDistSqr[i] = dx * dx + dz * dz;
                scratchUsed[i] = false;
            }

            int targetLimit = Mathf.Min(maxResults, Mathf.Min(cap, results.Length));
            float sepSqr = minSeparation * minSeparation;
            int chosen = 0;

            // Pass 1: well-separated targets closest to the hero.
            while (chosen < targetLimit)
            {
                int bestIndex = -1;
                float bestDist = float.MaxValue;
                for (int i = 0; i < cap; i++)
                {
                    if (scratchUsed[i]) continue;
                    bool separated = true;
                    for (int c = 0; c < chosen; c++)
                    {
                        float dx = candidates[i].x - results[c].x;
                        float dz = candidates[i].z - results[c].z;
                        if (dx * dx + dz * dz < sepSqr)
                        {
                            separated = false;
                            break;
                        }
                    }
                    if (!separated) continue;

                    if (scratchDistSqr[i] < bestDist)
                    {
                        bestDist = scratchDistSqr[i];
                        bestIndex = i;
                    }
                }

                if (bestIndex < 0) break;
                scratchUsed[bestIndex] = true;
                results[chosen++] = candidates[bestIndex];
            }

            // Pass 2: fill any remaining spikes with the closest unused enemies in a dense cluster.
            while (chosen < targetLimit)
            {
                int bestIndex = -1;
                float bestDist = float.MaxValue;
                for (int i = 0; i < cap; i++)
                {
                    if (scratchUsed[i]) continue;
                    if (scratchDistSqr[i] < bestDist)
                    {
                        bestDist = scratchDistSqr[i];
                        bestIndex = i;
                    }
                }

                if (bestIndex < 0) break;
                scratchUsed[bestIndex] = true;
                results[chosen++] = candidates[bestIndex];
            }

            return chosen;
        }

        public bool SpawnSpike(Vector3 position, bool emitVfx = true)
        {
            var d = SpikesData;
            if (d == null) return false;

            int freeSlot = -1;
            for (int i = 0; i < spikes.Length; i++)
            {
                if (!spikes[i].active)
                {
                    freeSlot = i;
                    break;
                }
            }
            if (freeSlot < 0)
            {
                freeSlot = spikes.Length;
                EnsureSpikeCapacity(Mathf.Max(spikes.Length + 4, currentSpikeCount));
            }

            position.y = 0f;
            float erupt = Mathf.Max(0.02f, d.eruptDuration);
            float hold = Mathf.Max(0.05f, d.holdDuration);
            float total = erupt + hold + Mathf.Max(0.04f, d.retractDuration);
            float radius = EffectiveRadius;
            float ratio = radius / Mathf.Max(0.1f, d.spikeRadius);
            float xzScale = VisualConfig.EvaluateScale(ratio * OverdriveSizeMultiplier);
            float yScale = VisualScaleMultiplier;
            float depth = d.undergroundDepth * yScale;
            float yaw = (freeSlot * 137.5f) % 360f;

            ref SpikeState spike = ref spikes[freeSlot];
            spike.active = true;
            spike.position = position;
            spike.elapsed = 0f;
            spike.eruptDuration = erupt;
            spike.holdDuration = hold;
            spike.totalDuration = total;
            spike.undergroundDepth = depth;
            spike.yaw = yaw;
            spike.visualXZScale = xzScale;
            spike.visualYScale = yScale;
            spike.groundHandle = groundFx?.SpawnWave(position, radius, GroundFxPalette.Earth, d.ringDuration, transform) ?? 0;

            if (freeSlot < spikeVisuals.Length && spikeVisuals[freeSlot] != null)
            {
                Transform v = spikeVisuals[freeSlot];
                v.gameObject.SetActive(true);
                v.position = new Vector3(position.x, -depth, position.z);
                v.rotation = Quaternion.Euler(0f, yaw, 0f);
                v.localScale = new Vector3(xzScale, yScale, xzScale);
            }

            ResolveImpact(position, radius);

            if (emitVfx)
            {
                eventBus?.Publish(new AbilityVfxEvent(AbilityVfxType.EarthSpikesErupt, position, radius));
            }
            return true;
        }

        /// <summary>Deals physical AoE damage under a spike. Exposed for tests.</summary>
        public int ResolveImpact(Vector3 point, float? radiusOverride = null)
        {
            var d = SpikesData;
            if (d == null) return 0;

            float radius = radiusOverride ?? EffectiveRadius;
            int found = Physics.OverlapSphereNonAlloc(point, radius, hitBuffer, d.targetLayer);
            int hitCount = 0;
            for (int i = 0; i < found; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null || !col.TryGetComponent<IDamageable>(out var damageable) || damageable.IsDead) continue;

                int dmg = RollScaledDamage(currentDamage, out bool isCrit);
                DealDamage(damageable, dmg, isCrit, null, isAoE: true, sourcePosition: point,
                    knockbackScale: HitFeelConfig.Default.blastScale);
                hitCount++;
            }
            return hitCount;
        }

        /// <summary>Advances spike eruption, hold (~0.4 s) and retraction animations.</summary>
        public void StepSpikes(float dt)
        {
            if (dt <= 0f) return;

            for (int i = 0; i < spikes.Length; i++)
            {
                ref SpikeState s = ref spikes[i];
                if (!s.active) continue;

                s.elapsed += dt;
                if (s.elapsed >= s.totalDuration)
                {
                    s.active = false;
                    if (i < spikeVisuals.Length && spikeVisuals[i] != null)
                    {
                        spikeVisuals[i].gameObject.SetActive(false);
                    }
                    groundFx?.Release(ref s.groundHandle);
                    continue;
                }

                if (i < spikeVisuals.Length && spikeVisuals[i] != null)
                {
                    float holdEnd = s.eruptDuration + s.holdDuration;
                    float yOffset;
                    float scalePulse = 1f;
                    if (s.elapsed < s.eruptDuration)
                    {
                        float t = Mathf.Clamp01(s.elapsed / s.eruptDuration);
                        float inv = 1f - t;
                        float eased = 1f - inv * inv * inv;
                        yOffset = Mathf.Lerp(-s.undergroundDepth, 0f, eased);
                        scalePulse = 1f + 0.12f * Mathf.Sin(t * Mathf.PI);
                    }
                    else if (s.elapsed < holdEnd)
                    {
                        yOffset = 0f;
                    }
                    else
                    {
                        float retractDuration = Mathf.Max(0.01f, s.totalDuration - holdEnd);
                        float t = Mathf.Clamp01((s.elapsed - holdEnd) / retractDuration);
                        yOffset = Mathf.Lerp(0f, -s.undergroundDepth, t * t);
                    }

                    Transform v = spikeVisuals[i];
                    v.position = new Vector3(s.position.x, yOffset, s.position.z);
                    v.localScale = new Vector3(s.visualXZScale, s.visualYScale * scalePulse, s.visualXZScale);
                }
            }
        }

        private void OnDisable()
        {
            for (int i = 0; i < spikes.Length; i++)
            {
                spikes[i].active = false;
                if (i < spikeVisuals.Length && spikeVisuals[i] != null)
                {
                    spikeVisuals[i].gameObject.SetActive(false);
                }
                groundFx?.Release(ref spikes[i].groundHandle);
            }
        }

        private void OnDestroy()
        {
            if (visualRoot != null)
            {
                if (Application.isPlaying) Destroy(visualRoot.gameObject);
                else DestroyImmediate(visualRoot.gameObject);
                visualRoot = null;
            }
        }
    }
}

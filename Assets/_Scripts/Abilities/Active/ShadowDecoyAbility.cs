using System.Collections.Generic;
using UnityEngine;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Elements;
using ProjectB.Enemies;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Shadow Decoy (Epic): deploys a holographic decoy that taunts nearby enemies and explodes after 3.5s.
    /// Sprint 21.7d: the decoy is a totem. It steps onto a nearby puddle, so the taunt draws enemies into
    /// it, and explodes with the puddle's element: fire, water, poison and tar spread a puddle of the same kind, ice
    /// freezes at once, current stuns the wet. Physical when there is no puddle.
    /// </summary>
    public class ShadowDecoyAbility : ActiveAbility
    {
        private float FireInterval => GetEffectiveCooldown(currentCooldown, 2f);
        public override AbilityReadout Readout =>
            new AbilityReadout(GetScaledDamage(currentDamage), FireInterval, currentDecoyCount, ScaleArea(currentExplosionRadius));

        private const int INITIAL_DECOY_POOL = 4;

        private ShadowDecoyAbilityData DecoyData => Data as ShadowDecoyAbilityData;

        private readonly Collider[] hitBuffer = new Collider[128];
        private readonly List<ShadowDecoyEntity> decoys = new List<ShadowDecoyEntity>(INITIAL_DECOY_POOL);
        private Transform decoyRoot;

        private float currentDamage;
        private float currentCooldown;
        private int currentDecoyCount;
        private float currentLifetime;
        private float currentExplosionRadius;

        public float TauntPulseInterval => DecoyData != null ? DecoyData.tauntPulseInterval : 0.4f;
        public int LastTauntedCount { get; private set; }

        public int ActiveDecoyCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < decoys.Count; i++) if (decoys[i] != null && decoys[i].IsActive) c++;
                return c;
            }
        }

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);
            var d = DecoyData;
            if (d != null)
            {
                currentDamage = d.baseDamage;
                currentCooldown = d.baseCooldown;
                currentDecoyCount = d.decoyCount;
                currentLifetime = d.decoyLifetime;
                currentExplosionRadius = d.explosionRadius;
            }

            decoyRoot = new GameObject("ShadowDecoys").transform;
            decoys.Clear();
            PrewarmPools();
        }

        public override void PrewarmPools(int count = 0)
        {
            if (decoyRoot == null) return;
            // A new cast waits for every decoy in the previous cast to detonate.
            int capacity = Mathf.Max(INITIAL_DECOY_POOL, Mathf.Max(count, currentDecoyCount));
            while (decoys.Count < capacity)
            {
                CreateDecoy(decoys.Count);
            }
        }

        private ShadowDecoyEntity CreateDecoy(int index)
        {
            using var sample = AbilityPool.CreateMarker.Auto();
            var d = DecoyData;
            GameObject go = d != null && d.decoyPrefab != null
                ? Instantiate(d.decoyPrefab, decoyRoot)
                : new GameObject($"ShadowDecoy_{index}");
            go.name = $"ShadowDecoy_{index}";
            go.transform.SetParent(decoyRoot, false);
            var entity = go.GetComponent<ShadowDecoyEntity>();
            if (entity == null) entity = go.AddComponent<ShadowDecoyEntity>();
            entity.CacheParts();
            entity.ForceDeactivate();
            decoys.Add(entity);
            return entity;
        }

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Damage: currentDamage += value; break;
                case ModifierType.Cooldown: currentCooldown = Mathf.Max(2f, currentCooldown - value); break;
                case ModifierType.Count:
                    currentDecoyCount += Mathf.Max(1, Mathf.RoundToInt(value));
                    PrewarmPools();
                    break;
                case ModifierType.Duration: currentLifetime += value; break;
                case ModifierType.Radius:
                case ModifierType.Area: currentExplosionRadius += value; break;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1) currentExplosionRadius *= 1.2f;
            else if (tier == 2)
            {
                currentDecoyCount += 1;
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
            if (IsCooldownReady && ActiveDecoyCount == 0)
            {
                Deploy();
                StartCooldown(FireInterval);
            }
        }

        /// <summary>Deploys decoys around the hero. Returns the number deployed.</summary>
        public int Deploy()
        {
            var d = DecoyData;
            if (d == null) return 0;

            int deployed = 0;
            float angleOffset = Random.Range(0f, Mathf.PI * 2f);
            for (int n = 0; n < currentDecoyCount; n++)
            {
                ShadowDecoyEntity decoy = FindFreeDecoy();
                if (decoy == null) break;

                float angle = angleOffset + n * (Mathf.PI * 2f / Mathf.Max(1, currentDecoyCount));
                Vector3 pos = transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * d.deployDistance;
                pos.y = 0f;
                pos = TotemSpot(pos);
                decoy.Activate(this, pos, currentLifetime, VisualScaleMultiplier);
                PulseTaunt(decoy);
                eventBus?.Publish(new AbilityVfxEvent(AbilityVfxType.DecoyDeploy, pos, d.tauntRadius));
                deployed++;
            }
            return deployed;
        }

        private ShadowDecoyEntity FindFreeDecoy()
        {
            for (int i = 0; i < decoys.Count; i++)
            {
                if (decoys[i] != null && !decoys[i].IsActive) return decoys[i];
            }
            return decoyRoot != null ? CreateDecoy(decoys.Count) : null;
        }

        /// <summary>Taunts every non-boss enemy within the taunt radius. Returns enemies taunted.</summary>
        public int PulseTaunt(ShadowDecoyEntity decoy)
        {
            var d = DecoyData;
            if (d == null || decoy == null || !decoy.IsActive) return 0;

            if (elemental != null && elemental.HasEnvironment)
            {
                decoy.ShowElement(ElementImbue.ElementAt(elemental, decoy.transform.position), elemental.ElementConfig);
            }

            int found = Physics.OverlapSphereNonAlloc(decoy.transform.position, ScaleArea(d.tauntRadius), hitBuffer, d.targetLayer);
            int taunted = 0;
            for (int i = 0; i < found; i++)
            {
                if (hitBuffer[i] == null || !hitBuffer[i].TryGetComponent<EnemyBase>(out var enemy) || enemy.IsDead) continue;
                if (enemy.ApplyTaunt(decoy.transform, decoy.Remaining + 0.1f)) taunted++;
            }
            LastTauntedCount = taunted;
            return taunted;
        }

        /// <summary>Decoy explosion. Called by the decoy.</summary>
        public int HandleDecoyDetonated(ShadowDecoyEntity decoy, Vector3 position)
        {
            var d = DecoyData;
            if (d == null) return 0;

            float radius = ScaleArea(currentExplosionRadius);
            Element blast = TotemBlast(position, out HitTraits traits, out SurfaceType spread);
            LastBlastElement = blast;
            if (blast != Element.None) SpreadTotemElement(blast, spread, position, radius);

            int found = Physics.OverlapSphereNonAlloc(position, radius, hitBuffer, d.targetLayer);
            int hits = 0;
            for (int i = 0; i < found; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null || !col.TryGetComponent<IDamageable>(out var damageable) || damageable.IsDead) continue;
                int dmg = RollScaledDamage(currentDamage, out bool isCrit);
                DealDamage(damageable, dmg, isCrit, isAoE: true, sourcePosition: position,
                    knockbackScale: ProjectB.Data.HitFeelConfig.Default.blastScale, element: blast, traits: traits);
                hits++;
            }

            eventBus?.Publish(new AbilityVfxEvent(AbilityVfxType.DecoyDetonate, position, radius));
            return hits;
        }

        /// <summary>Element of the last decoy explosion (None: physical).</summary>
        public Element LastBlastElement { get; private set; }

        /// <summary>
        /// What a decoy exploding at <paramref name="position"/> hits with: the element of the newest puddle under
        /// it, else of a cloud. Ice adds double frost (Freeze at once); fire, water, poison and tar are spread.
        /// </summary>
        public Element TotemBlast(Vector3 position, out HitTraits traits, out SurfaceType spread)
        {
            traits = HitTraits.None;
            spread = SurfaceType.None;
            if (elemental == null || !elemental.HasEnvironment) return Element.None;
            if (elemental.Surfaces.TryGetNewestAt(position, out SurfaceType surface, out _))
            {
                if (surface == SurfaceType.Ice) traits = HitTraits.DoubleFrost;
                else if (surface != SurfaceType.ElectrifiedWater) spread = surface;
                return SurfaceRules.ElementOf(surface);
            }
            return elemental.Clouds.TryGetNewestAt(position, out CloudType cloud) ? SurfaceRules.ElementOf(cloud) : Element.None;
        }

        // The explosion's element touches the surfaces in its radius (fire explodes poison nearby, frost freezes
        // water, current electrifies it), then the puddle under the decoy spreads unless the touch spent it.
        private void SpreadTotemElement(Element blast, SurfaceType spread, Vector3 position, float radius)
        {
            SurfaceSystem surfaces = Surfaces;
            if (surfaces == null) return;
            bool spent = surfaces.Touch(blast, position, radius, ElementOwner.Hero);
            if (spread == SurfaceType.None || spent) return;
            var d = DecoyData;
            // Sprint 21.18: the puddle is splashed round the decoy; a bigger blast flings more drops.
            float growth = d.explosionRadius > 0f ? radius / d.explosionRadius : AreaMultiplier;
            SurfaceShape shape = d.puddleShape.GrownFor(radius * d.puddleRadiusFactor, growth, out float reach);
            surfaces.Create(spread, position, reach, in shape, d.puddleDuration, ElementOwner.Hero,
                cachedAbilityId);
        }

        private void OnDestroy()
        {
            if (decoyRoot != null)
            {
                if (Application.isPlaying) Destroy(decoyRoot.gameObject);
                else DestroyImmediate(decoyRoot.gameObject);
            }
        }
    }
}

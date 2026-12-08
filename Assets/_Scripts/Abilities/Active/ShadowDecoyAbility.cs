using UnityEngine;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Enemies;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Shadow Decoy (Epic): deploys a holographic decoy that taunts nearby enemies and explodes after 3.5s.
    /// </summary>
    public class ShadowDecoyAbility : ActiveAbility
    {
        private float FireInterval => GetEffectiveCooldown(currentCooldown, 2f);
        public override AbilityReadout Readout =>
            new AbilityReadout(GetScaledDamage(currentDamage), FireInterval, currentDecoyCount, ScaleArea(currentExplosionRadius));

        public const int MAX_DECOYS = 4;

        private ShadowDecoyAbilityData DecoyData => Data as ShadowDecoyAbilityData;

        private readonly Collider[] hitBuffer = new Collider[128];
        private readonly ShadowDecoyEntity[] decoys = new ShadowDecoyEntity[MAX_DECOYS];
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
                for (int i = 0; i < decoys.Length; i++) if (decoys[i] != null && decoys[i].IsActive) c++;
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
            for (int i = 0; i < MAX_DECOYS; i++)
            {
                GameObject go = d != null && d.decoyPrefab != null
                    ? Instantiate(d.decoyPrefab, decoyRoot)
                    : new GameObject($"ShadowDecoy_{i}");
                go.name = $"ShadowDecoy_{i}";
                go.transform.SetParent(decoyRoot, false);
                var entity = go.GetComponent<ShadowDecoyEntity>();
                if (entity == null) entity = go.AddComponent<ShadowDecoyEntity>();
                entity.ForceDeactivate();
                decoys[i] = entity;
            }
        }

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Damage: currentDamage += value; break;
                case ModifierType.Cooldown: currentCooldown = Mathf.Max(2f, currentCooldown - value); break;
                case ModifierType.Count: currentDecoyCount = Mathf.Min(MAX_DECOYS, currentDecoyCount + Mathf.Max(1, Mathf.RoundToInt(value))); break;
                case ModifierType.Duration: currentLifetime += value; break;
                case ModifierType.Radius:
                case ModifierType.Area: currentExplosionRadius += value; break;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1) currentExplosionRadius *= 1.2f;
            else if (tier == 2) currentDecoyCount = Mathf.Min(MAX_DECOYS, currentDecoyCount + 1);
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
                decoy.Activate(this, pos, currentLifetime, VisualScaleMultiplier);
                PulseTaunt(decoy);
                eventBus?.Publish(new AbilityVfxEvent(AbilityVfxType.DecoyDeploy, pos, d.tauntRadius));
                deployed++;
            }
            return deployed;
        }

        private ShadowDecoyEntity FindFreeDecoy()
        {
            for (int i = 0; i < decoys.Length; i++)
            {
                if (decoys[i] != null && !decoys[i].IsActive) return decoys[i];
            }
            return null;
        }

        /// <summary>Taunts every non-boss enemy within the taunt radius. Returns enemies taunted.</summary>
        public int PulseTaunt(ShadowDecoyEntity decoy)
        {
            var d = DecoyData;
            if (d == null || decoy == null || !decoy.IsActive) return 0;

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
            int found = Physics.OverlapSphereNonAlloc(position, radius, hitBuffer, d.targetLayer);
            int hits = 0;
            for (int i = 0; i < found; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null || !col.TryGetComponent<IDamageable>(out var damageable) || damageable.IsDead) continue;
                int dmg = RollScaledDamage(currentDamage, out bool isCrit);
                DealDamage(damageable, dmg, isCrit, isAoE: true, sourcePosition: position, knockbackScale: ProjectB.Data.HitFeelConfig.Default.blastScale);
                hits++;
            }

            eventBus?.Publish(new AbilityVfxEvent(AbilityVfxType.DecoyDetonate, position, radius));
            return hits;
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

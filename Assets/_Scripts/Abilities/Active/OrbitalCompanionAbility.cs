using System.Collections.Generic;
using UnityEngine;
using ProjectB.Combat;

namespace ProjectB.Abilities
{
    public class OrbitalCompanionAbility : ActiveAbility
    {
        private float TickInterval => GetEffectiveCooldown(tickRate, 0.15f);
        public override AbilityReadout Readout =>
            new AbilityReadout(GetScaledDamage(currentDamage), TickInterval, currentCount, HitRadius, isTickInterval: true);

        private const float SCAN_INTERVAL = 0.08f;
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private OrbitalCompanionAbilityData OrbitalData => Data as OrbitalCompanionAbilityData;
        private readonly List<Transform> instances = new List<Transform>();
        private float currentAngle = 0f;

        private float tickRate = 0.5f;
        private readonly Dictionary<EntityId, float> enemyDamageCooldowns = new Dictionary<EntityId, float>(128);
        private float nextCleanupTime = 0f;
        private float nextScanTime = 0f;
        private readonly List<EntityId> keysToRemove = new List<EntityId>(128);

        private MaterialPropertyBlock overdrivePropBlock;
        // Sprint 21.7d: swords passing through a puddle keep its element for a few seconds.
        private readonly OrbitImbue imbue = new OrbitImbue();

        /// <summary>Element sword <paramref name="index"/> hits with now (tests, HUD).</summary>
        public ProjectB.Elements.Element GetInstanceElement(int index) => imbue.ElementOf(index);
        public Transform GetInstance(int index) => index >= 0 && index < instances.Count ? instances[index] : null;

        // Modifiable stats
        private int currentCount;
        private float currentDamage;
        private float currentSpeed;
        private float currentRadius;
        private float currentArea;

        private readonly Collider[] hitBuffer = new Collider[64];

        public float HitRadius => currentArea * OverdriveSizeMultiplier / 2f;

        private float SwordVisualSize
        {
            get
            {
                float baseArea = Mathf.Max(0.01f, OrbitalData.baseArea);
                return baseArea * VisualConfig.EvaluateScale(currentArea / baseArea * OverdriveSizeMultiplier);
            }
        }

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);

            currentCount = OrbitalData.count;
            currentDamage = OrbitalData.baseDamage;
            currentSpeed = OrbitalData.orbitSpeed;
            currentRadius = OrbitalData.orbitDistance;
            currentArea = OrbitalData.baseArea;

            overdrivePropBlock = new MaterialPropertyBlock();

            SpawnInstances();
        }

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Count:
                    currentCount += (int)value;
                    SpawnInstances();
                    break;
                case ModifierType.Speed:
                    currentSpeed += value;
                    break;
                case ModifierType.Damage:
                    currentDamage += value;
                    break;
                case ModifierType.Radius:
                    currentRadius += value;
                    break;
                case ModifierType.Area:
                    currentArea += value;
                    UpdateInstanceScales();
                    break;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1)
            {
                currentSpeed *= 1.2f;
                currentRadius *= 1.15f;
                UpdateInstanceScales();
                ApplyOverdriveGlow();
            }
            else if (tier == 2)
            {
                currentCount += 1;
                SpawnInstances();
                UpdateInstanceScales();
                ApplyOverdriveGlow();
            }
        }

        public override void SimulateFrameTick()
        {
            Update();
        }

        private void SpawnInstances()
        {
            while (instances.Count > currentCount)
            {
                var inst = instances[instances.Count - 1];
                if (inst != null)
                {
                    if (Application.isPlaying) Destroy(inst.gameObject);
                    else DestroyImmediate(inst.gameObject);
                }
                instances.RemoveAt(instances.Count - 1);
            }

            for (int i = instances.Count; i < currentCount; i++)
            {
                GameObject obj;
                if (OrbitalData.prefab != null)
                {
                    obj = Instantiate(OrbitalData.prefab, transform);
                }
                else
                {
                    obj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    obj.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    obj.transform.SetParent(transform);
                    var col = obj.GetComponent<Collider>();
                    if (col != null)
                    {
                        if (Application.isPlaying) Destroy(col);
                        else DestroyImmediate(col);
                    }
                }
                obj.name = $"Orbital_{i}";
                obj.transform.localScale = Vector3.one * SwordVisualSize;

                instances.Add(obj.transform);
            }
            imbue.Sync(instances);
            RecalculatePositions();
            if (OverdriveTier > 0) ApplyOverdriveGlow();
        }

        private void UpdateInstanceScales()
        {
            Vector3 scale = Vector3.one * SwordVisualSize;
            for (int i = 0; i < instances.Count; i++)
            {
                if (instances[i] != null)
                {
                    instances[i].localScale = scale;
                }
            }
        }

        private void ApplyOverdriveGlow()
        {
            if (OverdriveTier <= 0) return;
            if (overdrivePropBlock == null) overdrivePropBlock = new MaterialPropertyBlock();

            Color emission = OverdriveTier >= 2
                ? VisualConfig.swordAwakenedGlow
                : VisualConfig.swordOverdriveGlow;
            overdrivePropBlock.SetColor(EmissionColorId, emission);

            for (int i = 0; i < instances.Count; i++)
            {
                if (instances[i] == null) continue;
                var renderers = instances[i].GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    if (renderers[r] != null)
                    {
                        renderers[r].SetPropertyBlock(overdrivePropBlock);
                    }
                }
            }
        }

        private void Update()
        {
            if (Data == null || Time.deltaTime <= 0f) return;

            currentAngle += currentSpeed * Time.deltaTime;
            currentAngle %= 360f;
            RecalculatePositions();
            imbue.Tick(elemental, instances, Time.time);

            if (Time.time >= nextScanTime)
            {
                nextScanTime = Time.time + SCAN_INTERVAL;
                ApplyDamageTick();
            }

            CleanupCooldowns();
        }

        private void RecalculatePositions()
        {
            if (instances.Count == 0) return;
            float angleStep = 360f / instances.Count;
            for (int i = 0; i < instances.Count; i++)
            {
                float angle = currentAngle + (i * angleStep);
                float rad = angle * Mathf.Deg2Rad;
                Vector3 offset = new Vector3(Mathf.Sin(rad), 0, Mathf.Cos(rad)) * currentRadius;
                instances[i].position = transform.position + offset;
                if (offset != Vector3.zero)
                {
                    instances[i].rotation = Quaternion.LookRotation(offset);
                }
            }
        }

        private void ApplyDamageTick()
        {
            float hitRadius = HitRadius;
            float currentTime = Time.time;
            float effectiveTick = TickInterval;

            for (int n = 0; n < instances.Count; n++)
            {
                Transform inst = instances[n];
                if (inst == null) continue;
                ProjectB.Elements.Element element = imbue.ElementOf(n);
                int count = Physics.OverlapSphereNonAlloc(inst.position, hitRadius, hitBuffer, ActiveData.targetLayer);
                for (int i = 0; i < count; i++)
                {
                    var col = hitBuffer[i];
                    if (col == null || !col.TryGetComponent<IDamageable>(out var damageable) || damageable.IsDead) continue;

                    EntityId enemyId = col.gameObject.GetEntityId();

                    if (!enemyDamageCooldowns.TryGetValue(enemyId, out float nextDamageTime) || currentTime >= nextDamageTime)
                    {
                        int scaledDamage = RollScaledDamage(currentDamage, out bool isCrit);
                        DealDamage(damageable, scaledDamage, isCrit, sourcePosition: inst.position, isAoE: false,
                            element: element);
                        ProjectB.Elements.ElementImbue.TouchAtImpact(elemental, element, col.transform.position, scaledDamage);
                        enemyDamageCooldowns[enemyId] = currentTime + effectiveTick;
                    }
                }
            }
        }

        private void CleanupCooldowns()
        {
            if (Time.time < nextCleanupTime) return;
            nextCleanupTime = Time.time + 5f;

            keysToRemove.Clear();
            float currentTime = Time.time;
            foreach (var kvp in enemyDamageCooldowns)
            {
                if (currentTime >= kvp.Value + 1f)
                {
                    keysToRemove.Add(kvp.Key);
                }
            }
            foreach (var key in keysToRemove)
            {
                enemyDamageCooldowns.Remove(key);
            }
        }
    }
}

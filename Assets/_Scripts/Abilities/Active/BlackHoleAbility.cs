using UnityEngine;
using ProjectB.Visuals;
using ProjectB.Combat;
using ProjectB.Enemies;

namespace ProjectB.Abilities
{
    public class BlackHoleAbility : ActiveAbility
    {
        private float TickInterval => GetEffectiveCooldown(HoleData.tickRate, 0.15f);
        public override AbilityReadout Readout =>
            new AbilityReadout(GetScaledDamage(currentDamage), TickInterval, radius: CurrentRadius, isTickInterval: true);

        private BlackHoleAbilityData HoleData => Data as BlackHoleAbilityData;

        private const float SCAN_INTERVAL = 0.1f;

        private static int cachedObstacleMask = -1;

        private float currentDamage;
        private float currentRadius;
        private float currentPullForce;
        
        private float nextScanTime;
        private Collider[] hitBuffer = new Collider[128];
        private readonly System.Collections.Generic.List<EnemyBase> capturedEnemies = new System.Collections.Generic.List<EnemyBase>(128);
        private int groundHandle;

        public float CurrentRadius => ScaleArea(currentRadius);
        public Vector3 Center => transform.position;
        public Transform VisualTransform => groundFx?.GetVisualTransform(groundHandle);

        public override void SimulateFrameTick()
        {
            Update();
        }

        private static int ObstacleMask
        {
            get
            {
                if (cachedObstacleMask == -1)
                {
                    cachedObstacleMask = LayerMask.GetMask("Obstacles");
                }
                return cachedObstacleMask;
            }
        }

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);
            
            currentDamage = HoleData.baseDamage;
            currentRadius = HoleData.pullRadius;
            currentPullForce = HoleData.pullForce;

            groundFx?.Release(ref groundHandle);
            UpdateVisual();
        }

        private void UpdateVisual()
        {
            if (groundFx == null || !isActiveAndEnabled) return;
            if (groundHandle == 0)
            {
                groundHandle = groundFx.Spawn(new GroundFxRequest(transform, Center, CurrentRadius,
                    GroundFxPalette.Arcane, GroundFxMotion.Vortex));
                return;
            }

            groundFx.Update(groundHandle, Center, CurrentRadius);
        }

        private void OnDisable() => groundFx?.Release(ref groundHandle);

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Damage: currentDamage += value; break;
                case ModifierType.Radius: 
                    currentRadius += value; 
                    UpdateVisual();
                    break;
                case ModifierType.Speed: currentPullForce += value; break;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1)
            {
                currentRadius *= 1.2f;
                currentPullForce *= 1.2f;
                UpdateVisual();
            }
            else if (tier == 2)
            {
                currentRadius *= 1.15f;
                currentPullForce *= 1.2f;
                UpdateVisual();
            }
        }

        private void Update()
        {
            if (Data == null || Time.deltaTime <= 0f) return;

            if (Time.time >= nextScanTime)
            {
                nextScanTime = Time.time + SCAN_INTERVAL;
                RefreshCapturedEnemies();
            }

            bool applyDamage = IsCooldownReady;
            ApplyPullAndDamage(applyDamage);
            PullClouds(Time.deltaTime);

            if (applyDamage)
            {
                StartCooldown(TickInterval);
            }

            UpdateVisual();
        }

        /// <summary>
        /// Sprint 21.7d: the hole draws clouds toward its centre as well — steam and electrified steam gather over
        /// the enemies it holds. Returns clouds moved.
        /// </summary>
        public int PullClouds(float dt)
        {
            if (elemental == null || elemental.Clouds.ActiveCount == 0 || dt <= 0f) return 0;
            float step = currentPullForce * HoleData.cloudPullFactor * dt;
            return elemental.Clouds.Pull(transform.position, CurrentRadius, step);
        }

        private void RefreshCapturedEnemies()
        {
            capturedEnemies.Clear();
            int targetsFound = Physics.OverlapSphereNonAlloc(transform.position, CurrentRadius, hitBuffer, HoleData.targetLayer);
            for (int i = 0; i < targetsFound; i++)
            {
                var col = hitBuffer[i];
                if (col != null && col.TryGetComponent<EnemyBase>(out var enemy) && !enemy.IsDead)
                {
                    capturedEnemies.Add(enemy);
                }
            }
        }

        private void ApplyPullAndDamage(bool applyDamage)
        {
            float dt = Time.deltaTime;
            Vector3 center = transform.position;
            float minDist = HoleData != null ? Mathf.Max(0.5f, HoleData.minPullDistance) : 2.5f;
            int obstacleMask = ObstacleMask;

            for (int i = 0; i < capturedEnemies.Count; i++)
            {
                EnemyBase enemy = capturedEnemies[i];
                if (enemy == null || enemy.IsDead || !enemy.gameObject.activeInHierarchy) continue;

                Vector3 enemyPos = enemy.transform.position;
                Vector3 toCenter = center - enemyPos;
                toCenter.y = 0f;
                float dist = toCenter.magnitude;

                if (dist > minDist)
                {
                    Vector3 pullDir = toCenter / dist;
                    float pullStep = Mathf.Min(currentPullForce * dt, dist - minDist);

                    // Не протаскиваем врагов сквозь стены и препятствия
                    if (pullStep > 0.0001f &&
                        (obstacleMask == 0 || !Physics.SphereCast(enemyPos + Vector3.up * 0.5f, 0.35f, pullDir, out _, pullStep + 0.2f, obstacleMask, QueryTriggerInteraction.Ignore)))
                    {
                        enemy.ApplyPull(pullDir * pullStep);
                    }
                }

                if (applyDamage)
                {
                    int dmg = RollScaledDamage(currentDamage, out bool isCrit);
                    DealDamage(enemy, dmg, isCrit, isAoE: true);
                }
            }
        }
    }
}

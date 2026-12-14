using UnityEngine;
using ProjectB.Visuals;
using UnityEngine.Pool;
using Unity.Profiling;
using UnityEngine.Rendering;
using ProjectB.Arena;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Core.Events;
using ProjectB.Elements;

namespace ProjectB.Enemies
{
    public partial class EnemyBase : MonoBehaviour, IDamageable, ISlowable
    {
        [SerializeField] protected EnemyData enemyData;

        // Кэш id источника урона по герою (Object.name аллоцирует строку на каждом вызове).
        private string heroDamageSourceId = "EnemyContact";
        private EnemyData damageSourceData;
        protected string HeroDamageSourceId => heroDamageSourceId;

        // Rigidbody цели (героя) — для упреждающей стрельбы и прыжков боссов. Кэшируется в Initialize.
        private Rigidbody targetBody;
        private IDamageable assignedHeroDamageable;
        private static readonly ProfilerMarker DeathMarker = new("EnemyDeath.Total");
        private static readonly ProfilerMarker PoolReturnMarker = new("EnemyDeath.PoolReturn");

        // Тела героя и врага: враги останавливаются вплотную, а не вдавливаются в коллайдер героя
        // (иначе физика выталкивает героя — враги его «толкают»).
        private const float BODY_CONTACT_MARGIN = 0.05f;
        private const float BODY_CONTACT_ATTACK_SLACK = 0.1f;
        private Collider bodyCollider;
        private bool bodyColliderCached;
        private Rigidbody physicsBody;
        private bool physicsBodyCached;
        private Transform heroBodyTransform;
        private Collider heroBodyCollider;
        private ISlowable heroSlowable;

        // Radii are read several times per enemy per frame (contact distance, separation, blob shadow, status
        // particles), and lossyScale walks the hierarchy: ~0.8 % of the frame in a dense scene on S10 (21.9). They are
        // measured again only when the root's local scale changes (spawn sizing, elites, the Bomb Slime fuse, boss
        // growth); the enemy container and the hero's parent are never scaled.
        private float bodyRadius = -1f;
        private Vector3 bodyRadiusScale;
        private Transform bodyRadiusRoot;
        private Transform heroRadiusOwner;
        private Vector3 heroRadiusScale;
        private float heroRadius;

        /// <summary>Горизонтальный радиус коллайдера врага с учётом масштаба (элиты, мини-боссы).</summary>
        public float BodyRadius
        {
            get
            {
                if (!bodyColliderCached)
                {
                    bodyColliderCached = true;
                    bodyCollider = GetComponent<Collider>();
                }
                // Component.transform is a native call in IL2CPP: half of its cost in a dense S10 frame came from here.
                Transform root = bodyRadiusRoot;
                if (root is null) bodyRadiusRoot = root = transform;
                Vector3 scale = root.localScale;
                if (bodyRadius < 0f || !scale.Equals(bodyRadiusScale))
                {
                    bodyRadiusScale = scale;
                    bodyRadius = GetHorizontalRadius(bodyCollider, root);
                }
                return bodyRadius;
            }
        }

        /// <summary>Радиус коллайдера героя (0, если герой не задан).</summary>
        public float HeroBodyRadius
        {
            get
            {
                Transform hero = heroBodyTransform;
                if (hero == null) return 0f;
                Vector3 scale = hero.localScale;
                if (!ReferenceEquals(hero, heroRadiusOwner) || !scale.Equals(heroRadiusScale))
                {
                    heroRadiusOwner = hero;
                    heroRadiusScale = scale;
                    heroRadius = GetHorizontalRadius(heroBodyCollider, hero);
                }
                return heroRadius;
            }
        }

        /// <summary>Дистанция между центрами, на которой тела врага и героя соприкасаются.</summary>
        public float HeroContactDistance => BodyRadius + HeroBodyRadius + BODY_CONTACT_MARGIN;

        protected bool IsTargetingHero => heroBodyTransform != null && ReferenceEquals(target, heroBodyTransform);

        private static float GetHorizontalRadius(Collider col, Transform owner)
        {
            if (col == null || owner == null) return 0f;
            Vector3 s = owner.lossyScale;
            float scale = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z));
            switch (col)
            {
                case CapsuleCollider capsule: return capsule.radius * scale;
                case SphereCollider sphere: return sphere.radius * scale;
                case BoxCollider box: return Mathf.Max(box.size.x * Mathf.Abs(s.x), box.size.z * Mathf.Abs(s.z)) * 0.5f;
                default: return 0.5f * scale;
            }
        }

        /// <summary>
        /// Обрезает шаг вдоль <paramref name="dir"/> (нормализован, XZ), чтобы тело врага не заходило в тело героя.
        /// </summary>
        protected float ClampStepToHeroBody(Vector3 from, Vector3 dir, float step)
        {
            if (step <= 0f || !IsTargetingHero) return step;

            Vector3 toHero = heroBodyTransform.position - from;
            toHero.y = 0f;
            float along = toHero.x * dir.x + toHero.z * dir.z;
            if (along <= 0f) return step; // движемся от героя

            float minDist = HeroContactDistance;
            float minDistSq = minDist * minDist;
            float perpSq = toHero.sqrMagnitude - along * along;
            if (perpSq >= minDistSq) return step; // проходим мимо

            float entry = along - Mathf.Sqrt(minDistSq - perpSq);
            return Mathf.Clamp(entry, 0f, step);
        }

        protected Vector3 TargetVelocityXZ
        {
            get
            {
                if (targetBody == null) return Vector3.zero;
                Vector3 v = targetBody.linearVelocity;
                v.y = 0f;
                return v;
            }
        }

        /// <summary>Точка упреждения: позиция цели + скорость × время полёта снаряда × leadFactor (одна итерация).</summary>
        protected Vector3 GetLeadAimPoint(float leadFactor, float projectileSpeed)
        {
            if (target == null) return transform.position + transform.forward;
            Vector3 targetPos = target.position;
            if (leadFactor <= 0f || projectileSpeed <= 0.01f) return targetPos;

            Vector3 toTarget = targetPos - transform.position;
            toTarget.y = 0f;
            float flightTime = toTarget.magnitude / projectileSpeed;
            Vector3 predicted = targetPos + TargetVelocityXZ * (flightTime * leadFactor);
            // Вторая итерация: время полёта до предсказанной точки.
            Vector3 toPredicted = predicted - transform.position;
            toPredicted.y = 0f;
            flightTime = toPredicted.magnitude / projectileSpeed;
            return targetPos + TargetVelocityXZ * (flightTime * leadFactor);
        }
        private IObjectPool<EnemyBase> pool;
        protected Transform target;
        protected GameEventBus eventBus;
        
        protected int currentHp;
        protected int maxHp;
        protected int currentDamage;
        protected float currentDamageMultiplier = 1f;
        private float lastDamageTime;
        protected bool isAlive;
        protected IDamageable targetDamageable;
        protected float slowFactor = 1f;
        private float slowTimer = 0f;

        private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
        private static readonly int HitFlashPropertyId = Shader.PropertyToID("_HitFlash");
        private static readonly int RimColorPropertyId = Shader.PropertyToID("_RimColor");
        private static readonly int RimPowerPropertyId = Shader.PropertyToID("_RimPower");
        private static readonly int EmissionColorPropertyId = Shader.PropertyToID("_EmissionColor");
        private static readonly Color EliteTintColor = new Color(0.92f, 0.76f, 1.00f, 1f);
        private static readonly Color JuggernautTintColor = new Color(1.00f, 0.90f, 0.72f, 1f);
        private static readonly Color HasteAuraTintColor = new Color(0.76f, 0.96f, 1.00f, 1f);
        private static readonly Color MiniBossTintColor = new Color(1.00f, 0.84f, 0.68f, 1f);
        private static readonly Color EliteRimColor = new Color(0.95f, 0.20f, 1.00f, 1f);
        private static readonly Color JuggernautRimColor = new Color(1.00f, 0.78f, 0.14f, 1f);
        private static readonly Color HasteAuraRimColor = new Color(0.18f, 0.94f, 1.00f, 1f);
        private static readonly Color MiniBossRimColor = new Color(1.00f, 0.45f, 0.10f, 1f);
        private static readonly Color DefaultBossRimColor = new Color(1.00f, 0.72f, 0.22f, 0.85f);
        private static readonly Color HealGlowRimColor = new Color(0.30f, 1.00f, 0.42f, 1f);
        private static readonly Color HealGlowTintColor = new Color(0.78f, 1.00f, 0.80f, 1f);
        private const float HEAL_GLOW_DURATION = 0.6f;
        private const float HASTE_PULSE_INTERVAL = 0.25f;
        private const float HASTE_BUFF_DURATION = 0.45f;

        private static readonly Collider[] EliteAuraHitBuffer = new Collider[48];
        private static int cachedEnemyMask = -1;

        private Renderer[] enemyRenderers;
        private Renderer[] shadowRenderers;
        private ArenaGenerator arenaGenerator;
        internal uint SpawnGeneration { get; private set; }
        internal bool CastsRealShadow => IsBoss || isElite || isMiniBoss || (enemyData != null && enemyData.castRealShadow);
        protected ObstacleGrid MovementObstacleGrid => arenaGenerator != null ? arenaGenerator.ObstacleGrid : null;

        protected GroundFxSystem groundFx;
        public void SetGroundFx(GroundFxSystem system) => groundFx = system;

        internal void SetArenaGenerator(ArenaGenerator arena) => arenaGenerator = arena;

        // The way round poison canals to the hero (22.5a4); null or idle on maps without canals.
        private CanalFlowField canalFlow;
        internal void SetCanalFlow(CanalFlowField flow) => canalFlow = flow;
        private MaterialPropertyBlock propBlock;
        // Regular enemies write their look into per-enemy materials (SRP Batcher); bosses use propBlock (21.9).
        private EnemyLookMaterials lookMaterials;
        private float healGlowTimer;
        private float healGlowDuration = HEAL_GLOW_DURATION;
        private bool healGlowRampUp;
        protected Vector3 baseLocalScale = Vector3.one;
        protected float activeScaleMultiplier = 1f;
        private bool baseScaleCaptured;
        private bool isElite;
        private EliteArchetype eliteArchetype;
        protected bool hasBossRim;
        protected bool hasCustomRim;
        protected float eliteSpeedMultiplier = 1f;
        protected float externalHasteMultiplier = 1f;
        private float externalHasteTimer = 0f;
        protected float pullResistance = 1f;
        private float hasteAuraRadius = 3.5f;
        private float hasteAuraSpeedBonus = 0.2f;
        private float nextHasteAuraPulseTime = 0f;
        private float hitFlashTimer;
        /// <summary>Game time of the last hit flash; an enemy hit again sooner than hitFlashMinInterval does not re-flash.</summary>
        private float lastHitFlashTime = float.NegativeInfinity;
        protected bool isMiniBoss;
        protected string activeBossId;
        private int shardRewardMultiplier = 1;
        private bool isSummoned;
        private EnemyRuntimeModifiers runtimeModifiers;

        // --- Sprint 19.2: Flank approach (M6), formation speed multiplier & Stampede ---
        private float flankAngleDeg;
        private float flankDirectRadius = 4f;
        private float formationSpeedMultiplier = 1f;
        private bool isStampeding;
        private Vector3 stampedeDirection;
        private float stampedeRemainingTime;
        private bool stampedeExpired;

        protected float EventSpeedMultiplier => runtimeModifiers != null ? runtimeModifiers.EventSpeedMultiplier : 1f;

        /// <summary>
        /// Constellation "Boss Damage" bonus applied to all damage taken by bosses and mini-bosses (run-scoped).
        /// </summary>
        protected float BossDamageTakenMultiplier => runtimeModifiers != null ? runtimeModifiers.BossDamageTakenMultiplier : 1f;

        public void SetRuntimeModifiers(EnemyRuntimeModifiers modifiers)
        {
            runtimeModifiers = modifiers;
        }

        // --- Sprint 11: Taunt (Freeze moved to the element statuses, Sprint 21.7) ---
        private Transform tauntTarget;
        private IDamageable tauntDamageable;
        private float tauntTimer;
        private Transform heroTargetCache;
        private IDamageable heroDamageableCache;

        public bool IsFrozen => isAlive && (elementState.Flags & StatusFlags.Frozen) != 0;
        public bool IsTaunted => tauntTimer > 0f && tauntTarget != null;
        public Transform TauntTarget => IsTaunted ? tauntTarget : null;
        public virtual bool CanBeTaunted => !IsBoss;

        public bool IsDead => !isAlive;
        public EnemyData EnemyData => enemyData;
        public bool IsElite => isElite;
        public EliteArchetype EliteType => eliteArchetype;
        public bool IsMiniBoss => isMiniBoss;
        public bool IsBossOrMiniBoss => IsBoss || isMiniBoss;
        public int ShardRewardMultiplier => shardRewardMultiplier;
        /// <summary>Призван боссом или саммонером. Сбрасывается в <see cref="Initialize"/>.</summary>
        public bool IsSummoned => isSummoned;
        public virtual bool IsBoss => false;

        /// <summary>Помечает врага как призванного миньона (вызывать после <see cref="Initialize"/>).</summary>
        public void MarkSummoned()
        {
            isSummoned = true;
        }
        public virtual bool CanBeLeashed => !isStampeding;
        protected virtual bool UsesFlankApproach => !IsBoss;
        public bool IsStampeding => isStampeding;
        public bool StampedeExpired => stampedeExpired;
        public Vector3 StampedeDirection => stampedeDirection;
        public float FlankAngleDeg => flankAngleDeg;
        /// <summary>Within this distance of the hero the flank approach heads straight at it.</summary>
        protected float FlankDirectRadius => flankDirectRadius;
        public virtual string BossId => activeBossId;

        public void SetFlankApproach(float angleDeg, float directRadius = 4f)
        {
            flankAngleDeg = angleDeg;
            flankDirectRadius = Mathf.Max(0.5f, directRadius);
        }

        public void SetFormationSpeedMultiplier(float mult)
        {
            formationSpeedMultiplier = Mathf.Max(0.2f, mult);
        }

        public void ConfigureStampede(Vector3 directionXZ, float durationSeconds, float speedMultiplier = 1f)
        {
            Vector3 dir = new Vector3(directionXZ.x, 0f, directionXZ.z);
            if (dir.sqrMagnitude <= 1e-5f) dir = Vector3.forward;
            else dir.Normalize();

            isStampeding = true;
            stampedeDirection = dir;
            stampedeRemainingTime = Mathf.Max(0.5f, durationSeconds);
            stampedeExpired = false;
            formationSpeedMultiplier = Mathf.Max(0.2f, speedMultiplier);
            flankAngleDeg = 0f;
            currentMoveDir = dir;
        }

        public static Vector3 ComputeFlankApproachDirection(
            Vector3 enemyPos,
            Vector3 heroPos,
            float flankAngleDeg,
            float directRadius)
        {
            Vector3 toHero = heroPos - enemyPos;
            toHero.y = 0f;
            float distSq = toHero.sqrMagnitude;
            if (distSq <= 1e-5f) return Vector3.zero;

            float invDist = 1f / Mathf.Sqrt(distSq);
            Vector3 directDir = toHero * invDist;
            float dist = distSq * invDist;

            float safeDirectRadius = Mathf.Max(0.1f, directRadius);
            if (dist <= safeDirectRadius || Mathf.Abs(flankAngleDeg) < 0.01f)
            {
                return directDir;
            }

            float rad = flankAngleDeg * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            // Rotate fromHeroDir = -directDir around Y by flankAngleDeg so the target sits on a circle ahead/beside hero
            float fromX = -directDir.x;
            float fromZ = -directDir.z;
            float rotX = fromX * cos + fromZ * sin;
            float rotZ = -fromX * sin + fromZ * cos;

            float circleRadius = dist * 0.65f;
            Vector3 toApproach = new Vector3(
                heroPos.x + rotX * circleRadius - enemyPos.x,
                0f,
                heroPos.z + rotZ * circleRadius - enemyPos.z);

            float appSq = toApproach.sqrMagnitude;
            if (appSq <= 1e-5f) return directDir;
            return toApproach / Mathf.Sqrt(appSq);
        }

        public void SetShardRewardMultiplier(int mult)
        {
            shardRewardMultiplier = Mathf.Max(1, mult);
        }
        public bool IsHitFlashing => hitFlashTimer > 0f;

        private HitFeelConfig HitFeel => hitFeel ?? HitFeelConfig.Default;

        private float HitFlashDuration => Mathf.Max(0.01f, HitFeel.hitFlashDuration);
        public int CurrentHp => currentHp;
        public int MaxHp => maxHp;
        public float PullResistance => pullResistance;
        public float EffectiveMoveSpeed => enemyData != null
            ? enemyData.speed * Mathf.Min(slowFactor, ElementSpeedFactor) * eliteSpeedMultiplier * externalHasteMultiplier * EventSpeedMultiplier * formationSpeedMultiplier * GetAdditionalSpeedMultiplier()
            : 0f;
        public bool IsSlowed => slowTimer > 0f && slowFactor < 0.999f;
        public float CurrentSlowFactor => slowTimer > 0f ? slowFactor : 1f;
        public bool HasExternalSpeedBuff => externalHasteTimer > 0f && externalHasteMultiplier > 1.001f;

        public event System.Action<EnemyBase> OnDied;

        protected static int EnemyMask
        {
            get
            {
                if (cachedEnemyMask == -1)
                {
                    cachedEnemyMask = LayerMask.GetMask("Enemy");
                    if (cachedEnemyMask == 0) cachedEnemyMask = 1 << 8;
                }
                return cachedEnemyMask;
            }
        }

        // Sprint 19.3: cached id for per-target damage-number aggregation (0 = not cached yet).
        private int damageTargetId;

        protected virtual void Awake()
        {
            CaptureBaseScale();
        }

        private int DamageTargetId
        {
            get
            {
                if (damageTargetId == 0)
                {
                    damageTargetId = GetEntityId().GetHashCode();
                    if (damageTargetId == 0) damageTargetId = 1;
                }
                return damageTargetId;
            }
        }

        protected void CaptureBaseScale()
        {
            if (!baseScaleCaptured)
            {
                baseLocalScale = transform.localScale;
                baseScaleCaptured = true;
            }
        }

        public virtual void Initialize(EnemyData data, Transform heroTarget, IObjectPool<EnemyBase> enemyPool, GameEventBus bus, float difficultyMultiplier = 1f, float damageDifficultyMultiplier = -1f)
        {
            CaptureBaseScale();
            activeScaleMultiplier = 1f;
            transform.localScale = baseLocalScale;

            OnDied = null;
            ResetTransientStates();
            enemyData = data;
            if (!ReferenceEquals(data, damageSourceData))
            {
                damageSourceData = data;
                heroDamageSourceId = data != null ? data.name : "EnemyContact";
            }
            if (!ReferenceEquals(heroTarget, target) || targetBody == null)
            {
                targetBody = null;
                if (heroTarget != null) heroTarget.TryGetComponent(out targetBody);
            }
            if (!ReferenceEquals(heroTarget, heroBodyTransform))
            {
                heroBodyTransform = heroTarget;
                heroBodyCollider = null;
                heroSlowable = null;
                assignedHeroDamageable = null;
                if (heroTarget != null)
                {
                    heroTarget.TryGetComponent(out heroBodyCollider);
                    heroTarget.TryGetComponent(out heroSlowable);
                    heroTarget.TryGetComponent(out assignedHeroDamageable);
                }
            }
            target = heroTarget;
            pool = enemyPool;
            eventBus = bus;

            float effectiveHpMult = Mathf.Max(0.01f, difficultyMultiplier);
            float effectiveDmgMult = damageDifficultyMultiplier >= 0f
                ? Mathf.Max(0.01f, damageDifficultyMultiplier)
                : effectiveHpMult;

            currentDamageMultiplier = effectiveDmgMult;
            if (enemyData != null)
            {
                maxHp = Mathf.Max(1, Mathf.RoundToInt(enemyData.hp * effectiveHpMult));
                currentHp = maxHp;
                currentDamage = Mathf.Max(1, Mathf.RoundToInt(enemyData.contactDamage * effectiveDmgMult));
            }
            isAlive = true;
            SpawnGeneration++;
            lastDamageTime = 0f;
            slowFactor = 1f;
            slowTimer = 0f;
            currentMoveDir = Vector3.zero;
            nextCheckTime = 0f;
            targetDamageable = assignedHeroDamageable;

            CacheVisuals();
            if (hitFeel == null) SetHitFeel(null, null);
            ResetHitFeel();

            isElite = false;
            eliteArchetype = EliteArchetype.None;
            hasBossRim = false;
            hasCustomRim = false;
            eliteSpeedMultiplier = 1f;
            externalHasteMultiplier = 1f;
            externalHasteTimer = 0f;
            pullResistance = 1f;
            hasteAuraRadius = 3.5f;
            hasteAuraSpeedBonus = 0.2f;
            nextHasteAuraPulseTime = 0f;
            hitFlashTimer = 0f;
            lastHitFlashTime = float.NegativeInfinity;
            healGlowTimer = 0f;
            healGlowRampUp = false;
            isMiniBoss = false;
            activeBossId = null;
            shardRewardMultiplier = 1;
            isSummoned = false;
            flankAngleDeg = 0f;
            flankDirectRadius = 4f;
            formationSpeedMultiplier = 1f;
            isStampeding = false;
            stampedeDirection = Vector3.zero;
            stampedeRemainingTime = 0f;
            stampedeExpired = false;

            SetShadowCasting(CastsRealShadow);
            SetOutline(OutlineKind.None);
            ClearTint();
        }

        /// <summary>Sprint 19.7.3: opts the model into the elite / boss outline pass (or out of it).</summary>
        protected void SetOutline(OutlineKind kind) => OutlineLayers.Apply(shadowRenderers, kind);

        internal void CacheVisuals()
        {
            if (enemyRenderers != null) return;
            CacheEnemyRenderers();
            if (!IsBoss)
            {
                lookMaterials = GetComponent<EnemyLookMaterials>();
                if (lookMaterials == null) lookMaterials = gameObject.AddComponent<EnemyLookMaterials>();
                lookMaterials.Bind(enemyRenderers);
            }
            hitVisuals = transform.Find("Visuals");
            if (hitVisuals != null) hitVisualScale = hitVisuals.localScale;
            shadowRenderers = hitVisuals != null ? hitVisuals.GetComponentsInChildren<Renderer>(true) : enemyRenderers;
            propBlock = new MaterialPropertyBlock();
            CacheLockAnimators();
            attackMotion.Bind(hitVisuals, lockAnimators);
        }

        private void SetShadowCasting(bool castRealShadow)
        {
            if (shadowRenderers == null) return;
            var mode = castRealShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            for (int i = 0; i < shadowRenderers.Length; i++)
            {
                var renderer = shadowRenderers[i];
                if (renderer != null && renderer.shadowCastingMode != mode) renderer.shadowCastingMode = mode;
            }
        }

        private void CacheEnemyRenderers()
        {
            var all = GetComponentsInChildren<MeshRenderer>(true);
            int validCount = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && !all[i].gameObject.name.Contains("Telegraph"))
                {
                    validCount++;
                }
            }

            enemyRenderers = new Renderer[validCount];
            int idx = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && !all[i].gameObject.name.Contains("Telegraph"))
                {
                    enemyRenderers[idx++] = all[i];
                }
            }
        }

        public virtual void MakeElite(float hpMultiplier = 3f, float damageMultiplier = 2f)
        {
            MakeElite(
                EliteArchetype.Berserker,
                hpMultiplier,
                damageMultiplier,
                speedMultiplier: 1.25f,
                scaleMultiplier: 1f,
                pullResistanceOverride: 1f,
                auraRadius: 0f,
                auraSpeedBonus: 0f);
        }

        public virtual void MakeElite(EliteArchetype archetype, EnemyRulesConfig config)
        {
            if (archetype == EliteArchetype.None) archetype = EliteArchetype.Berserker;

            switch (archetype)
            {
                case EliteArchetype.Juggernaut:
                    MakeElite(
                        EliteArchetype.Juggernaut,
                        config != null ? config.juggernautHpMultiplier : 4.5f,
                        config != null ? config.juggernautDamageMultiplier : 1.5f,
                        speedMultiplier: 1f,
                        scaleMultiplier: config != null ? config.juggernautScaleMultiplier : 1.35f,
                        pullResistanceOverride: config != null ? config.juggernautPullResistance : 0.2f,
                        auraRadius: 0f,
                        auraSpeedBonus: 0f);
                    break;

                case EliteArchetype.HasteAura:
                    MakeElite(
                        EliteArchetype.HasteAura,
                        config != null ? config.hasteAuraHpMultiplier : 3.0f,
                        config != null ? config.hasteAuraDamageMultiplier : 1.5f,
                        speedMultiplier: 1f,
                        scaleMultiplier: 1f,
                        pullResistanceOverride: 1f,
                        auraRadius: config != null ? config.hasteAuraRadius : 3.5f,
                        auraSpeedBonus: config != null ? config.hasteAuraSpeedBonus : 0.2f);
                    break;

                case EliteArchetype.Berserker:
                default:
                    MakeElite(
                        EliteArchetype.Berserker,
                        config != null ? config.eliteHpMultiplier : 3f,
                        config != null ? config.eliteDamageMultiplier : 2f,
                        speedMultiplier: config != null ? config.berserkerSpeedMultiplier : 1.25f,
                        scaleMultiplier: 1f,
                        pullResistanceOverride: 1f,
                        auraRadius: 0f,
                        auraSpeedBonus: 0f);
                    break;
            }
        }

        public virtual void MakeElite(
            EliteArchetype archetype,
            float hpMultiplier,
            float damageMultiplier,
            float speedMultiplier = 1f,
            float scaleMultiplier = 1f,
            float pullResistanceOverride = 1f,
            float auraRadius = 3.5f,
            float auraSpeedBonus = 0.2f)
        {
            if (isElite || isMiniBoss || IsBoss || !isAlive) return;
            if (archetype == EliteArchetype.None) archetype = EliteArchetype.Berserker;

            CaptureBaseScale();
            isElite = true;
            eliteArchetype = archetype;
            SetShadowCasting(true);
            SetOutline(OutlineKind.Elite);

            currentDamageMultiplier *= damageMultiplier;
            maxHp = Mathf.Max(1, Mathf.RoundToInt(maxHp * hpMultiplier));
            currentHp = maxHp;
            currentDamage = Mathf.Max(1, Mathf.RoundToInt(currentDamage * damageMultiplier));
            eliteSpeedMultiplier = Mathf.Max(0.1f, speedMultiplier);
            activeScaleMultiplier = Mathf.Max(1f, scaleMultiplier);
            transform.localScale = baseLocalScale * activeScaleMultiplier;
            pullResistance = Mathf.Clamp01(pullResistanceOverride);
            hasteAuraRadius = Mathf.Max(0.5f, auraRadius);
            hasteAuraSpeedBonus = Mathf.Max(0f, auraSpeedBonus);
            nextHasteAuraPulseTime = Time.time;

            ApplyVisualState(hitFlashTimer > 0f ? Mathf.Clamp01(hitFlashTimer / HitFlashDuration) : 0f);
        }

        public static Color GetEliteTintColor(EliteArchetype archetype)
        {
            return archetype switch
            {
                EliteArchetype.Juggernaut => JuggernautTintColor,
                EliteArchetype.HasteAura => HasteAuraTintColor,
                _ => EliteTintColor
            };
        }

        public static Color GetEliteRimColor(EliteArchetype archetype)
        {
            return archetype switch
            {
                EliteArchetype.Juggernaut => JuggernautRimColor,
                EliteArchetype.HasteAura => HasteAuraRimColor,
                _ => EliteRimColor
            };
        }

        protected virtual float GetAdditionalSpeedMultiplier() => 1f;
        protected virtual Color GetBossRimColor() => DefaultBossRimColor;
        // Sprint 19.6: big rigged voxel bosses have whole side planes at grazing angles, so a soft rim washes them out.
        protected virtual float BossRimPower => 2.2f;

        // Красная подсветка боссов в ярости по таймеру (BossBase).
        protected virtual bool HasEnrageRim => false;
        private static readonly Color EnrageRimColor = new Color(1f, 0.12f, 0.08f, 1f);
        protected virtual Color GetBossBaseTint() => Color.white;
        protected virtual Color GetCustomBaseTint() => Color.white;
        protected virtual Color GetCustomRimColor() => Color.clear;

        public virtual void MakeMiniBoss(float hpMultiplier = 5f, float damageMultiplier = 2f, float scaleMultiplier = 1.85f, string displayName = null)
        {
            if (isMiniBoss || IsBoss || !isAlive) return;
            CaptureBaseScale();
            isMiniBoss = true;
            SetShadowCasting(true);
            SetOutline(OutlineKind.Boss);

            currentDamageMultiplier *= damageMultiplier;
            maxHp = Mathf.Max(1, Mathf.RoundToInt(maxHp * hpMultiplier));
            currentHp = maxHp;
            currentDamage = Mathf.Max(1, Mathf.RoundToInt(currentDamage * damageMultiplier));
            activeScaleMultiplier = Mathf.Max(1f, scaleMultiplier);
            transform.localScale = baseLocalScale * activeScaleMultiplier;

            activeBossId = $"miniboss_{(enemyData != null ? enemyData.name.ToLowerInvariant() : "enemy")}";
            string rawName = enemyData != null ? enemyData.name.Replace("Data", "") : "Brute";
            string label = !string.IsNullOrEmpty(displayName)
                ? displayName
                : Loc.Format("ui.hud.miniboss_prefix", rawName);

            ApplyVisualState(hitFlashTimer > 0f ? Mathf.Clamp01(hitFlashTimer / HitFlashDuration) : 0f);
            eventBus?.Publish(new BossSpawnedEvent(activeBossId, label, currentHp, maxHp, isMiniBoss: true));
        }

        /// <summary>Per-renderer emission override for glow sub-meshes (19.6.4 boss glow pulse). False = material value.</summary>
        protected virtual bool TryGetGlowEmission(out Color emission)
        {
            emission = default;
            return false;
        }

        /// <summary>Re-applies the property block with the current hit flash (glow pulse, rim changes).</summary>
        protected void RefreshVisualState()
        {
            ApplyVisualState(hitFlashTimer > 0f ? Mathf.Clamp01(hitFlashTimer / HitFlashDuration) : 0f);
        }

        protected void ApplyVisualState(float hitFlashAmount)
        {
            if (enemyRenderers == null || enemyRenderers.Length == 0) return;

            HitFeelConfig feel = HitFeel;
            float flash = Mathf.Clamp01(hitFlashAmount);
            if (IsBoss || isMiniBoss) flash *= feel.bossHitFlash;
            // 21.11: the style decides what the flash lights — the whole model (Full, Soft) or only the silhouette (Rim).
            float clampedFlash = 0f;
            float rimFlash = 0f;
            switch (feel.hitFlashStyle)
            {
                case HitFlashStyle.Full: clampedFlash = flash; break;
                case HitFlashStyle.Soft: clampedFlash = flash * feel.softFlashStrength; break;
                case HitFlashStyle.Rim: rimFlash = flash; break;
            }
            float healGlow = GetHealGlowStrength();
            Color statusTint = CurrentStatusTint;
            // A glow override (boss pulse, the goblin shaman's orb, 22.3a4) keeps the look even on a plain enemy.
            bool hasGlow = TryGetGlowEmission(out Color glowEmission);
            if (!isElite && !isMiniBoss && !hasBossRim && !hasCustomRim && !hasGlow && clampedFlash <= 0.001f &&
                rimFlash <= 0.001f && healGlow <= 0.001f && statusTint.a <= 0.001f)
            {
                ClearTint();
                return;
            }

            if (propBlock == null) propBlock = new MaterialPropertyBlock();
            propBlock.Clear();

            Color baseTint = Color.white;
            Color rimColor = Color.clear;
            float rimPower = 2.6f;

            if (isMiniBoss)
            {
                baseTint = MiniBossTintColor;
                rimColor = MiniBossRimColor;
                rimPower = 2.1f;
            }
            else if (hasBossRim)
            {
                baseTint = GetBossBaseTint();
                rimColor = HasEnrageRim ? EnrageRimColor : GetBossRimColor();
                // Timed enrage widens the rim; big v2 bosses (BossRimPower 4.5) keep it on the silhouette instead of
                // washing whole side planes red (19.6.3). Bosses on the default 2.2 still get 1.5.
                rimPower = HasEnrageRim ? Mathf.Max(1.5f, BossRimPower - 1.5f) : BossRimPower;
            }
            else if (isElite)
            {
                baseTint = GetEliteTintColor(eliteArchetype);
                rimColor = GetEliteRimColor(eliteArchetype);
                rimPower = 2.1f;
            }
            else if (hasCustomRim)
            {
                baseTint = GetCustomBaseTint();
                rimColor = GetCustomRimColor();
                rimPower = 2.1f;
            }

            if (healGlow > 0.001f)
            {
                // Green heal glow overrides the rim so a healed (or about-to-heal) enemy reads instantly.
                rimColor = Color.Lerp(rimColor, HealGlowRimColor, healGlow);
                rimPower = Mathf.Lerp(rimPower, 1.1f, healGlow);
                baseTint = Color.Lerp(baseTint, HealGlowTintColor, healGlow * 0.6f);
            }

            if (rimFlash > 0.001f)
            {
                // The silhouette lights up over whatever rim the enemy has (elite, heal glow), then settles back.
                rimColor = Color.Lerp(rimColor, feel.rimFlashColor, rimFlash);
                rimPower = Mathf.Lerp(rimPower, feel.rimFlashPower, rimFlash);
            }

            if (lookMaterials != null)
            {
                lookMaterials.Apply(baseTint, rimColor, rimPower, clampedFlash, statusTint, hasGlow, glowEmission, CurrentStatusIce);
                return;
            }

            propBlock.SetColor(BaseColorPropertyId, baseTint);
            propBlock.SetColor(RimColorPropertyId, rimColor);
            propBlock.SetFloat(RimPowerPropertyId, rimPower);
            propBlock.SetFloat(HitFlashPropertyId, clampedFlash);
            propBlock.SetColor(StatusTintPropertyId, statusTint);
            propBlock.SetFloat(StatusIcePropertyId, CurrentStatusIce);
            // Only glow sub-meshes compile _EMISSION, so this pulses the glow without lighting the base material.
            if (hasGlow) propBlock.SetColor(EmissionColorPropertyId, glowEmission);

            for (int i = 0; i < enemyRenderers.Length; i++)
            {
                if (enemyRenderers[i] != null)
                {
                    enemyRenderers[i].SetPropertyBlock(propBlock);
                }
            }
        }

        protected void ApplyTint(Color color)
        {
            if (enemyRenderers == null || enemyRenderers.Length == 0) return;
            if (lookMaterials != null)
            {
                lookMaterials.ApplyBaseColor(color);
                return;
            }
            if (propBlock == null) propBlock = new MaterialPropertyBlock();

            propBlock.SetColor(BaseColorPropertyId, color);
            for (int i = 0; i < enemyRenderers.Length; i++)
            {
                if (enemyRenderers[i] != null)
                {
                    enemyRenderers[i].SetPropertyBlock(propBlock);
                }
            }
        }

        protected void ClearTint()
        {
            if (enemyRenderers == null || enemyRenderers.Length == 0) return;
            if (lookMaterials != null)
            {
                lookMaterials.Clear();
                return;
            }

            for (int i = 0; i < enemyRenderers.Length; i++)
            {
                if (enemyRenderers[i] != null)
                {
                    enemyRenderers[i].SetPropertyBlock(null);
                }
            }
        }

        private static int cachedObstacleMask = -1;
        protected Vector3 currentMoveDir;
        protected float nextCheckTime;

        protected static int ObstacleMask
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

        public void SimulateFrameTick()
        {
            Tick(Time.deltaTime);
        }

        public virtual void Tick(float deltaTime)
        {
            if (!isAlive || enemyData == null) return;
            TickKnockback(deltaTime);
            TickSquash(deltaTime);
            // Statuses run without a target too: a burning enemy keeps burning (Sprint 21.7).
            TickElements(deltaTime);
            // Surfaces and clouds under the enemy (21.7c).
            PollEnvironment();
            TickAttackMotion(deltaTime);
            if (!isAlive || target == null) return;
            UpdateHitFlash(deltaTime);
            UpdateHealGlow(deltaTime);
            UpdateFreezeAndTaunt(deltaTime);
            UpdateSlowTimer(deltaTime);
            UpdateSpeedBuffTimer(deltaTime);
            UpdateEliteAura();
            if (isStampeding && !stampedeExpired)
            {
                stampedeRemainingTime -= deltaTime;
                if (stampedeRemainingTime <= 0f)
                {
                    stampedeRemainingTime = 0f;
                    stampedeExpired = true;
                }
            }
            if (IsTargetDead()) return;
            // Frozen / Stunned (Sprint 21.7): no movement, no attacks of any kind.
            if (IsActionLocked) return;
            UpdateMovement();
            UpdateAttack();
        }

        /// <summary>
        /// Starts the hit flash in the configured style (21.11). Off never flashes; an enemy hit again within
        /// hitFlashMinInterval keeps its current look, so auras and fast multi-hits do not strobe the horde.
        /// </summary>
        private void TryHitFlash()
        {
            HitFeelConfig feel = HitFeel;
            if (feel.hitFlashStyle == HitFlashStyle.Off) return;
            float time = Time.time;
            if (time - lastHitFlashTime < feel.hitFlashMinInterval) return;
            lastHitFlashTime = time;
            hitFlashTimer = HitFlashDuration;
            ApplyVisualState(1f);
        }

        private void UpdateHitFlash(float deltaTime)
        {
            if (hitFlashTimer <= 0f) return;
            hitFlashTimer -= deltaTime;
            if (hitFlashTimer <= 0f)
            {
                hitFlashTimer = 0f;
                RestoreBaseTint();
            }
            else
            {
                ApplyVisualState(Mathf.Clamp01(hitFlashTimer / HitFlashDuration));
            }
        }

        protected virtual void RestoreBaseTint()
        {
            ApplyVisualState(0f);
        }

        /// <summary>
        /// Plays the green heal glow. With <paramref name="rampUp"/> the glow grows over the duration
        /// (healer telegraph); otherwise it starts bright and fades (healed target).
        /// </summary>
        public void PlayHealGlow(float duration = HEAL_GLOW_DURATION, bool rampUp = false)
        {
            if (!isAlive || duration <= 0f) return;
            healGlowDuration = duration;
            healGlowTimer = duration;
            healGlowRampUp = rampUp;
            ApplyVisualState(hitFlashTimer > 0f ? Mathf.Clamp01(hitFlashTimer / HitFlashDuration) : 0f);
        }

        public bool IsHealGlowing => healGlowTimer > 0f;

        /// <summary>Stops a heal glow early (an interrupted healer telegraph, Sprint 21.7).</summary>
        protected void CancelHealGlow()
        {
            if (healGlowTimer <= 0f) return;
            healGlowTimer = 0f;
            healGlowRampUp = false;
            RefreshVisualState();
        }

        protected float GetHealGlowStrength()
        {
            if (healGlowTimer <= 0f || healGlowDuration <= 0f) return 0f;
            float t = Mathf.Clamp01(healGlowTimer / healGlowDuration);
            return healGlowRampUp ? 1f - t : t;
        }

        private void UpdateHealGlow(float deltaTime)
        {
            if (healGlowTimer <= 0f) return;
            healGlowTimer -= deltaTime;
            if (healGlowTimer <= 0f)
            {
                healGlowTimer = 0f;
                healGlowRampUp = false;
                if (hitFlashTimer <= 0f)
                {
                    RestoreBaseTint();
                    return;
                }
            }
            ApplyVisualState(hitFlashTimer > 0f ? Mathf.Clamp01(hitFlashTimer / HitFlashDuration) : 0f);
        }

        private void UpdateSlowTimer(float deltaTime)
        {
            if (slowTimer > 0f)
            {
                slowTimer -= deltaTime;
                if (slowTimer <= 0f)
                {
                    slowTimer = 0f;
                    slowFactor = 1f;
                }
            }
        }

        private void UpdateSpeedBuffTimer(float deltaTime)
        {
            if (externalHasteTimer > 0f)
            {
                externalHasteTimer -= deltaTime;
                if (externalHasteTimer <= 0f)
                {
                    externalHasteTimer = 0f;
                    externalHasteMultiplier = 1f;
                }
            }
        }

        private void UpdateEliteAura()
        {
            if (isElite && eliteArchetype == EliteArchetype.HasteAura)
            {
                if (Time.time >= nextHasteAuraPulseTime)
                {
                    nextHasteAuraPulseTime = Time.time + HASTE_PULSE_INTERVAL;
                    PulseHasteAura();
                }
            }
        }

        public int PulseHasteAura()
        {
            if (!isAlive || !isElite || eliteArchetype != EliteArchetype.HasteAura) return 0;

            int found = Physics.OverlapSphereNonAlloc(transform.position, hasteAuraRadius, EliteAuraHitBuffer, EnemyMask);
            if (found <= 0) return 0;

            int buffed = 0;
            float targetMult = 1f + hasteAuraSpeedBonus;
            for (int i = 0; i < found; i++)
            {
                Collider col = EliteAuraHitBuffer[i];
                if (col == null) continue;

                if (!col.TryGetComponent<EnemyBase>(out var ally))
                {
                    ally = col.GetComponentInParent<EnemyBase>();
                }
                if (ally == null || ally == this || ally.IsDead || ally.IsElite || ally.IsMiniBoss || ally.IsBoss)
                {
                    continue;
                }

                ally.ApplySpeedBuff(targetMult, HASTE_BUFF_DURATION);
                buffed++;
            }

            return buffed;
        }

        public void ApplySpeedBuff(float multiplier, float duration)
        {
            if (!isAlive || duration <= 0f) return;
            float safeMult = Mathf.Max(1f, multiplier);
            if (externalHasteTimer <= 0f || safeMult > externalHasteMultiplier)
            {
                externalHasteMultiplier = safeMult;
            }
            if (duration > externalHasteTimer)
            {
                externalHasteTimer = duration;
            }
        }

        protected bool IsTargetDead()
        {
            return (targetDamageable != null && targetDamageable.IsDead);
        }

        /// <summary>Attack timing spread from <see cref="EnemyData.attackTimingJitter"/>, seconds.</summary>
        protected float AttackTimingJitter => enemyData != null ? Mathf.Max(0f, enemyData.attackTimingJitter) : 0f;

        /// <summary>Cooldown varied by ±half the jitter: the average attack rate stays the same, packs drift apart.</summary>
        protected float JitterCooldown(float cooldown, float minCooldown)
        {
            return Mathf.Max(minCooldown, cooldown + Random.Range(-0.5f, 0.5f) * AttackTimingJitter);
        }

        /// <summary>Random reaction delay in [0, jitter] — used when a pack enters range together.</summary>
        protected float RandomAttackDelay()
        {
            return Random.Range(0f, AttackTimingJitter);
        }

        protected virtual void UpdateMovement()
        {
            Vector3 position = transform.position;
            Vector3 direction;
            if (isStampeding)
            {
                direction = stampedeDirection;
                if (direction.sqrMagnitude <= 1e-5f) return;
            }
            else if (UsesFlankApproach && IsTargetingHero && Mathf.Abs(flankAngleDeg) > 0.01f)
            {
                direction = ComputeFlankApproachDirection(position, target.position, flankAngleDeg, flankDirectRadius);
                if (direction.sqrMagnitude <= 1e-5f) return;
            }
            else
            {
                direction = target.position - position;
                direction.y = 0f;
                if (direction.sqrMagnitude <= 0.01f) return;
                direction.Normalize();
            }

            StepAlong(position, direction, PursuitMoveSpeed * Time.deltaTime);
        }

        /// <summary>
        /// One walking step toward <paramref name="point"/> (22.3a1): the same obstacle steering, hero-body stop and
        /// facing as the chase of the hero, for enemies that walk somewhere else (the shaman to a puddle).
        /// </summary>
        protected void StepToward(Vector3 point)
        {
            Vector3 position = transform.position;
            Vector3 direction = point - position;
            direction.y = 0f;
            if (direction.sqrMagnitude <= 0.01f) return;
            StepAlong(position, direction.normalized, PursuitMoveSpeed * Time.deltaTime);
        }

        /// <summary>
        /// A walking step of up to <paramref name="distance"/> along <paramref name="direction"/> (normalized, XZ):
        /// slides along obstacles, escapes one it stands in and stops at the hero's body.
        /// </summary>
        private void StepAlong(Vector3 position, Vector3 direction, float distance)
        {
            var enemyTransform = transform;
            ObstacleGrid grid = MovementObstacleGrid;
            Vector3 currentEscapeDirection = Vector3.zero;
            bool escaping = grid != null && grid.TryGetEscapeDirection(position, out currentEscapeDirection);
            if (escaping)
            {
                currentMoveDir = currentEscapeDirection;
                nextCheckTime = 0f;
            }
            else if (Time.time >= nextCheckTime)
            {
                nextCheckTime = Time.time + 0.1f + Random.Range(0f, 0.05f);
                // Walking toward the hero with a canal in the way: round by the nearest bridge, keeping to the side
                // already taken.
                if (canalFlow != null && !isStampeding && IsTargetingHero
                    && Vector3.Dot(direction, target.position - position) > 0f
                    && canalFlow.TryGetDetour(position, currentMoveDir.sqrMagnitude > 0.01f ? currentMoveDir : direction,
                        out Vector3 detour))
                {
                    direction = detour;
                }
                currentMoveDir = direction;
                if (grid != null)
                {
                    grid.TrySlide(position, direction, 0.7f, out currentMoveDir);
                }
                else if (Physics.SphereCast(position + Vector3.up * 0.5f, 0.4f, direction, out RaycastHit hit, 0.7f, ObstacleMask)
                         && (target == null || !hit.transform.IsChildOf(target)))
                {
                    currentMoveDir = Vector3.ProjectOnPlane(direction, hit.normal).normalized;
                    if (currentMoveDir.sqrMagnitude < 0.01f)
                        currentMoveDir = Vector3.Cross(hit.normal, Vector3.up).normalized;
                }
            }

            float step = ClampStepToHeroBody(position, currentMoveDir, distance);
            if (grid != null && !escaping) step = grid.ClampStep(position, currentMoveDir, step);
            if (step > 0f) enemyTransform.position = position + currentMoveDir * step;
            if (currentMoveDir.sqrMagnitude > 0.01f) enemyTransform.rotation = Quaternion.LookRotation(currentMoveDir);
        }

        protected virtual void UpdateAttack()
        {
            Vector3 direction = (target.position - transform.position);
            direction.y = 0;
            float distSqr = direction.sqrMagnitude;

            float radius = enemyData != null ? enemyData.contactRadius : 1.0f;
            float cooldown = enemyData != null ? enemyData.damageCooldown : 1.0f;
            // Враг останавливается вплотную к телу героя, поэтому кусать должен хотя бы с этой дистанции.
            if (IsTargetingHero)
            {
                radius = Mathf.Max(radius, HeroContactDistance + BODY_CONTACT_ATTACK_SLACK);
            }

            if (distSqr <= radius * radius
                && Time.time >= lastDamageTime + cooldown)
            {
                if (targetDamageable != null)
                {
                    bool biteLands = !targetDamageable.IsDead;
                    if (targetDamageable is ProjectB.Player.HeroHealth heroHealth)
                    {
                        string src = IsBoss && !string.IsNullOrEmpty(BossId)
                            ? BossId
                            : heroDamageSourceId;
                        // Укус в i-frames урон не наносит — и не замедляет.
                        biteLands &= !heroHealth.IsInvulnerable;
                        heroHealth.TakeDamage(currentDamage, src, fromBoss: IsBossOrMiniBoss);
                    }
                    else
                    {
                        targetDamageable.TakeDamage(currentDamage);
                    }
                    if (biteLands && IsTargetingHero)
                    {
                        ApplyBiteSlow();
                    }
                    lastDamageTime = Time.time;
                    attackMotion.Lunge(transform, target.position, AttackMotionScale);
                }
            }
        }

        /// <summary>Лёгкое замедление героя при прошедшем укусе (параметры — в <see cref="EnemyData"/>).</summary>
        protected void ApplyBiteSlow()
        {
            if (heroSlowable == null || enemyData == null) return;
            if (enemyData.biteSlowDuration <= 0f || enemyData.biteSlowFactor >= 0.999f) return;
            heroSlowable.ApplySlow(enemyData.biteSlowFactor, enemyData.biteSlowDuration);
        }

        public virtual int Heal(int amount)
        {
            if (!isAlive || amount <= 0 || currentHp >= maxHp) return 0;

            int prevHp = currentHp;
            currentHp = Mathf.Min(maxHp, currentHp + amount);
            int healed = currentHp - prevHp;

            if (healed > 0 && (isMiniBoss || IsBoss))
            {
                eventBus?.Publish(new BossHealthChangedEvent(BossId, currentHp, maxHp));
            }

            if (healed > 0)
            {
                PlayHealGlow();
            }

            return healed;
        }

        public virtual void TakeDamage(int amount)
        {
            TakeDamage(amount, isCrit: false);
        }

        public virtual void TakeDamage(int amount, bool isCrit)
        {
            ApplyIncomingDamage(amount, isCrit, hasSourcePosition: false, sourcePosition: default, isAoE: false);
        }

        /// <summary>
        /// Damage from a known point. Sprint 21.7: every hero hit passes its <paramref name="element"/> and a non-zero
        /// <paramref name="elementSource"/> (<see cref="ElementSource"/>), which runs the element rules — statuses,
        /// reactions, Shatter. <see cref="ElementSource.None"/> keeps the hit out of the element system (enemy friendly
        /// fire, debug kills). Returns the damage credited to the caller; the reaction part is credited to the reaction.
        /// <paramref name="owner"/> is <see cref="ElementOwner.Enemy"/> only for an enemy Explosion reaching enemies
        /// (22.4e): its status burns by the enemy side of the power table and is not the hero's damage.
        /// </summary>
        public virtual int TakeDamageFrom(int amount, bool isCrit, Vector3 sourcePosition, bool isAoE = false,
            float? knockbackScale = null, bool useSourceForMitigation = true,
            Element element = Element.None, int elementSource = ElementSource.None, HitTraits traits = HitTraits.None,
            ElementOwner owner = ElementOwner.Hero)
        {
            if (!isAlive || amount <= 0) return 0;
            if (elementSource != ElementSource.None)
            {
                return ApplyElementalHit(amount, isCrit, sourcePosition, isAoE, knockbackScale, useSourceForMitigation,
                    element, elementSource, traits, owner);
            }
            return ApplyIncomingDamage(amount, isCrit, hasSourcePosition: true, sourcePosition: sourcePosition,
                isAoE: isAoE, knockbackScale: knockbackScale, useSourceForMitigation: useSourceForMitigation);
        }

        protected virtual int ModifyIncomingDamage(int rawAmount, bool hasSourcePosition, Vector3 sourcePosition, bool isAoE, out bool wasBlocked)
        {
            wasBlocked = false;
            return rawAmount;
        }

        protected virtual int AbsorbIncomingDamage(int finalAmount, bool isCrit, bool wasBlocked)
        {
            return finalAmount;
        }

        protected virtual void OnDamageApplied(int finalAmount, bool isCrit, bool wasBlocked)
        {
        }

        protected virtual void OnBeforeDeathBroadcast()
        {
        }

        private int ApplyIncomingDamage(int amount, bool isCrit, bool hasSourcePosition, Vector3 sourcePosition,
            bool isAoE, float? knockbackScale = null, bool useSourceForMitigation = true, bool quiet = false,
            Element element = Element.None)
        {
            if (!isAlive || amount <= 0) return 0;

            if ((isMiniBoss || IsBoss) && !Mathf.Approximately(BossDamageTakenMultiplier, 1f))
            {
                amount = Mathf.Max(1, Mathf.RoundToInt(amount * BossDamageTakenMultiplier));
            }

            // Staggered bosses take more damage from every source (Sprint 21.7).
            float statusMultiplier = ElementDamageTakenMultiplier;
            if (statusMultiplier > 1.0001f)
            {
                amount = Mathf.Max(1, Mathf.RoundToInt(amount * statusMultiplier));
            }

            int finalAmount = Mathf.Max(1, ModifyIncomingDamage(amount, hasSourcePosition && useSourceForMitigation, sourcePosition, isAoE, out bool wasBlocked));
            float impactScale = hasSourcePosition ? knockbackScale ?? (isAoE ? 0f : 1f) : 0f;
            EnemyTier impactTier = impactScale > 0f ? KnockbackTier : default;
            int hpDamage = AbsorbIncomingDamage(finalAmount, isCrit, wasBlocked);
            int executedHp = 0;
            if (hpDamage > 0)
            {
                currentHp = Mathf.Max(0, currentHp - hpDamage);
                executedHp = TryExecute();
            }

            bool isBossTarget = isMiniBoss || IsBoss;
            if (eventBus != null)
            {
                var damagedEvent = new EnemyDamagedEvent(
                    transform.position,
                    finalAmount,
                    isBossTarget,
                    isCrit,
                    wasBlocked,
                    DamageTargetId,
                    maxHp,
                    currentHp <= 0,
                    isBossTarget ? BodyRadius : 0f);
                damagedEvent.IsStatusDamage = quiet;
                damagedEvent.Element = element;
                eventBus.Publish(damagedEvent);
            }

            if (isMiniBoss || IsBoss)
            {
                eventBus?.Publish(new BossHealthChangedEvent(BossId, currentHp, maxHp));
            }

            OnDamageApplied(finalAmount, isCrit, wasBlocked);

            if (currentHp <= 0)
            {
                Die();
            }
            else if (!quiet)
            {
                if (impactScale > 0f) ApplyHitKnockback(sourcePosition, impactScale, impactTier);
                TrySquash(isCrit);
                TryHitFlash();
            }

            // Executed HP is credited to the hit so Damage Breakdown attributes it to the same source.
            return finalAmount + executedHp;
        }

        /// <summary>
        /// Constellation "Execute" (Sprint 21.6d): finishes off a surviving non-boss, non-mini-boss enemy whose HP
        /// dropped to <c>maxHp × ExecuteThreshold</c> or lower. Elites can be executed. Returns the HP removed.
        /// </summary>
        private int TryExecute()
        {
            if (currentHp <= 0 || isMiniBoss || IsBoss || runtimeModifiers == null) return 0;
            float threshold = runtimeModifiers.ExecuteThreshold;
            if (threshold <= 0f || currentHp > maxHp * threshold) return 0;
            int executed = currentHp;
            currentHp = 0;
            return executed;
        }

        protected virtual void Die()
        {
            if (!isAlive) return; // Guard от двойного вызова
            using var deathSample = DeathMarker.Auto();
            isAlive = false;

            if (isMiniBoss || IsBoss)
            {
                eventBus?.Publish(new BossDefeatedEvent(BossId, isMiniBoss));
            }

            eventBus?.Publish(new EnemyDiedEvent(
                transform.position,
                enemyData,
                isElite,
                wasMiniBoss: isMiniBoss,
                wasBoss: IsBoss,
                bossId: BossId,
                eliteArchetype: eliteArchetype,
                shardMultiplier: shardRewardMultiplier,
                wasSummoned: isSummoned,
                bodyRadius: BodyRadius,
                bodyHeight: IsBoss ? 0f : GetDeathVisualHeight()));

            OnBeforeDeathBroadcast();
            OnDied?.Invoke(this);
            using (PoolReturnMarker.Auto()) ReturnToPool();
        }

        private float GetDeathVisualHeight()
        {
            if (shadowRenderers == null) return 0f;
            float ground = transform.position.y;
            float height = 0f;
            for (int i = 0; i < shadowRenderers.Length; i++)
            {
                Renderer renderer = shadowRenderers[i];
                if (renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy &&
                    renderer.shadowCastingMode != ShadowCastingMode.ShadowsOnly)
                    height = Mathf.Max(height, renderer.bounds.max.y - ground);
            }
            return height;
        }

        public virtual void Despawn()
        {
            if (!isAlive) return;
            isAlive = false;
            ReturnToPool();
        }

        public virtual void Teleport(Vector3 newPosition)
        {
            if (!isAlive) return;
            PlaceAt(newPosition);
            currentMoveDir = Vector3.zero;
            nextCheckTime = 0f;
        }

        /// <summary>
        /// Jumps the enemy and its physics body to <paramref name="position"/> in one go (spawn from the pool,
        /// teleport). Physics.autoSyncTransforms is off, so moving only the transform leaves the collider at the old
        /// spot (the pool's creation point or the last death spot) until the next physics step, and Update-time
        /// queries (Knight sweep, auto-aim) hit an enemy that is far away (21.15). Small per-frame steps can keep
        /// moving the transform: the next step syncs them.
        /// </summary>
        public void PlaceAt(Vector3 position)
        {
            transform.position = position;
            if (!physicsBodyCached)
            {
                physicsBodyCached = true;
                physicsBody = GetComponent<Rigidbody>();
            }
            if (physicsBody != null) physicsBody.position = position;
        }

        protected void ReturnToPool()
        {
            ResetHitFeel();
            if (isElite || isMiniBoss) SetShadowCasting(IsBoss || (enemyData != null && enemyData.castRealShadow));
            if (pool != null)
            {
                pool.Release(this);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }

        public void ApplySlow(float factor, float duration)
        {
            if (factor < slowFactor)
            {
                slowFactor = factor;
            }
            if (duration > slowTimer)
            {
                slowTimer = duration;
            }
        }

        public virtual void ApplyPull(Vector3 pullDelta)
        {
            if (!isAlive || pullResistance <= 0f) return;
            transform.position += pullDelta * pullResistance;
        }

        /// <summary>
        /// Freezes the enemy outright (Frozen status, ignores escalation and immunity) and marks it
        /// <see cref="IsFrozen"/> for Shatter. Bosses and mini-bosses are only slowed.
        /// </summary>
        public virtual void ApplyFreeze(float duration, float slowFactorWhileFrozen = 0.05f)
        {
            if (!isAlive || duration <= 0f) return;
            bool bossLike = ElementClass == EnemyClass.Boss;
            float factor = bossLike ? Mathf.Max(0.5f, slowFactorWhileFrozen) : Mathf.Clamp(slowFactorWhileFrozen, 0.01f, 1f);
            ApplySlow(factor, duration);
            bool wasFrozen = (elementState.Flags & StatusFlags.Frozen) != 0;
            if (!ElementRules.ForceFreeze(ref elementState, ElementClass, duration) || wasFrozen) return;
            OnElementInterrupted();
            OnStatusesChanged();
        }

        /// <summary>Ends Frozen (starts the freeze immunity).</summary>
        public void ClearFreeze()
        {
            if ((elementState.Flags & StatusFlags.Frozen) == 0) return;
            ElementRules.RemoveFrozen(ref elementState, ElementClass, ElementCfg);
            OnStatusesChanged();
        }

        /// <summary>
        /// Forces the enemy to chase (and attack) a decoy instead of the hero for the given duration.
        /// </summary>
        public bool ApplyTaunt(Transform decoy, float duration)
        {
            if (!isAlive || decoy == null || duration <= 0f || !CanBeTaunted) return false;

            if (tauntTarget == null)
            {
                heroTargetCache = target;
                heroDamageableCache = targetDamageable;
            }

            tauntTarget = decoy;
            tauntDamageable = decoy.GetComponent<IDamageable>();
            tauntTimer = Mathf.Max(tauntTimer, duration);
            target = decoy;
            targetDamageable = tauntDamageable;
            return true;
        }

        public void ClearTaunt()
        {
            if (tauntTarget == null) return;
            tauntTarget = null;
            tauntDamageable = null;
            tauntTimer = 0f;
            if (heroTargetCache != null)
            {
                target = heroTargetCache;
                targetDamageable = heroDamageableCache;
            }
            heroTargetCache = null;
            heroDamageableCache = null;
        }

        private void UpdateFreezeAndTaunt(float deltaTime)
        {
            if (tauntTarget != null)
            {
                tauntTimer -= deltaTime;
                bool decoyGone = !tauntTarget.gameObject.activeInHierarchy ||
                                 (tauntDamageable != null && tauntDamageable.IsDead);
                if (tauntTimer <= 0f || decoyGone)
                {
                    ClearTaunt();
                }
            }
        }

        /// <summary>Resets Sprint 11 transient states when reused from the pool.</summary>
        protected void ResetTransientStates()
        {
            ResetElements();
            tauntTarget = null;
            tauntDamageable = null;
            tauntTimer = 0f;
            heroTargetCache = null;
            heroDamageableCache = null;
            flankAngleDeg = 0f;
            flankDirectRadius = 4f;
            formationSpeedMultiplier = 1f;
            isStampeding = false;
            stampedeDirection = Vector3.zero;
            stampedeRemainingTime = 0f;
            stampedeExpired = false;
        }
    }
}

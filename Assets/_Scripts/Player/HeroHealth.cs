using UnityEngine;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Meta;
using VContainer;
using ProjectB.Core.Events;
using ProjectB.Elements;

namespace ProjectB.Player
{
    public class HeroHealth : MonoBehaviour, IDamageable
    {
        private const float HERO_HIT_FLASH_DURATION = 0.14f;

        [SerializeField] private HeroData heroData;

        private static readonly Collider[] secondWindBuffer = new Collider[96];
        private bool secondWindUsed;
        private RunRulesConfig runRulesConfig;

        public event System.Action<int, int> OnHealthChanged;
        /// <summary>Damage after armour, and whether it was a hit or a status tick (22.4d).</summary>
        public event System.Action<int, HeroDamageKind> OnDamageTaken;
        public event System.Action OnDied;

        private int currentHp;
        private int currentMaxHp;
        private bool isDead;
        private bool isInvulnerable;
        private bool isGodMode;
        private float reviveInvulnerabilityTimer;
        private float postHitInvulnerabilityTimer;
        private float hitFlashTimer;
        private float talentRegenAccumulator;
        private Renderer[] heroRenderers;
        private readonly HeroLook look = new HeroLook();
        private HeroRuntimeStats runtimeStats;
        private GameEventBus eventBus;
        private SelectedHeroService selectedHeroService;
        private RunLaunchContext launchContext;

        public bool IsDead => isDead;
        public bool IsInvulnerable => isInvulnerable || isGodMode || reviveInvulnerabilityTimer > 0f || postHitInvulnerabilityTimer > 0f;
        public bool IsPostHitInvulnerable => postHitInvulnerabilityTimer > 0f;
        /// <summary>The seconds of invulnerability after a revive or Second Wind.</summary>
        public bool IsReviveInvulnerable => reviveInvulnerabilityTimer > 0f;
        public bool IsHitFlashing => hitFlashTimer > 0f;
        public float PostHitInvulnerabilityDuration => BasePostHitInvulnerabilityDuration + (runtimeStats != null ? runtimeStats.BonusIFrameSeconds : 0f);
        public bool HasSecondWindAvailable => runtimeStats != null && runtimeStats.HasSecondWind && !secondWindUsed;
        public bool SecondWindUsed => secondWindUsed;
        public float SecondWindHpPercent => runRulesConfig != null ? runRulesConfig.secondWindHpPercent : RunRulesConfig.DEFAULT_SECOND_WIND_HP_PERCENT;
        public float SecondWindInvulnerability => runRulesConfig != null ? runRulesConfig.secondWindInvulnerability : RunRulesConfig.DEFAULT_SECOND_WIND_INVULNERABILITY;
        public float SecondWindKnockbackRadius => runRulesConfig != null ? runRulesConfig.secondWindKnockbackRadius : RunRulesConfig.DEFAULT_SECOND_WIND_KNOCKBACK_RADIUS;
        public float SecondWindKnockbackDistance => runRulesConfig != null ? runRulesConfig.secondWindKnockbackDistance : RunRulesConfig.DEFAULT_SECOND_WIND_KNOCKBACK_DISTANCE;
        private float BasePostHitInvulnerabilityDuration => runRulesConfig != null ? runRulesConfig.postHitInvulnerabilityDuration : RunRulesConfig.DEFAULT_POST_HIT_IFRAMES;

        public void SetRunRulesConfig(RunRulesConfig rules)
        {
            runRulesConfig = rules;
        }
        public bool IsGodMode => isGodMode;

        /// <summary>Hit flash, status tint and ice of the model: one property block (22.4d).</summary>
        public HeroLook Look => look;

        /// <summary>
        /// How loud status damage is (22.4d): set by <c>HeroElementStatus</c> from <c>HeroStatusConfig.statusFeedback</c>,
        /// switched live by the DEV menu. Hits always play in full.
        /// </summary>
        public HeroStatusFeedback StatusFeedback { get; set; } = HeroStatusFeedback.Full;
        public int CurrentHp => currentHp;
        public int MaxHp => currentMaxHp;
        public float Armor => runtimeStats != null ? runtimeStats.Armor : 0f;
        public HeroData ActiveHeroData =>
            launchContext != null && launchContext.IsAttract
                ? launchContext.ResolveHero(selectedHeroService) ?? heroData
                : (selectedHeroService?.GetSelectedHero() ?? heroData);
        public string LastDamageSourceId { get; private set; }

        [Inject]
        public void Construct(
            HeroRuntimeStats runtimeStats,
            GameEventBus eventBus,
            SelectedHeroService selectedHeroService = null,
            RunRulesConfig runRulesConfig = null,
            RunLaunchContext launchContext = null)
        {
            this.runtimeStats = runtimeStats;
            this.eventBus = eventBus;
            this.selectedHeroService = selectedHeroService;
            if (runRulesConfig != null) this.runRulesConfig = runRulesConfig;
            this.launchContext = launchContext;
        }

        private void Start()
        {
            HeroData activeHero = ActiveHeroData;
            int baseMaxHp = 100;
            if (activeHero != null)
            {
                baseMaxHp = activeHero.maxHp;
                if (launchContext == null || !launchContext.IsAttract)
                {
                    if (selectedHeroService == null || selectedHeroService.GetSelectedHero() == null)
                    {
                        runtimeStats?.ApplyHeroPassive(activeHero, notify: false);
                    }
                }
            }
            else
            {
                Debug.LogWarning("HeroData is not assigned to HeroHealth!");
            }

            if (launchContext != null && launchContext.IsAttract)
            {
                SetGodMode(true);
            }

            currentMaxHp = runtimeStats != null ? runtimeStats.GetMaxHp(baseMaxHp) : baseMaxHp;
            currentHp = currentMaxHp;
            LastDamageSourceId = null;
            RefreshRenderers();
            OnHealthChanged?.Invoke(currentHp, currentMaxHp);
        }

        /// <summary>Live hero swap while running an Attract battle in the main menu.</summary>
        public void SetAttractHero(HeroData hero)
        {
            if (hero == null) return;
            heroData = hero;
            runtimeStats?.ApplyHeroPassive(hero, notify: false);
            currentMaxHp = runtimeStats != null ? runtimeStats.GetMaxHp(hero.maxHp) : hero.maxHp;
            currentHp = currentMaxHp;
            isDead = false;
            SetGodMode(true);
            RefreshRenderers();
            OnHealthChanged?.Invoke(currentHp, currentMaxHp);
        }

        public void RefreshRenderers()
        {
            Transform visuals = transform.Find("Visuals");
            Transform searchRoot = visuals != null ? visuals : transform;
            var meshRenderers = searchRoot.GetComponentsInChildren<MeshRenderer>(true);

            int validCount = 0;
            for (int i = 0; i < meshRenderers.Length; i++)
            {
                if (meshRenderers[i] != null && IsHeroBodyRenderer(meshRenderers[i]))
                {
                    validCount++;
                }
            }

            heroRenderers = new Renderer[validCount];
            int idx = 0;
            for (int i = 0; i < meshRenderers.Length; i++)
            {
                if (meshRenderers[i] != null && IsHeroBodyRenderer(meshRenderers[i]))
                {
                    heroRenderers[idx++] = meshRenderers[i];
                }
            }
            look.Bind(heroRenderers);
        }

        private static bool IsHeroBodyRenderer(MeshRenderer mr)
        {
            string name = mr.gameObject.name;
            return !name.Contains("ShieldVisual") && !name.Contains("Telegraph");
        }

        private void ApplyHitFlash(float amount) => look.SetHitFlash(amount);

        public void SetInvulnerable(bool invulnerable)
        {
            isInvulnerable = invulnerable;
        }

        public void SetGodMode(bool enabled)
        {
            isGodMode = enabled;
        }

        private void Update()
        {
            if (Time.deltaTime > 0f)
            {
                TickInvulnerability(Time.deltaTime);
                TickTalentRegen(Time.deltaTime);
            }
        }

        /// <summary>
        /// Constellation "Regeneration" (Sprint 21.6d): <see cref="HeroRuntimeStats.TalentRegenPerSecond"/> × healing
        /// multiplier, accumulated as fractional HP and applied in whole points. Stacks with Vitality Regen.
        /// Idle while dead, at full HP, paused or in LevelUp (<paramref name="deltaTime"/> = 0).
        /// </summary>
        public void TickTalentRegen(float deltaTime)
        {
            float regen = runtimeStats != null ? runtimeStats.TalentRegenPerSecond : 0f;
            if (regen <= 0f || deltaTime <= 0f || isDead) return;
            if (currentHp >= currentMaxHp)
            {
                talentRegenAccumulator = 0f;
                return;
            }

            talentRegenAccumulator += regen * runtimeStats.HealingMultiplier * deltaTime;
            if (talentRegenAccumulator < 1f) return;

            int healAmount = Mathf.FloorToInt(talentRegenAccumulator);
            talentRegenAccumulator -= healAmount;
            currentHp = Mathf.Min(currentHp + healAmount, currentMaxHp);
            OnHealthChanged?.Invoke(currentHp, currentMaxHp);
        }

        public void TickInvulnerability(float deltaTime)
        {
            if (deltaTime <= 0f) return;

            if (reviveInvulnerabilityTimer > 0f)
            {
                reviveInvulnerabilityTimer = Mathf.Max(0f, reviveInvulnerabilityTimer - deltaTime);
            }

            if (postHitInvulnerabilityTimer > 0f)
            {
                postHitInvulnerabilityTimer = Mathf.Max(0f, postHitInvulnerabilityTimer - deltaTime);
            }

            if (hitFlashTimer > 0f)
            {
                hitFlashTimer = Mathf.Max(0f, hitFlashTimer - deltaTime);
                ApplyHitFlash(hitFlashTimer > 0f ? Mathf.Clamp01(hitFlashTimer / HERO_HIT_FLASH_DURATION) : 0f);
            }
        }

        public void Revive(float invulnerabilityDuration = 3f)
        {
            isDead = false;
            currentHp = currentMaxHp;
            LastDamageSourceId = null;
            postHitInvulnerabilityTimer = 0f;
            hitFlashTimer = 0f;
            look.Clear();
            reviveInvulnerabilityTimer = Mathf.Max(0f, invulnerabilityDuration);
            OnHealthChanged?.Invoke(currentHp, currentMaxHp);
        }

        public void TakeDamage(int amount)
        {
            TakeDamage(amount, null, fromBoss: false);
        }

        public void TakeDamage(int amount, string sourceId)
        {
            TakeDamage(amount, sourceId, fromBoss: false);
        }

        public void TakeDamage(int amount, string sourceId, bool fromBoss)
        {
            if (isDead || IsInvulnerable || amount <= 0) return;

            int finalDamage = runtimeStats != null ? runtimeStats.CalculateMitigatedDamage(amount, fromBoss) : amount;
            if (finalDamage <= 0) return;

            ApplyDamage(finalDamage, sourceId, startInvulnerability: true, HeroDamageKind.Hit);
        }

        /// <summary>
        /// Aegis, god mode, revive and Second Wind invulnerability: no element status lands on the hero and no status
        /// damage passes (22.4c). The short i-frames after a hit do not count.
        /// </summary>
        public bool IsStatusImmune => isInvulnerable || isGodMode || reviveInvulnerabilityTimer > 0f;

        /// <summary>
        /// The quiet way of element statuses (22.4c, <c>HeroElementStatus</c>): Burning, Poisoned, current, Explosion.
        /// Armour does not reduce it (elemental protection already did), i-frames neither block it nor start from it,
        /// Aegis and revive invulnerability block it, Second Wind still saves. A tick of a status (<paramref name="kind"/>
        /// <see cref="HeroDamageKind.Status"/>) plays the feedback of <see cref="StatusFeedback"/> (22.4d); the Explosion
        /// passes <see cref="HeroDamageKind.Hit"/> and plays in full.
        /// </summary>
        public void TakeStatusDamage(int amount, string sourceId, HeroDamageKind kind = HeroDamageKind.Status)
        {
            if (isDead || IsStatusImmune || amount <= 0) return;
            ApplyDamage(amount, sourceId, startInvulnerability: false, kind);
        }

        /// <summary>
        /// Instant death, a fall into a poison canal (22.5a4): armour, i-frames, Aegis and revive invulnerability do not
        /// stop it, god mode does (the caller spares a hero just revived). Second Wind still saves: true when the hero
        /// lives on, and the caller puts him back on firm ground.
        /// </summary>
        public bool TakeLethalDamage(string sourceId)
        {
            if (isDead) return false;
            if (isGodMode) return true;
            ApplyDamage(Mathf.Max(1, currentHp), sourceId, startInvulnerability: false, HeroDamageKind.Hit);
            return !isDead;
        }

        private void ApplyDamage(int finalDamage, string sourceId, bool startInvulnerability, HeroDamageKind kind)
        {
            string resolvedSource = !string.IsNullOrEmpty(sourceId) ? sourceId : "Unknown";
            LastDamageSourceId = resolvedSource;

            currentHp -= finalDamage;
            if (currentHp < 0) currentHp = 0;

            if (currentHp <= 0 && TryTriggerSecondWind())
            {
                OnDamageTaken?.Invoke(finalDamage, kind);
                OnHealthChanged?.Invoke(currentHp, currentMaxHp);
                eventBus?.Publish(new HeroDamagedEvent(finalDamage, currentHp, currentMaxHp, resolvedSource, kind));
                return;
            }

            float iFrames = startInvulnerability ? PostHitInvulnerabilityDuration : 0f;
            if (currentHp > 0 && iFrames > 0f)
            {
                postHitInvulnerabilityTimer = Mathf.Max(postHitInvulnerabilityTimer, iFrames);
            }

            if (heroRenderers == null)
            {
                RefreshRenderers();
            }
            if (currentHp > 0 && HeroDamageFeedback.HitFeel(kind, StatusFeedback))
            {
                hitFlashTimer = HERO_HIT_FLASH_DURATION;
                ApplyHitFlash(1f);
            }

            OnDamageTaken?.Invoke(finalDamage, kind);
            OnHealthChanged?.Invoke(currentHp, currentMaxHp);
            eventBus?.Publish(new HeroDamagedEvent(finalDamage, currentHp, currentMaxHp, resolvedSource, kind));
            
            if (currentHp <= 0)
            {
                Die();
            }
        }

        /// <summary>
        /// Keystone "Second Wind": once per run survive a lethal hit with 30% HP, 2.5s invulnerability and a knockback wave.
        /// </summary>
        private bool TryTriggerSecondWind()
        {
            if (!HasSecondWindAvailable) return false;

            secondWindUsed = true;
            float hpPct = SecondWindHpPercent;
            float invuln = SecondWindInvulnerability;
            float kbRadius = SecondWindKnockbackRadius;
            float kbDist = SecondWindKnockbackDistance;

            currentHp = Mathf.Max(1, Mathf.RoundToInt(currentMaxHp * hpPct));
            reviveInvulnerabilityTimer = Mathf.Max(reviveInvulnerabilityTimer, invuln);
            postHitInvulnerabilityTimer = 0f;
            hitFlashTimer = HERO_HIT_FLASH_DURATION;
            ApplyHitFlash(1f);

            int pushed = PushEnemiesAway(transform.position, kbRadius, kbDist);
            eventBus?.Publish(new SecondWindTriggeredEvent(transform.position, kbRadius, pushed));
            return true;
        }

        private static int PushEnemiesAway(Vector3 center, float radius, float distance)
        {
            if (radius <= 0f || distance <= 0f) return 0;
            int mask = LayerMask.GetMask("Enemy", "Enemies");
            if (mask == 0) mask = 1 << 8;

            int hits = Physics.OverlapSphereNonAlloc(center, radius, secondWindBuffer, mask);
            int pushed = 0;
            for (int i = 0; i < hits; i++)
            {
                Collider col = secondWindBuffer[i];
                if (col == null || !col.TryGetComponent<ProjectB.Enemies.EnemyBase>(out var enemy) || enemy.IsDead) continue;

                if (enemy.ApplyKnockbackDistance(center, distance, Vector3.forward)) pushed++;
            }
            return pushed;
        }

        private void Die()
        {
            if (isDead) return;
            isDead = true;
            isInvulnerable = false;
            postHitInvulnerabilityTimer = 0f;
            reviveInvulnerabilityTimer = 0f;
            hitFlashTimer = 0f;
            look.Clear();
            DevLog.Log("[HeroHealth] Hero has died. Game Over!");
            OnDied?.Invoke();
            eventBus?.Publish(new HeroDiedEvent());
        }

        [ContextMenu("Debug Kill")]
        public void DebugKill()
        {
            DebugKill("DebugKill");
        }

        public void DebugKill(string cause)
        {
            if (!isDead)
            {
                LastDamageSourceId = !string.IsNullOrEmpty(cause) ? cause : "DebugKill";
                currentHp = 0;
                OnHealthChanged?.Invoke(currentHp, currentMaxHp);
                Die();
            }
        }

        public void Heal(int amount)
        {
            if (isDead || amount <= 0) return;
            int finalAmount = runtimeStats != null ? runtimeStats.GetHealAmount(amount) : amount;
            currentHp = Mathf.Min(currentHp + finalAmount, currentMaxHp);
            OnHealthChanged?.Invoke(currentHp, currentMaxHp);
        }

        /// <summary>Heals the hero when resistance to <paramref name="element"/> exceeds 100% (no hit flash, no damage event).</summary>
        public int HealFromElement(int amount, Element element) => HealAndShow(amount, element);

        /// <summary>
        /// Heals (through the Healing star multiplier) and publishes <see cref="HeroHealedEvent"/>, so the hero shows a
        /// green "+N" (healing hearts, resistance over 100%). Returns the HP actually restored.
        /// </summary>
        public int HealAndShow(int amount, Element element = Element.None)
        {
            if (isDead || amount <= 0) return 0;
            int before = currentHp;
            Heal(amount);
            int healed = Mathf.Max(0, currentHp - before);
            if (healed > 0)
            {
                eventBus?.Publish(new HeroHealedEvent(healed, currentHp, currentMaxHp, element));
            }
            return healed;
        }

        public void RestoreFullHealth()
        {
            if (isDead || currentHp >= currentMaxHp) return;
            currentHp = currentMaxHp;
            OnHealthChanged?.Invoke(currentHp, currentMaxHp);
        }

        public void IncreaseMaxHealth(int amount)
        {
            if (isDead || amount <= 0) return;
            runtimeStats?.AddMaxHp(amount);
            currentMaxHp += amount;
            currentHp += amount;
            OnHealthChanged?.Invoke(currentHp, currentMaxHp);
        }
    }
}

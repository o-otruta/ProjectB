using System;
using System.Collections.Generic;
using UnityEngine;
using ProjectB.Visuals;
using VContainer;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;

namespace ProjectB.Abilities
{
    public class HeroAbilities : MonoBehaviour
    {
        public const int DEFAULT_ACTIVE_SLOTS = AbilitySlotService.BASE_ACTIVE_SLOTS;
        public const int DEFAULT_PASSIVE_SLOTS = AbilitySlotService.BASE_PASSIVE_SLOTS;
        public const int MAX_ACTIVE_SLOTS = AbilitySlotService.MAX_ACTIVE_SLOTS;
        public const int MAX_PASSIVE_SLOTS = AbilitySlotService.MAX_PASSIVE_SLOTS;

        private readonly List<ActiveAbility> activeAbilities = new List<ActiveAbility>();
        private readonly List<PassiveAbility> passiveAbilities = new List<PassiveAbility>();

        private HeroRuntimeStats runtimeStats;
        private HeroHealth heroHealth;
        private GameEventBus eventBus;
        private AchievementManager achievementManager;
        private AbilitySlotService abilitySlotService;
        private RunStatistics runStatistics;
        private RunRulesConfig runRulesConfig;
        private int levelCapOverride;

        public IReadOnlyList<ActiveAbility> ActiveAbilities => activeAbilities;
        public IReadOnlyList<PassiveAbility> PassiveAbilities => passiveAbilities;
        public int TotalAbilitiesCount => activeAbilities.Count + passiveAbilities.Count;
        public int UnlockedActiveSlots => abilitySlotService != null ? abilitySlotService.MaxActiveSlots : DEFAULT_ACTIVE_SLOTS;
        public int UnlockedPassiveSlots => abilitySlotService != null ? abilitySlotService.MaxPassiveSlots : DEFAULT_PASSIVE_SLOTS;

        /// <summary>
        /// Per-run ability level cap: <see cref="RunRulesConfig.baseAbilityMaxLevel"/> (5) raised by the Constellation
        /// (10 / 15 / 20). Applies to active and passive abilities alike.
        /// </summary>
        public int MaxAbilityLevel
        {
            get
            {
                if (levelCapOverride > 0) return levelCapOverride;
                int baseCap = runRulesConfig != null ? runRulesConfig.baseAbilityMaxLevel : RunRulesConfig.DEFAULT_BASE_ABILITY_MAX_LEVEL;
                int talentCap = runtimeStats != null ? runtimeStats.TalentAbilityLevelCap : 0;
                return Mathf.Max(1, Mathf.Max(baseCap, talentCap));
            }
        }

        public event Action OnAbilitiesUpdated;

        private GroundFxSystem groundFx;
        private AbilityVisualConfig abilityVisualConfig;
        private RunLaunchContext launchContext;
        private ElementalSystem elemental;
        internal EnemyRegistry EnemyRegistry { get; private set; }

        [Inject]
        public void Construct(
            HeroRuntimeStats runtimeStats,
            GameEventBus eventBus,
            AchievementManager achievementManager = null,
            HeroHealth heroHealth = null,
            AbilitySlotService abilitySlotService = null,
            RunStatistics runStatistics = null,
            RunRulesConfig runRulesConfig = null,
            GroundFxSystem groundFx = null,
            AbilityVisualConfig abilityVisualConfig = null,
            RunLaunchContext launchContext = null,
            ElementalSystem elemental = null,
            EnemyRegistry enemyRegistry = null)
        {
            if (this.abilitySlotService != null)
            {
                this.abilitySlotService.OnSlotCapacityChanged -= OnAbilitiesChanged;
            }

            this.runtimeStats = runtimeStats;
            this.eventBus = eventBus;
            this.achievementManager = achievementManager;
            this.heroHealth = heroHealth != null ? heroHealth : GetComponent<HeroHealth>();
            this.abilitySlotService = abilitySlotService;
            this.runStatistics = runStatistics;
            this.runRulesConfig = runRulesConfig;
            this.groundFx = groundFx;
            this.abilityVisualConfig = abilityVisualConfig;
            this.launchContext = launchContext;
            this.elemental = elemental;
            EnemyRegistry = enemyRegistry;

            for (int i = 0; i < activeAbilities.Count; i++)
            {
                if (activeAbilities[i] != null)
                {
                    activeAbilities[i].SetRunStatistics(runStatistics);
                    activeAbilities[i].SetVisualConfig(abilityVisualConfig);
                    activeAbilities[i].SetElementalSystem(elemental);
                }
            }

            if (this.abilitySlotService != null)
            {
                this.abilitySlotService.OnSlotCapacityChanged += OnAbilitiesChanged;
            }
        }

        private void OnDestroy()
        {
            if (abilitySlotService != null)
            {
                abilitySlotService.OnSlotCapacityChanged -= OnAbilitiesChanged;
            }
        }

        public void SetRunRulesConfig(RunRulesConfig rules)
        {
            runRulesConfig = rules;
        }

        /// <summary>Forces a level cap (tests / debug). 0 restores the config + Constellation cap.</summary>
        public void SetAbilityLevelCapOverride(int cap)
        {
            levelCapOverride = Mathf.Max(0, cap);
        }

        public bool IsAbilityAtMaxLevel(string id)
        {
            int level = GetAbilityLevel(id);
            return level > 0 && level >= MaxAbilityLevel;
        }

        public T GetActiveAbility<T>() where T : ActiveAbility
        {
            for (int i = 0; i < activeAbilities.Count; i++)
            {
                if (activeAbilities[i] is T typed)
                {
                    return typed;
                }
            }
            return null;
        }

        public ActiveAbility GetActiveAbilityById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < activeAbilities.Count; i++)
            {
                ActiveAbility ability = activeAbilities[i];
                if (ability != null && ability.Data != null && ability.Data.id == id)
                {
                    return ability;
                }
            }
            return null;
        }

        public bool AddAbility(AbilityData data)
        {
            if (data == null) return false;

            bool added = false;

            if (data.type == AbilityType.Active)
            {
                if (!HasActive(data.id, out _) && activeAbilities.Count < UnlockedActiveSlots)
                {
                    var ability = data.CreateAbility(transform) as ActiveAbility;
                    if (ability != null)
                    {
                        ability.SetRuntimeStats(runtimeStats);
                        ability.SetEventBus(eventBus);
                        ability.SetHeroAbilities(this);
                        ability.SetRunStatistics(runStatistics);
                        ability.SetGroundFx(groundFx);
                        ability.SetElementalSystem(elemental);
                        ability.SetVisualConfig(abilityVisualConfig);
                        ability.Initialize(data);
                        activeAbilities.Add(ability);
                        added = true;
                    }
                }
            }
            else if (data.type == AbilityType.Passive)
            {
                if (!HasPassive(data.id, out _) && passiveAbilities.Count < UnlockedPassiveSlots)
                {
                    var ability = data.CreateAbility(transform) as PassiveAbility;
                    if (ability != null)
                    {
                        var health = heroHealth != null ? heroHealth : GetComponent<HeroHealth>();
                        ability.SetContext(runtimeStats, health);
                        ability.SetEventBus(eventBus);
                        ability.Initialize(data);
                        passiveAbilities.Add(ability);
                        added = true;
                    }
                }
            }

            bool isAttract = launchContext != null && launchContext.IsAttract;
            if (added)
            {
                OnAbilitiesChanged();
                if (!isAttract)
                {
                    achievementManager?.OnAbilitiesCollectedInRun(TotalAbilitiesCount);
                }
                eventBus?.Publish(new AbilityUnlockedEvent(data.id, data.type));
            }

            return added;
        }

        public bool UpgradeAbility(string id, ModifierType type, float value)
        {
            return UpgradeAbility(id, type, value, hasSecondary: false, default, 0f);
        }

        /// <summary>Applies a modifier and raises the ability level. Returns false when the ability is missing or capped.</summary>
        public bool UpgradeAbility(
            string id,
            ModifierType type,
            float value,
            bool hasSecondary,
            ModifierType secondaryType,
            float secondaryValue)
        {
            if (IsAbilityAtMaxLevel(id))
            {
                DevLog.Log($"[HeroAbilities] {id} is at the level cap (Lv {MaxAbilityLevel}); upgrade ignored.");
                return false;
            }

            if (HasActive(id, out ActiveAbility active))
            {
                active.ApplyModifier(type, value);
                if (hasSecondary)
                {
                    active.ApplyModifier(secondaryType, secondaryValue);
                }
                active.IncrementLevel();
                if (launchContext == null || !launchContext.IsAttract)
                {
                    achievementManager?.OnAbilityUpgraded(id, active.Level);
                }
                OnAbilitiesChanged();
            }
            else if (HasPassive(id, out PassiveAbility passive))
            {
                passive.ApplyModifier(type, value);
                if (hasSecondary)
                {
                    passive.ApplyModifier(secondaryType, secondaryValue);
                }
                passive.IncrementLevel();
                if (launchContext == null || !launchContext.IsAttract)
                {
                    achievementManager?.OnAbilityUpgraded(id, passive.Level);
                }
                OnAbilitiesChanged();
            }
            else
            {
                Debug.LogWarning($"[HeroAbilities] Trying to upgrade ability {id} but it's not equipped.");
                return false;
            }
            return true;
        }

        /// <summary>
        /// Equips the shared "Weapon" passive slot on first weapon upgrade (requires a free passive slot)
        /// or levels it up on subsequent upgrades up to <see cref="MaxAbilityLevel"/>.
        /// </summary>
        public bool ApplyWeaponUpgradeSlot(WeaponUpgradeType upgradeType, float value, WeaponPassiveAbilityData dataOverride = null)
        {
            if (!HasPassive(WeaponPassiveAbilityData.ABILITY_ID, out PassiveAbility existing))
            {
                if (!CanAddPassive()) return false;
                WeaponPassiveAbilityData data = dataOverride != null ? dataOverride : WeaponPassiveAbilityData.LoadDefault();
                if (!AddAbility(data)) return false;
                if (HasPassive(WeaponPassiveAbilityData.ABILITY_ID, out existing) && existing is WeaponPassiveAbility newlyAdded)
                {
                    newlyAdded.RecordUpgrade(upgradeType, value);
                }
                return true;
            }

            if (IsAbilityAtMaxLevel(WeaponPassiveAbilityData.ABILITY_ID))
            {
                DevLog.Log($"[HeroAbilities] {WeaponPassiveAbilityData.ABILITY_ID} is at the level cap (Lv {MaxAbilityLevel}); upgrade ignored.");
                return false;
            }

            if (existing is WeaponPassiveAbility weaponPassive)
            {
                weaponPassive.RecordUpgrade(upgradeType, value);
            }
            existing.IncrementLevel();
            if (launchContext == null || !launchContext.IsAttract)
            {
                achievementManager?.OnAbilityUpgraded(WeaponPassiveAbilityData.ABILITY_ID, existing.Level);
            }
            OnAbilitiesChanged();
            return true;
        }

        /// <summary>Clears all active and passive abilities cleanly for Attract soft reset.</summary>
        public void ClearAllForAttract()
        {
            for (int i = 0; i < activeAbilities.Count; i++)
            {
                var ability = activeAbilities[i];
                if (ability == null) continue;
                ability.gameObject.SetActive(false);
                Destroy(ability.gameObject);
            }
            for (int i = 0; i < passiveAbilities.Count; i++)
            {
                var passive = passiveAbilities[i];
                if (passive == null) continue;
                passive.gameObject.SetActive(false);
                Destroy(passive.gameObject);
            }

            activeAbilities.Clear();
            passiveAbilities.Clear();
            OnAbilitiesChanged();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void ClearActiveBuildForBenchmark()
        {
            for (int i = 0; i < activeAbilities.Count; i++)
            {
                var ability = activeAbilities[i];
                if (ability == null) continue;
                ability.gameObject.SetActive(false);
                Destroy(ability.gameObject);
            }

            activeAbilities.Clear();
            OnAbilitiesChanged();
        }
#endif

        public bool CanAddActive() => activeAbilities.Count < UnlockedActiveSlots;
        public bool CanAddPassive() => passiveAbilities.Count < UnlockedPassiveSlots;

        public int GetAbilityLevel(string id)
        {
            if (string.IsNullOrEmpty(id)) return 0;
            if (HasActive(id, out ActiveAbility active)) return active.Level;
            if (HasPassive(id, out PassiveAbility passive)) return passive.Level;
            return 0;
        }

        public bool HasAbility(string id)
        {
            return HasActive(id, out _) || HasPassive(id, out _);
        }

        private bool HasActive(string id, out ActiveAbility existing)
        {
            foreach (var a in activeAbilities)
            {
                if (a.Data.id == id)
                {
                    existing = a;
                    return true;
                }
            }
            existing = null;
            return false;
        }

        private bool HasPassive(string id, out PassiveAbility existing)
        {
            foreach (var p in passiveAbilities)
            {
                if (p.Data.id == id)
                {
                    existing = p;
                    return true;
                }
            }
            existing = null;
            return false;
        }

        private void OnAbilitiesChanged()
        {
            OnAbilitiesUpdated?.Invoke();
        }
    }
}

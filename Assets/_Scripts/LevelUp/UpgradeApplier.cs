using UnityEngine;
using ProjectB.Player;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Combat;
using ProjectB.Data;

namespace ProjectB.LevelUp
{
    public class UpgradeApplier
    {
        private readonly HeroHealth heroHealth;
        private readonly HeroRuntimeStats runtimeStats;
        private readonly HeroAbilities heroAbilities;
        private readonly GameEventBus eventBus;
        private readonly HeroCombat heroCombat;
        private readonly HeroEconomy heroEconomy;
        private readonly RunClock runClock;
        private readonly RunRulesConfig runRulesConfig;

        internal bool CanApplyFullHeal => heroHealth != null && !heroHealth.IsDead && heroHealth.CurrentHp < heroHealth.MaxHp;

        public UpgradeApplier(
            HeroHealth heroHealth,
            HeroRuntimeStats runtimeStats,
            HeroAbilities heroAbilities,
            GameEventBus eventBus = null,
            HeroCombat heroCombat = null,
            HeroEconomy heroEconomy = null,
            RunClock runClock = null,
            RunRulesConfig runRulesConfig = null)
        {
            this.heroCombat = heroCombat;
            this.heroHealth = heroHealth;
            this.runtimeStats = runtimeStats;
            this.heroAbilities = heroAbilities;
            this.eventBus = eventBus;
            this.heroEconomy = heroEconomy;
            this.runClock = runClock;
            this.runRulesConfig = runRulesConfig;
        }

        public void ApplyCard(CardData card, UpgradeManager upgradeManager)
        {
            if (card == null) return;

            switch (card)
            {
                case StatUpgradeCardData statCard:
                    ApplyStatUpgrade(statCard);
                    break;
                case AbilityCardData abilityCard:
                    ApplyAbilityCard(abilityCard, upgradeManager);
                    break;
                case AbilityModifierCardData modifierCard:
                    if (ApplyModifierCard(modifierCard))
                    {
                        upgradeManager?.RecordModifierPick(modifierCard);
                    }
                    break;
                case WeaponUpgradeCardData weaponCard:
                    ApplyWeaponUpgrade(weaponCard);
                    break;
                default:
                    Debug.LogWarning($"[UpgradeApplier] Unsupported card type: {card.GetType().Name}");
                    break;
            }
        }

        private void ApplyStatUpgrade(StatUpgradeCardData card)
        {
            switch (card.statType)
            {
                case StatType.FullHeal:
                    heroHealth?.RestoreFullHealth();
                    break;

                case StatType.MoveSpeed:
                    runtimeStats?.AddMoveSpeed(card.value);
                    break;

                case StatType.MagnetRadius:
                    runtimeStats?.AddMagnetRadius(card.value);
                    break;

                case StatType.Armor:
                    runtimeStats?.AddArmor(card.value);
                    break;

                case StatType.XpBonusPercent:
                    runtimeStats?.AddXpBonusPercent(card.value);
                    break;

                case StatType.CoinBag:
                    int coins = RunRulesConfig.CalculateCoinBagAmount(runRulesConfig, runClock != null ? runClock.Seconds : 0f);
                    heroEconomy?.AddCoin(coins);
                    break;

                default:
                    Debug.LogWarning($"[UpgradeApplier] Unknown StatType: {card.statType} with value {card.value}");
                    break;
            }
        }

        private void ApplyWeaponUpgrade(WeaponUpgradeCardData card)
        {
            if (card == null) return;
            if (heroCombat == null)
            {
                Debug.LogWarning("[UpgradeApplier] HeroCombat missing; weapon upgrade card ignored.");
                return;
            }

            if (heroAbilities != null && !heroAbilities.ApplyWeaponUpgradeSlot(card.upgradeType, card.value))
            {
                return;
            }

            heroCombat.ApplyWeaponUpgrade(card.upgradeType, card.value);
        }

        private void ApplyAbilityCard(AbilityCardData card, UpgradeManager upgradeManager)
        {
            bool added = false;
            if (card.abilityData != null && heroAbilities != null)
            {
                added = heroAbilities.AddAbility(card.abilityData);
            }

            if (added && card.unlockedModifiers != null && card.unlockedModifiers.Count > 0 && upgradeManager != null)
            {
                upgradeManager.AddCardsToPool(card.unlockedModifiers);
            }
        }

        private bool ApplyModifierCard(AbilityModifierCardData card)
        {
            if (heroAbilities != null)
            {
                return heroAbilities.UpgradeAbility(
                    card.targetAbilityId,
                    card.modifierType,
                    card.value,
                    card.hasSecondaryModifier,
                    card.secondaryModifierType,
                    card.secondaryValue);
            }
            return false;
        }
    }
}


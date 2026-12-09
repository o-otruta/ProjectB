#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using ProjectB.Abilities;
using ProjectB.LevelUp;
using UnityEngine;

namespace ProjectB.UI.DevMenu
{
    /// <summary>
    /// Gives the hero any ability card, locked ones too, or levels it up with the card's own modifiers in turn, the way
    /// a LevelUp pick would. Slots and the level cap still apply; when they refuse, <see cref="Notice"/> says why.
    /// Used by the DEV menu, the device probe, Visual Benchmark and the perf tests.
    /// </summary>
    public sealed class DevAbilityGranter
    {
        private readonly HeroAbilities abilities;
        private readonly UpgradeManager upgrades;
        private readonly UpgradeApplier applier;
        private readonly CardCatalog catalog;
        private readonly List<AbilityCardData> cards = new List<AbilityCardData>();

        /// <summary>Why the last grant was refused (null after a grant that worked).</summary>
        public string Notice { get; private set; }

        public DevAbilityGranter(HeroAbilities abilities, UpgradeManager upgrades, UpgradeApplier applier, CardCatalog catalog)
        {
            this.abilities = abilities;
            this.upgrades = upgrades;
            this.applier = applier;
            this.catalog = catalog;
        }

        public HeroAbilities Abilities => abilities;

        public void ClearNotice() => Notice = null;

        /// <summary>Every ability card once, by name: the run's pool, else the catalog.</summary>
        public IReadOnlyList<AbilityCardData> Cards
        {
            get
            {
                if (cards.Count == 0) CollectCards();
                return cards;
            }
        }

        public AbilityCardData FindCard(string abilityId)
        {
            IReadOnlyList<AbilityCardData> all = Cards;
            for (int i = 0; i < all.Count; i++)
            {
                if (string.Equals(all[i].abilityData.id, abilityId, StringComparison.OrdinalIgnoreCase)) return all[i];
            }
            return null;
        }

        public bool GrantOrUpgrade(AbilityCardData card)
        {
            if (card == null || card.abilityData == null || abilities == null) return false;

            AbilityData data = card.abilityData;
            if (!abilities.HasAbility(data.id))
            {
                bool canAdd = data.type == AbilityType.Active ? abilities.CanAddActive() : abilities.CanAddPassive();
                if (!canAdd)
                {
                    Notice = data.type == AbilityType.Active
                        ? "Active slots full: tap +1 Slot"
                        : "Passive slots full: tap +1 Slot";
                    return false;
                }

                if (applier != null)
                {
                    applier.ApplyCard(card, upgrades);
                }
                else if (abilities.AddAbility(data) && card.unlockedModifiers != null && card.unlockedModifiers.Count > 0)
                {
                    upgrades?.AddCardsToPool(card.unlockedModifiers);
                }

                Notice = null;
                return abilities.HasAbility(data.id);
            }

            if (abilities.IsAbilityAtMaxLevel(data.id))
            {
                Notice = $"{data.abilityName}: Lv {abilities.MaxAbilityLevel} cap (Constellation: Max level)";
                return false;
            }

            int level = Mathf.Max(1, abilities.GetAbilityLevel(data.id));
            AbilityModifierCardData modifier = PickModifier(card, level);
            if (modifier == null)
            {
                abilities.UpgradeAbility(data.id, ModifierType.Damage, 5f);
            }
            else if (applier != null)
            {
                applier.ApplyCard(modifier, upgrades);
            }
            else
            {
                abilities.UpgradeAbility(modifier.targetAbilityId, modifier.modifierType, modifier.value,
                    modifier.hasSecondaryModifier, modifier.secondaryModifierType, modifier.secondaryValue);
            }

            Notice = null;
            return true;
        }

        /// <summary>Grants <paramref name="abilityId"/> and levels it up to <paramref name="level"/> (or as far as allowed).</summary>
        public bool GrantUpTo(string abilityId, int level)
        {
            if (string.IsNullOrEmpty(abilityId) || abilities == null) return false;
            AbilityCardData card = FindCard(abilityId.Trim());
            if (card == null) return false;
            for (int guard = 0; guard < 80 && abilities.GetAbilityLevel(card.abilityData.id) < level; guard++)
            {
                int before = abilities.GetAbilityLevel(card.abilityData.id);
                GrantOrUpgrade(card);
                if (abilities.GetAbilityLevel(card.abilityData.id) == before) break;
            }
            return abilities.HasAbility(card.abilityData.id);
        }

        /// <summary>The card's modifiers in turn, one per level.</summary>
        private static AbilityModifierCardData PickModifier(AbilityCardData card, int currentLevel)
        {
            List<CardData> modifiers = card.unlockedModifiers;
            if (modifiers == null || modifiers.Count == 0) return null;

            int valid = 0;
            for (int i = 0; i < modifiers.Count; i++)
            {
                if (modifiers[i] is AbilityModifierCardData) valid++;
            }
            if (valid == 0) return null;

            int target = (currentLevel - 1) % valid;
            for (int i = 0, seen = 0; i < modifiers.Count; i++)
            {
                if (!(modifiers[i] is AbilityModifierCardData modifier)) continue;
                if (seen == target) return modifier;
                seen++;
            }
            return null;
        }

        private void CollectCards()
        {
            cards.Clear();
            IReadOnlyList<CardData> source = upgrades != null ? upgrades.ResolvedCardPool : null;
            if (source == null || source.Count == 0) source = catalog != null ? catalog.cards : null;
            if (source == null || source.Count == 0)
            {
                CardCatalog fallback = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);
                source = fallback != null ? fallback.cards : null;
            }
            if (source == null) return;

            var seen = new HashSet<string>();
            for (int i = 0; i < source.Count; i++)
            {
                if (source[i] is AbilityCardData card && card.abilityData != null && seen.Add(card.abilityData.id)) cards.Add(card);
            }
            cards.Sort((a, b) => string.Compare(a.abilityData.abilityName, b.abilityData.abilityName, StringComparison.OrdinalIgnoreCase));
        }
    }
}
#endif

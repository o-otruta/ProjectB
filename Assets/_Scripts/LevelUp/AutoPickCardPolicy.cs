using ProjectB.Abilities;
using ProjectB.Data;
using ProjectB.Elements;

namespace ProjectB.LevelUp
{
    /// <summary>Scores only cards that passed the run's normal offer rules.</summary>
    internal static class AutoPickCardPolicy
    {
        public static float Score(CardData card, HeroAbilities hero, RunRulesConfig rules)
        {
            float rarityWeight = rules != null ? rules.autoPickRarityWeight : RunRulesConfig.DEFAULT_AUTO_PICK_RARITY_WEIGHT;
            float score = (int)card.rarity * rarityWeight;
            if (card is AbilityCardData ability && ability.abilityData != null)
            {
                if (card.rarity >= CardRarity.Rare)
                    score += rules != null ? rules.autoPickNewRareBonus : RunRulesConfig.DEFAULT_AUTO_PICK_NEW_RARE_BONUS;
                if (ReactsWithOwned(ability.abilityData.element, hero))
                    score += rules != null ? rules.autoPickReactionBonus : RunRulesConfig.DEFAULT_AUTO_PICK_REACTION_BONUS;
            }
            else if (card is AbilityModifierCardData modifier && hero != null &&
                hero.GetActiveAbilityById(modifier.targetAbilityId) != null)
            {
                score += rules != null ? rules.autoPickActiveUpgradeBonus : RunRulesConfig.DEFAULT_AUTO_PICK_ACTIVE_UPGRADE_BONUS;
            }
            return score;
        }

        /// <summary>
        /// Sprint 21.7: the offered element reacts with the element of an active ability the hero already has
        /// (fire + poison, water + lightning, a second frost source...). Physical abilities never count: the hero's
        /// weapon already shatters frozen enemies, so another physical ability adds no new reaction.
        /// </summary>
        internal static bool ReactsWithOwned(Element offered, HeroAbilities hero)
        {
            if (offered == Element.None || hero == null) return false;
            var owned = hero.ActiveAbilities;
            for (int i = 0; i < owned.Count; i++)
            {
                ActiveAbility active = owned[i];
                if (active == null) continue;
                Element element = active.Element;
                if (element != Element.None && ElementRules.Reacts(offered, element)) return true;
            }
            return false;
        }
    }
}

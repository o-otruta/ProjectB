using ProjectB.Abilities;
using ProjectB.Data;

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
                if (hero != null && hero.WouldCompleteUnlockedSynergy(ability.abilityData.id))
                    score += rules != null ? rules.autoPickSynergyBonus : RunRulesConfig.DEFAULT_AUTO_PICK_SYNERGY_BONUS;
                if (card.rarity >= CardRarity.Rare)
                    score += rules != null ? rules.autoPickNewRareBonus : RunRulesConfig.DEFAULT_AUTO_PICK_NEW_RARE_BONUS;
            }
            else if (card is AbilityModifierCardData modifier && hero != null &&
                hero.GetActiveAbilityById(modifier.targetAbilityId) != null)
            {
                score += rules != null ? rules.autoPickActiveUpgradeBonus : RunRulesConfig.DEFAULT_AUTO_PICK_ACTIVE_UPGRADE_BONUS;
            }
            return score;
        }
    }
}

using ProjectB.Abilities;
using ProjectB.Data;

namespace ProjectB.LevelUp
{
    /// <summary>
    /// Weight of a card in the LevelUp roll. Rarity sets the base; a new ability whose element reacts with an active
    /// ability the hero already has is raised by <see cref="RunRulesConfig.reactiveAbilityCardWeight"/>. With two
    /// active slots a fresh run rarely held two reacting elements, so reactions (the game's pillar) barely showed up
    /// there (backlog #1).
    /// </summary>
    internal static class CardOfferWeights
    {
        public static float Weight(CardData card, HeroAbilities hero, RunRulesConfig rules)
        {
            float weight = Rarity(card.rarity);
            if (card is AbilityCardData ability && ability.abilityData != null &&
                AutoPickCardPolicy.ReactsWithOwned(ability.abilityData.element, hero))
            {
                weight *= rules != null ? rules.reactiveAbilityCardWeight : RunRulesConfig.DEFAULT_REACTIVE_ABILITY_CARD_WEIGHT;
            }
            return weight;
        }

        public static float Rarity(CardRarity rarity)
        {
            switch (rarity)
            {
                case CardRarity.Common: return 50f;
                case CardRarity.Rare: return 30f;
                case CardRarity.Epic: return 15f;
                case CardRarity.Legendary: return 5f;
                default: return 50f;
            }
        }
    }
}

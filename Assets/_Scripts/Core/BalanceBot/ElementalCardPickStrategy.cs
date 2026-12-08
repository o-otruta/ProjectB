#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using ProjectB.Abilities;
using ProjectB.Elements;
using ProjectB.LevelUp;

namespace ProjectB.Core.BalanceBot
{
    /// <summary>
    /// Sprint 21.7f: builds around reactions. While an active slot is open it takes a new active whose element reacts
    /// with an element the build already has (fire to poison, lightning to water, a second frost source...); with no
    /// elemental active yet, any elemental one. Every other pick is random like <see cref="RandomCardPickStrategy"/>
    /// and it never rerolls, so the gap to Random measures what reactions add, not smarter card choice.
    /// </summary>
    public sealed class ElementalCardPickStrategy : ICardPickStrategy
    {
        private const int MAX_OFFER = 8;

        private readonly Random rng;
        private readonly int[] candidates = new int[MAX_OFFER];

        public string StrategyId => "Elemental";

        public ElementalCardPickStrategy(int seed = 0)
        {
            rng = seed != 0 ? new Random(seed) : new Random();
        }

        public CardPickDecision Choose(CardPickContext context)
        {
            if (context == null) return CardPickDecision.PickSlot(0);
            int freeCount = Math.Min(context.FreeOfferCount, MAX_OFFER);
            if (freeCount <= 1) return CardPickDecision.PickSlot(0);

            int count = 0;
            for (int i = 0; i < freeCount; i++)
                if (IsElementalPick(context.OfferedCards[i], context)) candidates[count++] = i;

            return CardPickDecision.PickSlot(count > 0 ? candidates[rng.Next(0, count)] : rng.Next(0, freeCount));
        }

        /// <summary>
        /// A new active for an open slot that reacts with an equipped active, or the first elemental active of the
        /// build. Physical abilities never count: the hero's weapon already shatters frozen enemies.
        /// </summary>
        public static bool IsElementalPick(CardData card, CardPickContext context)
        {
            if (!(card is AbilityCardData ability) || ability.abilityData == null) return false;
            if (ability.abilityData.type != AbilityType.Active || !context.CanAddActive) return false;
            if (context.HasAbility != null && context.HasAbility(ability.abilityData.id)) return false;

            Element element = ability.abilityData.element;
            if (element == Element.None) return false;
            return ReactsWithEquipped(element, context) || !HasElementalActive(context);
        }

        private static bool ReactsWithEquipped(Element element, CardPickContext context)
        {
            var equipped = context.EquippedActiveElements;
            if (equipped == null) return false;
            for (int i = 0; i < equipped.Count; i++)
                if (equipped[i] != Element.None && ElementRules.Reacts(element, equipped[i])) return true;
            return false;
        }

        private static bool HasElementalActive(CardPickContext context)
        {
            var equipped = context.EquippedActiveElements;
            if (equipped == null) return false;
            for (int i = 0; i < equipped.Count; i++)
                if (equipped[i] != Element.None) return true;
            return false;
        }
    }
}
#endif

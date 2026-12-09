#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using ProjectB.Abilities;
using ProjectB.LevelUp;
using UnityEngine;

namespace ProjectB.UI.DevMenu
{
    /// <summary>
    /// Grant any ability, locked ones too, or level it up (owned ones show their level). Actives and passives are two
    /// lists; "+1 Slot" opens a slot of each kind for this run.
    /// </summary>
    public sealed class DevAbilitiesTab : IDevMenuTab
    {
        private readonly DevMenuContext c;
        private DevMenuBuilder list;
        private Transform listRoot;

        public DevAbilitiesTab(DevMenuContext context) => c = context;

        public string Title => "Abilities";

        public bool ShowingPassives { get; private set; }

        /// <summary>The ability buttons of the shown list (tests count them).</summary>
        public int ListedCount { get; private set; }

        public void Build(DevMenuBuilder b)
        {
            b.Button(() => $"Actives ({Count(AbilityType.Active)})", () => Show(false),
                () => ShowingPassives ? DevMenuStyle.Neutral : DevMenuStyle.TabActive);
            b.Button(() => $"Passives ({Count(AbilityType.Passive)})", () => Show(true),
                () => ShowingPassives ? DevMenuStyle.TabActive : DevMenuStyle.Neutral);
            b.Button("+1 Slot", () =>
            {
                c.Save?.AddBonusActiveSlots(1, false);
                c.Save?.AddBonusPassiveSlots(1, false);
                c.Granter?.ClearNotice();
            }, DevMenuStyle.Action);
            b.Text(StatusLine, DevMenuStyle.Status);
            listRoot = b.Group("AbilityList");
            list = b.Into(listRoot, 3);
            Rebuild();
        }

        public void OnShown()
        {
            c.Granter?.ClearNotice();
            Rebuild();
        }

        public void Show(bool passives)
        {
            ShowingPassives = passives;
            c.Granter?.ClearNotice();
            Rebuild();
        }

        private string StatusLine()
        {
            DevAbilityGranter granter = c.Granter;
            if (granter != null && !string.IsNullOrEmpty(granter.Notice)) return "<color=#FF9966>" + granter.Notice + "</color>";
            HeroAbilities abilities = c.Abilities;
            if (abilities == null) return "No hero";
            return $"Active {abilities.ActiveAbilities.Count}/{abilities.UnlockedActiveSlots}  |  " +
                   $"Passive {abilities.PassiveAbilities.Count}/{abilities.UnlockedPassiveSlots}  |  Lv cap {abilities.MaxAbilityLevel}";
        }

        private int Count(AbilityType type)
        {
            if (c.Granter == null) return 0;
            int count = 0;
            IReadOnlyList<AbilityCardData> cards = c.Granter.Cards;
            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i].abilityData.type == type) count++;
            }
            return count;
        }

        private void Rebuild()
        {
            if (list == null || c.Granter == null) return;
            list.Clear(listRoot);
            ListedCount = 0;
            AbilityType type = ShowingPassives ? AbilityType.Passive : AbilityType.Active;
            IReadOnlyList<AbilityCardData> cards = c.Granter.Cards;
            for (int i = 0; i < cards.Count; i++)
            {
                AbilityCardData card = cards[i];
                if (card.abilityData.type != type) continue;
                int level = c.Abilities != null ? c.Abilities.GetAbilityLevel(card.abilityData.id) : 0;
                string label = level > 0 ? $"{card.abilityData.abilityName}  Lv {level}" : card.abilityData.abilityName;
                list.Button(label, () =>
                {
                    c.Granter.GrantOrUpgrade(card);
                    Rebuild();
                }, level > 0 ? DevMenuStyle.On : DevMenuStyle.Neutral);
                ListedCount++;
            }
            list.EndRow();
        }
    }
}
#endif

using UnityEngine;
using ProjectB.LevelUp;

namespace ProjectB.Abilities
{
    public enum AbilityType
    {
        Active,
        Passive
    }

    public abstract class AbilityData : ScriptableObject
    {
        [Header("Base Info")]
        public string id;
        public string abilityName;
        [TextArea] public string description;
        [Header("Localization")]
        public string nameKey;
        public string descriptionKey;
        public Sprite icon;
        public AbilityType type;
        public CardRarity rarity = CardRarity.Common;

        [Header("Element (Sprint 21.7)")]
        [Tooltip("Element of this ability's hits. None = physical (can Shatter frozen enemies). Passives keep None")]
        public ProjectB.Elements.Element element = ProjectB.Elements.Element.None;

        public virtual bool HasElement => type == AbilityType.Active;

        /// <summary>
        /// Sprint 21.7e: the ability draws in puddles and clouds and carries their element (Elemental Vortex). Its
        /// cards show the air icon and "+ any puddle → Vortex".
        /// </summary>
        public virtual bool ElementalVortex => false;

        [Header("Meta Unlock")]
        [Tooltip("Если false — способность закрыта по умолчанию и разблокируется через SaveData.unlockedAbilityIds")]
        public bool unlockedByDefault = true;

        // Abstract factory method to allow data to spawn its specific ability script
        public abstract AbilityBase CreateAbility(Transform parent);
    }
}

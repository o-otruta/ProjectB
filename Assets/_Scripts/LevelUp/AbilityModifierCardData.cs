using UnityEngine;
using ProjectB.Abilities;

namespace ProjectB.LevelUp
{
    [CreateAssetMenu(fileName = "NewAbilityModifierCard", menuName = "ProjectB/Data/Cards/Ability Modifier Card")]
    public class AbilityModifierCardData : CardData
    {
        public string targetAbilityId;
        public ModifierType modifierType;
        public float value;

        [Header("Optional Secondary Modifier")]
        public bool hasSecondaryModifier;
        public ModifierType secondaryModifierType;
        public float secondaryValue;

        [Header("Pick Limit")]
        [Tooltip("How many times this modifier can be taken per run (0 = unlimited). Caps multiplicative stats " +
                 "(count, cooldown, slow) so high Path of Mastery levels grow through linear damage instead.")]
        [Min(0)] public int maxPicks;
    }
}

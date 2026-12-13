using UnityEngine;
using ProjectB.LevelUp;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Shared passive slot ("Weapon") occupied by hero weapon upgrades (Fire Rate, Multishot, Overcharge, Wide Sweep).
    /// Stored in Resources so runs equip it on the first weapon upgrade without adding it to the MainMenu AbilityCatalog.
    /// </summary>
    [CreateAssetMenu(fileName = "WeaponPassiveData", menuName = "ProjectB/Abilities/Weapon Passive Ability")]
    public class WeaponPassiveAbilityData : PassiveAbilityData
    {
        public const string ABILITY_ID = "Weapon";
        public const string RESOURCE_PATH = "Abilities/WeaponPassiveData";

        private static WeaponPassiveAbilityData fallbackInstance;

        public static WeaponPassiveAbilityData LoadDefault()
        {
            var asset = Resources.Load<WeaponPassiveAbilityData>(RESOURCE_PATH);
            if (asset != null) return asset;

            if (fallbackInstance == null)
            {
                fallbackInstance = CreateInstance<WeaponPassiveAbilityData>();
                fallbackInstance.name = "WeaponPassiveData";
                fallbackInstance.id = ABILITY_ID;
                fallbackInstance.abilityName = "Weapon";
                fallbackInstance.description = "Hero weapon upgrades share this passive slot.";
                fallbackInstance.nameKey = "ability.weapon.name";
                fallbackInstance.descriptionKey = "ability.weapon.desc";
                fallbackInstance.type = AbilityType.Passive;
                fallbackInstance.rarity = CardRarity.Common;
                fallbackInstance.unlockedByDefault = true;
            }
            return fallbackInstance;
        }

        public override AbilityBase CreateAbility(Transform parent)
        {
            var go = new GameObject($"Passive_{id}");
            go.transform.SetParent(parent, false);
            return go.AddComponent<WeaponPassiveAbility>();
        }
    }
}

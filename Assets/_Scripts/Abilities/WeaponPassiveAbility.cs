using UnityEngine;
using ProjectB.LevelUp;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Runtime passive component occupying the shared "Weapon" passive slot.
    /// Tracks accumulated weapon upgrade bonuses for inspection in Pause/LevelUp popups; never enters Overdrive.
    /// </summary>
    public class WeaponPassiveAbility : PassiveAbility
    {
        public float DamageBonusPercent { get; private set; }
        public float FireRateBonusPercent { get; private set; }
        public int ExtraProjectiles { get; private set; }
        public float RadiusBonusPercent { get; private set; }

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);
            DamageBonusPercent = 0f;
            FireRateBonusPercent = 0f;
            ExtraProjectiles = 0;
            RadiusBonusPercent = 0f;
        }

        public void RecordUpgrade(WeaponUpgradeType upgradeType, float value)
        {
            switch (upgradeType)
            {
                case WeaponUpgradeType.Power:
                    DamageBonusPercent += value;
                    break;
                case WeaponUpgradeType.FireRate:
                    FireRateBonusPercent += value;
                    break;
                case WeaponUpgradeType.Multishot:
                    ExtraProjectiles += Mathf.Max(1, Mathf.RoundToInt(value));
                    break;
                case WeaponUpgradeType.Radius:
                    RadiusBonusPercent += value;
                    break;
            }
        }

        public override void ApplyModifier(ModifierType type, float value)
        {
            // Weapon upgrades enter through HeroAbilities.ApplyWeaponUpgradeSlot.
        }
    }
}

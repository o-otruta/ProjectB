using UnityEngine;

namespace ProjectB.LevelUp
{
    public enum StatType
    {
        MoveSpeed = 1,
        Armor = 3,
        MagnetRadius = 4,
        FullHeal = 5,
        XpBonusPercent = 6,
        CoinBag = 7
    }

    [CreateAssetMenu(fileName = "NewStatUpgradeCard", menuName = "ProjectB/Data/Cards/Stat Upgrade Card")]
    public class StatUpgradeCardData : CardData
    {
        public StatType statType = StatType.MagnetRadius;
        public float value;
    }
}

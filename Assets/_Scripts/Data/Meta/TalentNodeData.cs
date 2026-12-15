using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectB.Data
{
    /// <summary>
    /// Star kind on the Constellation map (Sprint 21.6).
    /// <see cref="Leveled"/> — round star with levels bought with coins;
    /// <see cref="Key"/> — rounded-square star bought once with Boss Shards.
    /// Value 2 belonged to the removed synergy stars (21.7); do not reuse it.
    /// </summary>
    public enum TalentNodeType
    {
        Origin = 0,
        Leveled = 1,
        Key = 3
    }

    /// <summary>Branch the star belongs to (colour and label on the map). Value 5 was the removed synergy branch (21.7).</summary>
    public enum TalentBranch
    {
        Core = 0,
        Attack = 1,
        Defense = 2,
        Loot = 3,
        Abilities = 4
    }

    /// <summary>
    /// Effects granted permanently by Constellation stars. Values are per level and additive across stars
    /// (total = value × level), except <see cref="AbilityMaxLevel"/>, where the highest bought value wins.
    /// Percent effects use whole numbers (10 = +10%). Never reuse numbers: append new values at the end.
    /// </summary>
    public enum TalentEffectType
    {
        None = 0,
        CritChancePercent = 1,
        GlobalAreaPercent = 2,
        BossDamagePercent = 3,
        CooldownReductionPercent = 4,
        ArmorFlat = 5,
        HealingPercent = 6,
        IFrameSeconds = 7,
        UltimateCooldownPercent = 8,
        CoinGainPercent = 9,
        FreeRerolls = 10,
        BarrelRespawnBonus = 11,
        SecretAndShrineRewardPercent = 12,
        BonusActiveSlots = 13,
        BonusPassiveSlots = 14,
        SecondWind = 15,
        CrystalCoinBonus = 16,
        MaxHpPercent = 17,
        MoveSpeedPercent = 18,
        XpGainPercent = 19,
        GlobalDamagePercent = 20,
        /// <summary>Raises the per-run ability level cap to this value (max across bought stars, not summed).</summary>
        AbilityMaxLevel = 21,
        /// <summary>+N% to the critical hit multiplier (10 = +0.1×).</summary>
        CritDamagePercent = 22,
        MagnetPercent = 23,
        /// <summary>Hero starts the run this many levels higher.</summary>
        StartLevel = 24,
        /// <summary>HP restored per second (fractional, accumulated).</summary>
        RegenPerSecond = 25,
        /// <summary>Non-boss enemies at or below this % of max HP die on any hit.</summary>
        ExecuteThresholdPercent = 26,
        /// <summary>Extra Boss Shards per mini-boss kill.</summary>
        MiniBossBonusShards = 27,
        /// <summary>Cards that can be banished from the level-up pool per run.</summary>
        BanishCharges = 28,
        /// <summary>
        /// % less element damage on the hero (Burning, Poisoned, current, Explosion — own and enemy puddles alike) and
        /// shorter Freeze / Stun slows (22.4g, star "Elemental Protection").
        /// </summary>
        ElementProtectionPercent = 29,
        /// <summary>Hours added to the offline income cap (22.7a, star "Offline Income").</summary>
        OfflineIncomeHours = 30,
        /// <summary>% added to the offline income rate (22.7a, star "Offline Income").</summary>
        OfflineIncomePercent = 31,
        /// <summary>% added to the coins a claimed quest pays, counted from the base share of the best run (star "Coins for Quests").</summary>
        QuestCoinsPercent = 32,
        /// <summary>Percentage points added to the chance that an enemy drops a healing heart (star "Heart Chance").</summary>
        HeartDropChancePercent = 33
    }

    [Serializable]
    public struct TalentEffect
    {
        public TalentEffectType type;
        public float value;

        public TalentEffect(TalentEffectType type, float value)
        {
            this.type = type;
            this.value = value;
        }
    }

    public enum TalentCurrency
    {
        None = 0,
        Coins = 1,
        Shards = 2
    }

    [CreateAssetMenu(fileName = "TalentNode", menuName = "ProjectB/Meta/Talent Node")]
    public class TalentNodeData : ScriptableObject
    {
        [Header("Identity")]
        public string id;
        public string displayName;
        [TextArea(2, 4)] public string description;
        [Header("Localization")]
        public string nameKey;
        public string descriptionKey;
        [Tooltip("Localization keys substituted into the description format as {0}, {1}….")]
        public List<string> descriptionArgKeys = new List<string>();
        [Tooltip("Optional key of the per-level value format, e.g. \"+{0}% to all damage\". Empty = talent.<id>.value.")]
        public string valueKey;
        public Sprite icon;
        public TalentNodeType nodeType = TalentNodeType.Leveled;
        public TalentBranch branch = TalentBranch.Core;

        [Header("Layout (canvas units, Origin at 0,0, Y up)")]
        public Vector2 position;

        [Header("Graph")]
        [Tooltip("Star opens when ANY of these stars has at least one level. Origin counts as bought.")]
        public List<string> prerequisiteIds = new List<string>();

        [Header("Levels & Cost")]
        [Tooltip("Leveled: ≥ 2. Key: 1.")]
        [Min(1)] public int maxLevel = 1;
        [Tooltip("Leveled only: coins for level 1. Price = round(base × mult^level / 5) × 5.")]
        [Min(0)] public int coinBaseCost;
        [Tooltip("Leveled only: price multiplier per bought level.")]
        [Min(1f)] public float coinCostMultiplier = 1.3f;
        [Tooltip("Key only: Boss Shards for the single purchase.")]
        [Min(0)] public int shardCost;

        [Header("Effects (per level)")]
        public List<TalentEffect> effects = new List<TalentEffect>();

        public string ValueKey => string.IsNullOrEmpty(valueKey) ? $"talent.{id}.value" : valueKey;

        public bool IsOrigin => nodeType == TalentNodeType.Origin;
        public bool IsLeveled => nodeType == TalentNodeType.Leveled;
        /// <summary>Rounded-square star bought once with Boss Shards.</summary>
        public bool IsKeyShaped => nodeType == TalentNodeType.Key;
        public TalentCurrency Currency => IsLeveled ? TalentCurrency.Coins : (IsKeyShaped ? TalentCurrency.Shards : TalentCurrency.None);
        public int MaxLevel => IsOrigin ? 0 : (IsLeveled ? Mathf.Max(1, maxLevel) : 1);

        /// <summary>Price of the next level when <paramref name="currentLevel"/> levels are bought (-1 when maxed / Origin).</summary>
        public int GetCostForLevel(int currentLevel)
        {
            if (IsOrigin || currentLevel < 0 || currentLevel >= MaxLevel) return -1;
            if (IsKeyShaped) return Mathf.Max(0, shardCost);
            return CoinCost(coinBaseCost, coinCostMultiplier, currentLevel);
        }

        public static int CoinCost(int baseCost, float multiplier, int level)
        {
            double raw = baseCost * Math.Pow(multiplier, Math.Max(0, level));
            return (int)Math.Round(raw / 5.0, MidpointRounding.AwayFromZero) * 5;
        }

        /// <summary>Effect value of a single level.</summary>
        public float GetEffectValue(TalentEffectType type)
        {
            if (effects == null) return 0f;
            float sum = 0f;
            for (int i = 0; i < effects.Count; i++)
            {
                if (effects[i].type == type) sum += effects[i].value;
            }
            return sum;
        }

        /// <summary>Returns an empty string when the data is consistent, otherwise the first problem found.</summary>
        public string Validate()
        {
            if (string.IsNullOrEmpty(id)) return "missing id";
            switch (nodeType)
            {
                case TalentNodeType.Leveled:
                    if (maxLevel < 2) return $"{id}: leveled star needs maxLevel >= 2";
                    if (coinBaseCost <= 0) return $"{id}: leveled star needs a coin price";
                    if (shardCost != 0) return $"{id}: leveled star must not cost shards";
                    break;
                case TalentNodeType.Key:
                    if (maxLevel != 1) return $"{id}: key star needs maxLevel = 1";
                    if (shardCost <= 0) return $"{id}: key star needs a shard price";
                    if (coinBaseCost != 0) return $"{id}: key star must not cost coins";
                    break;
            }
            return string.Empty;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            string problem = Validate();
            if (!string.IsNullOrEmpty(problem)) Debug.LogWarning($"[TalentNodeData] {problem}", this);
        }
#endif
    }
}

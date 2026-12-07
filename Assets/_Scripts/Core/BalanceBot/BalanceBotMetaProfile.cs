#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using UnityEngine;
using ProjectB.Abilities;
using ProjectB.Data;
using ProjectB.LevelUp;
using ProjectB.Meta;

namespace ProjectB.Core.BalanceBot
{
    public enum BalanceBotMetaTier
    {
        Fresh = 0,
        Mid = 1,
        Full = 2,
        Custom = 3
    }

    [CreateAssetMenu(fileName = "BalanceBotMetaProfile", menuName = "ProjectB/Debug/Balance Bot Meta Profile")]
    public class BalanceBotMetaProfile : ScriptableObject
    {
        public string profileId = "Fresh";
        public BalanceBotMetaTier tier = BalanceBotMetaTier.Fresh;

        [Header("FTUE Suppression")]
        [Min(1)] public int initialTotalRuns = 10;

        [Header("Custom Overrides (used when tier == Custom)")]
        [Tooltip("Fraction of levels bought on every round Constellation star.")]
        [UnityEngine.Serialization.FormerlySerializedAs("customMetaUpgradeFraction")]
        [Range(0f, 1f)] public float customLeveledFraction = 0.5f;
        [Range(0, 3)] public int customBonusActiveSlots;
        [Range(0, 3)] public int customBonusPassiveSlots;
        [Tooltip("Key / synergy stars bought (level 1).")]
        public List<string> customUnlockedTalentIds = new List<string>();
        public List<string> customUnlockedAbilityIds = new List<string>();

        /// <summary>Mid profile (Sprint 21.6): first slot pair, Max level 5 and the first four synergies.</summary>
        public static readonly string[] MidKeyStarIds =
        {
            "abl_active_1", "abl_passive_1", "abl_cap_5",
            "syn_blade_storm", "syn_aegis_phalanx", "syn_steam_blast", "syn_thunder_storm"
        };

        public string ResolvedProfileId => !string.IsNullOrEmpty(profileId) ? profileId : tier.ToString();

        public SaveData BuildSaveData(
            string selectedHeroId,
            TalentTreeData talentTree = null,
            IReadOnlyList<AbilityData> allAbilities = null,
            HeroCatalog heroCatalog = null)
        {
            var data = new SaveData
            {
                selectedHeroId = string.IsNullOrEmpty(selectedHeroId) ? "knight" : selectedHeroId,
                totalRuns = Mathf.Max(1, initialTotalRuns),
                ftueStarterCoinsGranted = true,
                ftueMenuFlowCompleted = true,
                ftueShardHintShown = true,
                coins = 0,
                bossShards = 0,
                musicVolume = 0f,
                sfxVolume = 0f
            };

            // Always ensure the requested test hero is unlocked so SelectedHeroService can select it
            if (!data.unlockedHeroIds.Contains(data.selectedHeroId))
            {
                data.unlockedHeroIds.Add(data.selectedHeroId);
            }

            if (talentTree == null)
            {
                talentTree = Resources.Load<TalentTreeData>(TalentTreeData.RESOURCE_PATH);
            }
            if (allAbilities == null || allAbilities.Count == 0)
            {
                allAbilities = LoadAbilitiesFromCardCatalog();
            }
            if (heroCatalog == null)
            {
                heroCatalog = Resources.Load<HeroCatalog>(SelectedHeroService.CATALOG_RESOURCE_PATH);
            }

            switch (tier)
            {
                case BalanceBotMetaTier.Fresh:
                    // Empty star map, zero extra slots, only default-unlocked abilities
                    break;

                case BalanceBotMetaTier.Mid:
                    ApplyLeveledFraction(data, talentTree, 0.5f);
                    ApplyKeyStars(data, talentTree, MidKeyStarIds);
                    ApplyAbilityUnlocks(data, allAbilities, 0.5f);
                    data.bonusActiveSlots = 1;
                    data.bonusPassiveSlots = 1;
                    UnlockAllHeroes(data, heroCatalog);
                    break;

                case BalanceBotMetaTier.Full:
                    ApplyLeveledFraction(data, talentTree, 1f);
                    ApplyAllKeyStars(data, talentTree);
                    ApplyAbilityUnlocks(data, allAbilities, 1f);
                    data.bonusActiveSlots = 3;
                    data.bonusPassiveSlots = 3;
                    UnlockAllHeroes(data, heroCatalog);
                    break;

                case BalanceBotMetaTier.Custom:
                    ApplyLeveledFraction(data, talentTree, customLeveledFraction);
                    data.bonusActiveSlots = Mathf.Clamp(customBonusActiveSlots, 0, 3);
                    data.bonusPassiveSlots = Mathf.Clamp(customBonusPassiveSlots, 0, 3);
                    if (customUnlockedTalentIds != null)
                    {
                        ApplyKeyStars(data, talentTree, customUnlockedTalentIds);
                    }
                    if (customUnlockedAbilityIds != null)
                    {
                        for (int i = 0; i < customUnlockedAbilityIds.Count; i++)
                        {
                            string aid = customUnlockedAbilityIds[i];
                            if (!string.IsNullOrEmpty(aid) && !data.unlockedAbilityIds.Contains(aid))
                            {
                                data.unlockedAbilityIds.Add(aid);
                            }
                        }
                    }
                    UnlockAllHeroes(data, heroCatalog);
                    break;
            }

            return data;
        }

        /// <summary>Buys round(maxLevel × fraction) levels (at least 1 when fraction &gt; 0) on every round star.</summary>
        private static void ApplyLeveledFraction(SaveData data, TalentTreeData talentTree, float fraction)
        {
            if (talentTree == null || talentTree.nodes == null || fraction <= 0f) return;
            float clamped = Mathf.Clamp01(fraction);
            for (int i = 0; i < talentTree.nodes.Count; i++)
            {
                TalentNodeData node = talentTree.nodes[i];
                if (node == null || !node.IsLeveled || string.IsNullOrEmpty(node.id)) continue;
                int level = Mathf.Clamp(Mathf.RoundToInt(node.MaxLevel * clamped), 1, node.MaxLevel);
                data.talentLevels[node.id] = level;
            }
        }

        private static void ApplyKeyStars(SaveData data, TalentTreeData talentTree, IReadOnlyList<string> ids)
        {
            if (talentTree == null || ids == null) return;
            for (int i = 0; i < ids.Count; i++)
            {
                TalentNodeData node = talentTree.GetById(ids[i]);
                if (node != null && node.IsKeyShaped) data.talentLevels[node.id] = 1;
            }
        }

        private static void ApplyAllKeyStars(SaveData data, TalentTreeData talentTree)
        {
            if (talentTree == null || talentTree.nodes == null) return;
            for (int i = 0; i < talentTree.nodes.Count; i++)
            {
                TalentNodeData node = talentTree.nodes[i];
                if (node != null && node.IsKeyShaped && !string.IsNullOrEmpty(node.id)) data.talentLevels[node.id] = 1;
            }
        }

        private static void ApplyAbilityUnlocks(SaveData data, IReadOnlyList<AbilityData> allAbilities, float fraction)
        {
            if (allAbilities == null || fraction <= 0f) return;
            var locked = new List<AbilityData>();
            for (int i = 0; i < allAbilities.Count; i++)
            {
                AbilityData ab = allAbilities[i];
                if (ab != null && !ab.unlockedByDefault && !string.IsNullOrEmpty(ab.id))
                {
                    locked.Add(ab);
                }
            }

            locked.Sort((a, b) =>
            {
                int rarityCmp = a.rarity.CompareTo(b.rarity);
                return rarityCmp != 0 ? rarityCmp : string.CompareOrdinal(a.id, b.id);
            });

            int count = Mathf.Clamp(Mathf.RoundToInt(locked.Count * Mathf.Clamp01(fraction)), 0, locked.Count);
            for (int i = 0; i < count; i++)
            {
                if (!data.unlockedAbilityIds.Contains(locked[i].id))
                {
                    data.unlockedAbilityIds.Add(locked[i].id);
                }
            }
        }

        private static void UnlockAllHeroes(SaveData data, HeroCatalog heroCatalog)
        {
            if (heroCatalog == null || heroCatalog.heroes == null) return;
            for (int i = 0; i < heroCatalog.heroes.Count; i++)
            {
                HeroData hero = heroCatalog.heroes[i];
                if (hero != null && !string.IsNullOrEmpty(hero.id) && !data.unlockedHeroIds.Contains(hero.id))
                {
                    data.unlockedHeroIds.Add(hero.id);
                }
            }
        }

        private static IReadOnlyList<AbilityData> LoadAbilitiesFromCardCatalog()
        {
            var catalog = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);
            if (catalog == null || catalog.cards == null) return Array.Empty<AbilityData>();

            var list = new List<AbilityData>(32);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < catalog.cards.Count; i++)
            {
                if (catalog.cards[i] is AbilityCardData ac && ac.abilityData != null && !string.IsNullOrEmpty(ac.abilityData.id))
                {
                    if (seen.Add(ac.abilityData.id))
                    {
                        list.Add(ac.abilityData);
                    }
                }
            }
            return list;
        }
    }
}
#endif

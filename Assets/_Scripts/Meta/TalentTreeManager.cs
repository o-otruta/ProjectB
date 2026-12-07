using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer;
using ProjectB.Data;

namespace ProjectB.Meta
{
    public enum TalentNodeState
    {
        Locked = 0,
        Available = 1,
        /// <summary>At least one level bought, more levels left.</summary>
        Partial = 2,
        /// <summary>All levels bought.</summary>
        Maxed = 3
    }

    /// <summary>
    /// How much of a star the map shows (Sprint 21.6, fog of war — author decisions 07.12.2026, no exceptions):
    /// open / bought stars are revealed, a locked star next to a revealed one is glimpsed as a bright, non-clickable
    /// little star, the rest is hidden (a faint dot like the background stars).
    /// </summary>
    public enum TalentNodeVisibility
    {
        Hidden = 0,
        Glimpse = 1,
        Revealed = 2
    }

    public enum TalentUnlockResult
    {
        Success = 0,
        UnknownNode = 1,
        MaxLevel = 2,
        NotConnected = 3,
        NotEnoughShards = 4,
        NotEnoughCoins = 5
    }

    /// <summary>
    /// Constellation star map (Sprint 21.6): one meta screen for coins and Boss Shards.
    /// Round stars (<see cref="TalentNodeType.Leveled"/>) have levels bought with coins; rounded-square stars
    /// (<see cref="TalentNodeType.Key"/> / <see cref="TalentNodeType.Synergy"/>) are bought once with Boss Shards.
    /// A star opens when any parent has at least one level (Origin counts as bought).
    /// Levels persist in <see cref="SaveData.talentLevels"/>. Grants ability slots through
    /// <see cref="IAbilitySlotBonusProvider"/> and gates reactive synergies through <see cref="ISynergyUnlockProvider"/>.
    /// </summary>
    public class TalentTreeManager : IAbilitySlotBonusProvider, ISynergyUnlockProvider, IDisposable
    {
        private static readonly int EffectTypeCount = Enum.GetValues(typeof(TalentEffectType)).Length + 4;

        private readonly SaveManager saveManager;
        private readonly AbilitySlotService slotService;
        private readonly TalentTreeData treeData;
        private readonly Dictionary<string, TalentNodeData> nodesById = new Dictionary<string, TalentNodeData>(StringComparer.Ordinal);
        private readonly List<TalentNodeData> orderedNodes = new List<TalentNodeData>();
        private readonly HashSet<string> gatedSynergyIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly float[] effectTotals;
        private readonly float[] effectHighest;
        private bool effectsDirty = true;
        private bool disposed;

        public TalentTreeData TreeData => treeData;
        public IReadOnlyCollection<TalentNodeData> Nodes => nodesById.Values;
        /// <summary>Stars in asset order (stable for UI and tests).</summary>
        public IReadOnlyList<TalentNodeData> OrderedNodes => orderedNodes;
        public int BossShards => saveManager != null ? saveManager.BossShards : 0;
        public int Coins => saveManager?.Data != null ? saveManager.Data.coins : 0;

        public event Action OnSlotBonusesChanged;
        public event Action<TalentNodeData, int> OnTalentLevelChanged;
        public event Action OnTreeChanged;

        [Inject]
        public TalentTreeManager(SaveManager saveManager, AbilitySlotService slotService = null)
            : this(saveManager, Resources.Load<TalentTreeData>(TalentTreeData.RESOURCE_PATH), slotService)
        {
        }

        public TalentTreeManager(SaveManager saveManager, TalentTreeData treeData, AbilitySlotService slotService = null)
        {
            this.saveManager = saveManager;
            this.treeData = treeData;
            this.slotService = slotService;
            int size = Mathf.Max(32, EffectTypeCount);
            effectTotals = new float[size];
            effectHighest = new float[size];

            if (treeData != null && treeData.nodes != null)
            {
                for (int i = 0; i < treeData.nodes.Count; i++)
                {
                    TalentNodeData node = treeData.nodes[i];
                    if (node == null || string.IsNullOrEmpty(node.id) || nodesById.ContainsKey(node.id)) continue;
                    nodesById.Add(node.id, node);
                    orderedNodes.Add(node);
                    if (node.nodeType == TalentNodeType.Synergy && !string.IsNullOrEmpty(node.synergyId))
                    {
                        gatedSynergyIds.Add(node.synergyId);
                    }
                }
            }

            if (this.saveManager != null)
            {
                this.saveManager.OnDataChanged += HandleSaveDataChanged;
            }

            slotService?.RegisterBonusProvider(this);
        }

        public TalentNodeData GetNode(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            nodesById.TryGetValue(id, out TalentNodeData node);
            return node;
        }

        // --- Levels ---

        public int GetLevel(string id) => GetLevel(GetNode(id));

        public int GetLevel(TalentNodeData node)
        {
            if (node == null) return 0;
            if (node.IsOrigin) return 1;
            int level = saveManager != null ? saveManager.GetTalentLevel(node.id) : 0;
            return Mathf.Clamp(level, 0, node.MaxLevel);
        }

        public int GetMaxLevel(string id)
        {
            TalentNodeData node = GetNode(id);
            return node != null ? node.MaxLevel : 0;
        }

        public bool IsMaxed(string id) => IsMaxed(GetNode(id));

        public bool IsMaxed(TalentNodeData node) => node != null && (node.IsOrigin || GetLevel(node) >= node.MaxLevel);

        /// <summary>True when the star has at least one level (Origin always).</summary>
        public bool IsBought(string id) => GetLevel(id) > 0;

        /// <summary>Stars with at least one level, Origin excluded.</summary>
        public int BoughtStarCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < orderedNodes.Count; i++)
                {
                    TalentNodeData node = orderedNodes[i];
                    if (!node.IsOrigin && GetLevel(node) > 0) count++;
                }
                return count;
            }
        }

        /// <summary>Bought key stars (Key type only, synergies excluded).</summary>
        public int BoughtKeyCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < orderedNodes.Count; i++)
                {
                    TalentNodeData node = orderedNodes[i];
                    if (node.nodeType == TalentNodeType.Key && GetLevel(node) > 0) count++;
                }
                return count;
            }
        }

        /// <summary>Sum of levels bought on round stars.</summary>
        public int LeveledLevelsBought
        {
            get
            {
                int count = 0;
                for (int i = 0; i < orderedNodes.Count; i++)
                {
                    TalentNodeData node = orderedNodes[i];
                    if (node.IsLeveled) count += GetLevel(node);
                }
                return count;
            }
        }

        /// <summary>Bought levels across all stars (Origin excluded).</summary>
        public int TotalLevelsBought
        {
            get
            {
                int count = 0;
                for (int i = 0; i < orderedNodes.Count; i++)
                {
                    if (!orderedNodes[i].IsOrigin) count += GetLevel(orderedNodes[i]);
                }
                return count;
            }
        }

        /// <summary>All purchasable levels across all stars (Origin excluded).</summary>
        public int TotalLevels
        {
            get
            {
                int count = 0;
                for (int i = 0; i < orderedNodes.Count; i++)
                {
                    count += orderedNodes[i].MaxLevel;
                }
                return count;
            }
        }

        public void GetBranchProgress(TalentBranch branch, out int bought, out int total)
        {
            bought = 0;
            total = 0;
            for (int i = 0; i < orderedNodes.Count; i++)
            {
                TalentNodeData node = orderedNodes[i];
                if (node.branch != branch || node.IsOrigin) continue;
                bought += GetLevel(node);
                total += node.MaxLevel;
            }
        }

        // --- Graph ---

        /// <summary>Open = Origin, no parents, or any parent with at least one level.</summary>
        public bool IsConnected(TalentNodeData node)
        {
            if (node == null) return false;
            if (node.IsOrigin) return true;
            if (node.prerequisiteIds == null || node.prerequisiteIds.Count == 0) return true;

            for (int i = 0; i < node.prerequisiteIds.Count; i++)
            {
                if (GetLevel(node.prerequisiteIds[i]) > 0) return true;
            }
            return false;
        }

        public TalentNodeState GetState(TalentNodeData node)
        {
            if (node == null) return TalentNodeState.Locked;
            if (node.IsOrigin) return TalentNodeState.Maxed;
            int level = GetLevel(node);
            if (level >= node.MaxLevel) return TalentNodeState.Maxed;
            if (level > 0) return TalentNodeState.Partial;
            return IsConnected(node) ? TalentNodeState.Available : TalentNodeState.Locked;
        }

        public TalentNodeState GetState(string id) => GetState(GetNode(id));

        /// <summary>
        /// Fog of war: Origin, bought and open stars are <see cref="TalentNodeVisibility.Revealed"/>; a locked star linked
        /// to a revealed one (as its parent or its child) is a <see cref="TalentNodeVisibility.Glimpse"/>; the rest is hidden.
        /// Derived from the saved levels only — nothing extra is stored.
        /// </summary>
        public TalentNodeVisibility GetVisibility(TalentNodeData node)
        {
            if (node == null) return TalentNodeVisibility.Hidden;
            if (GetState(node) != TalentNodeState.Locked) return TalentNodeVisibility.Revealed;

            if (node.prerequisiteIds != null)
            {
                for (int i = 0; i < node.prerequisiteIds.Count; i++)
                {
                    TalentNodeData parent = GetNode(node.prerequisiteIds[i]);
                    if (parent != null && GetState(parent) != TalentNodeState.Locked) return TalentNodeVisibility.Glimpse;
                }
            }

            for (int i = 0; i < orderedNodes.Count; i++)
            {
                TalentNodeData child = orderedNodes[i];
                if (child == node || child.prerequisiteIds == null || !child.prerequisiteIds.Contains(node.id)) continue;
                if (GetState(child) != TalentNodeState.Locked) return TalentNodeVisibility.Glimpse;
            }
            return TalentNodeVisibility.Hidden;
        }

        public TalentNodeVisibility GetVisibility(string id) => GetVisibility(GetNode(id));

        /// <summary>A link is drawn when one end is revealed and the other is at least glimpsed.</summary>
        public static bool IsLinkVisible(TalentNodeVisibility a, TalentNodeVisibility b)
        {
            return (a == TalentNodeVisibility.Revealed || b == TalentNodeVisibility.Revealed)
                && a != TalentNodeVisibility.Hidden && b != TalentNodeVisibility.Hidden;
        }

        // --- Buying ---

        /// <summary>Price of the next level. Returns false when the star is unknown, Origin or maxed.</summary>
        public bool GetNextCost(string id, out TalentCurrency currency, out int amount)
        {
            TalentNodeData node = GetNode(id);
            currency = node != null ? node.Currency : TalentCurrency.None;
            amount = node != null ? node.GetCostForLevel(GetLevel(node)) : -1;
            return node != null && amount >= 0 && currency != TalentCurrency.None;
        }

        public TalentUnlockResult CanBuy(string id)
        {
            TalentNodeData node = GetNode(id);
            if (node == null || node.IsOrigin) return TalentUnlockResult.UnknownNode;
            int level = GetLevel(node);
            if (level >= node.MaxLevel) return TalentUnlockResult.MaxLevel;
            if (!IsConnected(node)) return TalentUnlockResult.NotConnected;

            int cost = node.GetCostForLevel(level);
            if (node.IsLeveled)
            {
                return Coins >= cost ? TalentUnlockResult.Success : TalentUnlockResult.NotEnoughCoins;
            }
            return BossShards >= cost ? TalentUnlockResult.Success : TalentUnlockResult.NotEnoughShards;
        }

        /// <summary>Buys one level: coins for round stars, Boss Shards for key stars.</summary>
        public TalentUnlockResult TryBuy(string id)
        {
            TalentUnlockResult check = CanBuy(id);
            if (check != TalentUnlockResult.Success) return check;

            TalentNodeData node = GetNode(id);
            int level = GetLevel(node);
            int cost = node.GetCostForLevel(level);
            bool paid = node.IsLeveled
                ? saveManager.SpendCoins(cost, saveImmediately: false)
                : saveManager.SpendBossShards(cost, saveImmediately: false);
            if (!paid)
            {
                return node.IsLeveled ? TalentUnlockResult.NotEnoughCoins : TalentUnlockResult.NotEnoughShards;
            }

            bool grantsSlots = node.GetEffectValue(TalentEffectType.BonusActiveSlots) > 0f ||
                               node.GetEffectValue(TalentEffectType.BonusPassiveSlots) > 0f;

            int newLevel = level + 1;
            effectsDirty = true;
            saveManager.SetTalentLevel(id, newLevel, saveImmediately: true);

            OnTalentLevelChanged?.Invoke(node, newLevel);
            OnTreeChanged?.Invoke();
            if (grantsSlots)
            {
                OnSlotBonusesChanged?.Invoke();
            }

            return TalentUnlockResult.Success;
        }

        /// <summary>Cheapest open round star whose next level the player can pay for right now (null when none).</summary>
        public TalentNodeData GetCheapestAffordableLeveled() => GetCheapestLeveled(out _, affordableOnly: true);

        /// <summary>
        /// Cheapest open round star by next-level price, affordable or not (ties broken by id).
        /// Used by FTUE top-up and the Game Over "next upgrade" goal.
        /// </summary>
        public TalentNodeData GetCheapestLeveled(out int cost, bool affordableOnly = false)
        {
            TalentNodeData best = null;
            cost = -1;
            int coins = Coins;
            for (int i = 0; i < orderedNodes.Count; i++)
            {
                TalentNodeData node = orderedNodes[i];
                if (!node.IsLeveled || !IsConnected(node)) continue;
                int price = node.GetCostForLevel(GetLevel(node));
                if (price < 0) continue;
                if (affordableOnly && price > coins) continue;
                if (best == null || price < cost || (price == cost && string.CompareOrdinal(node.id, best.id) < 0))
                {
                    best = node;
                    cost = price;
                }
            }
            return best;
        }

        /// <summary>Number of stars whose next level can be bought right now (hub badge).</summary>
        public int GetAffordableCount()
        {
            int count = 0;
            for (int i = 0; i < orderedNodes.Count; i++)
            {
                TalentNodeData node = orderedNodes[i];
                if (!node.IsOrigin && CanBuy(node.id) == TalentUnlockResult.Success) count++;
            }
            return count;
        }

        public bool CanAffordAny()
        {
            for (int i = 0; i < orderedNodes.Count; i++)
            {
                TalentNodeData node = orderedNodes[i];
                if (!node.IsOrigin && CanBuy(node.id) == TalentUnlockResult.Success) return true;
            }
            return false;
        }

        // --- Effects ---

        /// <summary>Sum of value × level of an effect across all stars (cached).</summary>
        public float GetTotalEffect(TalentEffectType type)
        {
            if (effectsDirty) RecalculateEffects();
            int idx = (int)type;
            return idx >= 0 && idx < effectTotals.Length ? effectTotals[idx] : 0f;
        }

        public bool HasEffect(TalentEffectType type) => GetTotalEffect(type) > 0f;

        /// <summary>Highest value × level of an effect on a single bought star (0 when none, cached).</summary>
        public float GetHighestEffect(TalentEffectType type)
        {
            if (effectsDirty) RecalculateEffects();
            int idx = (int)type;
            return idx >= 0 && idx < effectHighest.Length ? effectHighest[idx] : 0f;
        }

        /// <summary>
        /// Ability level cap granted by "Max level" stars (highest bought star wins, 0 = none).
        /// The run-wide base cap lives in <see cref="RunRulesConfig.baseAbilityMaxLevel"/>.
        /// </summary>
        public int GetAbilityLevelCapBonus() => Mathf.Max(0, Mathf.RoundToInt(GetHighestEffect(TalentEffectType.AbilityMaxLevel)));

        private void RecalculateEffects()
        {
            Array.Clear(effectTotals, 0, effectTotals.Length);
            Array.Clear(effectHighest, 0, effectHighest.Length);
            for (int n = 0; n < orderedNodes.Count; n++)
            {
                TalentNodeData node = orderedNodes[n];
                if (node.effects == null || node.effects.Count == 0) continue;
                int level = GetLevel(node);
                if (level <= 0 || node.IsOrigin) continue;

                for (int i = 0; i < node.effects.Count; i++)
                {
                    int idx = (int)node.effects[i].type;
                    if (idx <= 0 || idx >= effectTotals.Length) continue;
                    float value = node.effects[i].value * level;
                    effectTotals[idx] += value;
                    if (value > effectHighest[idx]) effectHighest[idx] = value;
                }
            }
            effectsDirty = false;
        }

        // --- IAbilitySlotBonusProvider ---

        public int GetBonusActiveSlots() => Mathf.Max(0, Mathf.RoundToInt(GetTotalEffect(TalentEffectType.BonusActiveSlots)));
        public int GetBonusPassiveSlots() => Mathf.Max(0, Mathf.RoundToInt(GetTotalEffect(TalentEffectType.BonusPassiveSlots)));

        // --- ISynergyUnlockProvider ---

        /// <summary>
        /// A synergy that has a star on the map is unlocked only when that star is bought.
        /// Synergies without a star (or a missing tree asset) are never gated.
        /// </summary>
        public bool IsSynergyUnlocked(string synergyId)
        {
            if (string.IsNullOrEmpty(synergyId)) return false;
            if (!gatedSynergyIds.Contains(synergyId)) return true;

            for (int i = 0; i < orderedNodes.Count; i++)
            {
                TalentNodeData node = orderedNodes[i];
                if (node.nodeType == TalentNodeType.Synergy && node.synergyId == synergyId && GetLevel(node) > 0)
                {
                    return true;
                }
            }
            return false;
        }

        public TalentNodeData FindSynergyNode(string synergyId)
        {
            if (string.IsNullOrEmpty(synergyId)) return null;
            for (int i = 0; i < orderedNodes.Count; i++)
            {
                if (orderedNodes[i].nodeType == TalentNodeType.Synergy && orderedNodes[i].synergyId == synergyId) return orderedNodes[i];
            }
            return null;
        }

        /// <summary>Dev only: clears all bought levels (no refund).</summary>
        public void ResetAllLevels()
        {
            if (saveManager == null) return;
            saveManager.ClearTalentLevels(saveImmediately: true);
            effectsDirty = true;
            OnTreeChanged?.Invoke();
            OnSlotBonusesChanged?.Invoke();
        }

        private void HandleSaveDataChanged()
        {
            effectsDirty = true;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (saveManager != null)
            {
                saveManager.OnDataChanged -= HandleSaveDataChanged;
            }
            slotService?.UnregisterBonusProvider(this);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using ProjectB.Data;

namespace ProjectB.Tests.EditMode
{
    /// <summary>In-memory Constellation trees for tests (Sprint 21.6). Every created object goes into <c>track</c>.</summary>
    public static class ConstellationTestUtil
    {
        public const string ORIGIN = "origin";

        public static TalentNodeData Origin(List<Object> track)
        {
            TalentNodeData n = New(track, ORIGIN);
            n.nodeType = TalentNodeType.Origin;
            n.branch = TalentBranch.Core;
            n.maxLevel = 1;
            return n;
        }

        public static TalentNodeData Leveled(List<Object> track, string id, TalentEffectType effect, float perLevel,
            int maxLevel = 5, int coinBase = 100, float coinMult = 1.3f, params string[] parents)
        {
            TalentNodeData n = New(track, id);
            n.nodeType = TalentNodeType.Leveled;
            n.branch = TalentBranch.Attack;
            n.maxLevel = maxLevel;
            n.coinBaseCost = coinBase;
            n.coinCostMultiplier = coinMult;
            n.effects.Add(new TalentEffect(effect, perLevel));
            n.prerequisiteIds.AddRange(parents.Length > 0 ? parents : new[] { ORIGIN });
            return n;
        }

        public static TalentNodeData Key(List<Object> track, string id, TalentEffectType effect, float value, int shards,
            params string[] parents)
        {
            TalentNodeData n = New(track, id);
            n.nodeType = TalentNodeType.Key;
            n.branch = TalentBranch.Abilities;
            n.maxLevel = 1;
            n.shardCost = shards;
            n.effects.Add(new TalentEffect(effect, value));
            n.prerequisiteIds.AddRange(parents.Length > 0 ? parents : new[] { ORIGIN });
            return n;
        }

        public static TalentNodeData Synergy(List<Object> track, string id, string synergyId, int shards, params string[] parents)
        {
            TalentNodeData n = New(track, id);
            n.nodeType = TalentNodeType.Synergy;
            n.branch = TalentBranch.Synergies;
            n.maxLevel = 1;
            n.shardCost = shards;
            n.synergyId = synergyId;
            n.prerequisiteIds.AddRange(parents.Length > 0 ? parents : new[] { ORIGIN });
            return n;
        }

        /// <summary>Tree with an Origin star (added automatically when missing) followed by the given stars.</summary>
        public static TalentTreeData Tree(List<Object> track, params TalentNodeData[] nodes)
        {
            var tree = ScriptableObject.CreateInstance<TalentTreeData>();
            track?.Add(tree);
            bool hasOrigin = false;
            foreach (TalentNodeData n in nodes) hasOrigin |= n != null && n.IsOrigin;
            if (!hasOrigin) tree.nodes.Add(Origin(track));
            tree.nodes.AddRange(nodes);
            return tree;
        }

        private static TalentNodeData New(List<Object> track, string id)
        {
            var n = ScriptableObject.CreateInstance<TalentNodeData>();
            n.id = id;
            n.name = id;
            n.displayName = id;
            track?.Add(n);
            return n;
        }
    }
}

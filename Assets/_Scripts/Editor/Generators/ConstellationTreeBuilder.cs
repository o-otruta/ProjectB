using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using ProjectB.Data;

namespace ProjectB.Editor
{
    /// <summary>
    /// Sprint 21.6: builds the Constellation star map (Upgrades merged in) from the tables below.
    /// 21.7: the Synergies branch is gone — 35 stars in four branches, key stars cost 180 Shards in total.
    /// 22.4g: + Elemental Protection — 36 stars (21 round, 14 key).
    /// 22.7a: + Offline Income — 37 stars (22 round, 14 key); the first star with two effects per level.
    /// 22.7: + Coins for Quests — 38 stars (23 round, 14 key).
    /// 15.12.2026: + Heart Chance — 39 stars (24 round, 14 key).
    /// Idempotent: re-running with unchanged tables leaves every asset untouched.
    /// Coordinates are mockup units (Origin at 0,0, Y down) and are converted to canvas units (Y up) × <see cref="LAYOUT_SCALE"/>.
    /// </summary>
    public static class ConstellationTreeBuilder
    {
        public const string TALENTS_FOLDER = "Assets/_ScriptableObjects/Talents";
        public const string TREE_ASSET = "Assets/Resources/TalentTree.asset";
        public const string ICONS_FOLDER = "Assets/_UI/Icons/Constellation";

        /// <summary>Star icon look: white stroke icons tinted by branch, or coloured pixel art like the UI kit.</summary>
        public enum IconStyle { Line, Pixel }

        /// <summary>Pixel since 07.12.2026 (author: "как везде в игре"). Flip to Line and rebuild to compare with the stroke set.</summary>
        public const IconStyle ICON_STYLE = IconStyle.Pixel;

        public static string ActiveIconsFolder => ICON_STYLE == IconStyle.Pixel ? ProjectB.EditorScripts.UiKit.ConstellationPixelIcons.OUTPUT_FOLDER : ICONS_FOLDER;
        public const float LAYOUT_SCALE = 2.2f;
        public const float CANVAS_SIZE = 3000f;

        public sealed class StarSpec
        {
            public string id;
            public TalentNodeType type;
            public TalentBranch branch;
            public Vector2 mockupPosition;
            public string[] parents;
            public string englishName;
            public string icon;
            public int maxLevel = 1;
            public float perLevel;
            public int coinBase;
            public float coinMult = 1f;
            public int shards;
            public TalentEffectType effect;
            /// <summary>Optional second effect per level (None = one effect), shown as {1} in the value line.</summary>
            public TalentEffectType secondEffect;
            public float secondPerLevel;

            public StarSpec With(TalentEffectType effect2, float per2)
            {
                secondEffect = effect2;
                secondPerLevel = per2;
                return this;
            }
        }

        private static StarSpec L(string id, TalentBranch br, float x, float y, string[] parents, string name, string icon,
            int levels, float per, int coinBase, float mult, TalentEffectType effect)
            => new StarSpec
            {
                id = id, type = TalentNodeType.Leveled, branch = br, mockupPosition = new Vector2(x, y), parents = parents,
                englishName = name, icon = icon, maxLevel = levels, perLevel = per, coinBase = coinBase, coinMult = mult, effect = effect
            };

        private static StarSpec K(string id, TalentBranch br, float x, float y, string[] parents, string name, string icon,
            int shards, TalentEffectType effect, float value)
            => new StarSpec
            {
                id = id, type = TalentNodeType.Key, branch = br, mockupPosition = new Vector2(x, y), parents = parents,
                englishName = name, icon = icon, maxLevel = 1, perLevel = value, shards = shards, effect = effect
            };

        private static string[] P(params string[] ids) => ids;

        public const string ORIGIN_ID = "origin";

        /// <summary>Full star table (brief 21.6, approved 07.12.2026; synergy stars removed in 21.7). Origin is added separately.</summary>
        public static readonly StarSpec[] Stars =
        {
            // --- Attack ---
            L("atk_damage", TalentBranch.Attack, -90, -40, P(ORIGIN_ID), "Damage", "sword", 10, 5, 100, 1.28f, TalentEffectType.GlobalDamagePercent),
            L("atk_crit_chance", TalentBranch.Attack, -175, -85, P("atk_damage"), "Crit Chance", "target", 5, 2, 150, 1.30f, TalentEffectType.CritChancePercent),
            L("atk_crit_damage", TalentBranch.Attack, -110, -135, P("atk_damage"), "Crit Damage", "burst", 8, 10, 150, 1.30f, TalentEffectType.CritDamagePercent),
            L("atk_boss", TalentBranch.Attack, -265, -120, P("atk_crit_chance", "atk_crit_damage"), "Boss Damage", "skull", 5, 6, 250, 1.30f, TalentEffectType.BossDamagePercent),
            L("atk_area", TalentBranch.Attack, -190, -195, P("atk_crit_chance", "atk_crit_damage"), "Area", "area", 5, 4, 250, 1.30f, TalentEffectType.GlobalAreaPercent),
            L("atk_cooldown", TalentBranch.Attack, -290, -215, P("atk_boss", "atk_area"), "Cooldown", "clock", 5, 2, 400, 1.32f, TalentEffectType.CooldownReductionPercent),
            K("atk_execute", TalentBranch.Attack, -370, -165, P("atk_cooldown"), "Execute", "skull", 8, TalentEffectType.ExecuteThresholdPercent, 8),

            // --- Defense ---
            L("def_hp", TalentBranch.Defense, -75, 70, P(ORIGIN_ID), "Health", "heart", 10, 8, 80, 1.25f, TalentEffectType.MaxHpPercent),
            L("def_armor", TalentBranch.Defense, -160, 95, P("def_hp"), "Armor", "shield", 5, 1, 150, 1.30f, TalentEffectType.ArmorFlat),
            L("def_healing", TalentBranch.Defense, -100, 155, P("def_hp"), "Healing", "heal", 5, 10, 150, 1.30f, TalentEffectType.HealingPercent),
            L("def_speed", TalentBranch.Defense, -250, 135, P("def_armor", "def_healing"), "Move Speed", "bolt", 5, 3, 200, 1.30f, TalentEffectType.MoveSpeedPercent),
            L("def_regen", TalentBranch.Defense, -185, 215, P("def_armor", "def_healing"), "Regeneration", "regen", 5, 0.2f, 250, 1.30f, TalentEffectType.RegenPerSecond),
            // 22.4g: the third child of Armor and Healing. Speed and Regeneration fan out to the left, so it goes below
            // Healing, clear of every star, name and the branch title and inside the map's present bounds.
            L("def_elements", TalentBranch.Defense, -115, 270, P("def_armor", "def_healing"), "Elemental Protection", "element_shield", 5, 10, 150, 1.30f, TalentEffectType.ElementProtectionPercent),
            // 15.12.2026 (author): +2 % heart chance a level (2 % → 12 % at level 5), right of Healing towards Start.
            // Priced like Healing.
            L("def_hearts", TalentBranch.Defense, -30, 215, P("def_healing"), "Heart Chance", "heart_drop", 5, 2, 150, 1.30f, TalentEffectType.HeartDropChancePercent),
            L("def_iframes", TalentBranch.Defense, -280, 240, P("def_speed", "def_regen"), "Invulnerability", "shield", 2, 0.05f, 600, 1.50f, TalentEffectType.IFrameSeconds),
            K("def_second_wind", TalentBranch.Defense, -345, 300, P("def_iframes"), "Second Wind", "revive", 12, TalentEffectType.SecondWind, 1),

            // --- Loot ---
            L("loot_magnet", TalentBranch.Loot, 95, 20, P(ORIGIN_ID), "Magnet", "magnet", 8, 10, 80, 1.24f, TalentEffectType.MagnetPercent),
            L("loot_xp", TalentBranch.Loot, 180, -30, P("loot_magnet"), "Experience", "star", 10, 4, 120, 1.28f, TalentEffectType.XpGainPercent),
            L("loot_coins", TalentBranch.Loot, 190, 65, P("loot_magnet"), "Coins", "coin", 10, 5, 120, 1.28f, TalentEffectType.CoinGainPercent),
            // 22.7a: below Coins, left of Starting Level — the only free spot next to its parent inside the map's bounds.
            L("loot_offline", TalentBranch.Loot, 185, 160, P("loot_coins"), "Offline Income", "offline_income", 5, 1, 200, 1.35f, TalentEffectType.OfflineIncomeHours)
                .With(TalentEffectType.OfflineIncomePercent, 20),
            // 22.7: below Offline Income, so the two retention stars make one line under Coins; +50 % of the base quest
            // share a level (10 % of the best run → 35 % at level 5). Priced like Offline Income.
            L("loot_quests", TalentBranch.Loot, 185, 255, P("loot_offline"), "Coins for Quests", "quest_income", 5, 50, 200, 1.35f, TalentEffectType.QuestCoinsPercent),
            L("loot_reroll", TalentBranch.Loot, 275, 5, P("loot_xp", "loot_coins"), "Reroll", "dice", 3, 1, 300, 2.0f, TalentEffectType.FreeRerolls),
            L("loot_start_level", TalentBranch.Loot, 270, 115, P("loot_xp", "loot_coins"), "Starting Level", "up", 3, 1, 900, 1.9f, TalentEffectType.StartLevel),
            L("loot_barrels", TalentBranch.Loot, 365, 50, P("loot_reroll", "loot_start_level"), "Barrels", "barrel", 2, 2, 500, 1.5f, TalentEffectType.BarrelRespawnBonus),
            L("loot_secrets", TalentBranch.Loot, 355, 165, P("loot_reroll", "loot_start_level"), "Secrets & Shrines", "chest", 2, 15, 500, 1.5f, TalentEffectType.SecretAndShrineRewardPercent),
            K("loot_crystal_coins", TalentBranch.Loot, 450, 110, P("loot_barrels", "loot_secrets"), "Coins for XP", "coin", 8, TalentEffectType.CrystalCoinBonus, 5),
            K("loot_miniboss_shards", TalentBranch.Loot, 540, 60, P("loot_crystal_coins"), "Mini-boss Shards", "shard", 12, TalentEffectType.MiniBossBonusShards, 1),

            // --- Abilities ---
            L("abl_ult_cooldown", TalentBranch.Abilities, 15, -95, P(ORIGIN_ID), "Ultimate Cooldown", "ult", 5, 5, 150, 1.30f, TalentEffectType.UltimateCooldownPercent),
            K("abl_active_1", TalentBranch.Abilities, -30, -180, P("abl_ult_cooldown"), "Active Slot +1", "slot", 4, TalentEffectType.BonusActiveSlots, 1),
            K("abl_passive_1", TalentBranch.Abilities, 75, -170, P("abl_ult_cooldown"), "Passive Slot +1", "slot", 4, TalentEffectType.BonusPassiveSlots, 1),
            K("abl_cap_10", TalentBranch.Abilities, 25, -255, P("abl_active_1", "abl_passive_1"), "Max Level 10", "cap", 6, TalentEffectType.AbilityMaxLevel, 10),
            K("abl_active_2", TalentBranch.Abilities, -10, -335, P("abl_cap_10"), "Active Slot +1", "slot", 10, TalentEffectType.BonusActiveSlots, 1),
            K("abl_passive_2", TalentBranch.Abilities, 95, -330, P("abl_cap_10"), "Passive Slot +1", "slot", 10, TalentEffectType.BonusPassiveSlots, 1),
            K("abl_cap_15", TalentBranch.Abilities, 40, -415, P("abl_active_2", "abl_passive_2"), "Max Level 15", "cap", 16, TalentEffectType.AbilityMaxLevel, 15),
            K("abl_banish", TalentBranch.Abilities, 150, -405, P("abl_active_2", "abl_passive_2"), "Banish", "ban", 10, TalentEffectType.BanishCharges, 3),
            K("abl_active_3", TalentBranch.Abilities, 80, -495, P("abl_cap_15", "abl_banish"), "Active Slot +1", "slot", 20, TalentEffectType.BonusActiveSlots, 1),
            K("abl_passive_3", TalentBranch.Abilities, 190, -490, P("abl_cap_15", "abl_banish"), "Passive Slot +1", "slot", 20, TalentEffectType.BonusPassiveSlots, 1),
            K("abl_cap_20", TalentBranch.Abilities, 135, -575, P("abl_active_3", "abl_passive_3"), "Max Level 20", "cap", 40, TalentEffectType.AbilityMaxLevel, 20),

        };

        /// <summary>
        /// Branch label centres in mockup units (Y down). Defense sits above-left of its stars: at the default zoom in
        /// landscape the old spot (-400, 175) fell under the zoom buttons (plan 21.12).
        /// </summary>
        public static readonly (TalentBranch branch, Vector2 position)[] BranchLabels =
        {
            (TalentBranch.Attack, new Vector2(-365, -300)),
            (TalentBranch.Defense, new Vector2(-320, 50)),
            (TalentBranch.Loot, new Vector2(360, -60)),
            (TalentBranch.Abilities, new Vector2(-130, -420)),
        };

        public static Vector2 ToCanvas(Vector2 mockup) => new Vector2(mockup.x, -mockup.y) * LAYOUT_SCALE;

        [MenuItem("ProjectB/Meta/Rebuild Constellation")]
        public static void Rebuild()
        {
            int changed = RebuildAssets(out int removed);
            Debug.Log($"[ConstellationTreeBuilder] {Stars.Length + 1} stars, {changed} asset(s) changed, {removed} old asset(s) removed.");
        }

        public static int RebuildAssets(out int removed)
        {
            EnsureFolder(TALENTS_FOLDER);
            if (ICON_STYLE == IconStyle.Pixel) ProjectB.EditorScripts.UiKit.ConstellationPixelIcons.Generate();
            int changed = EnsureIconImportSettings();

            var keep = new HashSet<string>();
            var nodes = new List<TalentNodeData>();

            TalentNodeData origin = LoadOrCreate(ORIGIN_ID, keep, ref changed, n =>
            {
                n.id = ORIGIN_ID;
                n.displayName = "Start";
                n.description = string.Empty;
                n.nameKey = "talent.origin.name";
                n.descriptionKey = string.Empty;
                n.descriptionArgKeys.Clear();
                n.valueKey = string.Empty;
                n.icon = LoadIcon("star");
                n.nodeType = TalentNodeType.Origin;
                n.branch = TalentBranch.Core;
                n.position = Vector2.zero;
                n.prerequisiteIds.Clear();
                n.maxLevel = 1;
                n.coinBaseCost = 0;
                n.coinCostMultiplier = 1f;
                n.shardCost = 0;
                n.effects.Clear();
            });
            nodes.Add(origin);

            foreach (StarSpec spec in Stars)
            {
                StarSpec s = spec;
                nodes.Add(LoadOrCreate(s.id, keep, ref changed, n => Apply(n, s)));
            }

            removed = RemoveStaleAssets(keep);

            TalentTreeData tree = AssetDatabase.LoadAssetAtPath<TalentTreeData>(TREE_ASSET);
            if (tree == null)
            {
                tree = ScriptableObject.CreateInstance<TalentTreeData>();
                AssetDatabase.CreateAsset(tree, TREE_ASSET);
                changed++;
            }
            string before = EditorJsonUtility.ToJson(tree);
            tree.canvasSize = CANVAS_SIZE;
            tree.nodes = nodes;
            tree.coloredIcons = ICON_STYLE == IconStyle.Pixel;
            tree.branchLabels = new List<TalentBranchLabel>();
            foreach (var label in BranchLabels)
            {
                tree.branchLabels.Add(new TalentBranchLabel(label.branch, ToCanvas(label.position)));
            }
            if (EditorJsonUtility.ToJson(tree) != before)
            {
                EditorUtility.SetDirty(tree);
                changed++;
            }

            if (changed > 0 || removed > 0) AssetDatabase.SaveAssets();
            return changed;
        }

        private static void Apply(TalentNodeData n, StarSpec s)
        {
            n.id = s.id;
            n.displayName = s.englishName;
            n.description = string.Empty;
            n.icon = LoadIcon(s.icon);
            n.nodeType = s.type;
            n.branch = s.branch;
            n.position = ToCanvas(s.mockupPosition);
            n.prerequisiteIds.Clear();
            n.prerequisiteIds.AddRange(s.parents);
            n.maxLevel = s.maxLevel;
            n.descriptionArgKeys.Clear();
            n.valueKey = string.Empty;
            n.effects.Clear();
            n.nameKey = $"talent.{s.id}.name";
            n.descriptionKey = $"talent.{s.id}.desc";
            n.effects.Add(new TalentEffect(s.effect, s.perLevel));
            if (s.secondEffect != TalentEffectType.None) n.effects.Add(new TalentEffect(s.secondEffect, s.secondPerLevel));
            if (s.type == TalentNodeType.Leveled)
            {
                n.coinBaseCost = s.coinBase;
                n.coinCostMultiplier = s.coinMult;
                n.shardCost = 0;
            }
            else
            {
                n.coinBaseCost = 0;
                n.coinCostMultiplier = 1f;
                n.shardCost = s.shards;
            }
        }

        private static TalentNodeData LoadOrCreate(string id, HashSet<string> keep, ref int changed, System.Action<TalentNodeData> apply)
        {
            string path = $"{TALENTS_FOLDER}/{id}.asset";
            keep.Add(path);
            TalentNodeData node = AssetDatabase.LoadAssetAtPath<TalentNodeData>(path);
            if (node == null)
            {
                node = ScriptableObject.CreateInstance<TalentNodeData>();
                apply(node);
                node.name = id;
                AssetDatabase.CreateAsset(node, path);
                changed++;
                return node;
            }

            string before = EditorJsonUtility.ToJson(node);
            apply(node);
            if (EditorJsonUtility.ToJson(node) != before)
            {
                EditorUtility.SetDirty(node);
                changed++;
            }
            return node;
        }

        private static int RemoveStaleAssets(HashSet<string> keep)
        {
            int removed = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:TalentNodeData", new[] { TALENTS_FOLDER }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (keep.Contains(path)) continue;
                if (AssetDatabase.DeleteAsset(path)) removed++;
            }
            return removed;
        }

        public static Sprite LoadIcon(string name)
        {
            return AssetDatabase.LoadAssetAtPath<Sprite>($"{ActiveIconsFolder}/{name}.png");
        }

        /// <summary>White line icons: Sprite, no mipmaps, uncompressed, alpha is transparency. Returns the number of reimported files.</summary>
        public static int EnsureIconImportSettings()
        {
            if (!AssetDatabase.IsValidFolder(ICONS_FOLDER)) return 0;
            int count = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ICONS_FOLDER }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                bool dirty = ti.textureType != TextureImporterType.Sprite
                             || ti.spriteImportMode != SpriteImportMode.Single
                             || ti.mipmapEnabled
                             || ti.textureCompression != TextureImporterCompression.Uncompressed
                             || !ti.alphaIsTransparency
                             || ti.maxTextureSize != 256;
                if (!dirty) continue;
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.mipmapEnabled = false;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.alphaIsTransparency = true;
                ti.maxTextureSize = 256;
                ti.SaveAndReimport();
                count++;
            }
            return count;
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Editor;
using ProjectB.Meta;
using ProjectB.UI;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>Sprint 21.6: rules of the merged Constellation star map and consistency of the shipped tree asset.</summary>
    public class ConstellationTreeTests
    {
        private const string TREE_PATH = "Assets/Resources/TalentTree.asset";
        private readonly List<Object> created = new List<Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();
        private bool hadOriginalSave;
        private string originalSaveJson;

        [SetUp]
        public void SetUp()
        {
            hadOriginalSave = PlayerPrefs.HasKey(SaveManager.SAVE_KEY);
            originalSaveJson = hadOriginalSave ? PlayerPrefs.GetString(SaveManager.SAVE_KEY) : null;
            PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i]?.Dispose();
            disposables.Clear();
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
            if (hadOriginalSave) PlayerPrefs.SetString(SaveManager.SAVE_KEY, originalSaveJson);
            else PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            PlayerPrefs.Save();
        }

        private TalentTreeManager Manager(TalentTreeData tree, out SaveManager save)
        {
            save = new SaveManager();
            save.ResetAll();
            disposables.Add(save);
            var mgr = new TalentTreeManager(save, tree, null);
            disposables.Add(mgr);
            return mgr;
        }

        private static TalentTreeData LoadTree()
        {
            var tree = AssetDatabase.LoadAssetAtPath<TalentTreeData>(TREE_PATH);
            Assert.IsNotNull(tree, $"Missing {TREE_PATH}");
            return tree;
        }

        // ---------------------------------------------------------------- Rules

        [Test]
        public void RoundStarCost_FollowsFormula_RoundedToFive()
        {
            Assert.AreEqual(100, TalentNodeData.CoinCost(100, 1.28f, 0));
            Assert.AreEqual(130, TalentNodeData.CoinCost(100, 1.28f, 1), "128 → 130");
            Assert.AreEqual(165, TalentNodeData.CoinCost(100, 1.28f, 2), "163.84 → 165");
            Assert.AreEqual(80, TalentNodeData.CoinCost(80, 1.25f, 0));
            Assert.AreEqual(100, TalentNodeData.CoinCost(80, 1.25f, 1));

            var star = ConstellationTestUtil.Leveled(created, "s", TalentEffectType.GlobalDamagePercent, 5f, maxLevel: 3, coinBase: 100, coinMult: 1.28f);
            Assert.AreEqual(100, star.GetCostForLevel(0));
            Assert.AreEqual(165, star.GetCostForLevel(2));
            Assert.AreEqual(-1, star.GetCostForLevel(3), "Maxed star has no next price");
            Assert.AreEqual(TalentCurrency.Coins, star.Currency);

            var key = ConstellationTestUtil.Key(created, "k", TalentEffectType.SecondWind, 1f, 12);
            Assert.AreEqual(12, key.GetCostForLevel(0));
            Assert.AreEqual(-1, key.GetCostForLevel(1));
            Assert.AreEqual(TalentCurrency.Shards, key.Currency);
        }

        [Test]
        public void Buying_RoundStarSpendsCoins_KeyStarSpendsShards_NeverTheOther()
        {
            var tree = ConstellationTestUtil.Tree(created,
                ConstellationTestUtil.Leveled(created, "round", TalentEffectType.GlobalDamagePercent, 5f, coinBase: 100),
                ConstellationTestUtil.Key(created, "key", TalentEffectType.SecondWind, 1f, 6));
            var mgr = Manager(tree, out SaveManager save);
            save.AddCoins(1000, saveImmediately: false);
            save.AddBossShards(10, saveImmediately: false);

            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("round"));
            Assert.AreEqual(900, save.Data.coins);
            Assert.AreEqual(10, save.BossShards, "Round stars never cost shards");

            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("key"));
            Assert.AreEqual(4, save.BossShards);
            Assert.AreEqual(900, save.Data.coins, "Key stars never cost coins");
            Assert.AreEqual(TalentUnlockResult.MaxLevel, mgr.TryBuy("key"), "Key stars are bought once");

            save.SpendCoins(save.Data.coins - 50, saveImmediately: false);
            Assert.AreEqual(TalentUnlockResult.NotEnoughCoins, mgr.TryBuy("round"), "Shards cannot pay for coin levels");
        }

        [Test]
        public void OpeningRule_AnyParentWithALevelOpensTheStar()
        {
            var tree = ConstellationTestUtil.Tree(created,
                ConstellationTestUtil.Leveled(created, "a", TalentEffectType.GlobalDamagePercent, 5f),
                ConstellationTestUtil.Leveled(created, "b", TalentEffectType.CritChancePercent, 2f),
                ConstellationTestUtil.Leveled(created, "child", TalentEffectType.ArmorFlat, 3f, parents: new[] { "a", "b" }));
            var mgr = Manager(tree, out SaveManager save);
            save.AddCoins(100000, saveImmediately: false);

            Assert.AreEqual(TalentNodeState.Available, mgr.GetState("a"), "Children of Start are open right away");
            Assert.AreEqual(TalentNodeState.Locked, mgr.GetState("child"));
            Assert.AreEqual(TalentUnlockResult.NotConnected, mgr.TryBuy("child"));

            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("b"));
            Assert.AreEqual(TalentNodeState.Partial, mgr.GetState("b"));
            Assert.AreEqual(TalentNodeState.Available, mgr.GetState("child"), "One level in either parent is enough");
            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("child"));
        }

        [Test]
        public void Effects_AreValueTimesLevel_AbilityMaxLevelIsTheHighest()
        {
            var tree = ConstellationTestUtil.Tree(created,
                ConstellationTestUtil.Leveled(created, "dmg", TalentEffectType.GlobalDamagePercent, 5f, maxLevel: 10),
                ConstellationTestUtil.Key(created, "cap5", TalentEffectType.AbilityMaxLevel, 5f, 6),
                ConstellationTestUtil.Key(created, "cap20", TalentEffectType.AbilityMaxLevel, 20f, 16, "cap5"));
            var mgr = Manager(tree, out SaveManager save);

            save.SetTalentLevel("dmg", 4, saveImmediately: false);
            Assert.AreEqual(20f, mgr.GetTotalEffect(TalentEffectType.GlobalDamagePercent), 0.0001f, "5% × 4 levels");

            save.SetTalentLevel("cap5", 1, saveImmediately: false);
            save.SetTalentLevel("cap20", 1, saveImmediately: false);
            Assert.AreEqual(20, mgr.GetAbilityLevelCapBonus(), "Max level stars take the highest value, not 5 + 20");
        }

        // ---------------------------------------------------------------- Fog of war

        /// <summary>
        /// origin → a → c → d (key), c → x, a/b round stars; y has parents x and b.
        /// Fresh save: a, b open; c (child of a) and y (child of b) are glimpsed; d and x are hidden.
        /// </summary>
        private TalentTreeData FogTree()
        {
            TalentNodeData At(TalentNodeData n, float x, float y) { n.position = new Vector2(x, y); return n; }
            var tree = ConstellationTestUtil.Tree(created,
                At(ConstellationTestUtil.Leveled(created, "a", TalentEffectType.GlobalDamagePercent, 5f, coinBase: 100), -200f, 0f),
                At(ConstellationTestUtil.Leveled(created, "b", TalentEffectType.CritChancePercent, 2f, coinBase: 100), 200f, 0f),
                At(ConstellationTestUtil.Leveled(created, "c", TalentEffectType.ArmorFlat, 3f, parents: "a"), -400f, 0f),
                At(ConstellationTestUtil.Key(created, "d", TalentEffectType.SecondWind, 1f, 6, "c"), -600f, 0f),
                At(ConstellationTestUtil.Leveled(created, "x", TalentEffectType.MagnetPercent, 5f, parents: "c"), -400f, 300f),
                At(ConstellationTestUtil.Leveled(created, "y", TalentEffectType.XpGainPercent, 5f, parents: new[] { "x", "b" }), 0f, 300f));
            tree.branchLabels.Add(new TalentBranchLabel(TalentBranch.Abilities, new Vector2(-650f, 0f)));
            return tree;
        }

        [Test]
        public void Visibility_OpenStarsRevealed_TheirLockedNeighboursGlimpsed_RestHidden()
        {
            var mgr = Manager(FogTree(), out SaveManager save);
            save.AddCoins(100000, saveImmediately: false);

            Assert.AreEqual(TalentNodeVisibility.Revealed, mgr.GetVisibility(ConstellationTestUtil.ORIGIN));
            Assert.AreEqual(TalentNodeVisibility.Revealed, mgr.GetVisibility("a"), "Open star");
            Assert.AreEqual(TalentNodeVisibility.Glimpse, mgr.GetVisibility("c"), "Locked child of an open star");
            Assert.AreEqual(TalentNodeVisibility.Glimpse, mgr.GetVisibility("y"), "One open parent is enough to glimpse a star");
            Assert.AreEqual(TalentNodeVisibility.Hidden, mgr.GetVisibility("d"));
            Assert.AreEqual(TalentNodeVisibility.Hidden, mgr.GetVisibility("x"));

            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("b"));
            Assert.AreEqual(TalentNodeVisibility.Revealed, mgr.GetVisibility("y"));
            Assert.AreEqual(TalentNodeVisibility.Glimpse, mgr.GetVisibility("x"), "Locked parent of a revealed star is glimpsed too");
            Assert.AreEqual(TalentNodeVisibility.Hidden, mgr.GetVisibility("d"));

            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("a"));
            Assert.AreEqual(TalentNodeVisibility.Revealed, mgr.GetVisibility("c"));
            Assert.AreEqual(TalentNodeVisibility.Glimpse, mgr.GetVisibility("d"));

            Assert.IsTrue(TalentTreeManager.IsLinkVisible(TalentNodeVisibility.Revealed, TalentNodeVisibility.Glimpse));
            Assert.IsFalse(TalentTreeManager.IsLinkVisible(TalentNodeVisibility.Glimpse, TalentNodeVisibility.Glimpse));
            Assert.IsFalse(TalentTreeManager.IsLinkVisible(TalentNodeVisibility.Revealed, TalentNodeVisibility.Hidden));
        }

        [Test]
        public void ShippedTree_FreshSave_ShowsOnlyStartNeighbours_AndHidesMostOfTheMap()
        {
            var mgr = Manager(LoadTree(), out SaveManager save);
            string originId = null;
            foreach (TalentNodeData n in mgr.OrderedNodes) if (n.IsOrigin) originId = n.id;
            int revealed = 0, glimpsed = 0, hidden = 0;
            foreach (TalentNodeData n in mgr.OrderedNodes)
            {
                switch (mgr.GetVisibility(n))
                {
                    case TalentNodeVisibility.Revealed:
                        revealed++;
                        if (!n.IsOrigin) CollectionAssert.Contains(n.prerequisiteIds, originId, $"{n.id}: only children of Start are open on a fresh save");
                        break;
                    case TalentNodeVisibility.Glimpse: glimpsed++; break;
                    default: hidden++; break;
                }
            }
            Assert.Greater(revealed, 1);
            Assert.Greater(glimpsed, 0);
            Assert.Greater(hidden, mgr.OrderedNodes.Count / 2, "Most of the map starts in the fog");
        }

        [Test]
        public void MapUI_DrawsFog_GlimpsedStarsAreBrightAndNotClickable_AndPurchaseRevealsNeighbours()
        {
            var mgr = Manager(FogTree(), out SaveManager save);
            save.AddCoins(100000, saveImmediately: false);

            var host = new GameObject("ConstellationHost", typeof(RectTransform), typeof(ConstellationTreeUI));
            created.Add(host);
            RectTransform Child(string name)
            {
                var go = new GameObject(name, typeof(RectTransform));
                go.transform.SetParent(host.transform, false);
                return (RectTransform)go.transform;
            }
            TextMeshProUGUI Text(string name) => Child(name).gameObject.AddComponent<TextMeshProUGUI>();

            var ui = host.GetComponent<ConstellationTreeUI>();
            RectTransform sheet = Child("DetailSheet");
            sheet.gameObject.SetActive(false);
            var buy = Child("Buy").gameObject.AddComponent<Button>();
            SetField(ui, "nodesRoot", Child("Nodes"));
            SetField(ui, "linesRoot", Child("Lines"));
            SetField(ui, "detailSheet", sheet.gameObject);
            SetField(ui, "detailTitle", Text("Title"));
            SetField(ui, "detailType", Text("Type"));
            SetField(ui, "detailDescription", Text("Desc"));
            SetField(ui, "detailStatus", Text("Status"));
            SetField(ui, "unlockButton", buy);
            ui.Construct(mgr, save);
            ui.EnsureBuilt();
            ui.RefreshAll();

            Assert.AreEqual(TalentNodeVisibility.Hidden, ui.GetDrawnVisibility("d"));
            Assert.AreEqual(TalentNodeVisibility.Glimpse, ui.GetDrawnVisibility("c"));
            Assert.AreEqual(2, ui.CountDrawn(TalentNodeVisibility.Hidden));
            Assert.AreEqual(4, ui.VisibleLineCount, "origin-a, origin-b, a-c, b-y");
            Assert.AreEqual(0, ui.VisibleBranchLabelCount, "Branch title waits for its nearest star");
            Assert.AreEqual(new Vector2(400f, 300f), ui.RevealedExtent, "Hidden stars do not widen the map");

            // Plan 21.12: a revealed star's badge and name sit on a soft plate under the star, so links pass behind the
            // text instead of showing through the gaps between letters.
            Transform nodeA = host.transform.Find("Nodes/Node_a");
            var plateA = nodeA.Find("LabelPlate").GetComponent<Image>();
            Assert.IsTrue(plateA.enabled);
            Assert.AreEqual(0, plateA.transform.GetSiblingIndex(), "Plate draws under the star's own glow and ring");
            Assert.AreEqual(UiTheme.Current.softPlateSprite, plateA.sprite);
            Assert.IsFalse(plateA.raycastTarget);
            var labelA = nodeA.Find("Label").GetComponent<TextMeshProUGUI>();
            var badgeA = nodeA.Find("Badge").GetComponent<TextMeshProUGUI>();
            RectTransform plateRect = plateA.rectTransform;
            float fade = plateA.sprite.border.x;
            float plateTop = plateRect.anchoredPosition.y + plateRect.sizeDelta.y * 0.5f - fade;
            float plateBottom = plateRect.anchoredPosition.y - plateRect.sizeDelta.y * 0.5f + fade;
            float labelBottom = labelA.rectTransform.anchoredPosition.y - labelA.GetPreferredValues(labelA.text, labelA.rectTransform.sizeDelta.x, 0f).y;
            Assert.GreaterOrEqual(plateTop, badgeA.rectTransform.anchoredPosition.y + badgeA.fontSize * 0.5f - 0.01f, "Opaque part covers the badge");
            Assert.LessOrEqual(plateBottom, labelBottom + 0.01f, "Opaque part covers the name");
            Assert.GreaterOrEqual(plateRect.sizeDelta.x - fade * 2f, labelA.GetPreferredValues(labelA.text, labelA.rectTransform.sizeDelta.x, 0f).x - 0.01f);

            Transform nodeD = host.transform.Find("Nodes/Node_d");
            Assert.IsFalse(nodeD.Find("LabelPlate").GetComponent<Image>().enabled, "No name, no plate");
            Assert.IsFalse(host.transform.Find("Nodes/Node_c/LabelPlate").GetComponent<Image>().enabled);
            Assert.IsTrue(nodeD.Find("HiddenDot").GetComponent<Image>().enabled, "Hidden star is a sky dot");
            Assert.IsFalse(nodeD.Find("Face").GetComponent<Image>().enabled);
            Assert.IsFalse(nodeD.Find("Label").GetComponent<TextMeshProUGUI>().enabled);
            Assert.IsFalse(nodeD.Find("FogStar").gameObject.activeSelf);

            Transform nodeC = host.transform.Find("Nodes/Node_c");
            Assert.IsTrue(nodeC.Find("FogStar").gameObject.activeSelf, "Glimpsed star burns like a distant star");
            Assert.IsNotNull(nodeC.Find("FogStar/Core").GetComponent<Image>());
            Assert.IsNotNull(nodeC.Find("FogStar/Bloom").GetComponent<Image>());
            Assert.IsNotNull(nodeC.Find("FogStar/Halo").GetComponent<Image>());
            Assert.IsFalse(nodeC.Find("FogStar/Core").GetComponent<Image>().raycastTarget, "Glimpsed star takes no clicks");
            Assert.IsFalse(nodeC.Find("Ring").GetComponent<Image>().enabled, "No frame, so nothing to click");
            Assert.IsFalse(nodeC.Find("Face").GetComponent<Image>().enabled);
            Assert.IsFalse(nodeC.Find("Label").GetComponent<TextMeshProUGUI>().enabled, "No name");
            Assert.IsFalse(nodeC.GetComponent<Button>().interactable, "Glimpsed stars are not clickable");
            Assert.IsTrue(host.transform.Find("Nodes/Node_a").GetComponent<Button>().interactable);

            // A star in the fog has no card, even when something asks to open it.
            ui.SelectNode(mgr.GetNode("c"));
            Assert.IsFalse(ui.IsDetailOpen, "Glimpsed star opens no card");

            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("a"));
            Assert.AreEqual(TalentNodeVisibility.Revealed, ui.GetDrawnVisibility("c"), "Map refreshes on purchase");
            Assert.IsTrue(nodeC.GetComponent<Button>().interactable, "Revealed star takes clicks again");
            Assert.IsFalse(nodeC.Find("FogStar").gameObject.activeSelf);
            Assert.AreEqual(TalentNodeVisibility.Glimpse, ui.GetDrawnVisibility("d"));
            Assert.AreEqual(6, ui.VisibleLineCount, "+ c-d, c-x");
            Assert.AreEqual(1, ui.VisibleBranchLabelCount);
            Assert.AreEqual(650f, ui.RevealedExtent.x, 0.01f);
            ui.SelectNode(mgr.GetNode("c"));
            Assert.AreEqual(Loc.Name(mgr.GetNode("c")), GetField<TextMeshProUGUI>(ui, "detailTitle").text);
            Assert.IsTrue(buy.gameObject.activeSelf);
        }

        private static void SetField(object target, string name, object value)
        {
            FieldInfo f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(f, name);
            f.SetValue(target, value);
        }

        private static T GetField<T>(object target, string name)
        {
            return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        }

        // ---------------------------------------------------------------- Shipped asset

        [Test]
        public void TreeAsset_AllStarsValid_ParentsExist_AndReachableFromStart()
        {
            TalentTreeData tree = LoadTree();
            var byId = new Dictionary<string, TalentNodeData>();
            TalentNodeData origin = null;
            foreach (TalentNodeData n in tree.nodes)
            {
                Assert.IsNotNull(n, "Null star in the tree");
                Assert.IsFalse(byId.ContainsKey(n.id), $"Duplicate id {n.id}");
                byId[n.id] = n;
                if (n.IsOrigin) { Assert.IsNull(origin, "Exactly one Start star"); origin = n; }
                Assert.IsEmpty(n.Validate(), n.Validate());
            }
            Assert.IsNotNull(origin);
            Assert.AreEqual(39, tree.nodes.Count, "Start + 38 stars (21.7: the 12 synergy stars are gone; 22.4g: + Elemental Protection; 22.7a: + Offline Income; 22.7: + Coins for Quests; 15.12.2026: + Heart Chance)");

            var children = new Dictionary<string, List<string>>();
            foreach (TalentNodeData n in tree.nodes)
            {
                if (n.IsOrigin) continue;
                Assert.IsNotEmpty(n.prerequisiteIds, $"{n.id} has no parent");
                foreach (string p in n.prerequisiteIds)
                {
                    Assert.IsTrue(byId.ContainsKey(p), $"{n.id}: missing parent {p}");
                    if (!children.TryGetValue(p, out var list)) children[p] = list = new List<string>();
                    list.Add(n.id);
                }
            }

            var seen = new HashSet<string> { origin.id };
            var queue = new Queue<string>();
            queue.Enqueue(origin.id);
            while (queue.Count > 0)
            {
                string id = queue.Dequeue();
                if (!children.TryGetValue(id, out var list)) continue;
                foreach (string c in list)
                {
                    if (seen.Add(c)) queue.Enqueue(c);
                }
            }
            foreach (TalentNodeData n in tree.nodes)
            {
                Assert.IsTrue(seen.Contains(n.id), $"{n.id} is not reachable from Start");
            }
        }

        [Test]
        public void TreeAsset_StarsAtLeast60MockupUnitsApart_WithIconsBranchesAndLabels()
        {
            TalentTreeData tree = LoadTree();
            float minCanvas = 60f * ConstellationTreeBuilder.LAYOUT_SCALE;
            for (int i = 0; i < tree.nodes.Count; i++)
            {
                TalentNodeData a = tree.nodes[i];
                Assert.IsNotNull(a.icon, $"{a.id} has no icon");
                if (!a.IsOrigin) Assert.AreNotEqual(TalentBranch.Core, a.branch, $"{a.id} needs a branch");
                for (int j = i + 1; j < tree.nodes.Count; j++)
                {
                    TalentNodeData b = tree.nodes[j];
                    Assert.GreaterOrEqual(Vector2.Distance(a.position, b.position), minCanvas,
                        $"{a.id} and {b.id} are closer than 60 mockup units");
                }
            }
            Assert.AreEqual(4, tree.branchLabels.Count, "One label per branch");
        }

        [Test]
        public void TreeAsset_EveryStarHasLocalizedTexts_InEnglishUkrainianAndRussian()
        {
            TalentTreeData tree = LoadTree();
            foreach (string lang in new[] { "en", "uk", "ru" })
            {
                string json = File.ReadAllText($"Assets/Resources/Localization/{lang}.json");
                void Has(string key, string owner)
                {
                    if (string.IsNullOrEmpty(key)) return;
                    StringAssert.Contains($"\"{key}\":", json, $"{lang}: {owner} needs \"{key}\"");
                }

                foreach (TalentNodeData n in tree.nodes)
                {
                    Assert.IsNotEmpty(n.nameKey, $"{n.id} needs a name key");
                    Has(n.nameKey, n.id);
                    if (n.IsOrigin) continue;
                    Assert.IsNotEmpty(n.descriptionKey, $"{n.id} needs a description key");
                    Has(n.descriptionKey, n.id);
                    foreach (string arg in n.descriptionArgKeys) Has(arg, n.id);
                    if (n.IsLeveled) Has(n.ValueKey, n.id);
                }
                foreach (TalentBranch b in Enum.GetValues(typeof(TalentBranch)))
                {
                    Has(ProjectB.UI.ConstellationTreeUI.BranchKey(b), b.ToString());
                }
                Assert.IsFalse(json.Contains("\"upgrade."), $"{lang}: old upgrade.* keys must be removed");
            }
        }

        /// <summary>
        /// The shipped asset is what <see cref="ConstellationTreeBuilder"/> builds from its table, so re-running
        /// "Rebuild Constellation" has nothing to change. Read-only: compares the assets with the table.
        /// </summary>
        [Test]
        public void TreeAsset_MatchesTheBuilderTable()
        {
            TalentTreeData tree = LoadTree();
            Assert.AreEqual(ConstellationTreeBuilder.Stars.Length + 1, tree.nodes.Count, "Start + every star of the table");
            Assert.IsTrue(tree.nodes[0].IsOrigin, "Start comes first");
            for (int i = 0; i < ConstellationTreeBuilder.Stars.Length; i++)
            {
                ConstellationTreeBuilder.StarSpec spec = ConstellationTreeBuilder.Stars[i];
                TalentNodeData n = tree.nodes[i + 1];
                Assert.AreEqual(spec.id, n.id, "Asset order follows the table");
                Assert.AreEqual(spec.type, n.nodeType, spec.id);
                Assert.AreEqual(spec.branch, n.branch, spec.id);
                Assert.AreEqual(ConstellationTreeBuilder.ToCanvas(spec.mockupPosition), n.position, spec.id);
                CollectionAssert.AreEqual(spec.parents, n.prerequisiteIds, spec.id);
                Assert.AreEqual(spec.maxLevel, n.maxLevel, spec.id);
                bool twoEffects = spec.secondEffect != TalentEffectType.None;
                Assert.AreEqual(twoEffects ? 2 : 1, n.effects.Count, spec.id);
                Assert.AreEqual(spec.effect, n.effects[0].type, spec.id);
                Assert.AreEqual(spec.perLevel, n.effects[0].value, 1e-5f, spec.id);
                if (twoEffects)
                {
                    Assert.AreEqual(spec.secondEffect, n.effects[1].type, spec.id);
                    Assert.AreEqual(spec.secondPerLevel, n.effects[1].value, 1e-5f, spec.id);
                }
                Assert.AreEqual(spec.type == TalentNodeType.Leveled ? spec.coinBase : 0, n.coinBaseCost, spec.id);
                Assert.AreEqual(spec.type == TalentNodeType.Leveled ? spec.coinMult : 1f, n.coinCostMultiplier, 1e-6f, spec.id);
                Assert.AreEqual(spec.type == TalentNodeType.Key ? spec.shards : 0, n.shardCost, spec.id);
                Assert.AreEqual($"talent.{spec.id}.name", n.nameKey, spec.id);
                Assert.AreEqual($"talent.{spec.id}.desc", n.descriptionKey, spec.id);
                Assert.IsNotNull(n.icon, spec.id);
                Assert.AreEqual(spec.icon, n.icon.name, spec.id);
            }
        }

        /// <summary>
        /// Plan 22.4g: "Elemental Protection" — a round Defense star under Armor and Healing, 5 levels × 10 % (up to
        /// −50 % element damage on the hero), priced like Armor.
        /// </summary>
        [Test]
        public void ElementalProtectionStar_IsARoundDefenseStar_UnderArmorAndHealing_FiveLevelsOfTenPercent()
        {
            TalentTreeData tree = LoadTree();
            TalentNodeData star = tree.GetById("def_elements");
            TalentNodeData armor = tree.GetById("def_armor");
            Assert.IsNotNull(star, "def_elements is in the tree");
            Assert.IsTrue(star.IsLeveled, "Round star bought with coins");
            Assert.AreEqual(TalentBranch.Defense, star.branch);
            CollectionAssert.AreEquivalent(new[] { "def_armor", "def_healing" }, star.prerequisiteIds);
            Assert.AreEqual(5, star.MaxLevel);
            Assert.AreEqual(10f, star.GetEffectValue(TalentEffectType.ElementProtectionPercent), 1e-5f, "10 % a level");
            Assert.AreEqual(29, (int)TalentEffectType.ElementProtectionPercent, "Enum values are never reused");
            Assert.AreEqual(armor.coinBaseCost, star.coinBaseCost, "Priced like Armor");
            Assert.AreEqual(armor.coinCostMultiplier, star.coinCostMultiplier, 1e-6f, "Priced like Armor");
            int[] prices = new int[star.MaxLevel];
            for (int l = 0; l < prices.Length; l++) prices[l] = star.GetCostForLevel(l);
            CollectionAssert.AreEqual(new[] { 150, 195, 255, 330, 430 }, prices);
            Assert.AreEqual("element_shield", star.icon.name);

            var mgr = Manager(tree, out SaveManager save);
            save.AddCoins(100000, saveImmediately: false);
            Assert.AreEqual(TalentNodeVisibility.Hidden, mgr.GetVisibility("def_elements"), "Deep in the fog on a fresh save");
            Assert.AreEqual(TalentUnlockResult.NotConnected, mgr.TryBuy("def_elements"));

            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("def_hp"));
            Assert.AreEqual(TalentNodeVisibility.Glimpse, mgr.GetVisibility("def_elements"), "Burns like a distant star next to open Armor and Healing");
            Assert.AreEqual(TalentNodeState.Locked, mgr.GetState("def_elements"));

            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("def_healing"));
            Assert.AreEqual(TalentNodeVisibility.Revealed, mgr.GetVisibility("def_elements"), "One bought parent is enough");
            for (int l = 0; l < 5; l++) Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("def_elements"), $"level {l + 1}");
            Assert.AreEqual(TalentUnlockResult.MaxLevel, mgr.TryBuy("def_elements"));
            Assert.AreEqual(50f, mgr.GetTotalEffect(TalentEffectType.ElementProtectionPercent), 1e-4f, "−50 % at most");
        }

        /// <summary>
        /// Author 15.12.2026: "Heart Chance" — a round Defense star under Healing, 5 levels × +2 % to the 2 % heart drop
        /// chance (12 % at level 5), priced like Healing; the run reads it through HeroRuntimeStats.
        /// </summary>
        [Test]
        public void HeartChanceStar_IsARoundDefenseStar_UnderHealing_FiveLevelsOfTwoPercent()
        {
            TalentTreeData tree = LoadTree();
            TalentNodeData star = tree.GetById("def_hearts");
            TalentNodeData healing = tree.GetById("def_healing");
            Assert.IsNotNull(star, "def_hearts is in the tree");
            Assert.IsTrue(star.IsLeveled, "Round star bought with coins");
            Assert.AreEqual(TalentBranch.Defense, star.branch);
            CollectionAssert.AreEqual(new[] { "def_healing" }, star.prerequisiteIds);
            Assert.AreEqual(5, star.MaxLevel);
            Assert.AreEqual(2f, star.GetEffectValue(TalentEffectType.HeartDropChancePercent), 1e-5f, "+2 % a level");
            Assert.AreEqual(33, (int)TalentEffectType.HeartDropChancePercent, "Enum values are never reused");
            Assert.AreEqual(healing.coinBaseCost, star.coinBaseCost, "Priced like Healing");
            Assert.AreEqual(healing.coinCostMultiplier, star.coinCostMultiplier, 1e-6f, "Priced like Healing");
            Assert.AreEqual("heart_drop", star.icon.name);

            var mgr = Manager(tree, out SaveManager save);
            save.AddCoins(100000, saveImmediately: false);
            Assert.AreEqual(TalentUnlockResult.NotConnected, mgr.TryBuy("def_hearts"));
            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("def_hp"));
            Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("def_healing"));
            for (int l = 0; l < 5; l++) Assert.AreEqual(TalentUnlockResult.Success, mgr.TryBuy("def_hearts"), $"level {l + 1}");
            Assert.AreEqual(TalentUnlockResult.MaxLevel, mgr.TryBuy("def_hearts"));

            var stats = new ProjectB.Player.HeroRuntimeStats(null, mgr);
            Assert.AreEqual(0.10f, stats.HeartDropChanceBonus, 1e-5f);
            using var bus = new ProjectB.Core.Events.GameEventBus();
            var service = new ProjectB.LevelUp.HeartDropService(bus, null, Resources.Load<PickupConfig>(PickupConfig.DEFAULT_RESOURCE_PATH), null, stats);
            Assert.AreEqual(0.12f, service.DropChance, 1e-5f, "2 % + 5 × 2 %");
            service.Dispose();
        }

        /// <summary>Totals of the shipped map for the documents (CONTEXT 4.2). 22.4g: 20 → 21 round stars; 22.7a: → 22; 22.7: → 23; Heart Chance: → 24.</summary>
        [Test]
        public void ShippedTree_RoundAndKeyStarTotals()
        {
            TalentTreeData tree = LoadTree();
            int round = 0, key = 0, levels = 0, coins = 0, shards = 0;
            foreach (TalentNodeData n in tree.nodes)
            {
                if (n.IsLeveled)
                {
                    round++;
                    levels += n.MaxLevel;
                    for (int l = 0; l < n.MaxLevel; l++) coins += n.GetCostForLevel(l);
                }
                else if (n.IsKeyShaped)
                {
                    key++;
                    shards += n.shardCost;
                }
            }
            Assert.AreEqual(24, round, "Round stars");
            Assert.AreEqual(14, key, "Key stars");
            Assert.AreEqual(133, levels, "Levels of every round star");
            Assert.AreEqual(57335, coins, "Coins for every round star level");
            Assert.AreEqual(180, shards, "Shards for every key star");
        }

        /// <summary>The menu FTUE step "Buy your first star" still points at the same star: Health for 80 coins.</summary>
        [Test]
        public void ShippedTree_FreshSave_FtueFirstStarIsStillHealth()
        {
            var mgr = Manager(LoadTree(), out SaveManager save);
            TalentNodeData first = mgr.GetCheapestLeveled(out int cost);
            Assert.AreEqual("def_hp", first.id, "Cheapest open round star (tie with Magnet broken by id)");
            Assert.AreEqual(80, cost);

            save.AddCoins(80, saveImmediately: false);
            Assert.AreEqual("def_hp", mgr.GetCheapestAffordableLeveled().id, "The star the FTUE opens for \"Buy\"");
        }
    }
}

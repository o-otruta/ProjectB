using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Core.BalanceBot;
using ProjectB.Core.Events;
using ProjectB.Core.Telemetry;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.LevelUp;
using ProjectB.Meta;

namespace ProjectB.Tests.EditMode
{
    public class BalanceAutomationTests
    {
        private readonly List<UnityEngine.Object> tracked = new List<UnityEngine.Object>();
        private bool hadOriginalSave;
        private string originalSaveJson;

        [SetUp]
        public void SetUp()
        {
            hadOriginalSave = PlayerPrefs.HasKey(SaveManager.SAVE_KEY);
            originalSaveJson = hadOriginalSave ? PlayerPrefs.GetString(SaveManager.SAVE_KEY) : null;
            BalanceBotSaveIsolationScope.RestorePendingBackupIfAny();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = tracked.Count - 1; i >= 0; i--)
            {
                if (tracked[i] != null) UnityEngine.Object.DestroyImmediate(tracked[i]);
            }
            tracked.Clear();

            BalanceBotSaveIsolationScope.RestorePendingBackupIfAny();
            if (hadOriginalSave)
            {
                PlayerPrefs.SetString(SaveManager.SAVE_KEY, originalSaveJson);
            }
            else
            {
                PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            }
            PlayerPrefs.Save();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null) tracked.Add(obj);
            return obj;
        }

        [Test]
        public void CsvUtility_UsesInvariantCulture_EscapesSpecialChars_AndWritesUtf8WithoutBom()
        {
            CultureInfo prevCulture = Thread.CurrentThread.CurrentCulture;
            string tempFile = Path.Combine(Path.GetTempPath(), $"projectb_csv_{Guid.NewGuid():N}.csv");
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");

                var sb = new StringBuilder();
                CsvUtility.AppendCell(sb, "simple");
                CsvUtility.AppendCell(sb, "with, comma");
                CsvUtility.AppendCell(sb, "with \"quotes\"");
                CsvUtility.AppendCell(sb, "line1\nline2");
                CsvUtility.AppendFloat(sb, 12.34f);
                CsvUtility.AppendDouble(sb, 56.78, "F2", isLast: true);

                string row = sb.ToString();
                Assert.AreEqual("simple,\"with, comma\",\"with \"\"quotes\"\"\",\"line1\nline2\",12.34,56.78", row);

                CsvUtility.EnsureHeaderAndAppendLine(tempFile, "a,b,c,d,e,f", row);
                CsvUtility.EnsureHeaderAndAppendLine(tempFile, "a,b,c,d,e,f", "1,2,3,4,5,6");

                byte[] bytes = File.ReadAllBytes(tempFile);
                Assert.GreaterOrEqual(bytes.Length, 3);
                Assert.IsFalse(bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "CSV must be UTF-8 without BOM");

                string[] lines = File.ReadAllText(tempFile, Encoding.UTF8).Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                Assert.AreEqual(4, lines.Length); // header + multiline row (2 physical lines) + second row
                Assert.AreEqual("a,b,c,d,e,f", lines[0]);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = prevCulture;
                if (File.Exists(tempFile)) File.Delete(tempFile);
            }
        }

        [Test]
        public void RandomCardPickStrategy_NeverPicksAdSlot_AndIsDeterministic()
        {
            var c0 = CreateStatCard("Stat0", StatType.MaxHP, 10f);
            var c1 = CreateStatCard("Stat1", StatType.Armor, 5f);
            var c2Ad = CreateStatCard("Stat2_Ad", StatType.GlobalDamage, 50f);

            var ctx = new CardPickContext
            {
                OfferedCards = new CardData[] { c0, c1, c2Ad },
                FreeSlotsCount = 2,
                CanFreeReroll = true
            };

            var s1 = new RandomCardPickStrategy(12345);
            var s2 = new RandomCardPickStrategy(12345);

            for (int i = 0; i < 20; i++)
            {
                CardPickDecision d1 = s1.Choose(ctx);
                CardPickDecision d2 = s2.Choose(ctx);
                Assert.IsFalse(d1.RequestFreeReroll);
                Assert.That(d1.SlotIndex, Is.InRange(0, 1));
                Assert.AreEqual(d1.SlotIndex, d2.SlotIndex);
            }
        }

        [Test]
        public void GreedyDamageCardPickStrategy_PrioritizesNewActive_ThenTopDamageSourceModifiers()
        {
            var activeData = CreateStubAbility("Fireball", AbilityType.Active);
            var passiveData = CreateStubAbility("IronSkin", AbilityType.Passive);

            var newActiveCard = CreateAbilityCard("Card_Fireball", activeData);
            var newPassiveCard = CreateAbilityCard("Card_IronSkin", passiveData);
            var adCard = CreateStatCard("Card_AdStat", StatType.GlobalDamage, 20f);

            var ctxOpenSlot = new CardPickContext
            {
                OfferedCards = new CardData[] { newPassiveCard, newActiveCard, adCard },
                FreeSlotsCount = 2,
                CanAddActive = true,
                CanAddPassive = true,
                CanFreeReroll = false
            };

            var greedy = new GreedyDamageCardPickStrategy();
            CardPickDecision d1 = greedy.Choose(ctxOpenSlot);
            Assert.IsFalse(d1.RequestFreeReroll);
            Assert.AreEqual(1, d1.SlotIndex, "Should prefer new Active ability when active slot is available");

            // Full active slots: prefer Damage/Count/Cooldown modifier of highest-damage active
            var modLowDmg = CreateModifierCard("Mod_Low", "OrbitalSword", ModifierType.Damage, 10f);
            var modTopDmg = CreateModifierCard("Mod_Top", "Fireball", ModifierType.Damage, 15f);
            var statCard = CreateStatCard("Card_Hp", StatType.MaxHP, 20f);

            var ctxFullSlot = new CardPickContext
            {
                OfferedCards = new CardData[] { modLowDmg, modTopDmg, statCard },
                FreeSlotsCount = 2,
                CanAddActive = false,
                CanAddPassive = true,
                CanFreeReroll = false,
                EquippedActiveIds = new[] { "OrbitalSword", "Fireball" },
                GetAbilityDamage = id => id == "Fireball" ? 5000L : 1000L,
                GetAbilityLevel = id => 3
            };

            CardPickDecision d2 = greedy.Choose(ctxFullSlot);
            Assert.IsFalse(d2.RequestFreeReroll);
            Assert.AreEqual(1, d2.SlotIndex, "Should prefer DPS modifier for top-damage ability");

            // Open slot with weak offers + free reroll available -> reroll
            var ctxReroll = new CardPickContext
            {
                OfferedCards = new CardData[] { statCard, CreateStatCard("Card_Mag", StatType.MagnetRadius, 1f) },
                FreeSlotsCount = 2,
                CanAddActive = true,
                CanFreeReroll = true
            };
            CardPickDecision d3 = greedy.Choose(ctxReroll);
            Assert.IsTrue(d3.RequestFreeReroll, "Should use free reroll when active slot is open and only weak stat cards offered");
        }

        [Test]
        public void FixedBuildCardPickStrategy_FollowsPresetOrder_AndFallsBackToGreedy()
        {
            var ab1 = CreateStubAbility("Fireball", AbilityType.Active);
            var ab2 = CreateStubAbility("IceAura", AbilityType.Active);
            var abOther = CreateStubAbility("Shooter", AbilityType.Active);

            var preset = Track(ScriptableObject.CreateInstance<BalanceBotBuildPreset>());
            preset.presetId = "TestPreset";
            preset.useFreeRerollForPreset = true;
            preset.priorityAbilities.Add(ab1);
            preset.priorityAbilities.Add(ab2);

            var strategy = new FixedBuildCardPickStrategy(preset);

            var cardOther = CreateAbilityCard("Card_Shooter", abOther);
            var cardAb2 = CreateAbilityCard("Card_IceAura", ab2);
            var cardAb1 = CreateAbilityCard("Card_Fireball", ab1);

            // Both priority 2 and priority 1 offered -> pick priority 1 (index 1)
            var ctx1 = new CardPickContext
            {
                OfferedCards = new CardData[] { cardAb2, cardAb1 },
                FreeSlotsCount = 2,
                CanAddActive = true,
                CanFreeReroll = false,
                HasAbility = _ => false
            };
            Assert.AreEqual(1, strategy.Choose(ctx1).SlotIndex);

            // Only non-preset offered while preset still missing & free reroll available -> reroll
            var ctxReroll = new CardPickContext
            {
                OfferedCards = new CardData[] { cardOther, CreateStatCard("Card_Hp", StatType.MaxHP, 10f) },
                FreeSlotsCount = 2,
                CanAddActive = true,
                CanFreeReroll = true,
                HasAbility = _ => false
            };
            Assert.IsTrue(strategy.Choose(ctxReroll).RequestFreeReroll);

            // No free reroll & no preset cards -> fallback to GreedyDamage (picks new active Shooter over stat)
            ctxReroll.CanFreeReroll = false;
            CardPickDecision fallbackDecision = strategy.Choose(ctxReroll);
            Assert.IsFalse(fallbackDecision.RequestFreeReroll);
            Assert.AreEqual(0, fallbackDecision.SlotIndex);
        }

        [Test]
        public void SaveIsolationScope_RestoresOriginalSaveData_AndHandlesMissingOriginalSave()
        {
            // Case 1: Existing save
            var initialData = new SaveData { coins = 777, bossShards = 19, totalRuns = 12, selectedHeroId = "mage" };
            string initialJson = JsonUtility.ToJson(initialData, false);
            PlayerPrefs.SetString(SaveManager.SAVE_KEY, initialJson);
            PlayerPrefs.Save();

            using (var saveManager = new SaveManager())
            {
                using (var isolation = new BalanceBotSaveIsolationScope(saveManager))
                {
                    var botData = new SaveData { coins = 999999, totalRuns = 50, selectedHeroId = "knight" };
                    saveManager.ReplaceDataInMemory(botData, saveToActiveStorage: true);
                    Assert.AreEqual(999999, saveManager.Data.coins);
                    // PlayerPrefs must NOT have been overwritten by InMemorySaveStorage
                    Assert.AreEqual(initialJson, PlayerPrefs.GetString(SaveManager.SAVE_KEY));
                }

                Assert.AreEqual(initialJson, PlayerPrefs.GetString(SaveManager.SAVE_KEY));
                Assert.AreEqual(777, saveManager.Data.coins);
                Assert.AreEqual("mage", saveManager.Data.selectedHeroId);
                Assert.IsFalse(BalanceBotSaveIsolationScope.HasPendingBackup());
            }

            // Case 2: No prior save + crash backup recovery
            PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            PlayerPrefs.Save();

            using (var saveManager2 = new SaveManager())
            {
                var scope = new BalanceBotSaveIsolationScope(saveManager2);
                PlayerPrefs.SetString(SaveManager.SAVE_KEY, "{\"coins\":123}"); // Simulate dirty write
                Assert.IsTrue(BalanceBotSaveIsolationScope.HasPendingBackup());
                Assert.IsTrue(BalanceBotSaveIsolationScope.RestorePendingBackupIfAny());
                Assert.IsFalse(PlayerPrefs.HasKey(SaveManager.SAVE_KEY));
                scope.Dispose();
            }
        }

        [Test]
        public void BalanceBotMetaProfile_BuildsFreshMidFullCorrectly_WithFtueDisabled()
        {
            var talentTree = Resources.Load<TalentTreeData>(TalentTreeData.RESOURCE_PATH);
            var heroCatalog = Resources.Load<HeroCatalog>(SelectedHeroService.CATALOG_RESOURCE_PATH);

            var freshProfile = AssetDatabase.LoadAssetAtPath<BalanceBotMetaProfile>(
                "Assets/_ScriptableObjects/BalanceBot/Profile_Fresh.asset");
            var midProfile = AssetDatabase.LoadAssetAtPath<BalanceBotMetaProfile>(
                "Assets/_ScriptableObjects/BalanceBot/Profile_Mid.asset");
            var fullProfile = AssetDatabase.LoadAssetAtPath<BalanceBotMetaProfile>(
                "Assets/_ScriptableObjects/BalanceBot/Profile_Full.asset");

            Assert.IsNotNull(freshProfile);
            Assert.IsNotNull(midProfile);
            Assert.IsNotNull(fullProfile);

            SaveData fresh = freshProfile.BuildSaveData("ranger", talentTree, null, heroCatalog);
            Assert.Greater(fresh.totalRuns, 0);
            Assert.AreEqual(0, fresh.talentLevels.Count);
            Assert.IsTrue(fresh.unlockedHeroIds.Contains("ranger"));

            SaveData mid = midProfile.BuildSaveData("knight", talentTree, null, heroCatalog);
            Assert.Greater(mid.totalRuns, 0);
            Assert.Greater(mid.talentLevels.Count, 0);
            Assert.Less(mid.talentLevels.Count, talentTree.nodes.Count - 1, "Mid buys part of the map");
            Assert.AreEqual(1, mid.talentLevels["abl_cap_5"], "Mid owns the Lv 5 cap star");

            SaveData full = fullProfile.BuildSaveData("necromancer", talentTree, null, heroCatalog);
            Assert.Greater(full.totalRuns, 0);
            Assert.AreEqual(talentTree.nodes.Count - 1, full.talentLevels.Count, "Full owns every star except Origin");
            Assert.AreEqual(3, full.bonusActiveSlots);
            Assert.AreEqual(3, full.bonusPassiveSlots);
            foreach (var node in talentTree.nodes)
            {
                if (node.IsOrigin) continue;
                Assert.AreEqual(node.MaxLevel, full.talentLevels[node.id], node.id);
            }
        }

        [Test]
        public void MoveInputService_SetOverride_OverridesAndRestoresNormalInput()
        {
            var svc = new MoveInputService();
            Assert.IsFalse(svc.HasOverride);
            Assert.AreEqual(Vector2.zero, svc.Direction);

            svc.SetOverride(new Vector2(3f, 4f));
            Assert.IsTrue(svc.HasOverride);
            Assert.AreEqual(1f, svc.Direction.magnitude, 0.001f);

            svc.SetOverride(null);
            Assert.IsFalse(svc.HasOverride);
            Assert.AreEqual(Vector2.zero, svc.Direction);
        }

        [Test]
        public void CardSelectionUI_SelectCardForAutomation_AllowsAllThreeFreeSlotsAndRejectsOutOfRange()
        {
            var panel = Track(new GameObject("Panel"));
            var uiGo = Track(new GameObject("CardUIHost", typeof(CardSelectionUI)));
            var ui = uiGo.GetComponent<CardSelectionUI>();
            typeof(CardSelectionUI).GetField("selectionPanel", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.SetValue(ui, panel);
            ui.SetUnscaledTimeProviderForTest(() => 10f);
            Assert.AreEqual(3, ui.FreeSlotsCount);

            var c0 = CreateStatCard("C0", StatType.MaxHP, 10f);
            var c1 = CreateStatCard("C1", StatType.Armor, 5f);
            var c2 = CreateStatCard("C2", StatType.GlobalDamage, 50f);

            CardData picked = null;
            int rerollCount = 0;
            ui.ShowCards(
                new List<CardData> { c0, c1, c2 },
                c => picked = c,
                (prev, isFree) =>
                {
                    rerollCount++;
                    return new List<CardData> { c1, c0, c2 };
                },
                freeRerolls: 1);

            // Out-of-range slot (index 3) must be rejected
            Assert.IsFalse(ui.SelectCardForAutomation(3));
            Assert.IsNull(picked);

            // Free reroll works even while input lock is active
            Assert.IsTrue(ui.TryFreeRerollForAutomation());
            Assert.AreEqual(1, rerollCount);
            Assert.IsFalse(ui.CanFreeReroll);
            Assert.IsFalse(ui.TryFreeRerollForAutomation());

            // 3rd free slot (index 2) succeeds immediately
            Assert.IsTrue(ui.SelectCardForAutomation(2));
            Assert.AreSame(c2, picked);
            Assert.IsFalse(ui.IsActive);
        }

        [Test]
        public void ElementalCardPickStrategy_TakesReactingActives_ThenFirstElement_ElseRandom_NeverRerolls()
        {
            AbilityCardData Card(string id, Element element)
            {
                AbilityData data = CreateStubAbility(id, AbilityType.Active);
                data.element = element;
                return CreateAbilityCard("Card_" + id, data);
            }

            var physical = Card("Boomerang", Element.None);
            var lightning = Card("ChainLightning", Element.Lightning);
            var poison = Card("PoisonFlask", Element.Poison);
            var fire = Card("Fireball", Element.Fire);
            var stat = CreateStatCard("Card_Hp", StatType.MaxHP, 20f);

            CardPickContext Context(CardData[] offered, Element[] equipped, bool canAddActive = true) => new CardPickContext
            {
                OfferedCards = offered,
                FreeSlotsCount = 3,
                CanAddActive = canAddActive,
                CanFreeReroll = true,
                HasAbility = id => false,
                EquippedActiveIds = new string[equipped.Length],
                EquippedActiveElements = equipped
            };

            var strategy = new ElementalCardPickStrategy(4242);
            // Water and lightning stun; the physical ability and the stat card are ignored.
            var reacting = Context(new CardData[] { physical, lightning, stat }, new[] { Element.Water });
            for (int i = 0; i < 20; i++)
            {
                CardPickDecision decision = strategy.Choose(reacting);
                Assert.IsFalse(decision.RequestFreeReroll, "Elemental never rerolls, like Random");
                Assert.AreEqual(1, decision.SlotIndex, "Lightning reacts with the equipped water ability");
            }

            // Only a physical active so far: the first elemental active beats another physical one.
            var first = Context(new CardData[] { physical, stat, fire }, new[] { Element.None });
            for (int i = 0; i < 20; i++) Assert.AreEqual(2, strategy.Choose(first).SlotIndex);

            // Water and poison do not react and the build already has an element: a random pick.
            var none = Context(new CardData[] { poison, stat, physical }, new[] { Element.Water });
            var seen = new HashSet<int>();
            for (int i = 0; i < 60; i++) seen.Add(strategy.Choose(none).SlotIndex);
            Assert.Greater(seen.Count, 1, "Without an elemental pick the choice is random");

            // A full active bar never counts, nor does an ability the hero already has.
            var full = Context(new CardData[] { stat, lightning, physical }, new[] { Element.Water }, canAddActive: false);
            seen.Clear();
            for (int i = 0; i < 60; i++) seen.Add(strategy.Choose(full).SlotIndex);
            Assert.Greater(seen.Count, 1, "No open active slot: random");
            reacting.HasAbility = id => id == "ChainLightning";
            Assert.IsFalse(ElementalCardPickStrategy.IsElementalPick(lightning, reacting));

            var a = new ElementalCardPickStrategy(77);
            var b = new ElementalCardPickStrategy(77);
            for (int i = 0; i < 20; i++) Assert.AreEqual(a.Choose(none).SlotIndex, b.Choose(none).SlotIndex, "Same seed, same picks");
        }

        [Test]
        public void ReactionTelemetrySampler_CountsByType_ControlShare_SurfacePercentiles_AndDoesNotAllocate()
        {
            var sampler = new ReactionTelemetrySampler();
            sampler.ResetRun();
            Assert.AreEqual(-1f, sampler.SegmentControlPct, "No samples yet");
            Assert.AreEqual(-1, sampler.SegmentSurfacesPercentile(0.9f));

            sampler.RecordReaction(ReactionId.Steam);
            sampler.RecordReaction(ReactionId.Steam);
            sampler.RecordReaction(ReactionId.Steam);
            sampler.RecordReaction(ReactionId.Explosion);
            sampler.RecordReaction(ReactionId.None);
            for (int s = 0; s < 10; s++) sampler.AddSample(controllable: 20, locked: s < 5 ? 4 : 0, surfaces: s, clouds: s / 5);

            Assert.AreEqual(4, sampler.SegmentReactionTotal);
            Assert.AreEqual(3, sampler.SegmentReactionCount(ReactionId.Steam));
            Assert.AreEqual(10f, sampler.SegmentControlPct, 0.001f, "20 locked of 200 enemy-seconds");
            Assert.AreEqual(5, sampler.SegmentSurfacesPercentile(0.5f));
            Assert.AreEqual(8, sampler.SegmentSurfacesPercentile(0.9f));
            Assert.AreEqual(1, sampler.SegmentCloudsPercentile(0.9f));
            var text = new StringBuilder();
            sampler.AppendSegmentCounts(text);
            Assert.AreEqual("explosion:1|steam:3", text.ToString(), "Codex order, only reactions that happened");

            sampler.ResetSegment();
            Assert.AreEqual(0, sampler.SegmentReactionTotal);
            Assert.AreEqual(-1f, sampler.SegmentControlPct);
            Assert.AreEqual(4, sampler.RunReactionTotal, "A new segment keeps the run counts");
            Assert.AreEqual(2, sampler.RunUniqueReactions);
            Assert.AreEqual(10f, sampler.RunControlPct, 0.001f);
            Assert.AreEqual(8, sampler.RunSurfacesPercentile(0.9f));

            Assert.IsTrue(GcAllocs.CanCount(), "GC.Alloc recorder");
            GcAllocs.Begin();
            for (int s = 0; s < 600; s++)
            {
                sampler.RecordReaction(ReactionId.Freeze);
                sampler.AddSample(300, s % 7, s % 40, s % 10);
            }
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, "Recording and sampling allocate nothing");
        }

        [Test]
        public void ReactionTelemetry_CountsReactionAndStatusRows_AndSummaryHasReactionsSection()
        {
            Assert.IsTrue(RunTelemetry.IsReactionOrStatusSource("reaction_explosion"));
            Assert.IsTrue(RunTelemetry.IsReactionOrStatusSource(StatusDamageIds.Burning));
            Assert.IsTrue(RunTelemetry.IsReactionOrStatusSource(StatusDamageIds.Poisoned));
            Assert.IsFalse(RunTelemetry.IsReactionOrStatusSource("Fireball"));
            Assert.IsFalse(RunTelemetry.IsReactionOrStatusSource(DamageSourceIds.Weapon));
            Assert.IsFalse(RunTelemetry.IsReactionOrStatusSource(null));

            var counts = new int[ReactionIds.Count];
            counts[(int)ReactionId.Steam] = 30;
            counts[(int)ReactionId.Explosion] = 10;
            CompletedRunSummary Run(string strategy, float seconds, float reactionPct) => new CompletedRunSummary
            {
                RunId = strategy + seconds,
                HeroId = "knight",
                Strategy = strategy,
                MetaProfile = "Fresh",
                Outcome = RunTelemetryOutcome.Death,
                DeathCause = "SlimeData",
                RunTimeSeconds = seconds,
                ReactionsTotal = Mathf.RoundToInt(seconds / 3f),
                UniqueReactions = 2,
                ReactionCounts = counts,
                ReactionStatusDamagePct = reactionPct,
                ControlPct = 12f,
                SurfacesP90 = 9,
                CloudsP90 = 2,
                ComboTierPercentages = Array.Empty<float>(),
                TopDamageShares = Array.Empty<KeyValuePair<string, float>>()
            };

            string md = BalanceBotReportGenerator.BuildSummaryMarkdown(
                new[] { Run("Elemental", 120f, 30f), Run("Elemental", 180f, 34f), Run("Random", 90f, 8f) },
                new Dictionary<string, CardOfferStat>());
            StringAssert.Contains("## 7. Reactions", md);
            StringAssert.Contains("| Elemental | Fresh | 2 | 150 (n=2) | 20.0 (n=2) | 2 (n=2) | 32.0% (n=2) | 12.0% (n=2) | 9 (n=2) (9) | 2 (n=2) (2) |", md);
            StringAssert.Contains("steam 75% · explosion 25%", md);
            StringAssert.Contains("## 8. BalanceCurveSimulator", md);
        }

        [Test]
        public void BotReport_GroupStats_EndTimeBossAndVictoryShares_TimeLimitCountsAtTheLimit_StoppedLeftOut()
        {
            CompletedRunSummary Run(RunTelemetryOutcome outcome, float seconds, float bossAt, float fight, int coins) => new CompletedRunSummary
            {
                HeroId = "knight",
                Strategy = "Elemental",
                MetaProfile = "Mid",
                Outcome = outcome,
                RunTimeSeconds = seconds,
                BossReached = bossAt >= 0f,
                BossReachedSeconds = bossAt,
                BossDefeated = fight >= 0f,
                BossFightSeconds = fight,
                TotalCoins = coins,
                TotalKills = 100,
                ComboTierPercentages = Array.Empty<float>(),
                TopDamageShares = Array.Empty<KeyValuePair<string, float>>()
            };

            var runs = new[]
            {
                Run(RunTelemetryOutcome.Death, 300f, -1f, -1f, 100),
                Run(RunTelemetryOutcome.TimeLimit, 1200f, 450f, 70f, 1000),
                Run(RunTelemetryOutcome.Victory, 900f, 850f, 50f, 800),
                Run(RunTelemetryOutcome.Stopped, 60f, -1f, -1f, 20)
            };
            BalanceBotReportGenerator.GroupStats st = BalanceBotReportGenerator.ComputeGroupStats(runs);
            Assert.AreEqual(4, st.Runs);
            Assert.AreEqual(3, st.Counted, "a stopped run is left out of the end time and the shares");
            Assert.AreEqual(900.0, st.MedianEndSeconds, 0.001, "the time-limited run counts at the limit");
            Assert.AreEqual(2, st.BossReached);
            Assert.AreEqual(2, st.BossKilled);
            Assert.AreEqual(1, st.Victories);
            Assert.AreEqual(2, st.BossFightCount);
            Assert.AreEqual(60.0, st.MedianBossFightSeconds, 0.001);
            Assert.AreEqual(1, st.TimeLimit);
            Assert.AreEqual(1, st.Stopped);
            Assert.AreEqual(1920.0 * 60.0 / 2460.0, st.CoinsPerMinute, 0.001, "all coins over all run time");
            Assert.AreEqual("7:28", BalanceBotReportGenerator.FormatClock(448.0));

            string md = BalanceBotReportGenerator.BuildSummaryMarkdown(runs, new Dictionary<string, CardOfferStat>());
            StringAssert.Contains("| knight | Elemental | Mid | 4 | 15:00 | ", md);
            StringAssert.Contains("| 67% (2/3) | 67% (2/3) | 33% (1/3) | 60 (n=2) |", md);
            StringAssert.Contains("## 4. LevelUp Intervals by Run Time", md);

            Assert.IsTrue(BalanceBotReportGenerator.IsStalledRun(new CompletedRunSummary { Outcome = RunTelemetryOutcome.TimeLimit }));
            Assert.IsTrue(BalanceBotReportGenerator.IsStalledRun(new CompletedRunSummary { Outcome = RunTelemetryOutcome.Stopped }));
            Assert.IsFalse(BalanceBotReportGenerator.IsStalledRun(new CompletedRunSummary { Outcome = RunTelemetryOutcome.Death }));
            Assert.IsFalse(BalanceBotReportGenerator.IsStalledRun(new CompletedRunSummary { Outcome = RunTelemetryOutcome.Victory }));
            Assert.AreEqual(RunTelemetryOutcome.TimeLimit, RunTelemetrySession.OutcomeForStopReason(RunTelemetrySession.TIME_LIMIT_REASON));
            Assert.AreEqual(RunTelemetryOutcome.Stopped, RunTelemetrySession.OutcomeForStopReason("WatchdogTimeout"));
            Assert.AreEqual("victory", RunTelemetrySession.OutcomeId(RunTelemetryOutcome.Victory));
        }

        [Test]
        public void RunTelemetry_WritesARowPerRunMinute_AndOneForTheBossFight_RunRowHasEndTimeOutcomeAndBoss()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ProjectB_TelemetryMinutes_" + Guid.NewGuid().ToString("N"));
            try
            {
                RunTelemetrySession.BeginBatchSession(dir);
                RunTelemetrySession.ActiveStrategyLabel = "Random";
                RunTelemetrySession.ActiveMetaProfileLabel = "Fresh";
                RunTelemetrySession.ActiveRunIdOverride = "knight_Random_Fresh_s1_001";

                var bus = new GameEventBus();
                var stats = new RunStatistics();
                RunClock clock = stats.Clock;
                var telemetry = new RunTelemetry(bus, stats);
                telemetry.Start();
                telemetry.MarkBatchJobRun();

                clock.JumpTo(10f);
                bus.Publish(new HeroLeveledUpEvent(2));
                clock.JumpTo(30f);
                bus.Publish(new HeroLeveledUpEvent(3));
                telemetry.Tick();
                clock.JumpTo(61f);
                telemetry.Tick();                                   // minute 0 ends
                clock.JumpTo(100f);
                bus.Publish(new BossSpawnedEvent("golem", "Golem", 1000, 1000, isMiniBoss: false));   // cuts minute 1
                bus.Publish(new BossSpawnedEvent("orc", "Orc", 100, 100, isMiniBoss: true));          // mini-bosses do not count
                clock.JumpTo(130f);
                telemetry.Tick();                                   // a boss fight is one row, not split at 2:00
                clock.JumpTo(160f);
                bus.Publish(new BossDefeatedEvent("golem", isMiniBoss: false));                        // boss row
                clock.JumpTo(181f);
                telemetry.Tick();                                   // minute 2 (2:40–3:01)
                clock.JumpTo(200f);
                bus.Publish(new HeroLeveledUpEvent(4));

                // Between minute boundaries a tick allocates nothing.
                Assert.IsTrue(GcAllocs.CanCount(), "GC.Alloc recorder");
                GcAllocs.Begin();
                for (int i = 0; i < 600; i++)
                {
                    clock.JumpTo(200f + i * 0.05f);
                    telemetry.Tick();
                }
                int allocations = GcAllocs.End();
                Assert.AreEqual(0, allocations, "RunTelemetry.Tick between minute boundaries allocates nothing");

                clock.JumpTo(250f);
                telemetry.FinalizeRun(RunTelemetrySession.TIME_LIMIT_REASON);   // the last, interrupted minute 3
                telemetry.Dispose();

                string[] minutes = File.ReadAllLines(Path.Combine(dir, "minutes.csv"));
                Assert.AreEqual(RunTelemetry.MINUTES_HEADER, minutes[0]);
                Assert.AreEqual(6, minutes.Length, "header + minutes 0, 1 (cut), the boss fight, 2 and 3");
                string[] header = minutes[0].Split(',');
                int minuteCol = Array.IndexOf(header, "minute");
                int phaseCol = Array.IndexOf(header, "phase");
                int startCol = Array.IndexOf(header, "segment_start_s");
                int durationCol = Array.IndexOf(header, "segment_duration_s");
                string[] expectedMinute = { "0", "1", "1", "2", "3" };
                string[] expectedPhase = { "horde", "horde", "boss", "horde", "horde" };
                string[] expectedStart = { "0.00", "61.00", "100.00", "160.00", "181.00" };
                string[] expectedDuration = { "61.00", "39.00", "60.00", "21.00", "69.00" };
                for (int i = 0; i < 5; i++)
                {
                    string[] cells = minutes[i + 1].Split(',');
                    Assert.AreEqual(expectedMinute[i], cells[minuteCol], $"row {i} minute");
                    Assert.AreEqual(expectedPhase[i], cells[phaseCol], $"row {i} phase");
                    Assert.AreEqual(expectedStart[i], cells[startCol], $"row {i} start");
                    Assert.AreEqual(expectedDuration[i], cells[durationCol], $"row {i} duration");
                }

                string[] runs = File.ReadAllLines(Path.Combine(dir, "runs.csv"));
                Assert.AreEqual(RunTelemetry.RUNS_HEADER, runs[0]);
                string[] runHeader = runs[0].Split(',');
                string[] run = runs[1].Split(',');
                Assert.AreEqual("250.00", run[Array.IndexOf(runHeader, "end_time_s")]);
                Assert.AreEqual("time_limit", run[Array.IndexOf(runHeader, "outcome")]);
                Assert.AreEqual("TimeLimitReached", run[Array.IndexOf(runHeader, "death_cause")]);
                Assert.AreEqual("true", run[Array.IndexOf(runHeader, "boss_reached")]);
                Assert.AreEqual("100.00", run[Array.IndexOf(runHeader, "boss_reached_s")]);
                Assert.AreEqual("true", run[Array.IndexOf(runHeader, "boss_defeated")]);
                Assert.AreEqual("60.00", run[Array.IndexOf(runHeader, "boss_fight_s")]);
                Assert.AreEqual("15.00", run[Array.IndexOf(runHeader, "avg_levelup_interval_0_3m_s")], "level-ups at 0:10 and 0:30");
                Assert.AreEqual("170.00", run[Array.IndexOf(runHeader, "avg_levelup_interval_3_9m_s")], "the level-up at 3:20");
                Assert.AreEqual(string.Empty, run[Array.IndexOf(runHeader, "avg_levelup_interval_9m_plus_s")]);

                CompletedRunSummary summary = RunTelemetrySession.CompletedRuns[0];
                Assert.AreEqual(RunTelemetryOutcome.TimeLimit, summary.Outcome);
                Assert.AreEqual(250f, summary.RunTimeSeconds, 0.001f);
                Assert.IsTrue(summary.BossReached && summary.BossDefeated);
                Assert.AreEqual(60f, summary.BossFightSeconds, 0.001f);
                Assert.AreEqual(2, summary.LevelUpCountMin0_3);
                Assert.AreEqual(1, summary.LevelUpCountMin3_9);

                // A death: the game over event ends the run, a boss still alive counts its fight up to the end.
                RunTelemetrySession.ActiveRunIdOverride = "knight_Random_Fresh_s2_002";
                var bus2 = new GameEventBus();
                var stats2 = new RunStatistics();
                var dying = new RunTelemetry(bus2, stats2);
                dying.Start();
                dying.MarkBatchJobRun();
                stats2.Clock.JumpTo(400f);
                bus2.Publish(new BossSpawnedEvent("golem", "Golem", 1000, 1000, isMiniBoss: false));
                stats2.Clock.JumpTo(430f);
                bus2.Publish(new GameOverEvent(25, 0));
                dying.Dispose();
                CompletedRunSummary died = RunTelemetrySession.CompletedRuns[1];
                Assert.AreEqual(RunTelemetryOutcome.Death, died.Outcome);
                Assert.IsTrue(died.BossReached);
                Assert.IsFalse(died.BossDefeated);
                Assert.AreEqual(30f, died.BossFightSeconds, 0.001f);
                StringAssert.Contains(",death,", File.ReadAllLines(Path.Combine(dir, "runs.csv"))[2]);
            }
            finally
            {
                RunTelemetrySession.EndBatchSession();
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [Test]
        public void RunTelemetry_InBatchOnlyTheBotsRunWritesRows_MenuBackgroundIsNotARun_SceneExitIsNotADeath()
        {
            var attract = new RunLaunchContext();
            attract.SetAttract();
            var menuBackground = new RunTelemetry(new GameEventBus(), new RunStatistics(), launchContext: attract);
            menuBackground.Start();
            Assert.IsFalse(IsTelemetryStarted(menuBackground), "the menu's live background is not a run");
            menuBackground.Dispose();

            string dir = Path.Combine(Path.GetTempPath(), "ProjectB_TelemetryBatchClaim_" + Guid.NewGuid().ToString("N"));
            try
            {
                RunTelemetrySession.BeginBatchSession(dir);
                RunTelemetrySession.ActiveStrategyLabel = "Random";
                RunTelemetrySession.ActiveMetaProfileLabel = "Fresh";
                RunTelemetrySession.ActiveRunIdOverride = "knight_Random_Fresh_s1_001";

                // A scene the bot does not drive (the menu that finished loading after the job began).
                var stray = new RunTelemetry(new GameEventBus(), new RunStatistics());
                stray.Start();
                Assert.IsTrue(IsTelemetryStarted(stray));
                stray.FinalizeRun("SlimeData");
                stray.Dispose();
                Assert.IsFalse(File.Exists(Path.Combine(dir, "runs.csv")), "a stray run writes no rows");

                // The bot's run, stopped mid-fight: the row stays, as an interrupted run.
                var botRun = new RunTelemetry(new GameEventBus(), new RunStatistics());
                botRun.Start();
                botRun.MarkBatchJobRun();
                botRun.Dispose();

                string[] rows = File.ReadAllLines(Path.Combine(dir, "runs.csv"));
                Assert.AreEqual(2, rows.Length, "header + the bot's run");
                StringAssert.StartsWith("knight_Random_Fresh_s1_001,", rows[1]);
                StringAssert.Contains(",stopped,SceneExited,", rows[1]);
            }
            finally
            {
                RunTelemetrySession.EndBatchSession();
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        private static bool IsTelemetryStarted(RunTelemetry telemetry) =>
            (bool)typeof(RunTelemetry)
                .GetField("isStarted", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(telemetry);

        private StatUpgradeCardData CreateStatCard(string name, StatType statType, float value)
        {
            var c = Track(ScriptableObject.CreateInstance<StatUpgradeCardData>());
            c.name = name;
            c.cardName = name;
            c.statType = statType;
            c.value = value;
            return c;
        }

        private AbilityData CreateStubAbility(string id, AbilityType type)
        {
            var ab = Track(ScriptableObject.CreateInstance<OrbitalCompanionAbilityData>());
            ab.name = id;
            ab.id = id;
            ab.abilityName = id;
            ab.type = type;
            return ab;
        }

        private AbilityCardData CreateAbilityCard(string name, AbilityData ability)
        {
            var c = Track(ScriptableObject.CreateInstance<AbilityCardData>());
            c.name = name;
            c.cardName = name;
            c.abilityData = ability;
            return c;
        }

        private AbilityModifierCardData CreateModifierCard(string name, string targetId, ModifierType modType, float val)
        {
            var c = Track(ScriptableObject.CreateInstance<AbilityModifierCardData>());
            c.name = name;
            c.cardName = name;
            c.targetAbilityId = targetId;
            c.modifierType = modType;
            c.value = val;
            return c;
        }
    }
}

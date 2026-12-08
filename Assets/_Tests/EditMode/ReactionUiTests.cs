using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.UI;
using ProjectB.Visuals;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Sprint 21.7e: teaching reactions — world labels and their budget, "new reaction" discovery and toast, the card
    /// line "Reactions: + water → Steam", the codex, Game Over rows, HUD element dots, renamed achievements and the
    /// texts in EN / UK / RU.
    /// </summary>
    public class ReactionUiTests
    {
        private static readonly string[] Languages = { "en", "ru", "uk" };

        private readonly List<UnityEngine.Object> created = new List<UnityEngine.Object>();
        private LocalizationService previousLocalization;

        [SetUp]
        public void SetUp()
        {
            // Every test switches languages on its own service (English without a save in edit mode). Menu tests that
            // run earlier leave destroyed screens subscribed to the shared one: edit mode never calls their OnDestroy.
            previousLocalization = LocalizationService.Current;
            LocalizationService.SetCurrent(new LocalizationService());
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
            }
            created.Clear();
            LocalizationService.SetCurrent(previousLocalization);
        }

        // ------------------------------------------------------------ helpers

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            created.Add(obj);
            return obj;
        }

        private T Ability<T>(AbilityType type, Element element) where T : AbilityData
        {
            var data = Track(ScriptableObject.CreateInstance<T>());
            data.type = type;
            data.element = element;
            data.abilityName = typeof(T).Name;
            return data;
        }

        /// <summary>A world-space canvas with a fixed-size area, so layout does not depend on the Game view.</summary>
        private RectTransform Area(float width, float height)
        {
            var canvasGo = Track(new GameObject("Test Canvas", typeof(RectTransform), typeof(Canvas)));
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var canvasRect = (RectTransform)canvasGo.transform;
            canvasRect.sizeDelta = new Vector2(width, height);
            var area = (RectTransform)new GameObject("Area", typeof(RectTransform)).transform;
            area.SetParent(canvasRect, false);
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = area.offsetMax = Vector2.zero;
            return area;
        }

        private static Dictionary<string, string> LoadTable(string code)
        {
            TextAsset asset = Resources.Load<TextAsset>($"Localization/{code}");
            Assert.IsNotNull(asset, $"Localization/{code} missing");
            var table = new Dictionary<string, string>();
            foreach (Match m in Regex.Matches(asset.text, "\"((?:[^\"\\\\]|\\\\.)*)\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\""))
            {
                table[m.Groups[1].Value] = Regex.Unescape(m.Groups[2].Value);
            }
            return table;
        }

        private static IEnumerable<string> RequiredKeys()
        {
            foreach (ReactionId reaction in ReactionIds.All)
            {
                yield return ReactionIds.NameKey(reaction);
                yield return ReactionIds.DescKey(reaction);
                yield return ReactionIds.LabelKey(reaction);
            }
            foreach (ElementGlyph glyph in Enum.GetValues(typeof(ElementGlyph))) yield return ElementGlyphs.NameKey(glyph);
            yield return StatusDamageIds.NameKey(StatusDamageIds.Burning);
            yield return StatusDamageIds.NameKey(StatusDamageIds.Poisoned);
            yield return "reaction.stagger.label";
            yield return "ui.reaction.new_title";
            yield return "ui.reaction.codex_title";
            yield return "ui.reaction.codex_counter";
            yield return ReactionCodexButton.LABEL_KEY;
            yield return "ui.card.reactions";
            yield return "ui.gameover.reactions";
            yield return "ui.gameover.new_reactions";
            foreach (string id in new[] { "first_reaction", "reactions_in_run_5", "unique_reactions_8" })
            {
                yield return $"ach.{id}.title";
                yield return $"ach.{id}.desc";
            }
        }

        // ------------------------------------------------------------ localisation

        [Test]
        public void Texts_ExistInEnUkRu_WithPlaceholders_AndNoSynergyLeftovers()
        {
            foreach (string code in Languages)
            {
                Dictionary<string, string> table = LoadTable(code);
                foreach (string key in RequiredKeys())
                {
                    Assert.IsTrue(table.TryGetValue(key, out string value) && !string.IsNullOrWhiteSpace(value),
                        $"{code}: {key} missing");
                }

                StringAssert.Contains("{0}", table[ReactionIds.DescKey(ReactionId.ThermalShock)], $"{code}: Thermal Shock %");
                StringAssert.Contains("{0}", table[ReactionIds.DescKey(ReactionId.Shatter)], $"{code}: Shatter ×");
                StringAssert.Contains("{0}", table["ui.reaction.codex_counter"], code);
                StringAssert.Contains("{1}", table["ui.reaction.codex_counter"], code);
                StringAssert.Contains("{0}", table["ui.gameover.reactions"], code);
                StringAssert.Contains("{0}", table["ui.gameover.new_reactions"], code);

                foreach (ReactionId reaction in ReactionIds.All)
                {
                    string label = table[ReactionIds.LabelKey(reaction)];
                    Assert.AreEqual(label.ToUpperInvariant(), label, $"{code}: world label of {reaction} is upper-case");
                    Assert.LessOrEqual(table[ReactionIds.DescKey(reaction)].Length, 80,
                        $"{code}: the codex has one short line per reaction ({reaction})");
                }

                foreach (string key in table.Keys)
                {
                    StringAssert.DoesNotContain("synerg", key, $"{code}: synergy keys are gone ({key})");
                }
            }
        }

        [Test]
        public void Achievements_AreRenamedToReactions()
        {
            var ids = new HashSet<string>();
            foreach (AchievementData a in Resources.LoadAll<AchievementData>("Achievements"))
            {
                ids.Add(a.id);
                StringAssert.DoesNotContain("synerg", a.id);
            }
            Assert.IsTrue(ids.Contains("first_reaction"));
            Assert.IsTrue(ids.Contains("reactions_in_run_5"));
            Assert.IsTrue(ids.Contains("unique_reactions_8"));
        }

        [Test]
        public void Describe_UsesConfigNumbers_IndependentOfCulture()
        {
            CultureInfo culture = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("ru-RU");
                ReactionConfig config = ReactionConfig.Default;
                string thermal = ReactionHints.Describe(ReactionId.ThermalShock, config);
                string shatter = ReactionHints.Describe(ReactionId.Shatter, config);
                StringAssert.Contains($"+{Mathf.RoundToInt(config.thermalShockBonus * 100f)}%", thermal);
                StringAssert.Contains("×" + config.shatterMultiplier.ToString("0.##", CultureInfo.InvariantCulture), shatter);
                StringAssert.DoesNotContain("{0}", shatter);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = culture;
            }
        }

        // ------------------------------------------------------------ card line

        [Test]
        public void CardLine_ListsReactionsOfTheElement_AndHighlightsOnlyWhatTheBuildCanMake()
        {
            var fire = Ability<FireballAbilityData>(AbilityType.Active, Element.Fire);
            var buffer = new ReactionHints.Entry[ReactionHints.MAX_ENTRIES];
            int count = ReactionHints.Collect(fire, buffer);
            var reactions = new List<ReactionId>();
            for (int i = 0; i < count; i++) reactions.Add(buffer[i].Reaction);
            CollectionAssert.AreEquivalent(
                new[] { ReactionId.Steam, ReactionId.ThermalShock, ReactionId.Explosion, ReactionId.Wildfire }, reactions);

            ReactionConfig config = ReactionConfig.Default;
            string steamColor = ColorUtility.ToHtmlStringRGB(config.GetLook(ReactionId.Steam).color);
            string muted = ReactionHints.MutedHex;
            Assert.AreEqual(8, muted.Length, "Muted entries are faded (RRGGBBAA), so a white reaction still stands out");

            string all = ReactionHints.BuildLine(fire);
            StringAssert.StartsWith("Reactions:", all);
            StringAssert.Contains("water → <color=#" + steamColor + ">Steam</color>", all);
            StringAssert.Contains("<sprite name=\"" + ElementGlyphs.SpriteName(ElementGlyph.Water) + "\"", all);

            int waterBuild = ReactionHints.HERO_WEAPON_MASK | (1 << (int)Element.Water);
            string highlighted = ReactionHints.BuildLine(fire, waterBuild);
            StringAssert.Contains("<color=#" + steamColor + ">Steam</color>", highlighted);
            StringAssert.Contains("<color=#" + muted + ">Explosion</color>", highlighted);
            StringAssert.Contains("<color=#" + muted + ">Wildfire</color>", highlighted);

            var passive = Ability<StatPassiveAbilityData>(AbilityType.Passive, Element.None);
            Assert.AreEqual(string.Empty, ReactionHints.BuildLine(passive), "Passives have no element");
            Assert.IsFalse(ReactionHints.HasElement(passive));
        }

        [Test]
        public void CardLine_PhysicalShatters_TornadoTakesPuddles_SurfaceNeverHighlighted()
        {
            var buffer = new ReactionHints.Entry[ReactionHints.MAX_ENTRIES];
            var sword = Ability<OrbitalCompanionAbilityData>(AbilityType.Active, Element.None);
            Assert.AreEqual(1, ReactionHints.Collect(sword, buffer));
            Assert.AreEqual(ReactionId.Shatter, buffer[0].Reaction);
            Assert.AreEqual(ElementGlyph.Frost, buffer[0].Partner);
            Assert.AreEqual(ElementGlyph.Physical, ReactionHints.GlyphOf(sword));

            var tornado = Ability<VoxelTornadoAbilityData>(AbilityType.Active, Element.None);
            Assert.AreEqual(ElementGlyph.Air, ReactionHints.GlyphOf(tornado));
            int count = ReactionHints.Collect(tornado, buffer);
            Assert.GreaterOrEqual(count, 1);
            Assert.AreEqual(ReactionId.Vortex, buffer[0].Reaction);
            Assert.IsFalse(ReactionHints.IsAvailable(buffer[0], int.MaxValue), "Puddles are never 'in the build'");

            Assert.AreEqual(ReactionHints.HERO_WEAPON_MASK, ReactionHints.BuildElementMask(null),
                "Without abilities the build still has the physical weapon");
        }

        [Test]
        public void CompactLine_IconsForPartners_OneEntryPerReaction_BrightByBuildOrSave()
        {
            ReactionConfig config = ReactionConfig.Default;
            string muted = ReactionHints.MutedHex;
            string Bright(ReactionId r) => "<color=#" + ColorUtility.ToHtmlStringRGB(config.GetLook(r).color) + ">+";
            string Dim() => "<color=#" + muted + ">+";
            string Sprite(ElementGlyph g) => "<sprite name=\"" + ElementGlyphs.SpriteName(g) + "\"";

            // Frost: water → Freeze and frost → Freeze merge into one entry with both icons.
            var frost = Ability<IceAuraAbilityData>(AbilityType.Active, Element.Frost);
            string line = ReactionHints.BuildCompactLine(frost, -1, 0);
            StringAssert.StartsWith("<color=#" + muted + ">Reactions:</color>", line);
            Assert.AreEqual(1, Regex.Matches(line, " Freeze</color>").Count, "Freeze is listed once");
            StringAssert.Contains(Sprite(ElementGlyph.Water), line);
            StringAssert.Contains("/" + Sprite(ElementGlyph.Frost), line, "Second partner of the same reaction");
            StringAssert.Contains(" Thermal Shock</color></nobr>", line);
            StringAssert.Contains(" Shatter</color></nobr>", line);
            StringAssert.DoesNotContain(" water ", line, "Partners are icons, not words");
            Assert.AreEqual(3, Regex.Matches(line, "<nobr>").Count, "Freeze, Thermal Shock, Shatter");

            // LevelUp: bright when the build deals the partner element (the weapon is always physical).
            var fire = Ability<FireballAbilityData>(AbilityType.Active, Element.Fire);
            int waterBuild = ReactionHints.HERO_WEAPON_MASK | (1 << (int)Element.Water);
            line = ReactionHints.BuildCompactLine(fire, waterBuild, 0);
            StringAssert.Contains(Bright(ReactionId.Steam), line);
            StringAssert.Contains(Dim(), line);
            StringAssert.DoesNotContain(Bright(ReactionId.Explosion), line);

            // Collection: bright when the save has seen the reaction.
            int seen = 1 << (int)ReactionId.Explosion;
            line = ReactionHints.BuildCompactLine(fire, 0, seen);
            StringAssert.Contains(Bright(ReactionId.Explosion), line);
            StringAssert.DoesNotContain(Bright(ReactionId.Steam), line);
            Assert.AreEqual(seen | (1 << (int)ReactionId.Steam),
                ReactionHints.DiscoveredMask(r => r == ReactionId.Explosion || r == ReactionId.Steam));

            var passive = Ability<StatPassiveAbilityData>(AbilityType.Passive, Element.None);
            Assert.AreEqual(string.Empty, ReactionHints.BuildCompactLine(passive, -1, -1));
        }

        [Test]
        public void CollectionItem_PutsTheReactionsUnderTheDescription_AndHidesTheOldChipStrip()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/UI/AbilityCollectionItem.prefab");
            Assert.IsNotNull(prefab);
            RectTransform area = Area(980f, 384f);
            var go = Track((GameObject)UnityEngine.Object.Instantiate(prefab, area, false));
            var item = go.GetComponent<AbilityCollectionItemUI>();
            var fire = Ability<FireballAbilityData>(AbilityType.Active, Element.Fire);
            fire.description = "Launches fireballs.";
            string line = ReactionHints.BuildCompactLine(fire, 0, 1 << (int)ReactionId.Steam);

            item.Setup(fire, true, string.Empty, line);
            StringAssert.EndsWith("\n<size=88%>" + line + "</size>", item.DescriptionText);
            Transform strip = go.transform.Find("Info/PairChips");
            Assert.IsNotNull(strip);
            Assert.IsFalse(strip.gameObject.activeSelf, "One chip per row did not fit four reactions in the cell");
            Assert.IsNotNull(item.ElementBadge);
            Assert.IsTrue(item.ElementBadge.transform.parent.gameObject.activeSelf);
        }

        [Test]
        public void LevelUpCard_ShowsTheElementOfTheNewOrUpgradedAbility()
        {
            var fire = Ability<FireballAbilityData>(AbilityType.Active, Element.Fire);
            var card = Track(ScriptableObject.CreateInstance<AbilityCardData>());
            card.abilityData = fire;
            Assert.AreSame(fire, CardSelectionUI.ResolveElementAbility(card, null));

            var mod = Track(ScriptableObject.CreateInstance<AbilityModifierCardData>());
            mod.targetAbilityId = "Fireball";
            Assert.IsNull(CardSelectionUI.ResolveElementAbility(mod, null), "Not owned: nothing to show");

            var stat = Track(ScriptableObject.CreateInstance<StatUpgradeCardData>());
            Assert.IsNull(CardSelectionUI.ResolveElementAbility(stat, null));
        }

        // ------------------------------------------------------------ discovery and toast

        [Test]
        public void Discovery_PublishesOncePerSave_SavesIt_AndKnownReactionsCostNothing()
        {
            var storage = new InMemorySaveStorage();
            using var save = new SaveManager(storage);
            using var bus = new GameEventBus();
            var discovered = new List<ReactionId>();
            Action<ReactionDiscoveredEvent> onDiscovered = e => discovered.Add(e.Reaction);
            bus.Subscribe(onDiscovered);

            var discovery = new ReactionDiscovery(bus, save);
            discovery.Start();
            bus.Publish(new ReactionTriggeredEvent(ReactionId.Steam, Vector3.zero, false));
            bus.Publish(new ReactionTriggeredEvent(ReactionId.Steam, Vector3.zero, false));
            bus.Publish(new ReactionTriggeredEvent(ReactionId.Explosion, Vector3.zero, false));
            CollectionAssert.AreEqual(new[] { ReactionId.Steam, ReactionId.Explosion }, discovered);
            Assert.AreEqual(2, discovery.NewThisRun);
            Assert.AreEqual(2, discovery.DiscoveredCount);
            Assert.IsTrue(save.IsReactionDiscovered(ReactionIds.Id(ReactionId.Steam)));
            Assert.IsTrue(ReactionCodexButton.IsDiscovered(save, ReactionId.Explosion));
            Assert.IsFalse(ReactionCodexButton.IsDiscovered(save, ReactionId.Freeze));

            void Burst()
            {
                for (int i = 0; i < 200; i++) bus.Publish(new ReactionTriggeredEvent(ReactionId.Steam, Vector3.zero, false));
            }
            Burst(); // warm the call sites, as the other zero-GC tests do
            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            Burst();
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
            Assert.AreEqual(0, allocations, "A known reaction is a bool lookup");
            discovery.Dispose();

            // The next run reads the save: nothing is new again.
            save.Save();
            using var next = new SaveManager(storage);
            var again = new ReactionDiscovery(bus, next);
            again.Start();
            discovered.Clear();
            bus.Publish(new ReactionTriggeredEvent(ReactionId.Explosion, Vector3.zero, false));
            Assert.AreEqual(0, discovered.Count);
            Assert.AreEqual(0, again.NewThisRun);
            Assert.AreEqual(2, again.DiscoveredCount);
            Assert.IsTrue(again.IsKnown(ReactionId.Steam));
            again.Dispose();
            bus.Unsubscribe(onDiscovered);
        }

        [Test]
        public void Toast_QueuesDiscoveries_ShowsFormulaAndName_AndRunsOnTime()
        {
            RectTransform area = Area(1920f, 1080f);
            ReactionToastUI toast = ReactionToastUI.Create(area);
            Assert.IsFalse(toast.gameObject.activeSelf, "Hidden until something is queued");

            toast.Enqueue(ReactionId.None);
            Assert.IsFalse(toast.gameObject.activeSelf);

            toast.Enqueue(ReactionId.Steam);
            toast.Enqueue(ReactionId.Explosion);
            Assert.IsTrue(toast.gameObject.activeSelf);
            Assert.AreEqual(ReactionId.Steam, toast.Current);
            Assert.AreEqual(1, toast.PendingCount);
            Assert.AreEqual("NEW REACTION", toast.TitleText);
            Assert.AreEqual("Steam", toast.NameText);
            ReactionLook look = ReactionConfig.Default.GetLook(ReactionId.Steam);
            Assert.AreSame(ElementConfig.Default.GetGlyphIcon(look.first), toast.FirstIcon);
            Assert.AreSame(ElementConfig.Default.GetGlyphIcon(look.second), toast.SecondIcon);
            Assert.IsNotNull(toast.FirstIcon);
            // A row shorter than the font's line height hides an Ellipsis text entirely (the name vanished at 800×450).
            foreach (string row in new[] { "Toast/Title", "Toast/Name" })
            {
                var text = toast.transform.Find(row).GetComponent<TMP_Text>();
                Assert.GreaterOrEqual(((RectTransform)text.transform).rect.height, text.fontSize * 1.19f, row);
            }

            float duration = Mathf.Max(0.5f, ReactionConfig.Default.discoveryToastDuration);
            toast.Advance(duration - 0.1f);
            Assert.AreEqual(ReactionId.Steam, toast.Current);
            toast.Advance(0.2f);
            Assert.AreEqual(ReactionId.Explosion, toast.Current);
            Assert.AreEqual("Explosion", toast.NameText);
            toast.Advance(duration + 0.1f);
            Assert.AreEqual(ReactionId.None, toast.Current);
            Assert.IsFalse(toast.gameObject.activeSelf);
        }

        // ------------------------------------------------------------ world labels

        [Test]
        public void LabelBudget_CapsOnScreen_RefusesNearbyRepeats_AndIsAllocationFree()
        {
            ReactionConfig config = ReactionConfig.Default;
            var budget = new ReactionLabelBudget();
            Vector3 here = Vector3.zero;
            Vector3 far = new Vector3(config.labelRepeatRadius + 1f, 0f, 0f);

            Assert.IsTrue(budget.TryAccept(ReactionId.Steam, false, here, 0f, 0, config));
            Assert.IsFalse(budget.TryAccept(ReactionId.Steam, false, here, 0.1f, 1, config), "Same word, same place");
            Assert.IsTrue(budget.TryAccept(ReactionId.Steam, false, far, 0.1f, 1, config), "Far enough away");
            Assert.IsTrue(budget.TryAccept(ReactionId.Explosion, false, here, 0.1f, 2, config), "Another word");
            Assert.IsTrue(budget.TryAccept(ReactionId.Steam, true, here, 0.1f, 3, config), "STAGGER is its own word");
            Assert.IsFalse(budget.TryAccept(ReactionId.Freeze, false, here, 0.2f, config.labelMaxOnScreen, config),
                "Screen cap");
            Assert.IsTrue(budget.TryAccept(ReactionId.Steam, false, here, config.labelRepeatInterval + 0.2f, 0, config),
                "The repeat window has passed");

            void Burst(float start)
            {
                for (int i = 0; i < 500; i++)
                {
                    budget.TryAccept((ReactionId)(1 + i % (ReactionIds.Count - 1)), false,
                        new Vector3(i * 0.37f, 0f, i * 0.11f), start + i * 0.01f, i % 4, config);
                }
            }
            Burst(10f); // warm the call sites, as the other zero-GC tests do
            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            Burst(20f);
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
            Assert.AreEqual(0, allocations, "The label budget allocates nothing");
        }

        [Test]
        public void LabelService_WordsFollowTheLanguage_AndLabelsExpire()
        {
            RectTransform area = Area(1920f, 1080f);
            var service = new ReactionLabelService(area, ReactionConfig.Default);
            try
            {
                Assert.AreEqual("EXPLOSION!", service.GetText(ReactionId.Explosion, false));
                Assert.AreEqual("STAGGER", service.GetText(ReactionId.Freeze, true));

                LocalizationService.Current.SetLanguage(SystemLanguage.Russian, persist: false);
                Assert.AreEqual("ВЗРЫВ!", service.GetText(ReactionId.Explosion, false));
                Assert.AreEqual("ТОК", service.GetText(ReactionId.Electrify, false));
                LocalizationService.Current.SetLanguage(SystemLanguage.Ukrainian, persist: false);
                Assert.AreEqual("СТРУМ", service.GetText(ReactionId.Electrify, false));
                LocalizationService.Current.SetLanguage(SystemLanguage.English, persist: false);

                Assert.IsTrue(service.TrySpawn(ReactionId.Steam, false, Vector3.zero, null, null));
                Assert.AreEqual(1, service.ActiveCount);
                service.Tick(ReactionConfig.Default.labelLifetime + 0.1f, null);
                Assert.AreEqual(0, service.ActiveCount);
            }
            finally
            {
                service.Dispose();
            }
        }

        // ------------------------------------------------------------ codex

        [Test]
        public void Codex_ListsElevenReactions_SeenOnesBright_ColumnsByOrientation_FitsOneScreen()
        {
            RectTransform area = Area(1920f, 1080f);
            ReactionCodexUI codex = ReactionCodexUI.Create(area);
            codex.Show(r => r == ReactionId.Steam || r == ReactionId.Explosion);

            Assert.IsTrue(codex.IsOpen);
            Assert.AreEqual(ReactionIds.All.Length, codex.RowCount);
            Assert.AreEqual(11, codex.RowCount);
            Assert.AreEqual(2, codex.DiscoveredCount);
            Assert.AreEqual("REACTIONS", codex.TitleText);
            Assert.AreEqual("Discovered 2/11", codex.CounterText);
            Assert.AreEqual(2, codex.Columns, "Landscape: two columns");

            var seen = new HashSet<ReactionId>();
            for (int i = 0; i < codex.RowCount; i++)
            {
                Assert.IsTrue(codex.TryGetRow(i, out ReactionId reaction, out string name, out string description,
                    out bool discovered));
                Assert.AreEqual(ReactionHints.Name(reaction), name);
                Assert.AreEqual(ReactionHints.Describe(reaction), description);
                Assert.AreEqual(reaction == ReactionId.Steam || reaction == ReactionId.Explosion, discovered);
                seen.Add(reaction);

                Rect row = codex.GetRowRect(i).rect;
                Assert.Greater(row.width, 300f);
                Assert.LessOrEqual(codex.GetRowRect(i).anchoredPosition.x + row.width,
                    codex.Viewport.rect.width + 0.5f, $"Row {i} fits the card");
            }
            Assert.AreEqual(11, seen.Count, "Every reaction once");

            codex.Hide();
            Assert.IsFalse(codex.IsOpen);

            // Every row on one screen in each language: a hidden sixth row in landscape looked like a missing reaction.
            // 1040 tall leaves a margin under the real areas (the pause menu gives the codex about 1062).
            void AssertFitsWithoutScrolling(string orientation)
            {
                foreach (SystemLanguage language in LocalizationService.SupportedLanguages)
                {
                    LocalizationService.Current.SetLanguage(language, persist: false);
                    codex.Show(null);
                    Assert.IsFalse(codex.IsScrollable, $"{orientation}, {language}: all 11 rows without scrolling");
                    codex.Hide();
                }
                LocalizationService.Current.SetLanguage(SystemLanguage.English, persist: false);
            }
            ((RectTransform)area.parent).sizeDelta = new Vector2(1920f, 1040f);
            AssertFitsWithoutScrolling("Landscape");
            ((RectTransform)area.parent).sizeDelta = new Vector2(1080f, 1920f);
            AssertFitsWithoutScrolling("Portrait");

            codex.Show(null);
            Assert.AreEqual(1, codex.Columns, "Portrait: one column");
            Assert.AreEqual(0, codex.DiscoveredCount);
            Assert.LessOrEqual(codex.Card.rect.width, 1080f);
        }

        [Test]
        public void CodexButton_CopiesItsNeighbour_FollowsTheLetterCase_AndOnlyRunsItsOwnClick()
        {
            Assert.IsTrue(ReactionCodexButton.IsCapitals("SETTINGS"));
            Assert.IsTrue(ReactionCodexButton.IsCapitals("НАЛАШТУВАННЯ"));
            Assert.IsTrue(ReactionCodexButton.IsCapitals("QUIT TO MENU"));
            Assert.IsFalse(ReactionCodexButton.IsCapitals("Back"));
            Assert.IsFalse(ReactionCodexButton.IsCapitals("Назад"));
            Assert.IsFalse(ReactionCodexButton.IsCapitals("123"));

            RectTransform stack = Area(600f, 400f);
            Button Neighbour(string label, Action onClick)
            {
                var go = new GameObject("Neighbour", typeof(RectTransform), typeof(Image), typeof(Button));
                go.transform.SetParent(stack, false);
                var text = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                text.transform.SetParent(go.transform, false);
                text.GetComponent<TextMeshProUGUI>().text = label;
                var button = go.GetComponent<Button>();
                button.onClick.AddListener(() => onClick());
                return button;
            }

            int settingsClicks = 0, reactionsClicks = 0;
            Button settings = Neighbour("SETTINGS", () => settingsClicks++);
            ReactionCodexButton.Create(settings, stack, 1, () => reactionsClicks++);
            Transform copy = stack.GetChild(1);
            Assert.AreEqual("ReactionsButton", copy.name);
            var copyLabel = copy.GetComponentInChildren<TMP_Text>();
            Assert.AreEqual("REACTIONS", copyLabel.text, "A stack in capitals gets capitals");
            Assert.IsTrue(copyLabel.GetComponent<LocalizedText>().Uppercase);

            copy.GetComponent<Button>().onClick.Invoke();
            Assert.AreEqual(1, reactionsClicks);
            Assert.AreEqual(0, settingsClicks, "Runtime listeners of the template are not copied");

            Button back = Neighbour("Back", () => { });
            ReactionCodexButton.Create(back, stack, 0, () => { });
            Assert.AreEqual("Reactions", stack.GetChild(0).GetComponentInChildren<TMP_Text>().text,
                "A mixed-case neighbour keeps the case of the table");

            LocalizationService.Current.SetLanguage(SystemLanguage.Ukrainian, persist: false);
            copyLabel.GetComponent<LocalizedText>().Refresh();
            Assert.AreEqual("РЕАКЦІЇ", copyLabel.text);
        }

        // ------------------------------------------------------------ Game Over and HUD

        [Test]
        public void GameOver_ReactionAndStatusRows_AndSummaryLine()
        {
            Assert.IsNull(GameOverUI.FormatReactionSummary(0, 0), "No reactions: no line");
            Assert.AreEqual("Reactions: 7", GameOverUI.FormatReactionSummary(7, 0));
            string withNew = GameOverUI.FormatReactionSummary(7, 2);
            StringAssert.StartsWith("Reactions: 7", withNew);
            StringAssert.EndsWith("New reactions: 2", withNew);

            ReactionLook explosion = ReactionConfig.Default.GetLook(ReactionId.Explosion);
            GameOverUI.ResolveSourceMetadata(ReactionIds.DamageSourceId(ReactionId.Explosion), null, null,
                out string name, out Sprite icon, out Color bar, out Color tint);
            Assert.AreEqual("Explosion", name);
            Assert.IsNotNull(icon);
            Assert.AreEqual(explosion.color, bar);
            Assert.AreEqual(explosion.color, tint);

            GameOverUI.ResolveSourceMetadata(StatusDamageIds.Burning, null, null, out name, out icon, out bar, out tint);
            Assert.AreEqual("Burning", name);
            Assert.AreSame(ElementConfig.Default.GetElementIcon(Element.Fire), icon);
            GameOverUI.ResolveSourceMetadata(StatusDamageIds.Poisoned, null, null, out name, out icon, out bar, out tint);
            Assert.AreEqual("Poison", name);
        }

        [Test]
        public void HudSlot_ShowsElementDotForActivesOnly()
        {
            var go = Track(new GameObject("Slot", typeof(RectTransform)));
            ((RectTransform)go.transform).sizeDelta = new Vector2(96f, 96f);
            var slot = go.AddComponent<AbilityHudSlotUI>();

            slot.SetAbility(Ability<FireballAbilityData>(AbilityType.Active, Element.Fire), 1);
            Assert.IsTrue(slot.IsElementDotVisible);
            Assert.AreEqual(ElementConfig.Default.GetGlyphColor(ElementGlyph.Fire), slot.ElementDot.color);

            slot.SetAbility(Ability<StatPassiveAbilityData>(AbilityType.Passive, Element.None), 1);
            Assert.IsFalse(slot.IsElementDotVisible, "Passives have no element");

            slot.SetAbility(Ability<FireballAbilityData>(AbilityType.Active, Element.Water), 1);
            Assert.IsTrue(slot.IsElementDotVisible);
            slot.SetEmpty(AbilityType.Active);
            Assert.IsFalse(slot.IsElementDotVisible);
        }
    }
}

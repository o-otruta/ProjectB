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
using ProjectB.Data.Enemies;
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
            foreach (string key in new[]
                     {
                         ReactionCodexText.PowerKey, ReactionCodexText.PowerAtStartKey, ReactionCodexText.BurningDescKey,
                         ReactionCodexText.PoisonedDescKey, ReactionCodexText.OnYouTitleKey, ReactionCodexText.OnYouTimeKey,
                         ReactionCodexText.OwnersKey, ReactionCodexText.ProtectionKey, ReactionCodexText.ResistancesKey,
                         ReactionCodexText.SlowKey, ReactionCodexText.WetKey, ReactionCodexText.PerSecondKey,
                         ReactionCodexText.PerTickKey, ReactionCodexText.OnceKey, ReactionCodexText.HealPerSecondKey,
                         ReactionCodexText.HealPerTickKey, ReactionCodexText.HealOnceKey
                     })
            {
                yield return key;
            }
            foreach (string key in ReactionCodexText.OnYouNameKeys) yield return key;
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
                StringAssert.Contains("{0}", table[ReactionIds.DescKey(ReactionId.Explosion)], $"{code}: Explosion damage");
                StringAssert.Contains("{0}", table[ReactionIds.DescKey(ReactionId.Electrify)], $"{code}: current a tick");
                StringAssert.Contains("{1}", table[ReactionIds.DescKey(ReactionId.Electrify)], $"{code}: tick seconds");
                StringAssert.Contains("{0}", table[ReactionIds.DescKey(ReactionId.Wildfire)], $"{code}: Wildfire a second");
                StringAssert.Contains("{1}", table[ReactionIds.DescKey(ReactionId.Wildfire)], $"{code}: Wildfire ×");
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

        // ------------------------------------------------------------ element numbers (22.4b)

        private static ElementPower PowerAtLevel(int level)
        {
            var power = new ElementPower(ElementPowerConfig.Default, ReactionConfig.Default, null, null, null);
            power.PinHeroLevel(level);
            return power;
        }

        [Test]
        public void Describe_NumbersComeFromTheElementTable_AtHeroLevelOneAndTen()
        {
            CultureInfo culture = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("ru-RU");
                ReactionConfig rc = ReactionConfig.Default;
                foreach (int level in new[] { 1, 10 })
                {
                    ElementPower power = PowerAtLevel(level);
                    Assert.AreEqual(level, power.HeroLevel);

                    string explosion = ReactionHints.Describe(ReactionId.Explosion, rc, power);
                    StringAssert.Contains($" {power.ExplosionDamage(ElementOwner.Hero)} ", explosion, $"Lv {level}");

                    string electrify = ReactionHints.Describe(ReactionId.Electrify, rc, power);
                    StringAssert.Contains($" {power.CurrentPerTick(ElementOwner.Hero)} ", electrify, $"Lv {level}");
                    StringAssert.Contains(ReactionHints.Number(rc.surfaceTickInterval, 2) + " s", electrify,
                        "The current lands once a surface tick: the number the damage numbers show");

                    string wildfire = ReactionHints.Describe(ReactionId.Wildfire, rc, power);
                    float wildfirePerSecond = power.BurningPerSecond(ElementOwner.Hero) * rc.wildfireBurnMultiplier;
                    StringAssert.Contains($" {ReactionHints.Number(wildfirePerSecond)} ", wildfire, $"Lv {level}");
                    StringAssert.Contains("×" + ReactionHints.Number(rc.wildfireBurnMultiplier, 2), wildfire);

                    string burning = ReactionCodexText.StatusDescription(Element.Fire, power);
                    StringAssert.Contains($" {ReactionHints.Number(power.BurningPerSecond(ElementOwner.Hero))} ", burning);
                    StringAssert.Contains($" {ReactionHints.Number(ElementConfig.Default.burningDuration)} s", burning);
                    string poisoned = ReactionCodexText.StatusDescription(Element.Poison, power);
                    StringAssert.Contains($" {ReactionHints.Number(power.PoisonedPerSecond(ElementOwner.Hero))} ", poisoned);
                    StringAssert.Contains($" {ReactionHints.Number(ElementConfig.Default.poisonedDuration)} s", poisoned);

                    foreach (string text in new[] { explosion, electrify, wildfire, burning, poisoned })
                    {
                        StringAssert.DoesNotContain("{", text);
                        StringAssert.DoesNotContain(",", text.Replace(", ", " "), "Numbers use a dot in every culture");
                    }
                }

                Assert.AreEqual(25, PowerAtLevel(1).ExplosionDamage(ElementOwner.Hero), "Level 1: the table itself");
                StringAssert.Contains(" 25 ", ReactionHints.Describe(ReactionId.Explosion, rc, PowerAtLevel(1)));
                StringAssert.Contains(" 5 ", ReactionHints.Describe(ReactionId.Electrify, rc, PowerAtLevel(1)),
                    "10 a second, 5 a tick of 0.5 s");
                StringAssert.Contains(" 6 ", ReactionHints.Describe(ReactionId.Wildfire, rc, PowerAtLevel(1)),
                    "Fire 2 a second ×3");
                Assert.AreEqual(ReactionHints.Describe(ReactionId.Explosion, rc, ElementPower.Default),
                    ReactionHints.Describe(ReactionId.Explosion), "Without a table: level 1");
                Assert.AreNotEqual(ReactionHints.Describe(ReactionId.Explosion, rc, PowerAtLevel(1)),
                    ReactionHints.Describe(ReactionId.Explosion, rc, PowerAtLevel(10)), "Level 10 hits harder");
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = culture;
            }
        }

        [Test]
        public void Codex_PowerLine_ShowsTheLevelInARun_AndTheLevelOneNoteInTheMenu()
        {
            ReactionCodexUI codex = ReactionCodexUI.Create(Area(1920f, 1080f));
            ElementPower power = PowerAtLevel(10);
            string growth = Mathf.RoundToInt(power.GrowthPerHeroLevel * 100f).ToString(CultureInfo.InvariantCulture);

            codex.Show(null, ReactionCodexFigures.InRun(power, null, null));
            Assert.AreEqual(Loc.Format(ReactionCodexText.PowerKey, 10, ReactionHints.Number(power.Factor(ElementOwner.Hero), 2),
                growth), codex.PowerText);
            StringAssert.Contains("Hero level 10", codex.PowerText);
            StringAssert.Contains("×1.45", codex.PowerText, "+5% a level: ×1.45 at level 10");
            StringAssert.Contains("+5%", codex.PowerText);
            for (int i = 0; i < codex.RowCount; i++)
            {
                Assert.IsTrue(codex.TryGetRow(i, out ReactionId reaction, out _, out string description, out _));
                Assert.AreEqual(ReactionHints.Describe(reaction, ReactionConfig.Default, power), description,
                    "In a run the reactions show the run's numbers");
            }
            Assert.AreEqual(2, codex.StatusRowCount);
            Assert.IsTrue(codex.TryGetStatusRow(0, out string burningName, out string burning));
            Assert.AreEqual(ReactionCodexText.StatusName(Element.Fire), burningName);
            Assert.AreEqual(ReactionCodexText.StatusDescription(Element.Fire, power), burning);
            codex.Hide();

            codex.Show(null);
            Assert.AreEqual(Loc.Format(ReactionCodexText.PowerAtStartKey, growth), codex.PowerText);
            StringAssert.StartsWith("Numbers at hero level 1", codex.PowerText);
            Assert.IsTrue(codex.TryGetStatusRow(1, out _, out string poisoned));
            Assert.AreEqual(ReactionCodexText.StatusDescription(Element.Poison, ElementPower.Default), poisoned,
                "The menu shows level 1");
            Assert.IsTrue(codex.TryGetRow(0, out ReactionId first, out _, out string firstDescription, out _));
            Assert.AreEqual(ReactionHints.Describe(first), firstDescription);
        }

        [Test]
        public void Codex_OnYou_HealthPointsOfTheRunTime_AtTheStartAndAtFifteenMinutes_WithAndWithoutProtection()
        {
            RunScheduleConfig schedule = RunScheduleProvider.LoadDefault();
            Assert.IsNotNull(schedule);
            HeroStatusConfig hero = HeroStatusConfig.Default;
            ReactionCodexUI codex = ReactionCodexUI.Create(Area(1920f, 1080f));

            ReactionCodexFigures start = ReactionCodexFigures.AtRunStart();
            Assert.IsFalse(start.Live);
            Assert.AreEqual(hero.burningPerSecond * schedule.EvaluateDamage(0f), start.HeroBurningPerSecond, 1e-4f);
            Assert.AreEqual(3f, start.HeroBurningPerSecond, 1e-4f, "Burning 3 a second at 0:00");
            Assert.AreEqual(2f, start.HeroPoisonedPerSecond, 1e-4f, "Poisoned 2 a second");
            Assert.AreEqual(3, start.HeroCurrentPerTick, "Current 3 a tick");
            Assert.AreEqual(8, start.HeroExplosionDamage, "Explosion 8");
            Assert.AreEqual(0f, start.HeroProtection, 1e-4f, "The menu: no protection");

            float boss = schedule.bossTimeSeconds;
            float factor = schedule.EvaluateDamage(boss);
            Assert.AreEqual(2.2f, factor, 0.01f, "×2.2 at the boss");
            codex.Show(null, start);
            Assert.AreEqual("On you", codex.OnYouTitleText);
            Assert.AreEqual(Loc.Format(ReactionCodexText.OnYouTimeKey, "0:00", ReactionHints.Number(factor, 1), "15:00"),
                codex.OnYouTimeText);
            StringAssert.Contains("×2.2", codex.OnYouTimeText);
            Assert.AreEqual(ReactionConfig.Default.ownSurfacesHurtHero,
                codex.OwnersText == Loc.Get(ReactionCodexText.OwnersKey), "Own puddles hurt the hero: the line says so");
            Assert.AreEqual(string.Empty, codex.ProtectionText, "No protection: no line");
            Assert.AreEqual(4, codex.OnYouLineCount);
            Assert.AreEqual("Burning: 3 damage per second", codex.GetOnYouLine(0));
            Assert.AreEqual("Poison: 2 damage per second", codex.GetOnYouLine(1));
            Assert.AreEqual($"Electric current: 3 damage every {ReactionHints.Number(ReactionConfig.Default.surfaceTickInterval, 2)} s",
                codex.GetOnYouLine(2));
            Assert.AreEqual("Explosion: 8 damage", codex.GetOnYouLine(3));
            StringAssert.Contains(Mathf.RoundToInt(ElementConfig.Default.chilledSlow * 100f) + "%", codex.SlowText);
            StringAssert.Contains(Mathf.RoundToInt(ElementConfig.Default.tarredSlow * 100f) + "%", codex.SlowText);
            StringAssert.Contains(Mathf.RoundToInt((1f - hero.frozenSpeed) * 100f) + "%", codex.WetText);
            StringAssert.Contains(ReactionHints.Number(hero.frozenDuration, 2) + " s", codex.WetText);
            codex.Hide();

            ReactionCodexFigures late = ReactionCodexFigures.At(ElementPower.Default, boss, schedule, hero, 1f, true, live: true);
            Assert.AreEqual(hero.burningPerSecond * factor, late.HeroBurningPerSecond, 1e-3f, "6.6 a second at 15:00");
            Assert.AreEqual(Mathf.RoundToInt(hero.explosionDamage * factor), late.HeroExplosionDamage, "18 at 15:00");
            codex.Show(null, late);
            StringAssert.StartsWith("Numbers at 15:00 of the run", codex.OnYouTimeText);
            Assert.AreEqual($"Burning: {ReactionHints.Number(late.HeroBurningPerSecond)} damage per second", codex.GetOnYouLine(0));
            Assert.AreEqual($"Explosion: {late.HeroExplosionDamage} damage", codex.GetOnYouLine(3));
            Assert.AreEqual(string.Empty, codex.ProtectionText);
            codex.Hide();

            ReactionCodexFigures shielded = ReactionCodexFigures.At(ElementPower.Default, boss, schedule, hero, 0.5f, false,
                live: true);
            Assert.AreEqual(0.5f, shielded.HeroProtection, 1e-4f);
            Assert.AreEqual(late.HeroBurningPerSecond * 0.5f, shielded.HeroBurningPerSecond, 1e-3f,
                "Elemental protection cuts what the codex shows, as it cuts the damage");
            Assert.AreEqual(Mathf.RoundToInt(hero.explosionDamage * factor * 0.5f), shielded.HeroExplosionDamage);
            codex.Show(null, shielded);
            Assert.AreEqual(Loc.Format(ReactionCodexText.ProtectionKey, 50), codex.ProtectionText);
            StringAssert.Contains("-50%", codex.ProtectionText);
            Assert.AreEqual(string.Empty, codex.OwnersText, "Own puddles switched off: no line");
            StringAssert.Contains(ReactionHints.Number(hero.frozenDuration * 0.5f, 2) + " s", codex.WetText,
                "Protection shortens Freeze as it does on the hero");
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
            // The label is in the secondary text colour, like the author's mockup (16.12.2026); muted are the reactions.
            StringAssert.StartsWith("<color=#" + ColorUtility.ToHtmlStringRGB(UiTheme.Current.textSecondary)
                                    + ">Reactions:</color>", line);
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

        [Test]
        public void LabelBursts_OnAnAnchoredCanvas_AllocateNothing_WhenEveryLabelWasOff()
        {
            ReactionId[] words = { ReactionId.Steam, ReactionId.Explosion, ReactionId.Freeze, ReactionId.Stun };
            float life = ReactionConfig.Default.labelLifetime;

            // Spawns one label per word far apart, then lets them all expire: the canvas is left without a label.
            int Burst(ReactionLabelService service)
            {
                int spawned = 0;
                for (int i = 0; i < words.Length; i++)
                {
                    if (service.TrySpawn(words[i], false, new Vector3(i * 25f, 0f, 0f), null, null)) spawned++;
                }
                service.Tick(life + 0.1f, null);
                return spawned;
            }

            int MeasuredBurst(RectTransform area, bool anchored, out Canvas canvas)
            {
                canvas = area.GetComponentInParent<Canvas>();
                if (anchored)
                {
                    GraphicRegistryAnchor anchor = GraphicRegistryAnchor.AddTo(canvas.transform);
                    Assert.AreSame(anchor, GraphicRegistryAnchor.AddTo(canvas.transform), "One anchor per canvas");
                    Assert.IsFalse(anchor.raycastTarget, "The anchor catches no rays");
                }
                var service = new ReactionLabelService(area, ReactionConfig.Default);
                try
                {
                    Assert.AreEqual(words.Length, Burst(service), "Every word gets a label");
                    Burst(service); // warm the call sites, as the other zero-GC tests do
                    GcAllocs.Begin();
                    int spawned = Burst(service);
                    int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
                    Assert.AreEqual(words.Length, spawned);
                    return allocations;
                }
                finally
                {
                    service.Dispose();
                }
            }

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            // uGUI drops a canvas from its GraphicRegistry when its last graphic switches off, and the next one
            // allocates a new set: the case the anchor exists for.
            int bare = MeasuredBurst(Area(1920f, 1080f), anchored: false, out _);
            Assert.Greater(bare, 0, "Without the anchor a burst on an emptied canvas allocates");

            int anchoredAllocations = MeasuredBurst(Area(1920f, 1080f), anchored: true, out Canvas anchoredCanvas);
            Assert.AreEqual(0, anchoredAllocations, "A burst on the anchored canvas allocates nothing");
            Assert.AreEqual(1, GraphicRegistry.GetGraphicsForCanvas(anchoredCanvas).Count,
                "With every label off the anchor keeps the canvas registered");
        }

        // ------------------------------------------------------------ codex

        [Test]
        public void Codex_ListsElevenReactions_SeenOnesBright_ColumnsByOrientation_ScrollsWithoutOverlaps()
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

            // 22.4b: the statuses over the reactions and "On you" under them no longer fit one 16:9 screen, so the list
            // scrolls. In each language and orientation, in the menu and in a run with protection, every block lies
            // inside the list, no two blocks overlap, the statuses and the first reaction are on the first screen and no
            // text is smaller than the floor. 1040 tall leaves a margin under the real areas (the pause gives about 1062).
            ReactionCodexFigures inRun = ReactionCodexFigures.At(PowerAtLevel(10), 450f, RunScheduleProvider.LoadDefault(),
                HeroStatusConfig.Default, 0.7f, true, live: true);
            void AssertLayout(string orientation)
            {
                foreach (SystemLanguage language in LocalizationService.SupportedLanguages)
                foreach (bool live in new[] { false, true })
                {
                    LocalizationService.Current.SetLanguage(language, persist: false);
                    if (live) codex.Show(null, inRun);
                    else codex.Show(null);
                    string where = $"{orientation}, {language}, {(live ? "run" : "menu")}";
                    Assert.AreEqual(live, codex.ProtectionText.Length > 0, $"{where}: protection line only in the run");
                    RectTransform content = codex.Content;
                    float contentWidth = codex.Viewport.rect.width;
                    float contentHeight = content.rect.height;
                    Assert.AreEqual(contentHeight > codex.Viewport.rect.height + 0.5f, codex.IsScrollable,
                        $"{where}: scrolls only when the list is taller than the card");

                    var blocks = new List<(string name, Rect rect)>();
                    for (int i = 0; i < content.childCount; i++)
                    {
                        var child = (RectTransform)content.GetChild(i);
                        if (!child.gameObject.activeSelf) continue;
                        Vector2 size = child.sizeDelta;
                        Vector2 topLeft = child.anchoredPosition + new Vector2(-child.pivot.x * size.x, (1f - child.pivot.y) * size.y);
                        var rect = new Rect(topLeft.x, -topLeft.y, size.x, size.y); // y grows down from the top of the list
                        Assert.Greater(size.y, 0f, $"{where}: {child.name} has a height");
                        Assert.GreaterOrEqual(rect.xMin, -0.5f, $"{where}: {child.name} starts inside the list");
                        Assert.LessOrEqual(rect.xMax, contentWidth + 0.5f, $"{where}: {child.name} ends inside the list");
                        Assert.GreaterOrEqual(rect.yMin, -0.5f, $"{where}: {child.name} below the top");
                        Assert.LessOrEqual(rect.yMax, contentHeight + 0.5f, $"{where}: {child.name} above the bottom");
                        blocks.Add((child.name, rect));
                    }
                    for (int a = 0; a < blocks.Count; a++)
                    for (int b = a + 1; b < blocks.Count; b++)
                    {
                        Rect ra = blocks[a].rect, rb = blocks[b].rect;
                        bool overlap = ra.xMin < rb.xMax - 0.5f && rb.xMin < ra.xMax - 0.5f
                                       && ra.yMin < rb.yMax - 0.5f && rb.yMin < ra.yMax - 0.5f;
                        Assert.IsFalse(overlap, $"{where}: {blocks[a].name} and {blocks[b].name} overlap");
                    }

                    float firstScreen = codex.Viewport.rect.height;
                    RectTransform firstReaction = codex.GetRowRect(0);
                    Assert.LessOrEqual(-firstReaction.anchoredPosition.y + firstReaction.rect.height, firstScreen + 0.5f,
                        $"{where}: the statuses and the first reaction are on the first screen");

                    foreach (TMP_Text text in codex.GetComponentsInChildren<TMP_Text>(true))
                    {
                        Assert.GreaterOrEqual(text.fontSize, UiTheme.Current.minTextSize - 0.01f,
                            $"{where}: {text.name} is not smaller than the floor");
                    }
                    codex.Hide();
                }
                LocalizationService.Current.SetLanguage(SystemLanguage.English, persist: false);
            }
            ((RectTransform)area.parent).sizeDelta = new Vector2(1920f, 1040f);
            AssertLayout("Landscape");
            ((RectTransform)area.parent).sizeDelta = new Vector2(1080f, 1920f);
            AssertLayout("Portrait");

            codex.Show(null);
            Assert.AreEqual(1, codex.Columns, "Portrait: one column");
            Assert.AreEqual(0, codex.DiscoveredCount);
            Assert.LessOrEqual(codex.Card.rect.width, 1080f);

            // Up / down on the focused close button scroll the list (keyboard and gamepad have no wheel).
            Assert.IsTrue(codex.IsScrollable, "Portrait: the whole codex is taller than the screen");
            ScrollRect scroll = codex.Card.GetComponent<ScrollRect>();
            scroll.verticalNormalizedPosition = 1f;
            codex.ScrollBy(-0.6f);
            Assert.Less(scroll.verticalNormalizedPosition, 1f, "Down scrolls towards the end");
            codex.ScrollBy(10f);
            Assert.AreEqual(1f, scroll.verticalNormalizedPosition, 1e-4f, "Up stops at the top");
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
            StringAssert.EndsWith("2 new", withNew);

            ReactionLook explosion = ReactionConfig.Default.GetLook(ReactionId.Explosion);
            DamageBreakdownList.ResolveSourceMetadata(ReactionIds.DamageSourceId(ReactionId.Explosion), null, null,
                out string name, out Sprite icon, out Color bar, out Color tint);
            Assert.AreEqual("Explosion", name);
            Assert.IsNotNull(icon);
            Assert.AreEqual(explosion.color, bar);
            Assert.AreEqual(explosion.color, tint);

            DamageBreakdownList.ResolveSourceMetadata(StatusDamageIds.Burning, null, null, out name, out icon, out bar, out tint);
            Assert.AreEqual("Burning", name);
            Assert.AreSame(ElementConfig.Default.GetElementIcon(Element.Fire), icon);
            DamageBreakdownList.ResolveSourceMetadata(StatusDamageIds.Poisoned, null, null, out name, out icon, out bar, out tint);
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

        [Test]
        public void Codex_OnYou_ShowsPerElementResistances_AndFormatsFireHealingInGreen()
        {
            RunScheduleConfig schedule = RunScheduleProvider.LoadDefault();
            HeroStatusConfig hero = HeroStatusConfig.Default;
            ReactionCodexUI codex = ReactionCodexUI.Create(Area(1920f, 1080f));

            // 50% fire only: fire halved, poison/current unchanged
            ReactionCodexFigures fireOnly = ReactionCodexFigures.At(ElementPower.Default, 0f, schedule, hero,
                0.5f, 0f, 0f, 0f, ownPuddlesHurtHero: true, live: true);
            codex.Show(null, fireOnly);
            Assert.AreEqual("Burning: 1.5 damage per second", codex.GetOnYouLine(0));
            Assert.AreEqual("Poison: 2 damage per second", codex.GetOnYouLine(1));
            Assert.AreEqual("Electric current: 3 damage every 0.5 s", codex.GetOnYouLine(2));
            Assert.AreEqual("Explosion: 4 damage", codex.GetOnYouLine(3));
            StringAssert.Contains("Fire 50%", codex.ProtectionText);
            codex.Hide();

            // 150% fire (50% star + 2x Titan Heart), 50% poison/lightning/frost
            ReactionCodexFigures healing = ReactionCodexFigures.At(ElementPower.Default, 0f, schedule, hero,
                1.5f, 0.5f, 0.5f, 0.5f, ownPuddlesHurtHero: true, live: true);
            codex.Show(null, healing);
            Assert.IsTrue(ReactionCodexText.IsOnYouHealing(0, in healing));
            Assert.IsFalse(ReactionCodexText.IsOnYouHealing(1, in healing));
            Assert.IsFalse(ReactionCodexText.IsOnYouHealing(2, in healing));
            Assert.IsTrue(ReactionCodexText.IsOnYouHealing(3, in healing));
            Assert.AreEqual("Burning: +1.5 HP per second", codex.GetOnYouLine(0));
            Assert.AreEqual("Poison: 1 damage per second", codex.GetOnYouLine(1));
            Assert.AreEqual("Electric current: 2 damage every 0.5 s", codex.GetOnYouLine(2));
            Assert.AreEqual("Explosion: +4 HP", codex.GetOnYouLine(3));
            StringAssert.Contains("Fire 150%", codex.ProtectionText);
            StringAssert.Contains("Poison 50%", codex.ProtectionText);
            StringAssert.Contains("Lightning 50%", codex.ProtectionText);

            var burningLineText = codex.Content.Find("On You Line 0").GetComponent<TMP_Text>();
            Assert.AreEqual(UiTheme.Current.success, burningLineText.color, "Healing line uses success colour");
            foreach (TMP_Text text in codex.GetComponentsInChildren<TMP_Text>(true))
            {
                Assert.GreaterOrEqual(text.fontSize, UiTheme.Current.minTextSize - 0.01f);
            }
            codex.Hide();
        }
    }
}

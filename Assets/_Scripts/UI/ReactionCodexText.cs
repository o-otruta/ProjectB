using System.Collections.Generic;
using System.Globalization;
using ProjectB.Core;
using ProjectB.Elements;
using UnityEngine;

namespace ProjectB.UI
{
    /// <summary>
    /// Plan 22.4b: the lines of the reaction codex around the reactions — the power line (hero level and how power
    /// grows), the statuses Burning and Poisoned on enemies, and "On you": what puddles do to the hero in health points,
    /// whose puddles hurt him, his elemental protection and how statuses slow him. Numbers come from
    /// <see cref="ReactionCodexFigures"/> and the configs; text is built when the codex opens.
    /// </summary>
    public static class ReactionCodexText
    {
        public const string PowerKey = "ui.reaction.codex_power";
        public const string PowerAtStartKey = "ui.reaction.codex_power_start";
        public const string BurningDescKey = "status.burning.desc";
        public const string PoisonedDescKey = "status.poisoned.desc";
        public const string OnYouTitleKey = "ui.reaction.on_you.title";
        public const string OnYouTimeKey = "ui.reaction.on_you.time";
        public const string OwnersKey = "ui.reaction.on_you.owners";
        public const string ProtectionKey = "ui.reaction.on_you.protection";
        public const string ResistancesKey = "ui.reaction.on_you.resistances";
        public const string SlowKey = "ui.reaction.on_you.slow";
        public const string WetKey = "ui.reaction.on_you.wet";
        public const string PerSecondKey = "ui.reaction.amount_per_second";
        public const string PerTickKey = "ui.reaction.amount_per_tick";
        public const string OnceKey = "ui.reaction.amount_once";
        public const string HealPerSecondKey = "ui.reaction.heal_per_second";
        public const string HealPerTickKey = "ui.reaction.heal_per_tick";
        public const string HealOnceKey = "ui.reaction.heal_once";

        /// <summary>Names of what hurts the hero: the same words as the death causes of Game Over.</summary>
        public static readonly string[] OnYouNameKeys =
        {
            "ui.gameover.source.burning", "ui.gameover.source.poisoned", "ui.gameover.source.current",
            "ui.gameover.source.explosion"
        };

        private static readonly string[] OnYouNameFallbacks = { "Burning", "Poison", "Electric current", "Explosion" };

        /// <summary>The statuses with damage, in the order of their rows: Burning, Poisoned.</summary>
        public static readonly Element[] StatusElements = { Element.Fire, Element.Poison };

        /// <summary>Lines of "On you", in order: Burning, Poisoned, current, Explosion.</summary>
        public const int OnYouLineCount = 4;

        /// <summary>"Hero level 7: element power ×1.3. +5% per level…" in a run; "Numbers at hero level 1…" in the menu.</summary>
        public static string PowerLine(in ReactionCodexFigures figures)
        {
            ElementPower power = figures.Power ?? ElementPower.Default;
            string growth = Percent(power.GrowthPerHeroLevel);
            return figures.Live
                ? Loc.Format(PowerKey, power.HeroLevel, ReactionHints.Number(power.Factor(ElementOwner.Hero), 2), growth)
                : Loc.Format(PowerAtStartKey, growth);
        }

        public static string StatusName(Element element) =>
            Loc.Get(StatusDamageIds.NameKey(element == Element.Poison ? StatusDamageIds.Poisoned : StatusDamageIds.Burning));

        /// <summary>Damage per second on an enemy, how long it lasts after the last touch, what puts it out.</summary>
        public static string StatusDescription(Element element, ElementPower power, ElementConfig elements = null)
        {
            power ??= ElementPower.Default;
            elements = elements != null ? elements : ElementConfig.Default;
            return element == Element.Poison
                ? Loc.Format(PoisonedDescKey, ReactionHints.Number(power.PoisonedPerSecond(ElementOwner.Hero)),
                    ReactionHints.Number(elements.poisonedDuration))
                : Loc.Format(BurningDescKey, ReactionHints.Number(power.BurningPerSecond(ElementOwner.Hero)),
                    ReactionHints.Number(elements.burningDuration));
        }

        /// <summary>"Numbers at 4:12 of the run; they grow with time, up to ×2.2 by 15:00."</summary>
        public static string OnYouTime(in ReactionCodexFigures figures) =>
            Loc.Format(OnYouTimeKey, Clock(figures.RunSeconds), ReactionHints.Number(figures.EnemyFactorAtBoss, 1),
                Clock(figures.BossSeconds));

        /// <summary>"Your own puddles hurt you just like enemy ones."; empty while only enemy puddles hurt the hero.</summary>
        public static string OwnersLine(in ReactionCodexFigures figures) =>
            figures.OwnPuddlesHurtHero ? Loc.Get(OwnersKey, "Your own puddles hurt you just like enemy ones.") : string.Empty;

        /// <summary>"Elemental Protection: -30%, already in these numbers." or per-element list; empty without resistance.</summary>
        public static string ProtectionLine(in ReactionCodexFigures figures)
        {
            int fire = Mathf.RoundToInt(figures.HeroFireResistance * 100f);
            int poison = Mathf.RoundToInt(figures.HeroPoisonResistance * 100f);
            int lightning = Mathf.RoundToInt(figures.HeroLightningResistance * 100f);
            if (fire == poison && poison == lightning)
            {
                return fire > 0 ? Loc.Format(ProtectionKey, fire) : string.Empty;
            }

            var parts = new List<string>(3);
            if (fire > 0) parts.Add($"{Loc.Get(ElementGlyphs.NameKey(ElementGlyph.Fire), "Fire")} {fire}%");
            if (poison > 0) parts.Add($"{Loc.Get(ElementGlyphs.NameKey(ElementGlyph.Poison), "Poison")} {poison}%");
            if (lightning > 0) parts.Add($"{Loc.Get(ElementGlyphs.NameKey(ElementGlyph.Lightning), "Lightning")} {lightning}%");
            return parts.Count > 0 ? Loc.Format(ResistancesKey, string.Join(", ", parts)) : string.Empty;
        }

        public static bool IsOnYouHealing(int index, in ReactionCodexFigures figures) => index switch
        {
            0 => figures.HeroBurningPerSecond < 0f,
            1 => figures.HeroPoisonedPerSecond < 0f,
            2 => figures.HeroCurrentPerTick < 0,
            _ => figures.HeroExplosionDamage < 0
        };

        /// <summary>Glyph of an "On you" line (<see cref="OnYouLineCount"/>).</summary>
        public static ElementGlyph OnYouGlyph(int index) => index switch
        {
            1 => ElementGlyph.Poison,
            2 => ElementGlyph.Lightning,
            _ => ElementGlyph.Fire
        };

        /// <summary>Name of an "On you" line: "Burning", "Poison", "Electric current", "Explosion".</summary>
        public static string OnYouName(int index)
        {
            index = Mathf.Clamp(index, 0, OnYouLineCount - 1);
            return Loc.Get(OnYouNameKeys[index], OnYouNameFallbacks[index]);
        }

        /// <summary>One "On you" line in health points: "Burning: 3 damage per second" or "+1.5 HP per second".</summary>
        public static string OnYouLine(int index, in ReactionCodexFigures figures, ReactionConfig reactions = null)
        {
            reactions = reactions != null ? reactions : ReactionConfig.Default;
            switch (index)
            {
                case 0:
                    return figures.HeroBurningPerSecond < 0f
                        ? Loc.Format(HealPerSecondKey, OnYouName(0), ReactionHints.Number(-figures.HeroBurningPerSecond))
                        : Loc.Format(PerSecondKey, OnYouName(0), ReactionHints.Number(figures.HeroBurningPerSecond));
                case 1:
                    return figures.HeroPoisonedPerSecond < 0f
                        ? Loc.Format(HealPerSecondKey, OnYouName(1), ReactionHints.Number(-figures.HeroPoisonedPerSecond))
                        : Loc.Format(PerSecondKey, OnYouName(1), ReactionHints.Number(figures.HeroPoisonedPerSecond));
                case 2:
                    return figures.HeroCurrentPerTick < 0
                        ? Loc.Format(HealPerTickKey, OnYouName(2), -figures.HeroCurrentPerTick,
                            ReactionHints.Number(reactions.surfaceTickInterval, 2))
                        : Loc.Format(PerTickKey, OnYouName(2), figures.HeroCurrentPerTick,
                            ReactionHints.Number(reactions.surfaceTickInterval, 2));
                default:
                    return figures.HeroExplosionDamage < 0
                        ? Loc.Format(HealOnceKey, OnYouName(3), -figures.HeroExplosionDamage)
                        : Loc.Format(OnceKey, OnYouName(3), figures.HeroExplosionDamage);
            }
        }

        /// <summary>"Frost slows you by 35%, tar by 30%."</summary>
        public static string SlowLine(ElementConfig elements = null)
        {
            elements = elements != null ? elements : ElementConfig.Default;
            return Loc.Format(SlowKey, Percent(elements.chilledSlow), Percent(elements.tarredSlow));
        }

        /// <summary>"When you are wet, frost slows you by 70% for 0.8 s, lightning by 60% for 0.6 s."</summary>
        public static string WetLine(in ReactionCodexFigures figures)
        {
            HeroStatusConfig hero = figures.HeroConfig != null ? figures.HeroConfig : HeroStatusConfig.Default;
            float frostTaken = Mathf.Clamp01(figures.HeroFrostTakenMultiplier);
            float lightningTaken = Mathf.Clamp01(figures.HeroLightningTakenMultiplier);
            return Loc.Format(WetKey, Percent(1f - hero.frozenSpeed), ReactionHints.Number(hero.frozenDuration * frostTaken, 2),
                Percent(1f - hero.stunnedSpeed), ReactionHints.Number(hero.stunnedDuration * lightningTaken, 2));
        }

        private static string Percent(float share) =>
            Mathf.RoundToInt(Mathf.Max(0f, share) * 100f).ToString(CultureInfo.InvariantCulture);

        private static string Clock(float seconds) => VictoryPresenter.FormatClock(Mathf.FloorToInt(Mathf.Max(0f, seconds)));
    }
}

using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Elements;

namespace ProjectB.UI
{
    /// <summary>
    /// Sprint 21.7e: what an ability reacts with — the element glyph for the corner of its card, the full line
    /// "Reactions: + water → Steam, + poison → Explosion" (ability popup) and its short form for LevelUp cards and
    /// the collection. Abilities that carry an element show their reactions. Text is built when a card is
    /// shown, never per frame.
    /// </summary>
    public static class ReactionHints
    {
        public struct Entry
        {
            public ElementGlyph Partner;
            public ReactionId Reaction;
        }

        public const int MAX_ENTRIES = 8;

        /// <summary>Opacity of a muted reaction (not possible with the build / not seen yet).</summary>
        public const float MUTED_ALPHA = 0.55f;

        /// <summary>Partner icons per merged entry of the compact line ("+[water]/[frost] Freeze").</summary>
        private const int MAX_PARTNERS = 3;

        /// <summary>The hero's weapon is physical, so "+ physical" is always in the build.</summary>
        public const int HERO_WEAPON_MASK = 1 << (int)Element.None;

        private static readonly Element[] Partners =
        {
            Element.Water, Element.Fire, Element.Frost, Element.Lightning, Element.Poison, Element.Tar, Element.None
        };

        private static readonly StringBuilder Builder = new StringBuilder(256);
        private static readonly Entry[] Scratch = new Entry[MAX_ENTRIES];
        private static readonly ReactionId[] MergedReactions = new ReactionId[MAX_ENTRIES];
        private static readonly ElementGlyph[] MergedPartners = new ElementGlyph[MAX_ENTRIES * MAX_PARTNERS];
        private static readonly int[] MergedPartnerCounts = new int[MAX_ENTRIES];
        private static readonly bool[] MergedBright = new bool[MAX_ENTRIES];

        /// <summary>Rich-text colour (RRGGBBAA) of muted reactions: the secondary text colour, faded.</summary>
        public static string MutedHex =>
            ColorUtility.ToHtmlStringRGBA(UiTheme.WithAlpha(UiTheme.Current.textSecondary, MUTED_ALPHA));

        public static bool HasElement(AbilityData ability) => ability != null && ability.HasElement;

        public static ElementGlyph GlyphOf(AbilityData ability)
        {
            if (ability == null) return ElementGlyph.Physical;
            return ability.ElementalVortex ? ElementGlyph.Air : ElementGlyphs.Of(ability.element);
        }

        /// <summary>Reactions of <paramref name="ability"/> with each partner element, in a fixed order.</summary>
        public static int Collect(AbilityData ability, Entry[] buffer)
        {
            if (!HasElement(ability) || buffer == null) return 0;
            int count = 0;
            if (ability.ElementalVortex && count < buffer.Length)
            {
                buffer[count++] = new Entry { Partner = ElementGlyph.Surface, Reaction = ReactionId.Vortex };
            }
            for (int i = 0; i < Partners.Length && count < buffer.Length; i++)
            {
                ReactionId reaction = ElementRules.ReactionBetween(ability.element, Partners[i]);
                if (reaction == ReactionId.None) continue;
                buffer[count++] = new Entry { Partner = ElementGlyphs.Of(Partners[i]), Reaction = reaction };
            }
            return count;
        }

        /// <summary>
        /// Elements the build already deals: one bit per <see cref="Element"/> of the hero's active abilities, plus
        /// the physical weapon. <paramref name="except"/> is left out (the ability on the card itself).
        /// </summary>
        public static int BuildElementMask(HeroAbilities hero, AbilityData except = null)
        {
            int mask = HERO_WEAPON_MASK;
            if (hero == null) return mask;
            var actives = hero.ActiveAbilities;
            for (int i = 0; i < actives.Count; i++)
            {
                ActiveAbility active = actives[i];
                if (active == null || !HasElement(active.Data) || ReferenceEquals(active.Data, except)) continue;
                mask |= 1 << (int)active.Data.element;
            }
            return mask;
        }

        /// <summary>Whether a reaction of the card is possible with the elements in <paramref name="mask"/>.</summary>
        public static bool IsAvailable(in Entry entry, int mask)
        {
            if (mask < 0 || entry.Partner == ElementGlyph.Surface || entry.Partner == ElementGlyph.Air) return false;
            return (mask & (1 << (int)entry.Partner)) != 0;
        }

        /// <summary>
        /// "Reactions: + [icon] water → Steam, + [icon] poison → Explosion". With <paramref name="availableMask"/>
        /// ≥ 0 (LevelUp) the reactions the build can already make are in their colour and the rest are muted;
        /// with -1 every reaction is in its colour. Empty for passives.
        /// </summary>
        public static string BuildLine(AbilityData ability, int availableMask = -1, ElementConfig elements = null,
            ReactionConfig reactions = null)
        {
            int count = Collect(ability, Scratch);
            if (count == 0) return string.Empty;
            elements = elements != null ? elements : ElementConfig.Default;
            reactions = reactions != null ? reactions : ReactionConfig.Default;
            string muted = MutedHex;

            StringBuilder sb = Builder;
            sb.Clear();
            sb.Append(Loc.Get("ui.card.reactions", "Reactions:"));
            for (int i = 0; i < count; i++)
            {
                Entry entry = Scratch[i];
                sb.Append(i == 0 ? " " : ", ");
                sb.Append("+ ");
                AppendIcon(sb, entry.Partner, elements);
                sb.Append(Loc.Get(ElementGlyphs.NameKey(entry.Partner), entry.Partner.ToString()).ToLowerInvariant());
                sb.Append(" → ");
                bool bright = availableMask < 0 || IsAvailable(entry, availableMask);
                string color = bright
                    ? ColorUtility.ToHtmlStringRGB(reactions.GetLook(entry.Reaction).color)
                    : muted;
                sb.Append("<color=#").Append(color).Append('>');
                sb.Append(Loc.Get(ReactionIds.NameKey(entry.Reaction), ReactionIds.Id(entry.Reaction)));
                sb.Append("</color>");
            }
            return sb.ToString();
        }

        /// <summary>
        /// The short form for boxes shared with a description (LevelUp cards, the collection):
        /// "Reactions: +[water] Steam · +[poison] Explosion" — the partner element as its icon and one entry per
        /// reaction; a reaction reached from two partners shows both ("+[water]/[frost] Freeze"). An entry is bright
        /// (in the reaction's colour) when its partner is in <paramref name="partnerMask"/> (elements the build deals,
        /// LevelUp) or the reaction is in <paramref name="reactionMask"/> (bit per <see cref="ReactionId"/>, seen on the
        /// save); the rest are muted. Pass -1 to make every entry bright. Empty for passives.
        /// </summary>
        public static string BuildCompactLine(AbilityData ability, int partnerMask, int reactionMask,
            ElementConfig elements = null, ReactionConfig reactions = null)
        {
            int count = Collect(ability, Scratch);
            if (count == 0) return string.Empty;
            elements = elements != null ? elements : ElementConfig.Default;
            reactions = reactions != null ? reactions : ReactionConfig.Default;

            int merged = 0;
            for (int i = 0; i < count; i++)
            {
                Entry entry = Scratch[i];
                bool bright = partnerMask == -1 || reactionMask == -1 || IsAvailable(entry, partnerMask)
                              || (reactionMask & (1 << (int)entry.Reaction)) != 0;
                int slot = 0;
                while (slot < merged && MergedReactions[slot] != entry.Reaction) slot++;
                if (slot == merged)
                {
                    MergedReactions[merged] = entry.Reaction;
                    MergedPartnerCounts[merged] = 0;
                    MergedBright[merged] = false;
                    merged++;
                }
                if (MergedPartnerCounts[slot] < MAX_PARTNERS)
                    MergedPartners[slot * MAX_PARTNERS + MergedPartnerCounts[slot]++] = entry.Partner;
                MergedBright[slot] |= bright;
            }

            string muted = MutedHex;
            StringBuilder sb = Builder;
            sb.Clear();
            sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(UiTheme.Current.textSecondary)).Append('>')
                .Append(Loc.Get("ui.card.reactions", "Reactions:"))
                .Append("</color>");
            for (int i = 0; i < merged; i++)
            {
                if (i == 0) sb.Append(' ');
                else sb.Append("<color=#").Append(muted).Append("> · </color>");
                bool bright = MergedBright[i];
                string color = bright
                    ? ColorUtility.ToHtmlStringRGB(reactions.GetLook(MergedReactions[i]).color)
                    : muted;
                sb.Append("<nobr><color=#").Append(color).Append(">+");
                for (int p = 0; p < MergedPartnerCounts[i]; p++)
                {
                    if (p > 0) sb.Append('/');
                    AppendIcon(sb, MergedPartners[i * MAX_PARTNERS + p], elements, bright ? 1f : MUTED_ALPHA);
                }
                sb.Append(' ').Append(Name(MergedReactions[i])).Append("</color></nobr>");
            }
            return sb.ToString();
        }

        /// <summary>Bit per <see cref="ReactionId"/> the save has seen, for <see cref="BuildCompactLine"/>.</summary>
        public static int DiscoveredMask(System.Func<ReactionId, bool> isDiscovered)
        {
            if (isDiscovered == null) return 0;
            int mask = 0;
            ReactionId[] all = ReactionIds.All;
            for (int i = 0; i < all.Length; i++)
                if (isDiscovered(all[i])) mask |= 1 << (int)all[i];
            return mask;
        }

        /// <summary>Localised reaction name.</summary>
        public static string Name(ReactionId reaction) =>
            Loc.Get(ReactionIds.NameKey(reaction), ReactionIds.Id(reaction));

        /// <summary>
        /// One line of what a reaction does. Numbers of the mechanics come from <see cref="ReactionConfig"/>; the damage
        /// of the Explosion, the current of Electrify and the burning of Wildfire come from the element table (plan
        /// 22.4b): pass the run's <see cref="ElementPower"/> for its hero level and bonuses, or none for hero level 1
        /// (the menu). The current is per surface tick — the number the damage numbers show.
        /// </summary>
        public static string Describe(ReactionId reaction, ReactionConfig reactions = null, ElementPower power = null)
        {
            reactions = reactions != null ? reactions : ReactionConfig.Default;
            power ??= ElementPower.Default;
            string key = ReactionIds.DescKey(reaction);
            switch (reaction)
            {
                case ReactionId.ThermalShock:
                    return Loc.Format(key, Mathf.RoundToInt(reactions.thermalShockBonus * 100f));
                case ReactionId.Shatter:
                    return Loc.Format(key, Number(reactions.shatterMultiplier, 2));
                case ReactionId.Explosion:
                    return Loc.Format(key, power.ExplosionDamage(ElementOwner.Hero));
                case ReactionId.Electrify:
                    return Loc.Format(key, power.CurrentPerTick(ElementOwner.Hero),
                        Number(reactions.surfaceTickInterval, 2));
                case ReactionId.Wildfire:
                    float multiplier = Mathf.Max(1f, reactions.wildfireBurnMultiplier);
                    return Loc.Format(key, Number(power.BurningPerSecond(ElementOwner.Hero) * multiplier),
                        Number(multiplier, 2));
                default:
                    return Loc.Get(key, ReactionIds.Id(reaction));
            }
        }

        /// <summary>A number for a line of text: invariant culture (a dot in every language), at most
        /// <paramref name="decimals"/> decimals, no trailing zeros.</summary>
        public static string Number(float value, int decimals = 1) =>
            value.ToString(decimals >= 2 ? "0.##" : decimals == 1 ? "0.#" : "0", CultureInfo.InvariantCulture);

        /// <summary>Inline TMP sprite of an element glyph in its colour (faded by <paramref name="alpha"/>).</summary>
        public static void AppendIcon(StringBuilder sb, ElementGlyph glyph, ElementConfig elements = null,
            float alpha = 1f)
        {
            elements = elements != null ? elements : ElementConfig.Default;
            Color color = elements.GetGlyphColor(glyph);
            sb.Append("<sprite name=\"").Append(ElementGlyphs.SpriteName(glyph)).Append("\" color=#")
                .Append(alpha >= 1f
                    ? ColorUtility.ToHtmlStringRGB(color)
                    : ColorUtility.ToHtmlStringRGBA(UiTheme.WithAlpha(color, alpha)))
                .Append('>');
        }

        /// <summary>
        /// A small round element badge in a corner of <paramref name="host"/>: dark disc + tinted icon. Created
        /// once; returns the icon image (its parent is the disc). Hide it with <see cref="SetBadge"/>.
        /// </summary>
        public static Image EnsureBadge(RectTransform host, ref Image badge, float size, Vector2 corner,
            Vector2 offset)
        {
            if (badge != null || host == null) return badge;
            UiTheme theme = UiTheme.Current;
            var disc = (RectTransform)new GameObject("Element badge", typeof(RectTransform)).transform;
            disc.SetParent(host, false);
            disc.gameObject.layer = host.gameObject.layer;
            disc.anchorMin = disc.anchorMax = disc.pivot = corner;
            disc.anchoredPosition = offset;
            disc.sizeDelta = new Vector2(size, size);
            var discImage = disc.gameObject.AddComponent<Image>();
            discImage.sprite = theme.circleSprite;
            discImage.color = theme.background;
            discImage.raycastTarget = false;
            var layout = disc.gameObject.AddComponent<LayoutElement>();
            layout.ignoreLayout = true;

            var icon = (RectTransform)new GameObject("Icon", typeof(RectTransform)).transform;
            icon.SetParent(disc, false);
            icon.gameObject.layer = host.gameObject.layer;
            icon.anchorMin = Vector2.zero;
            icon.anchorMax = Vector2.one;
            float inset = size * 0.14f;
            icon.offsetMin = new Vector2(inset, inset);
            icon.offsetMax = new Vector2(-inset, -inset);
            badge = icon.gameObject.AddComponent<Image>();
            badge.preserveAspect = true;
            badge.raycastTarget = false;
            return badge;
        }

        /// <summary>Shows the element of <paramref name="ability"/> on a badge, or hides it for passives.</summary>
        public static void SetBadge(Image badge, AbilityData ability, bool dimmed = false, ElementConfig elements = null)
        {
            if (badge == null) return;
            bool show = HasElement(ability);
            GameObject disc = badge.transform.parent.gameObject;
            if (disc.activeSelf != show) disc.SetActive(show);
            if (!show) return;
            elements = elements != null ? elements : ElementConfig.Default;
            ElementGlyph glyph = GlyphOf(ability);
            badge.sprite = elements.GetGlyphIcon(glyph);
            Color color = elements.GetGlyphColor(glyph);
            badge.color = dimmed ? UiTheme.WithAlpha(color, 0.45f) : color;
        }
    }
}

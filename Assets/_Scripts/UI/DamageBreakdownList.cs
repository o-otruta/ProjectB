using System.Collections.Generic;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Elements;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// The Game Over "DAMAGE BREAKDOWN" list by the author's mockup (16.12.2026): a row per damage source — its icon, then
    /// the name with the total damage and DPS right after it and the share of the run's damage on the right, and under
    /// them a gold share bar (dark to light, a light rim, a soft glow; <c>kit_share_*</c>). In the header, when the run had
    /// reactions, "Reactions: 37 · 2 new". The section hides itself without damage; its body scrolls
    /// (<see cref="AdaptiveScrollHeight"/>). Rows are built when the screen opens, not per frame.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DamageBreakdownList : MonoBehaviour
    {
        [SerializeField] private RectTransform container;
        [Tooltip("\"Reactions: 37 · 2 new\" in the header, hidden without reactions.")]
        [SerializeField] private TMP_Text summaryText;
        [SerializeField, Min(1)] private int maxRows = 12;
        [SerializeField, Min(1f)] private float rowHeight = 72f;
        [SerializeField, Min(1f)] private float iconSize = 56f;
        [SerializeField, Min(0.1f)] private float textScale = 0.8f;
        [Tooltip("Pixels per unit multiplier of the bar sprites (their art is drawn at 2 px per unit).")]
        [SerializeField, Min(0.01f)] private float spriteScale = 2f;
        [SerializeField, Min(1f)] private float barHeight = 16f;
        [SerializeField, Min(0f)] private float barGlow = 14f;

        private readonly List<GameObject> rows = new List<GameObject>();

        public int MaxRows => maxRows;
        public int Count => rows.Count;
        /// <summary>"Reactions: 37 · 2 new" in the header (empty without reactions).</summary>
        public string SummaryText => summaryText != null && summaryText.gameObject.activeSelf ? summaryText.text : string.Empty;

        /// <summary>Rebuilds the rows; the section hides itself when the run dealt no damage.</summary>
        public void Show(IReadOnlyList<DamageSourceEntry> entries, HeroData hero, AbilityCatalog abilityCatalog, string summary)
        {
            Clear();
            bool hasData = entries != null && entries.Count > 0;
            gameObject.SetActive(hasData);
            if (summaryText != null)
            {
                bool showSummary = hasData && !string.IsNullOrEmpty(summary);
                summaryText.text = showSummary ? summary : string.Empty;
                summaryText.gameObject.SetActive(showSummary);
            }
            if (!hasData || container == null) return;

            for (int i = 0; i < entries.Count; i++)
            {
                DamageSourceEntry entry = entries[i];
                ResolveSourceMetadata(entry.SourceId, hero, abilityCatalog,
                    out string displayName, out Sprite icon, out Color accent, out Color iconTint);
                GameObject row = CreateRow(entry, displayName, icon, accent, iconTint,
                    rowHeight, iconSize, textScale, spriteScale, barHeight, barGlow);
                row.transform.SetParent(container, false);
                rows.Add(row);
            }
        }

        public void Clear()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i] == null) continue;
                // Destroy waits for the frame's end: hide now, so the panel's height counts only the new rows.
                rows[i].SetActive(false);
                Destroy(rows[i]);
            }
            rows.Clear();
        }

        /// <summary>
        /// A source's row: icon (or initials in <paramref name="accent"/>), "Name  210 • 16/s ... 41%" on one line and the
        /// share bar under it, from the text's start to the right edge.
        /// </summary>
        public static GameObject CreateRow(DamageSourceEntry entry, string displayName, Sprite icon, Color accent, Color iconTint,
            float height = 72f, float iconSize = 56f, float textScale = 0.8f, float spriteScale = 2f, float barHeight = 16f, float barGlow = 14f)
        {
            UiTheme theme = UiTheme.Current;
            var row = new GameObject($"DmgRow_{entry.SourceId}", typeof(RectTransform), typeof(LayoutElement), typeof(HorizontalLayoutGroup));
            var le = row.GetComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            Horizontal(row.GetComponent<HorizontalLayoutGroup>(), 18f);

            // Icon, or the source's initials.
            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(LayoutElement));
            iconGo.transform.SetParent(row.transform, false);
            var iconLe = iconGo.GetComponent<LayoutElement>();
            iconLe.minWidth = iconLe.preferredWidth = iconSize;
            iconLe.minHeight = iconLe.preferredHeight = iconSize;
            if (icon != null)
            {
                var image = iconGo.AddComponent<Image>();
                image.sprite = icon;
                image.color = iconTint;
                image.preserveAspect = true;
                image.raycastTarget = false;
            }
            else
            {
                TMP_Text initials = Label(iconGo.transform, "Initials", AbilityHudSlotUI.GetInitials(displayName), accent,
                    TextAlignmentOptions.Center, textScale);
                RectTransform rt = initials.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }

            // Text line and bar.
            var main = new GameObject("Main", typeof(RectTransform), typeof(LayoutElement), typeof(VerticalLayoutGroup));
            main.transform.SetParent(row.transform, false);
            main.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var vl = main.GetComponent<VerticalLayoutGroup>();
            vl.spacing = 6f;
            vl.childAlignment = TextAnchor.MiddleLeft;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;

            var line = new GameObject("Line", typeof(RectTransform), typeof(LayoutElement), typeof(HorizontalLayoutGroup));
            line.transform.SetParent(main.transform, false);
            Horizontal(line.GetComponent<HorizontalLayoutGroup>(), 14f);

            // Middle (line metrics), not Midline (glyph bounds): a name with descenders sits level with the numbers.
            TMP_Text name = Label(line.transform, "Name", displayName, theme.textPrimary, TextAlignmentOptions.Left, textScale);
            name.overflowMode = TextOverflowModes.Ellipsis;
            string dps = RewardDisplayFormatter.FormatCompactNumber(Mathf.RoundToInt(entry.Dps)) + Loc.Get("ui.unit.per_second", "/s");
            TMP_Text stats = Label(line.transform, "Stats",
                RewardDisplayFormatter.FormatCompactNumber(entry.TotalDamage) + "  •  " + dps,
                theme.badgeTimeText, TextAlignmentOptions.Left, textScale);
            var spacer = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
            spacer.transform.SetParent(line.transform, false);
            spacer.GetComponent<LayoutElement>().flexibleWidth = 1f;
            TMP_Text share = Label(line.transform, "Share", Mathf.RoundToInt(entry.Share * 100f) + "%",
                theme.badgeTimeText, TextAlignmentOptions.Right, textScale);
            // The name gives way first; the numbers keep their width.
            KeepWidth(stats);
            KeepWidth(share);
            var lineLe = line.GetComponent<LayoutElement>();
            lineLe.minHeight = lineLe.preferredHeight = Mathf.Ceil(name.fontSize * 1.25f);

            Bar(main.transform, Mathf.Clamp01(entry.Share), spriteScale, barHeight, barGlow);
            return row;
        }

        /// <summary>
        /// The share bar: a sunken track, a soft glow round the fill over it, and the fill (dark to light, light rim). The fill
        /// spans <paramref name="share"/> of the track but never less than a circle, so its rounded ends hold.
        /// </summary>
        private static void Bar(Transform parent, float share, float spriteScale, float height, float glow)
        {
            UiTheme theme = UiTheme.Current;
            var bar = new GameObject("Bar", typeof(RectTransform), typeof(LayoutElement));
            bar.transform.SetParent(parent, false);
            var le = bar.GetComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = height;

            // Width = share × track + height × (1 − share): a circle at 0, the whole track at 1.
            float tail = height * (1f - share);
            Image track = BarImage(bar.transform, "Track", theme.shareBarSprite, theme.surfaceSunken, spriteScale);
            Span(track.rectTransform, 1f, Vector2.zero, Vector2.zero);
            // Over the track: the fill's glow also lights the empty part next to it.
            Image glowImage = BarImage(bar.transform, "Glow", theme.shareBarGlowSprite, Color.white, spriteScale);
            Span(glowImage.rectTransform, share, new Vector2(-glow, -glow), new Vector2(tail + glow, glow));
            Image fill = BarImage(bar.transform, "Fill", theme.shareBarSprite, Color.white, spriteScale);
            Span(fill.rectTransform, share, Vector2.zero, new Vector2(tail, 0f));
            fill.gameObject.AddComponent<UiCornerGradient>().ConfigureHorizontal(UiColor.ShareBarDark, UiColor.ShareBarLight);
            Image rim = BarImage(fill.transform, "Rim", theme.shareBarRimSprite, theme.shareBarRim, spriteScale);
            Span(rim.rectTransform, 1f, Vector2.zero, Vector2.zero);
        }

        private static Image BarImage(Transform parent, string name, Sprite sprite, Color color, float spriteScale)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = sprite;
            image.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
            image.pixelsPerUnitMultiplier = spriteScale;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static void Span(RectTransform rt, float share, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(share, 1f);
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        private static void Horizontal(HorizontalLayoutGroup layout, float spacing)
        {
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
        }

        private static void KeepWidth(TMP_Text text)
        {
            text.GetComponent<LayoutElement>().minWidth = Mathf.Ceil(text.GetPreferredValues(text.text).x);
        }

        /// <summary>Flat Rubik Bold (H2 without its soft shadow), one size for the whole row.</summary>
        private static TMP_Text Label(Transform parent, string name, string text, Color color, TextAlignmentOptions align, float scale)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.alignment = align;
            tmp.color = color;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            go.AddComponent<ThemedText>().Configure(UiTextStyle.H2, scale, true, heavyFlat: true);
            var le = go.GetComponent<LayoutElement>();
            le.minHeight = Mathf.Ceil(tmp.fontSize * 1.25f);
            return tmp;
        }

        /// <summary>Name, icon and accent colour of a damage source (hero weapon, ultimate, ability, reaction, status).</summary>
        public static void ResolveSourceMetadata(
            string sourceId,
            HeroData hero,
            AbilityCatalog abCatalog,
            out string displayName,
            out Sprite icon,
            out Color barColor,
            out Color iconTint)
        {
            icon = null;
            iconTint = Color.white;

            // Sprint 21.7e: reactions and statuses get their own rows, coloured like their element.
            ReactionId reaction = ReactionIds.FromDamageSourceId(sourceId);
            if (reaction != ReactionId.None)
            {
                ReactionLook look = ReactionConfig.Default.GetLook(reaction);
                displayName = ReactionHints.Name(reaction);
                icon = ElementConfig.Default.GetGlyphIcon(look.first);
                barColor = look.color;
                iconTint = look.color;
                return;
            }

            string statusKey = StatusDamageIds.NameKey(sourceId);
            if (statusKey != null)
            {
                Element element = StatusDamageIds.ElementOf(sourceId);
                displayName = Loc.Get(statusKey, sourceId);
                icon = ElementConfig.Default.GetElementIcon(element);
                barColor = ElementConfig.Default.GetElementColor(element);
                iconTint = barColor;
                return;
            }

            if (sourceId == DamageSourceIds.Weapon)
            {
                displayName = hero != null && !string.IsNullOrEmpty(hero.heroName)
                    ? Loc.Format("ui.gameover.hero_weapon", Loc.Name(hero))
                    : Loc.Get("ui.gameover.base_weapon", "Base Weapon");
                icon = hero != null ? hero.icon : null;
                barColor = UiTheme.Current.gold;
                return;
            }

            if (sourceId == DamageSourceIds.Ultimate)
            {
                displayName = hero != null && !string.IsNullOrEmpty(hero.ultimateName)
                    ? Loc.Format("ui.gameover.ult_prefix", Loc.UltimateName(hero))
                    : Loc.Get("ui.gameover.ultimate", "Ultimate");
                icon = hero != null ? (hero.ultimateIcon != null ? hero.ultimateIcon : hero.icon) : null;
                barColor = UiTheme.Current.rarityEpic;
                return;
            }

            if (sourceId == DamageSourceIds.Barrel)
            {
                displayName = Loc.Get("ui.gameover.barrel", "Explosive Barrel");
                barColor = UiTheme.Current.warning;
                return;
            }

            if (abCatalog != null && abCatalog.abilities != null)
            {
                for (int i = 0; i < abCatalog.abilities.Count; i++)
                {
                    AbilityData ab = abCatalog.abilities[i];
                    if (ab != null && ab.id == sourceId)
                    {
                        displayName = Loc.Name(ab);
                        icon = ab.icon;
                        barColor = AbilityHudSlotUI.GetRarityColor(ab.rarity);
                        return;
                    }
                }
            }

            displayName = RewardDisplayFormatter.ResolveAbilityName(sourceId, abCatalog);
            barColor = UiTheme.Current.xpFill;
        }
    }
}

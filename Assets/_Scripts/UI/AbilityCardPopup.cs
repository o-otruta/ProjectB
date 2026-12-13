using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Abilities;
using ProjectB.Core;

namespace ProjectB.UI
{
    /// <summary>Reusable detail card owned by a pause or LevelUp panel.</summary>
    public sealed class AbilityCardPopup : MonoBehaviour
    {
        private RectTransform card;
        private Image icon;
        private Image iconFrame;
        private TMP_Text initials;
        private TMP_Text title;
        private TMP_Text subtitle;
        private TMP_Text maxBadge;
        private TMP_Text description;
        private TMP_Text reactions;
        private TMP_Text stats;
        private Image elementBadge;
        private Button close;
        private Selectable previousFocus;
        private readonly List<string> values = new List<string>(5);

        public AbilityData CurrentData { get; private set; }
        public string ReactionsText => reactions != null ? reactions.text : string.Empty;
        public Image ElementBadge => elementBadge;
        public bool IsOpen => gameObject.activeSelf;

        internal static AbilityCardPopup Create(Transform parent)
        {
            RectTransform root = NewRect("Ability Card Popup", parent);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            root.gameObject.SetActive(false);
            var popup = root.gameObject.AddComponent<AbilityCardPopup>();
            popup.Build();
            return popup;
        }

        internal void Show(AbilityData data, HeroAbilities hero, Selectable source)
        {
            if (data == null || hero == null || !hero.HasAbility(data.id)) return;

            CurrentData = data;
            previousFocus = source;
            var active = hero.GetActiveAbilityById(data.id);
            int level = hero.GetAbilityLevel(data.id);
            int cap = hero.MaxAbilityLevel;
            UiTheme theme = UiTheme.Current;
            Color rarity = theme.GetRarityColor(data.rarity);
            iconFrame.color = rarity;
            icon.sprite = data.icon;
            icon.enabled = data.icon != null;
            initials.text = AbilityHudSlotUI.GetInitials(Loc.Name(data));
            initials.enabled = !icon.enabled;
            title.text = Loc.Name(data);
            maxBadge.text = Loc.Get("ui.card.max", "MAX");
            maxBadge.transform.parent.gameObject.SetActive(level >= cap);
            string rarityName = Loc.Get("ui.rarity." + data.rarity.ToString().ToLowerInvariant(), data.rarity.ToString());
            subtitle.text = rarityName + "  ·  " + Loc.Format("ui.ability_detail.level", level, cap);
            subtitle.color = rarity;
            description.text = Loc.Desc(data);
            // Sprint 21.7e: element badge and reactions; the ones the rest of the build can make are bright.
            ReactionHints.SetBadge(elementBadge, data);
            reactions.text = ReactionHints.BuildLine(data, ReactionHints.BuildElementMask(hero, data));

            values.Clear();
            if (active != null)
            {
                AbilityReadout readout = active.Readout;
                AddValue(readout.IsDamagePerSecond ? "dps" : "damage", readout.Damage);
                AddValue(readout.IsTickInterval ? "tick" : "cooldown", readout.Interval);
                AddValue(readout.IsBounceCount ? "bounces" : "count", readout.Count);
                AddValue(readout.IsRange ? "range" : "radius", readout.Radius);
                if (active.OverdriveTier > 0)
                    values.Add(Loc.Format("ui.ability_detail.overdrive", active.OverdriveTier));
            }
            else if (data is StatPassiveAbilityData passiveData)
            {
                foreach (var ability in hero.PassiveAbilities)
                {
                    if (ability is not StatPassiveAbility passive || passive.Data != data) continue;
                    FillPassiveValues(passive, passiveData.effectType);
                    break;
                }
            }
            else if (data is WeaponPassiveAbilityData)
            {
                foreach (var ability in hero.PassiveAbilities)
                {
                    if (ability is not WeaponPassiveAbility weapon || weapon.Data != data) continue;
                    FillWeaponValues(weapon);
                    break;
                }
            }
            stats.text = values.Count == 0 ? string.Empty :
                "<nobr>" + string.Join("</nobr>   ·   <nobr>", values) + "</nobr>";

            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            Resize();
            UiFocusHelper.SetFirstSelected(close);
        }

        public void Hide() => Hide(restoreFocus: true);

        internal void Hide(bool restoreFocus)
        {
            if (!IsOpen) return;
            gameObject.SetActive(false);
            CurrentData = null;
            if (restoreFocus) UiFocusHelper.SetFirstSelected(previousFocus);
            previousFocus = null;
        }

        internal void FocusClose() => UiFocusHelper.SetFirstSelected(close);

        private void AddValue(string key, float? value)
        {
            if (value.HasValue)
                values.Add(Loc.Format("ui.ability_detail." + key, value.Value.ToString("0.##")));
        }

        private void FillPassiveValues(StatPassiveAbility passive, PassiveEffectType type)
        {
            if (type == PassiveEffectType.HealOnKills)
            {
                values.Add(Loc.Format("ui.ability_detail.heal_on_kills", passive.HealPerTrigger, passive.KillsPerTrigger));
                return;
            }

            string key = type switch
            {
                PassiveEffectType.DamagePercent => "bonus_damage",
                PassiveEffectType.ArmorFlat => "armor",
                PassiveEffectType.MoveSpeedFlat => "move_speed",
                PassiveEffectType.HealthRegenPerSecond => "regen",
                PassiveEffectType.MagnetRadiusFlat => "magnet",
                PassiveEffectType.MaxHpFlat => "max_hp",
                PassiveEffectType.CooldownReductionPercent => "cooldown_reduction",
                PassiveEffectType.CritChancePercent => "crit_chance",
                PassiveEffectType.CoinBonusPercent => "coins",
                PassiveEffectType.AreaPercent => "area",
                _ => null
            };
            if (key != null)
                AddValue(key, type == PassiveEffectType.HealthRegenPerSecond ? passive.CurrentRegenPerSecond : passive.CurrentEffectValue);
            if (passive.CurrentCritMultiplierBonus != 0f)
                AddValue("crit_multiplier", passive.CurrentCritMultiplierBonus);
            if (passive.CurrentBossDamageReductionPercent > 0f)
                AddValue("boss_damage_reduction", passive.CurrentBossDamageReductionPercent);
            if (passive.CurrentFireResistancePercent > 0f)
                AddValue("fire_resistance", passive.CurrentFireResistancePercent);
        }

        private void FillWeaponValues(WeaponPassiveAbility weapon)
        {
            if (weapon.DamageBonusPercent > 0f)
                AddValue("weapon_damage", weapon.DamageBonusPercent);
            if (weapon.FireRateBonusPercent > 0f)
                AddValue("weapon_fire_rate", weapon.FireRateBonusPercent);
            if (weapon.ExtraProjectiles > 0)
                AddValue("weapon_multishot", weapon.ExtraProjectiles);
            if (weapon.RadiusBonusPercent > 0f)
                AddValue("weapon_radius", weapon.RadiusBonusPercent);
        }

        private void Build()
        {
            UiTheme theme = UiTheme.Current;
            RectTransform background = NewRect("Backdrop", transform);
            Stretch(background);
            Image backdrop = AddImage(background, null, theme.overlay);
            var outside = backdrop.gameObject.AddComponent<Button>();
            outside.transition = Selectable.Transition.None;
            outside.navigation = new Navigation { mode = Navigation.Mode.None };
            outside.onClick.AddListener(Hide);

            card = NewRect("Card", transform);
            AddImage(card, theme.panelSprite, theme.surfaceSunken);
            RectTransform frame = NewRect("Icon frame", card);
            SetTopRow(frame, 24, 24, 78, 78);
            iconFrame = AddImage(frame, theme.slotFrameSprite, theme.outline, false);
            RectTransform glyph = NewRect("Icon", frame);
            glyph.anchorMin = Vector2.zero;
            glyph.anchorMax = Vector2.one;
            glyph.offsetMin = new Vector2(9, 9);
            glyph.offsetMax = new Vector2(-9, -9);
            icon = AddImage(glyph, null, Color.white, false);
            icon.preserveAspect = true;
            initials = AddText("Initials", frame, 28, UiTextStyle.H2, theme.textPrimary);
            initials.alignment = TextAlignmentOptions.Center;
            Stretch(initials.rectTransform);
            ReactionHints.EnsureBadge(frame, ref elementBadge, 34, new Vector2(1, 0), new Vector2(9, -9));

            title = AddText("Name", card, 42, UiTextStyle.H2, theme.textPrimary);
            title.enableAutoSizing = true;
            title.fontSizeMin = 29;
            title.fontSizeMax = 42;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            title.overflowMode = TextOverflowModes.Ellipsis;
            subtitle = AddText("Rarity and level", card, 27, UiTextStyle.Caption, theme.textSecondary);
            RectTransform badge = NewRect("MAX badge", card);
            badge.anchorMin = badge.anchorMax = badge.pivot = new Vector2(1, 1);
            badge.anchoredPosition = new Vector2(-24, -77);
            badge.sizeDelta = new Vector2(78, 31);
            AddImage(badge, theme.pillSprite, theme.gold, false);
            maxBadge = AddText("MAX", badge, 22, UiTextStyle.Caption, theme.textDark);
            maxBadge.alignment = TextAlignmentOptions.Center;
            Stretch(maxBadge.rectTransform);

            RectTransform dismiss = NewRect("Close", card);
            dismiss.anchorMin = dismiss.anchorMax = dismiss.pivot = new Vector2(1, 1);
            dismiss.anchoredPosition = new Vector2(-22, -20);
            dismiss.sizeDelta = new Vector2(52, 52);
            Image face = AddImage(dismiss, theme.circleSprite, theme.surfaceRaised);
            close = dismiss.gameObject.AddComponent<Button>();
            close.targetGraphic = face;
            close.navigation = new Navigation { mode = Navigation.Mode.None };
            close.colors = theme.GetInteractionColors(close.colors);
            close.onClick.AddListener(Hide);
            RectTransform cross = NewRect("Cross", dismiss);
            cross.sizeDelta = new Vector2(24, 24);
            AddImage(cross, theme.iconClose, theme.textPrimary, false);

            description = AddText("Description", card, 32, UiTextStyle.Body, theme.textPrimary);
            reactions = AddText("Reactions", card, 28, UiTextStyle.Caption, theme.textSecondary);
            stats = AddText("Current values", card, 29, UiTextStyle.Caption, theme.textPrimary);
        }

        private void OnRectTransformDimensionsChange()
        {
            if (card != null && IsOpen && CurrentData != null) Resize();
        }

        private void Resize()
        {
            float width = Mathf.Min(760, ((RectTransform)transform).rect.width - 48);
            if (width <= 0f) return;

            SetTopRow(title.rectTransform, 122, 23, width - 206, 48);
            SetTopRow(subtitle.rectTransform, 122, 73, width - 230, 35);
            float y = 132;
            PlaceText(description, width, ref y);
            PlaceText(reactions, width, ref y);
            PlaceText(stats, width, ref y);
            card.sizeDelta = new Vector2(width, y + 28);
        }

        private static void PlaceText(TMP_Text text, float width, ref float y)
        {
            bool visible = !string.IsNullOrEmpty(text.text);
            text.gameObject.SetActive(visible);
            if (!visible) return;
            const float margin = 30;
            float textWidth = width - margin * 2;
            text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, textWidth);
            float height = Mathf.Ceil(text.GetPreferredValues(text.text, textWidth, 0).y);
            SetTopRow(text.rectTransform, margin, y, textWidth, height);
            y += height + 20;
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.gameObject.layer = parent.gameObject.layer;
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static void SetTopRow(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        private static Image AddImage(RectTransform rect, Sprite sprite, Color color, bool raycast = true)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = raycast;
            if (sprite != null && sprite.border != Vector4.zero) image.type = Image.Type.Sliced;
            return image;
        }

        private static TMP_Text AddText(string name, RectTransform parent, float size, UiTextStyle style, Color color)
        {
            var label = NewRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            label.font = UiTheme.Current.GetFont(style);
            label.fontSize = size;
            label.color = color;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Truncate;
            label.raycastTarget = false;
            return label;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using TMPro;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.LevelUp;

namespace ProjectB.UI
{
    /// <summary>
    /// Ability card of the collection. Sprint 13.2: rarity frame, rarity-tinted meta tag, a strip of pair chips
    /// ("icon + icon → name") under the description, locked entries as a dark silhouette + lock + condition.
    /// All colours come from <see cref="UiTheme"/>.
    /// </summary>
    public class AbilityCollectionItemUI : MonoBehaviour
    {
        /// <summary>One chip "icon + icon → name"; bright chips use their accent colour, dim ones are muted.</summary>
        public struct PairChip
        {
            public Sprite leftIcon;
            public Sprite rightIcon;
            public string name;
            public Color accent;
            public bool bright;
        }

        private sealed class ChipView
        {
            public GameObject root;
            public Image background;
            public Image leftIcon;
            public Image rightIcon;
            public TMP_Text label;
            public bool hasData;
            public Sprite lastLeftIcon;
            public Sprite lastRightIcon;
            public string lastName;
            public Color lastAccent;
            public bool lastBright;
        }

        [SerializeField] private Image cardBackground;
        [SerializeField] private Image rarityStripe;
        [SerializeField] private Image iconBackground;
        [SerializeField] private Image iconImage;
        [SerializeField] private TextMeshProUGUI initialsText;
        [SerializeField] private TextMeshProUGUI nameText;
        [SerializeField] private TextMeshProUGUI metaTagText;
        [SerializeField] private TextMeshProUGUI descriptionText;
        [SerializeField] private TextMeshProUGUI statusText;

        [Header("Sprint 13")]
        [SerializeField] private Image frameImage;
        [SerializeField] private GameObject lockBadge;
        [FormerlySerializedAs("synergyChipsContainer")]
        [SerializeField] private Transform chipsContainer;
        [FormerlySerializedAs("synergyChipTemplate")]
        [SerializeField] private GameObject chipTemplate;

        private readonly List<ChipView> chipViews = new List<ChipView>(4);

        private AbilityData boundAbility;
        private bool boundUnlocked;
        private string boundUnlockReq;
        private string boundExtraLine;
        private SystemLanguage boundLanguage;
        private bool boundSupportsChips;

        public bool SupportsChips => chipsContainer != null && chipTemplate != null;

        /// <param name="extraLine">Optional accent line under the description (used when the card has no chip strip).</param>
        public void Setup(AbilityData data, bool isUnlocked, string unlockRequirementText, string extraLine = null)
        {
            if (data == null) return;

            SystemLanguage currentLanguage = LocalizationService.Current.CurrentLanguage;
            bool supportsChips = SupportsChips;
            if (ReferenceEquals(boundAbility, data)
                && boundUnlocked == isUnlocked
                && boundLanguage == currentLanguage
                && boundSupportsChips == supportsChips
                && string.Equals(boundUnlockReq, unlockRequirementText, StringComparison.Ordinal)
                && string.Equals(boundExtraLine, extraLine, StringComparison.Ordinal))
            {
                return;
            }

            boundAbility = data;
            boundUnlocked = isUnlocked;
            boundUnlockReq = unlockRequirementText;
            boundExtraLine = extraLine;
            boundLanguage = currentLanguage;
            boundSupportsChips = supportsChips;

            UiTheme theme = UiTheme.Current;
            Color rarityColor = theme.GetRarityColor(data.rarity);
            Color lockedRarity = UiTheme.Shade(rarityColor, 0.45f);
            Color iconFrameColor = data.rarity == CardRarity.Common ? theme.outline : rarityColor;

            if (cardBackground != null) cardBackground.color = isUnlocked ? theme.surface : theme.surfaceSunken;
            if (frameImage != null) frameImage.color = isUnlocked ? rarityColor : UiTheme.WithAlpha(lockedRarity, 0.7f);
            if (rarityStripe != null) rarityStripe.color = isUnlocked ? rarityColor : lockedRarity;
            if (iconBackground != null) iconBackground.color = isUnlocked ? iconFrameColor : theme.surfaceSunken;
            if (lockBadge != null && lockBadge.activeSelf != !isUnlocked) lockBadge.SetActive(!isUnlocked);

            bool hasIcon = data.icon != null;
            if (iconImage != null)
            {
                if (iconImage.gameObject.activeSelf != hasIcon) iconImage.gameObject.SetActive(hasIcon);
                if (hasIcon)
                {
                    if (iconImage.sprite != data.icon) iconImage.sprite = data.icon;
                    // Locked: dark silhouette of the icon.
                    iconImage.color = isUnlocked ? Color.white : UiTheme.WithAlpha(theme.background, 0.95f);
                }
            }

            string localizedName = Loc.Name(data);
            string localizedDesc = Loc.Desc(data);

            if (initialsText != null)
            {
                bool showInitials = !hasIcon;
                if (initialsText.gameObject.activeSelf != showInitials) initialsText.gameObject.SetActive(showInitials);
                if (showInitials)
                {
                    SetTextIfChanged(initialsText, AbilityHudSlotUI.GetInitials(localizedName));
                    initialsText.color = isUnlocked ? rarityColor : theme.textDisabled;
                }
            }

            if (nameText != null)
            {
                SetTextIfChanged(nameText, localizedName);
                nameText.color = isUnlocked ? theme.textPrimary : theme.textSecondary;
            }

            if (metaTagText != null)
            {
                string typeLabel = data.type == AbilityType.Passive ? Loc.Get("ui.abilities.passive", "Passive") : Loc.Get("ui.abilities.active", "Active");
                string rarityLabel = Loc.Get($"ui.rarity.{data.rarity.ToString().ToLowerInvariant()}", data.rarity.ToString());
                SetTextIfChanged(metaTagText, $"{typeLabel} • {rarityLabel}");
                metaTagText.color = isUnlocked ? (data.rarity == CardRarity.Common ? theme.textSecondary : rarityColor) : theme.textDisabled;
            }

            if (descriptionText != null)
            {
                string desc = string.IsNullOrEmpty(extraLine)
                    ? localizedDesc
                    : $"{localizedDesc}\n<color=#{ColorUtility.ToHtmlStringRGB(theme.gold)}>{extraLine}</color>";
                SetTextIfChanged(descriptionText, desc);
                descriptionText.color = isUnlocked ? theme.textSecondary : theme.textDisabled;
            }

            if (statusText != null)
            {
                if (isUnlocked)
                {
                    SetTextIfChanged(statusText, Loc.Get("ui.common.unlocked", "Unlocked"));
                    statusText.color = theme.success;
                    bool showStatus = !supportsChips;
                    if (statusText.gameObject.activeSelf != showStatus) statusText.gameObject.SetActive(showStatus);
                }
                else
                {
                    if (!statusText.gameObject.activeSelf) statusText.gameObject.SetActive(true);
                    string req = string.IsNullOrEmpty(unlockRequirementText)
                        ? Loc.Get("ui.common.locked", "Locked")
                        : $"<sprite name=\"lock\"> {unlockRequirementText}";
                    SetTextIfChanged(statusText, req);
                    statusText.color = theme.warning;
                }
            }
        }

        /// <summary>Pair chips "icon + icon → name" (bright chips in their accent colour, the rest dimmed).</summary>
        public void SetChips(IReadOnlyList<PairChip> chips)
        {
            if (!SupportsChips) return;
            if (chipTemplate.activeSelf) chipTemplate.SetActive(false);

            UiTheme theme = UiTheme.Current;
            int count = chips != null ? chips.Count : 0;

            while (chipViews.Count < count)
            {
                GameObject instance = Instantiate(chipTemplate, chipsContainer);
                Transform t = instance.transform;
                Image bg = instance.GetComponent<Image>();
                if (bg != null) bg.raycastTarget = false;
                // Chips are information only; an old template may still carry a button.
                Button btn = instance.GetComponent<Button>();
                if (btn != null) btn.interactable = false;
                chipViews.Add(new ChipView
                {
                    root = instance,
                    background = bg,
                    leftIcon = ResolveIconImage(t.Find("Left")),
                    rightIcon = ResolveIconImage(t.Find("Right")),
                    label = t.Find("Name") != null ? t.Find("Name").GetComponent<TMP_Text>() : null
                });
            }

            for (int i = 0; i < chipViews.Count; i++)
            {
                ChipView view = chipViews[i];
                bool visible = i < count;
                if (view.root.activeSelf != visible) view.root.SetActive(visible);
                if (!visible) continue;

                PairChip data = chips[i];
                if (view.hasData
                    && view.lastLeftIcon == data.leftIcon
                    && view.lastRightIcon == data.rightIcon
                    && view.lastBright == data.bright
                    && view.lastAccent == data.accent
                    && string.Equals(view.lastName, data.name, StringComparison.Ordinal))
                {
                    continue;
                }

                view.hasData = true;
                view.lastLeftIcon = data.leftIcon;
                view.lastRightIcon = data.rightIcon;
                view.lastName = data.name;
                view.lastAccent = data.accent;
                view.lastBright = data.bright;

                ApplyIcon(view.leftIcon, data.leftIcon, data.bright);
                ApplyIcon(view.rightIcon, data.rightIcon, data.bright);
                if (view.label != null)
                {
                    SetTextIfChanged(view.label, data.name);
                    view.label.color = data.bright ? data.accent : UiTheme.WithAlpha(theme.textSecondary, 0.78f);
                }
                if (view.background != null)
                {
                    view.background.color = UiTheme.WithAlpha(data.bright ? data.accent : theme.outline, 0.18f);
                }
            }

            bool showContainer = count > 0;
            if (chipsContainer.gameObject.activeSelf != showContainer)
            {
                chipsContainer.gameObject.SetActive(showContainer);
            }
        }

        private static Image ResolveIconImage(Transform t)
        {
            return t != null ? t.GetComponent<Image>() : null;
        }

        private static void ApplyIcon(Image img, Sprite sprite, bool bright)
        {
            if (img == null) return;
            if (img.sprite != sprite) img.sprite = sprite;
            bool shouldEnable = sprite != null;
            if (img.enabled != shouldEnable) img.enabled = shouldEnable;
            img.color = bright ? Color.white : UiTheme.WithAlpha(Color.white, 0.4f);
        }

        private static void SetTextIfChanged(TMP_Text textComponent, string value)
        {
            if (!string.Equals(textComponent.text, value, StringComparison.Ordinal))
            {
                textComponent.text = value;
            }
        }
    }
}

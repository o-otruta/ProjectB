using System;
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
    /// Ability card of the collection. Sprint 13.2: rarity frame, rarity-tinted meta tag, locked entries as a dark
    /// silhouette + lock + condition. Sprint 21.7e: an element badge on the icon and the ability's reactions as a short
    /// line under the description ("Reactions: +[water] Steam · +[poison] Explosion", see
    /// <see cref="ReactionHints.BuildCompactLine"/>). The 13.2 chip strip stays in the prefab but hidden: one chip per
    /// row did not fit four reactions into the fixed cell. All colours come from <see cref="UiTheme"/> and
    /// <see cref="ProjectB.Elements.ElementConfig"/>.
    /// </summary>
    public class AbilityCollectionItemUI : MonoBehaviour
    {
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
        [Tooltip("13.2 pair chip strip; hidden since 21.7e (the reactions are a line under the description)")]
        [FormerlySerializedAs("synergyChipsContainer")]
        [SerializeField] private Transform chipsContainer;
        [FormerlySerializedAs("synergyChipTemplate")]
        [SerializeField] private GameObject chipTemplate;

        private Image elementBadge;

        private AbilityData boundAbility;
        private bool boundUnlocked;
        private string boundUnlockReq;
        private string boundExtraLine;
        private SystemLanguage boundLanguage;
        private bool boundSupportsChips;

        /// <summary>Prefabs with the 13.2 chip strip hide the "Unlocked" status of unlocked cards.</summary>
        private bool SupportsChips => chipsContainer != null && chipTemplate != null;
        public Image ElementBadge => elementBadge;
        public string DescriptionText => descriptionText != null ? descriptionText.text : string.Empty;

        /// <param name="extraLine">Optional rich-text line under the description, smaller (the reactions line).</param>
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
            if (chipsContainer != null && chipsContainer.gameObject.activeSelf) chipsContainer.gameObject.SetActive(false);

            UiTheme theme = UiTheme.Current;
            Color rarityColor = theme.GetRarityColor(data.rarity);
            Color lockedRarity = UiTheme.Shade(rarityColor, 0.45f);
            Color iconFrameColor = data.rarity == CardRarity.Common ? theme.outline : rarityColor;

            if (cardBackground != null) cardBackground.color = isUnlocked ? theme.surface : theme.surfaceSunken;
            if (frameImage != null) frameImage.color = isUnlocked ? rarityColor : UiTheme.WithAlpha(lockedRarity, 0.7f);
            if (rarityStripe != null) rarityStripe.color = isUnlocked ? rarityColor : lockedRarity;
            if (iconBackground != null) iconBackground.color = isUnlocked ? iconFrameColor : theme.surfaceSunken;
            if (lockBadge != null && lockBadge.activeSelf != !isUnlocked) lockBadge.SetActive(!isUnlocked);

            // Sprint 21.7e: element badge in the corner of the icon (actives only).
            if (iconBackground != null && ReactionHints.HasElement(data))
            {
                ReactionHints.EnsureBadge(iconBackground.rectTransform, ref elementBadge, 34f, new Vector2(1f, 0f),
                    new Vector2(8f, -8f));
            }
            ReactionHints.SetBadge(elementBadge, data, dimmed: !isUnlocked);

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
                    : localizedDesc + "\n<size=88%>" + extraLine + "</size>";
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

        private static void SetTextIfChanged(TMP_Text textComponent, string value)
        {
            if (!string.Equals(textComponent.text, value, StringComparison.Ordinal))
            {
                textComponent.text = value;
            }
        }
    }
}

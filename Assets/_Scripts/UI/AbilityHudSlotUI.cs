using UnityEngine;
using UnityEngine.UI;
using TMPro;
using ProjectB.Abilities;
using ProjectB.LevelUp;

namespace ProjectB.UI
{
    /// <summary>
    /// One HUD ability socket. Sprint 13: frame tinted by rarity, level badge in the corner and Overdrive tiers —
    /// Lv 10 gold frame, Lv 20 pulsing glow, Lv 30+ iridescent frame (animated on unscaled time only for tier ≥ 2).
    /// Sprint 21.7e: a small dot in the element colour in the top-left corner of active abilities.
    /// Everything that changes every frame goes through <c>ProjectB/UI/Channel</c> (<see cref="UiChannelImage"/>): the
    /// shader cuts the cooldown overlay and tints the pulsing Overdrive glow and the iridescent frame, so none of them
    /// rebuilds a mesh or re-batches the HUD canvas. The slot's other plain images share that material and still batch
    /// with them.
    /// </summary>
    public class AbilityHudSlotUI : MonoBehaviour
    {
        [SerializeField] private Image borderImage;
        [SerializeField] private Image backgroundImage;
        [SerializeField] private Image iconImage;
        [SerializeField] private Image cooldownOverlay;
        [SerializeField] private TextMeshProUGUI initialsText;
        [SerializeField] private TextMeshProUGUI levelText;
        [SerializeField] private Image levelBadgeBackground;
        [SerializeField] private Sprite lockedIconSprite;
        [Tooltip("Sprint 13: Overdrive glow behind the frame (tier 2+).")]
        [SerializeField] private Image glowImage;

        private readonly char[] levelBuffer = new char[8];
        private int overdriveTier;
        private float animTime;
        private ActiveAbility cooldownSource;
        private UiChannelImage cooldownFill;
        private UiChannelImage glowChannel;
        private UiChannelImage borderChannel;
        private Button inspectButton;
        private System.Action<AbilityHudSlotUI> inspect;
        private Image elementDot;

        public AbilityData CurrentData { get; private set; }
        public bool IsLocked { get; private set; }
        public bool IsEmpty => CurrentData == null && !IsLocked;
        public int OverdriveTier => overdriveTier;
        public Button InspectButton => inspectButton;
        public Image ElementDot => elementDot;
        public bool IsElementDotVisible => elementDot != null && elementDot.transform.parent.gameObject.activeSelf;

        private void Awake()
        {
            // Frame, glow, overlay and icon draw with the channel material, so the animated ones batch with the rest.
            UiChannelImage.ShareMaterial(transform);
        }

        public void SetInspectHandler(System.Action<AbilityHudSlotUI> handler)
        {
            inspect = handler;
            if (inspectButton == null)
            {
                inspectButton = gameObject.AddComponent<Button>();
                inspectButton.targetGraphic = borderImage;
                inspectButton.colors = UiTheme.Current.GetInteractionColors(inspectButton.colors);
                inspectButton.onClick.AddListener(Inspect);
            }
            RefreshInspectState();
        }

        private void Inspect()
        {
            if (CurrentData != null) inspect?.Invoke(this);
        }

        private void RefreshInspectState()
        {
            if (inspectButton == null) return;
            bool available = CurrentData != null && inspect != null;
            inspectButton.enabled = available;
            if (backgroundImage != null) backgroundImage.raycastTarget = available;
            if (borderImage != null) borderImage.raycastTarget = available;
        }

        public void SetAbility(AbilityData data, int level, ActiveAbility cooldownSource = null)
        {
            if (data == null)
            {
                SetEmpty(AbilityType.Active);
                return;
            }

            UiTheme theme = UiTheme.Current;
            CurrentData = data;
            IsLocked = false;
            SetCooldownSource(cooldownSource);
            RefreshInspectState();
            gameObject.SetActive(true);

            Color rarityColor = theme.GetRarityColor(data.rarity);
            overdriveTier = data.type == AbilityType.Active ? ActiveAbility.CalculateOverdriveTier(level) : 0;
            Color frameColor = theme.GetOverdriveColor(overdriveTier, rarityColor);

            if (borderImage != null)
            {
                if (theme.slotFrameSprite != null) borderImage.sprite = theme.slotFrameSprite;
                borderImage.color = frameColor;
            }
            if (backgroundImage != null)
            {
                backgroundImage.color = UiTheme.WithAlpha(
                    data.type == AbilityType.Passive ? UiTheme.Shade(theme.passiveSlot, 0.25f) : theme.surface, 0.96f);
            }
            if (glowImage != null)
            {
                bool glow = overdriveTier >= 2;
                glowImage.gameObject.SetActive(glow);
                if (glow)
                {
                    // The pulse animates the channel tint's alpha; the image keeps the opaque frame colour.
                    glowChannel ??= UiChannelImage.For(glowImage);
                    bool tinted = glowChannel.Bind();
                    glowImage.color = UiTheme.WithAlpha(frameColor, tinted ? 1f : 0.6f);
                    if (tinted) glowChannel.Tint = new Color(1f, 1f, 1f, 0.6f);
                }
                else
                {
                    glowChannel?.Unbind();
                }
            }
            if (borderImage != null)
            {
                // Tier 3+ cycles the frame hue every frame through the channel tint over a white frame.
                if (overdriveTier >= 3)
                {
                    borderChannel ??= UiChannelImage.For(borderImage);
                    if (borderChannel.Bind())
                    {
                        borderImage.color = Color.white;
                        borderChannel.Tint = frameColor;
                    }
                }
                else
                {
                    borderChannel?.Unbind();
                }
            }

            bool hasIcon = data.icon != null;
            if (iconImage != null)
            {
                iconImage.gameObject.SetActive(hasIcon);
                if (hasIcon)
                {
                    iconImage.sprite = data.icon;
                    iconImage.color = Color.white;
                }
            }

            if (initialsText != null)
            {
                initialsText.gameObject.SetActive(!hasIcon);
                if (!hasIcon)
                {
                    initialsText.text = GetInitials(data.abilityName);
                    initialsText.color = rarityColor;
                }
            }

            SetElementDot(data);
            SetLevelBadgeVisible(true);
            bool circularBadge = levelBadgeBackground != null;
            if (levelText != null)
            {
                int len;
                if (circularBadge)
                {
                    len = UiFormat.WriteInt(levelBuffer, 0, Mathf.Max(0, level));
                }
                else
                {
                    levelBuffer[0] = 'L';
                    levelBuffer[1] = 'v';
                    len = UiFormat.WriteInt(levelBuffer, 2, Mathf.Max(0, level));
                }
                levelText.SetCharArray(levelBuffer, 0, len);
                levelText.color = circularBadge
                    ? theme.textDark
                    : (overdriveTier > 0 ? theme.GetOverdriveColor(overdriveTier, theme.textPrimary) : theme.textPrimary);
            }
            if (circularBadge)
            {
                levelBadgeBackground.color = overdriveTier >= 2 ? frameColor : theme.gold;
            }
        }

        public void SetEmpty(AbilityType slotType)
        {
            UiTheme theme = UiTheme.Current;
            CurrentData = null;
            IsLocked = false;
            SetCooldownSource(null);
            RefreshInspectState();
            overdriveTier = 0;
            gameObject.SetActive(true);

            if (borderImage != null)
            {
                if (theme.slotDashedSprite != null) borderImage.sprite = theme.slotDashedSprite;
                borderImage.color = UiTheme.WithAlpha(slotType == AbilityType.Passive ? theme.passiveSlot : theme.activeSlot, 0.72f);
            }
            if (backgroundImage != null)
            {
                backgroundImage.color = UiTheme.WithAlpha(theme.surfaceSunken, 0.28f);
            }
            ReleaseOverdriveChannels();
            if (glowImage != null) glowImage.gameObject.SetActive(false);
            if (iconImage != null)
            {
                iconImage.gameObject.SetActive(false);
            }
            if (initialsText != null)
            {
                initialsText.gameObject.SetActive(false);
            }
            SetElementDot(null);
            SetLevelBadgeVisible(false);
        }

        public void SetLocked(AbilityType slotType)
        {
            UiTheme theme = UiTheme.Current;
            CurrentData = null;
            IsLocked = true;
            SetCooldownSource(null);
            RefreshInspectState();
            overdriveTier = 0;
            gameObject.SetActive(true);

            if (borderImage != null)
            {
                if (theme.slotFrameSprite != null) borderImage.sprite = theme.slotFrameSprite;
                borderImage.color = UiTheme.WithAlpha(theme.outline, 0.35f);
            }
            if (backgroundImage != null)
            {
                backgroundImage.color = UiTheme.WithAlpha(theme.surfaceSunken, 0.6f);
            }
            ReleaseOverdriveChannels();
            if (glowImage != null) glowImage.gameObject.SetActive(false);

            Sprite lockSprite = lockedIconSprite != null ? lockedIconSprite : theme.iconLock;
            bool hasLockSprite = lockSprite != null;
            if (iconImage != null)
            {
                iconImage.gameObject.SetActive(hasLockSprite);
                if (hasLockSprite)
                {
                    iconImage.sprite = lockSprite;
                    iconImage.color = UiTheme.WithAlpha(theme.textSecondary, 0.75f);
                }
            }
            if (initialsText != null)
            {
                initialsText.gameObject.SetActive(!hasLockSprite);
                if (!hasLockSprite)
                {
                    initialsText.text = "LK";
                    initialsText.color = UiTheme.WithAlpha(theme.textDisabled, 0.75f);
                }
            }
            SetElementDot(null);
            SetLevelBadgeVisible(false);
        }

        /// <summary>Element dot of an active ability; hidden for passives, empty and locked slots.</summary>
        private void SetElementDot(AbilityData data)
        {
            bool show = ReactionHints.HasElement(data);
            if (!show && elementDot == null) return;
            if (elementDot == null)
            {
                // ~9 px at 800×450 on a 72-unit HUD slot (0.24 of the width gave a 4 px dot, hard to see).
                float width = ((RectTransform)transform).rect.width;
                float size = Mathf.Clamp(width * 0.3f, 16f, 34f);
                ReactionHints.EnsureBadge((RectTransform)transform, ref elementDot, size, new Vector2(0f, 1f),
                    new Vector2(size * 0.12f, -size * 0.12f));
                var dot = elementDot.rectTransform;
                dot.offsetMin = new Vector2(size * 0.17f, size * 0.17f);
                dot.offsetMax = new Vector2(-size * 0.17f, -size * 0.17f);
                elementDot.sprite = UiTheme.Current.circleSprite;
                elementDot.preserveAspect = false;
                UiChannelImage.ShareMaterial(elementDot.transform.parent);
            }
            GameObject disc = elementDot.transform.parent.gameObject;
            if (disc.activeSelf != show) disc.SetActive(show);
            if (!show) return;
            elementDot.color = ProjectB.Elements.ElementConfig.Default.GetGlyphColor(ReactionHints.GlyphOf(data));
        }

        private void SetCooldownSource(ActiveAbility source)
        {
            cooldownSource = source;
            if (cooldownOverlay != null)
            {
                if (source != null)
                {
                    cooldownFill ??= UiChannelImage.For(cooldownOverlay);
                    cooldownFill.Bind();
                }
                else if (cooldownFill != null)
                {
                    cooldownFill.Unbind();
                }
            }
            RefreshCooldown();
        }

        private void RefreshCooldown()
        {
            if (cooldownOverlay == null) return;
            float remaining = cooldownSource != null ? cooldownSource.CooldownRemainingFraction : 0f;
            if (cooldownFill != null && cooldownFill.IsRadial)
            {
                // The shader shows nothing at 0, so the overlay stays on while the slot has a cooldown source:
                // neither the running fill nor the end of a cooldown touches the canvas.
                cooldownFill.Fraction = remaining;
                if (!cooldownOverlay.enabled) cooldownOverlay.enabled = true;
                return;
            }
            cooldownOverlay.fillAmount = remaining;
            cooldownOverlay.enabled = remaining > 0f;
        }

        /// <summary>The overlay's current fill, whichever way it is drawn (tests, diagnostics).</summary>
        public float CooldownOverlayFraction => cooldownOverlay == null ? 0f
            : cooldownFill != null && cooldownFill.IsRadial ? cooldownFill.Fraction
            : cooldownOverlay.enabled ? cooldownOverlay.fillAmount : 0f;

        private void LateUpdate()
        {
            if (cooldownSource != null || (cooldownOverlay != null && cooldownOverlay.enabled))
            {
                RefreshCooldown();
            }

            if (overdriveTier < 2 || CurrentData == null) return;
            animTime += Time.unscaledDeltaTime;

            if (glowImage != null && glowImage.gameObject.activeSelf)
            {
                float alpha = 0.35f + 0.35f * (Mathf.Sin(animTime * 4f) + 1f) * 0.5f;
                if (glowChannel != null && glowChannel.IsBound)
                {
                    glowChannel.Tint = new Color(1f, 1f, 1f, alpha);
                }
                else
                {
                    Color g = glowImage.color;
                    g.a = alpha;
                    glowImage.color = g;
                }
            }

            if (overdriveTier >= 3 && borderImage != null)
            {
                // Iridescent frame: hue cycles around the tier-3 colour.
                Color.RGBToHSV(UiTheme.Current.overdriveTier3, out float h, out float s, out float v);
                Color hue = Color.HSVToRGB(Mathf.Repeat(h + animTime * 0.25f, 1f), s, v);
                if (borderChannel != null && borderChannel.IsBound) borderChannel.Tint = hue;
                else borderImage.color = hue;
            }
        }

        private void ReleaseOverdriveChannels()
        {
            glowChannel?.Unbind();
            borderChannel?.Unbind();
        }

        /// <summary>The Overdrive glow's current alpha, whichever way it is drawn (tests, diagnostics).</summary>
        public float GlowAlpha => glowImage == null || !glowImage.gameObject.activeSelf ? 0f
            : glowChannel != null && glowChannel.IsBound ? glowImage.color.a * glowChannel.Tint.a
            : glowImage.color.a;

        /// <summary>The frame colour as drawn, including a channel tint (tests, diagnostics).</summary>
        public Color FrameColor => borderImage == null ? Color.clear
            : borderChannel != null && borderChannel.IsBound ? borderImage.color * borderChannel.Tint
            : borderImage.color;

        private void SetLevelBadgeVisible(bool visible)
        {
            if (levelText == null) return;
            if (levelText.transform.parent != null && levelText.transform.parent != transform)
            {
                levelText.transform.parent.gameObject.SetActive(visible);
            }
            levelText.gameObject.SetActive(visible);
        }

        /// <summary>Rarity colour from the active <see cref="UiTheme"/> (kept for older call sites).</summary>
        public static Color GetRarityColor(CardRarity rarity)
        {
            return UiTheme.Current.GetRarityColor(rarity);
        }

        public static string GetInitials(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName)) return "?";

            string trimmed = displayName.Trim();
            int spaceIdx = trimmed.IndexOf(' ');
            if (spaceIdx > 0 && spaceIdx + 1 < trimmed.Length)
            {
                return $"{char.ToUpperInvariant(trimmed[0])}{char.ToUpperInvariant(trimmed[spaceIdx + 1])}";
            }

            return trimmed.Length >= 2
                ? trimmed.Substring(0, 2).ToUpperInvariant()
                : trimmed.ToUpperInvariant();
        }
    }
}

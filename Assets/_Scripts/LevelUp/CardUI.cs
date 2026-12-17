using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using System;
using System.Text;
using ProjectB.Core;
using ProjectB.UI;

namespace ProjectB.LevelUp
{
    /// <summary>
    /// One LevelUp card. Sprint 13: rarity lives in the frame, the icon frame and a soft glow (not in the whole card),
    /// a category tag (<c>ACTIVE</c> / <c>UPGRADE</c> / <c>WEAPON</c>…), a level / delta badge, a moving shine on
    /// Legendary cards and an optional lock + <c>▶ AD</c> badge when a slot is ad-gated.
    /// </summary>
    public class CardUI : MonoBehaviour, IPointerClickHandler, ISubmitHandler
    {
        [SerializeField] private TMP_Text nameText;
        [SerializeField] private TMP_Text descriptionText;
        [SerializeField] private Image bgImage;
        [SerializeField] private Image iconImage;
        [SerializeField] private GameObject adBadgeObject;
        [SerializeField] private TMP_Text adBadgeText;
        [SerializeField] private GameObject levelBadgeObject;
        [SerializeField] private TMP_Text levelBadgeText;
        [SerializeField] private Image levelBadgeBg;

        [Header("Sprint 13")]
        [SerializeField] private Image frameImage;
        [SerializeField] private Image glowImage;
        [SerializeField] private Image iconFrameImage;
        [SerializeField] private TMP_Text tagText;
        [SerializeField] private Image tagBg;
        [SerializeField] private GameObject lockOverlay;
        [SerializeField] private RectTransform shine;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private KeyHintBadgeUI keyHintBadge;

        [Header("UI redesign (variant A): rarity header band")]
        [Tooltip("The Tag image becomes a full-width band in the rarity colour: 'RARITY · CATEGORY' left, 'Lv a → b' right.")]
        [SerializeField] private bool rarityBand;
        [SerializeField] private Image[] levelPips;
        [SerializeField] private GameObject newTag;
        [SerializeField] private TMP_Text newTagText;
        [SerializeField] private Image iconInnerImage;
        [SerializeField] private Image activePipGlow;

        [Header("LevelUp by the author's mockup (16.12.2026): colours from UiTheme.GetLevelUpCard")]
        [Tooltip("Top-to-bottom tint of the body (Background).")]
        [SerializeField] private UiVerticalTint bodyTint;
        [SerializeField] private Image bodyStripes;
        [SerializeField] private Image headerStripes;
        [SerializeField] private Image headerLine;
        [Tooltip("The tab under the rarity label; its width follows the label.")]
        [SerializeField] private Image headerTab;
        [SerializeField] private Image headerTabRim;
        [SerializeField] private Image iconGlow;
        [SerializeField] private Image[] levelPipRims;

        /// <summary>Gap between the rarity label and the level badge / NEW sticker in the band (21.12).</summary>
        public const float BAND_LABEL_GAP = 6f;
        /// <summary>Room between the end of the rarity label and the tab's slanted side, and the slant itself.</summary>
        public const float TAB_TEXT_PAD = 14f;
        public const float TAB_SLANT = 20f;
        /// <summary>Narrowest tab: its two sliced ends (LevelUpScreenSpec.TabLeftSlice + TabRightSlice).</summary>
        private const float TAB_MIN_WIDTH = 65f;

        private static readonly string[] RarityKeys = { "ui.rarity.common", "ui.rarity.rare", "ui.rarity.epic", "ui.rarity.legendary" };
        private static readonly string[] RarityFallbacks = { "Common", "Rare", "Epic", "Legendary" };
        private static readonly System.Text.StringBuilder HighlightBuilder = new System.Text.StringBuilder(256);

        private CardData currentData;
        private string currentDescription = string.Empty;
        private string currentReactionLine = string.Empty;
        private Image elementBadge;
        private Action<CardData> onCardClicked;
        private Func<bool> isInputLockedCheck;
        private bool isInteractable = true;
        private string currentAdBadgeLabel = string.Empty;
        private string currentLevelBadgeLabel = string.Empty;
        private Button cachedButton;
        private bool buttonChecked;
        private bool shineActive;
        private float shineTime;
        private float headerRightReserve;
        private bool bandFitDirty;
        private LevelUpCardPalette palette;
        private bool hasPalette;
        private float headerOccupiedRight;

        public bool IsInteractable => isInteractable;
        public CardData CurrentData => currentData;
        public Button CardButton => buttonChecked ? cachedButton : (cachedButton = GetComponent<Button>());
        public string AdBadgeLabel => currentAdBadgeLabel;
        public string LevelBadgeLabel => levelBadgeText != null ? levelBadgeText.text : currentLevelBadgeLabel;
        public bool IsLevelBadgeVisible => levelBadgeObject != null
            ? levelBadgeObject.activeSelf
            : !string.IsNullOrEmpty(currentLevelBadgeLabel);

        public void Setup(
            CardData data,
            Action<CardData> clickCallback,
            bool requiresAd = false,
            bool canWatchAd = true,
            string levelBadge = null,
            Color? levelBadgeColor = null,
            Func<bool> isInputLockedCheck = null,
            string descriptionOverride = null)
        {
            UiTheme theme = UiTheme.Current;
            currentData = data;
            onCardClicked = clickCallback;
            this.isInputLockedCheck = isInputLockedCheck;
            isInteractable = !requiresAd || canWatchAd;
            currentAdBadgeLabel = requiresAd ? (canWatchAd ? "WATCH AD" : "AD UNAVAILABLE") : string.Empty;
            currentLevelBadgeLabel = levelBadge ?? string.Empty;

            if (!buttonChecked)
            {
                cachedButton = GetComponent<Button>();
                buttonChecked = true;
            }
            if (cachedButton != null)
            {
                cachedButton.interactable = isInteractable;
            }
            if (keyHintBadge != null)
            {
                keyHintBadge.SetAllowed(isInteractable);
            }

            SetDimmed(false);

            if (nameText != null) nameText.text = Loc.Name(data);
            currentReactionLine = string.Empty;
            if (descriptionText != null)
            {
                string desc = descriptionOverride ?? CardSelectionUI.FormatCardDescription(data, null, 0f);
                currentDescription = rarityBand ? HighlightNumbers(desc, ColorUtility.ToHtmlStringRGB(theme.levelUpNumber)) : desc;
                descriptionText.text = currentDescription;
            }
            if (elementBadge != null) ReactionHints.SetBadge(elementBadge, null);

            if (iconImage != null)
            {
                if (data.icon != null)
                {
                    iconImage.sprite = data.icon;
                    iconImage.gameObject.SetActive(true);
                }
                else
                {
                    iconImage.gameObject.SetActive(false);
                }
            }

            if (adBadgeObject != null)
            {
                adBadgeObject.SetActive(requiresAd);
            }
            if (adBadgeText != null && requiresAd)
            {
                adBadgeText.text = canWatchAd
                    ? Loc.Get("ui.card.ad_badge", "<sprite name=\"ad\"> AD")
                    : Loc.Get("ui.card.no_ad", "NO AD");
            }
            if (lockOverlay != null) lockOverlay.SetActive(requiresAd);

            bool hasLevelBadge = !string.IsNullOrEmpty(currentLevelBadgeLabel);
            // Sprint 13: with a category tag on the card, the badge only shows level progress ("Lv 2 → Lv 3").
            bool showLevelBadge = hasLevelBadge && (tagText == null || IsLevelProgressLabel(currentLevelBadgeLabel));
            if (levelBadgeObject != null)
            {
                levelBadgeObject.SetActive(showLevelBadge);
            }
            if (levelBadgeText != null && hasLevelBadge)
            {
                levelBadgeText.text = tagText != null
                    ? currentLevelBadgeLabel.Replace("->", "→")
                    : currentLevelBadgeLabel;
            }
            if (levelBadgeBg != null && hasLevelBadge && levelBadgeColor.HasValue)
            {
                levelBadgeBg.color = levelBadgeColor.Value;
            }

            if (tagText != null)
            {
                tagText.text = rarityBand ? FormatBandLabel(data) : FormatCardTag(data);
            }

            Color rarityColor = theme.GetRarityColor(data.rarity);
            if (!isInteractable) rarityColor = UiTheme.Shade(rarityColor, 0.5f);

            if (rarityBand)
            {
                ApplyPalette(theme, data);
                bool isNew = data is AbilityCardData || (data is WeaponUpgradeCardData && hasLevelBadge && !showLevelBadge);
                if (newTag != null) newTag.SetActive(isNew);
                if (newTagText != null && isNew) newTagText.text = Loc.Get("ui.card.new", "NEW!");
                SetLevelProgress(0, 0, 0);
            }
            else
            {
                if (frameImage != null)
                {
                    // Sprint 13 layout: rarity in the frame and glow, neutral card body.
                    frameImage.color = rarityColor;
                    if (bgImage != null) bgImage.color = isInteractable ? theme.surfaceRaised : theme.surfaceSunken;
                }
                else if (bgImage != null)
                {
                    // Legacy layout (no frame): tint the whole card.
                    bgImage.color = isInteractable ? rarityColor : UiTheme.WithAlpha(UiTheme.Shade(rarityColor, 0.9f), 0.7f);
                }
                if (glowImage != null) glowImage.color = UiTheme.WithAlpha(rarityColor, data.rarity >= CardRarity.Epic ? 0.55f : 0.28f);
                if (iconFrameImage != null) iconFrameImage.color = rarityColor;
                if (iconInnerImage != null) iconInnerImage.color = theme.surfaceSunken;
                if (tagBg != null) tagBg.color = UiTheme.WithAlpha(rarityColor, 0.25f);
                if (tagText != null) tagText.color = rarityColor;
            }

            shineActive = shine != null && data.rarity == CardRarity.Legendary && isInteractable;
            if (shine != null) shine.gameObject.SetActive(shineActive);
            shineTime = 0f;
            ApplyHeaderLayout();
        }

        /// <summary>
        /// Colours of the card by its rarity (author's mockup 16.12.2026): rim and glow, the body's gradient and stripes,
        /// the header strip, its tab and line, the icon frame, the key badge. A card behind an ad is dimmed.
        /// </summary>
        private void ApplyPalette(UiTheme theme, CardData data)
        {
            palette = theme.GetLevelUpCard(data.rarity);
            if (!isInteractable) palette = Dim(palette);
            hasPalette = true;
            LevelUpCardPalette p = palette;

            if (frameImage != null) frameImage.color = p.rim;
            if (glowImage != null) glowImage.color = p.glow;
            if (bgImage != null) bgImage.color = Color.white;
            if (bodyTint != null) bodyTint.Configure(p.bodyTop, p.bodyBottom);
            else if (bgImage != null) bgImage.color = p.bodyTop;
            SetColor(bodyStripes, p.bodyStripes);
            SetColor(tagBg, p.headerFill);
            SetColor(headerStripes, p.headerStripes);
            SetColor(headerLine, p.headerStripes); // the line looks like the stripes over the same strip
            SetColor(headerTab, p.tabFill);
            SetColor(headerTabRim, p.rim); // one rim colour for the card and its label tab
            if (tagText != null) tagText.color = p.tabText;
            if (levelBadgeBg != null) levelBadgeBg.color = Color.clear;
            if (levelBadgeText != null) levelBadgeText.color = p.levelText;
            SetColor(iconFrameImage, p.iconRim);
            SetColor(iconInnerImage, p.iconFill);
            SetColor(iconGlow, p.iconGlow);
            if (keyHintBadge != null) keyHintBadge.SetTint(p.badgeFill, p.badgeRim, theme.textPrimary);
            ApplyElementBadgeColors();
        }

        private static LevelUpCardPalette Dim(LevelUpCardPalette p)
        {
            p.rim = UiTheme.Shade(p.rim, 0.55f);
            p.glow = Color.clear;
            p.tabFill = UiTheme.Shade(p.tabFill, 0.55f);
            p.iconRim = UiTheme.Shade(p.iconRim, 0.55f);
            p.iconGlow = Color.clear;
            p.badgeRim = UiTheme.Shade(p.badgeRim, 0.55f);
            return p;
        }

        private static void SetColor(Graphic graphic, Color color)
        {
            if (graphic != null) graphic.color = color;
        }

        /// <summary>The element badge in the icon frame's corner: the card's badge colours, a rim like the key badge.</summary>
        private void ApplyElementBadgeColors()
        {
            if (!rarityBand || elementBadge == null) return;
            Transform disc = elementBadge.transform.parent;
            if (disc.TryGetComponent(out Image discImage)) discImage.color = palette.badgeFill;
            Transform rim = disc.Find("Rim");
            if (rim != null && rim.TryGetComponent(out Image rimImage)) rimImage.color = palette.badgeRim;
        }

        /// <summary>Restyles the round element badge as a rounded square with a rim (once, on creation).</summary>
        private static void StyleElementBadge(Image badge, UiTheme theme)
        {
            Transform disc = badge.transform.parent;
            if (disc.Find("Rim") != null || theme.levelUpSmallFaceSprite == null) return;
            if (disc.TryGetComponent(out Image discImage))
            {
                discImage.sprite = theme.levelUpSmallFaceSprite;
                discImage.type = Image.Type.Sliced;
                discImage.pixelsPerUnitMultiplier = theme.levelUpSpriteScale;
            }
            var rimGo = new GameObject("Rim", typeof(RectTransform));
            rimGo.layer = disc.gameObject.layer;
            var rect = (RectTransform)rimGo.transform;
            rect.SetParent(disc, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var rimImage = rimGo.AddComponent<Image>();
            rimImage.sprite = theme.levelUpSmallRimSprite;
            rimImage.type = Image.Type.Sliced;
            rimImage.pixelsPerUnitMultiplier = theme.levelUpSpriteScale;
            rimImage.raycastTarget = false;
        }

        /// <summary>
        /// The tab under the rarity label reaches from the card's left edge to just past the label's last letter, then
        /// leans away; it never runs under the level badge / NEW sticker on the right.
        /// </summary>
        private void FitHeaderTab(float occupiedRight)
        {
            if (headerTab == null || tagText == null) return;
            var tab = headerTab.rectTransform;
            var band = tab.parent as RectTransform;
            if (band == null) return;
            RectTransform label = tagText.rectTransform;
            float textRight = 0f;
            if (!string.IsNullOrEmpty(tagText.text))
            {
                tagText.ForceMeshUpdate();
                Bounds bounds = tagText.textBounds;
                textRight = label.offsetMin.x + (bounds.max.x - label.rect.xMin);
            }
            // The tab may grow up to the level badge or the NEW sticker (author 17.12.2026).
            float maxWidth = band.rect.width - (occupiedRight > 0f ? occupiedRight + BAND_LABEL_GAP : 0f);
            float width = Mathf.Clamp(textRight + TAB_TEXT_PAD + TAB_SLANT, TAB_MIN_WIDTH, Mathf.Max(TAB_MIN_WIDTH, maxWidth));
            // A label too long for one line has taken all the room: its tab does too, right up to the badge or sticker.
            if (tagText.textWrappingMode != TextWrappingModes.NoWrap) width = Mathf.Max(TAB_MIN_WIDTH, maxWidth);
            if (!Mathf.Approximately(tab.sizeDelta.x, width)) tab.sizeDelta = new Vector2(width, tab.sizeDelta.y);
        }

        /// <summary>Width of the label tab (tests).</summary>
        public float HeaderTabWidth => headerTab != null ? headerTab.rectTransform.sizeDelta.x : 0f;

        /// <summary>
        /// Plan 21.12: width at the right end of the rarity band covered by an overlay (the Banish button), measured from
        /// the card's right edge; 0 = nothing. The level badge and the NEW sticker step left of it, the rarity label
        /// gives them the room.
        /// </summary>
        public void SetHeaderRightReserve(float reserve)
        {
            reserve = Mathf.Max(0f, reserve);
            if (Mathf.Approximately(reserve, headerRightReserve)) return;
            headerRightReserve = reserve;
            ApplyHeaderLayout();
        }

        /// <summary>True when the rarity label wraps to a second line because one line does not fit at the text floor.</summary>
        public bool IsBandLabelWrapped => tagText != null && tagText.textWrappingMode != TextWrappingModes.NoWrap;

        private void ApplyHeaderLayout()
        {
            if (!rarityBand) return;
            // How far from the card's right edge the visible badge content reaches; the label box ends before it.
            float occupied = 0f;
            if (levelBadgeObject != null && levelBadgeObject.activeSelf)
            {
                var badge = (RectTransform)levelBadgeObject.transform;
                CardHeaderFit.KeepClearOfRight(badge, headerRightReserve);
                occupied = Mathf.Max(occupied, CardHeaderFit.LeftEdgeFromRight(badge, levelBadgeText));
            }
            if (newTag != null && newTag.activeSelf)
            {
                var sticker = (RectTransform)newTag.transform;
                // The sticker may tuck its padded end under the button (it sits beneath it); its word stays clear.
                float padding = newTagText != null ? CardHeaderFit.RightPadding(newTagText.rectTransform) : 0f;
                CardHeaderFit.KeepClearOfRight(sticker, headerRightReserve - padding);
                // The sticker sits on the card, the label and its tab in the strip inside the card's rim: measure from
                // the strip's right end.
                occupied = Mathf.Max(occupied, CardHeaderFit.LeftEdgeFromRight(sticker) - BandRightInset());
            }
            if (tagText != null)
            {
                // The label box reaches the strip's right end; it ends before the badge or the sticker and leaves the tab
                // room for its padding and slant, so the tab can grow right up to them.
                float authoredInset = -tagText.rectTransform.offsetMax.x;
                float reach = (occupied > 0f ? occupied + BAND_LABEL_GAP : 0f) + TAB_TEXT_PAD + TAB_SLANT;
                float extra = Mathf.Max(0f, reach - authoredInset);
                Vector4 margin = tagText.margin;
                if (!Mathf.Approximately(margin.z, extra))
                {
                    margin.z = extra;
                    tagText.margin = margin;
                }
            }
            headerOccupiedRight = occupied;
            FitBandLabel();
        }

        /// <summary>
        /// One line while it fits at the text floor, otherwise two lines at the floor or above — never an ellipsis or a
        /// size below <see cref="UiTheme.minTextSize"/> (long Russian / Ukrainian rarity labels).
        /// </summary>
        private void FitBandLabel()
        {
            bandFitDirty = false;
            if (tagText == null) return;
            UiTheme theme = UiTheme.Current;
            float floor = theme != null ? theme.minTextSize : tagText.fontSizeMin;
            TextWrappingModes mode = CardHeaderFit.NeedsSecondLine(tagText, floor)
                ? TextWrappingModes.Normal
                : TextWrappingModes.NoWrap;
            if (tagText.textWrappingMode != mode) tagText.textWrappingMode = mode;
            FitHeaderTab(headerOccupiedRight);
        }

        /// <summary>How far the strip holding the label ends short of the card's right edge (the card's rim).</summary>
        private float BandRightInset()
        {
            if (tagText == null || !(tagText.rectTransform.parent is RectTransform band) || band == transform) return 0f;
            return Mathf.Approximately(band.anchorMax.x, 1f) ? Mathf.Max(0f, -band.offsetMax.x) : 0f;
        }

        private void OnRectTransformDimensionsChange()
        {
            // The card may get its final width from the layout after Setup (first LevelUp, rotation): fit again then.
            // Not inside the layout pass itself: the label's wrapping change would ask for another layout rebuild.
            if (rarityBand && tagText != null) bandFitDirty = true;
        }

        private void OnEnable()
        {
            // Setup may run while the panel is hidden: the badge and sticker get their layout mode's place only when
            // they are enabled, so measure the header again once the card shows.
            if (rarityBand && tagText != null) bandFitDirty = true;
        }

        private void LateUpdate()
        {
            if (bandFitDirty) ApplyHeaderLayout();
        }

        /// <summary>The "Reactions: …" line under the description, empty when the card has none (21.7e).</summary>
        public string ReactionLine => currentReactionLine;

        /// <summary>The element badge on the card icon; null until a card with an element was shown.</summary>
        public Image ElementBadge => elementBadge;

        /// <summary>
        /// Sprint 21.7e: element badge in the corner of the icon (any card of an active ability) and the reactions
        /// line under the description (<paramref name="reactionLine"/>, new ability cards). Call after
        /// <see cref="Setup"/>.
        /// </summary>
        public void ShowElement(ProjectB.Abilities.AbilityData ability, string reactionLine)
        {
            if (ReactionHints.HasElement(ability))
            {
                RectTransform host = iconFrameImage != null ? iconFrameImage.rectTransform
                    : iconImage != null ? iconImage.rectTransform.parent as RectTransform : null;
                if (host != null && elementBadge == null)
                {
                    // Mockup 16.12.2026: a rounded square about a quarter of the frame, on its bottom-right corner.
                    float size = rarityBand ? Mathf.Clamp(host.rect.height * 0.27f, 36f, 48f) : Mathf.Clamp(host.rect.height * 0.36f, 30f, 52f);
                    float offset = rarityBand ? size * 0.12f : size * 0.22f;
                    ReactionHints.EnsureBadge(host, ref elementBadge, size, new Vector2(1f, 0f), new Vector2(offset, -offset));
                    if (rarityBand && elementBadge != null) StyleElementBadge(elementBadge, UiTheme.Current);
                }
            }
            if (elementBadge != null) ReactionHints.SetBadge(elementBadge, ability, dimmed: !isInteractable);
            ApplyElementBadgeColors();

            currentReactionLine = reactionLine ?? string.Empty;
            if (descriptionText == null) return;
            descriptionText.text = string.IsNullOrEmpty(currentReactionLine)
                ? currentDescription
                : currentDescription + "\n" + currentReactionLine;
        }

        public static bool IsLevelProgressLabel(string label)
        {
            return !string.IsNullOrEmpty(label)
                && (label.StartsWith("Lv", StringComparison.Ordinal)
                    || label.IndexOf("->", StringComparison.Ordinal) >= 0
                    || label.IndexOf('→') >= 0);
        }

        /// <summary>
        /// Category chip shown on the card. Ability cards name only the slot (ACTIVE / PASSIVE): the NEW! badge
        /// already says the ability is new (author 17.12.2026).
        /// </summary>
        public static string FormatCardTag(CardData card)
        {
            switch (card)
            {
                case AbilityCardData abilityCard:
                    return abilityCard.abilityData != null && abilityCard.abilityData.type == ProjectB.Abilities.AbilityType.Passive
                        ? Loc.Get("ui.card.passive", "PASSIVE")
                        : Loc.Get("ui.card.active", "ACTIVE");
                case AbilityModifierCardData:
                    return Loc.Get("ui.card.upgrade", "UPGRADE");
                case WeaponUpgradeCardData:
                    return Loc.Get("ui.card.weapon", "WEAPON");
                case StatUpgradeCardData:
                    return Loc.Get("ui.card.stat", "STAT");
                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// Level pips in the rarity band: <paramref name="current"/> filled, the pip the card grants highlighted, the
        /// rest empty. Hidden when <paramref name="cap"/> is 0 (stat / weapon cards) or exceeds the pip count
        /// (Path of Mastery caps 20 / 50 — the "Lv a → b" label carries the progress then).
        /// </summary>
        public void SetLevelProgress(int current, int next, int cap)
        {
            if (levelPips == null) return;
            UiTheme theme = UiTheme.Current;
            bool show = rarityBand && cap > 0 && cap <= levelPips.Length;
            if (!hasPalette) palette = theme.levelUpCommon;
            float pipW = cap > 5 ? PIP_SMALL_WIDTH : PIP_WIDTH;
            float pipH = cap > 5 ? PIP_SMALL_HEIGHT : PIP_HEIGHT;
            for (int i = 0; i < levelPips.Length; i++)
            {
                Image pip = levelPips[i];
                if (pip == null) continue;
                bool visible = show && i < cap;
                pip.gameObject.SetActive(visible);
                if (!visible) continue;
                pip.rectTransform.sizeDelta = new Vector2(pipW, pipH);
                Image rim = levelPipRims != null && i < levelPipRims.Length ? levelPipRims[i] : null;
                // Owned levels in the card's light colour, the level this card grants bright white (slightly taller),
                // future levels dark with a rim (author's mockup 16.12.2026).
                if (i < current)
                {
                    pip.color = palette.pipOwned;
                    SetColor(rim, UiTheme.Shade(palette.pipOwned, 0.6f));
                    pip.rectTransform.localScale = Vector3.one;
                }
                else if (i < next)
                {
                    pip.color = theme.white;
                    SetColor(rim, Color.Lerp(theme.white, palette.iconRim, 0.35f));
                    pip.rectTransform.localScale = new Vector3(1.06f, 1.12f, 1f);
                }
                else
                {
                    pip.color = palette.pipEmptyFill;
                    SetColor(rim, palette.pipEmptyRim);
                    pip.rectTransform.localScale = Vector3.one;
                }
            }

            if (activePipGlow != null)
            {
                int grantedIdx = next - 1;
                bool showGlow = show && next > current && grantedIdx >= 0 && grantedIdx < cap;
                activePipGlow.gameObject.SetActive(showGlow);
                if (showGlow)
                {
                    const float spacing = 10f;
                    float cx = grantedIdx * (pipW + spacing) + pipW * 0.5f;
                    activePipGlow.rectTransform.anchoredPosition = new Vector2(cx, -pipH * 0.5f);
                }
            }
        }

        /// <summary>Level pips: wide for a cap of 5, small rounded squares for more (author's mockup 16.12.2026).</summary>
        public const float PIP_WIDTH = 50f;
        public const float PIP_HEIGHT = 22f;
        public const float PIP_SMALL_WIDTH = 28f;
        public const float PIP_SMALL_HEIGHT = 22f;

        public int VisibleLevelPips
        {
            get
            {
                int count = 0;
                if (levelPips == null) return 0;
                for (int i = 0; i < levelPips.Length; i++)
                {
                    if (levelPips[i] != null && levelPips[i].gameObject.activeSelf) count++;
                }
                return count;
            }
        }

        /// <summary>Band label: "RARE · UPGRADE".</summary>
        public static string FormatBandLabel(CardData card)
        {
            int r = Mathf.Clamp((int)card.rarity, 0, RarityKeys.Length - 1);
            string rarity = Loc.Get(RarityKeys[r], RarityFallbacks[r]).ToUpperInvariant();
            string category = FormatCardTag(card);
            return string.IsNullOrEmpty(category) ? rarity : rarity + " · " + category;
        }

        /// <summary>
        /// Wraps numeric tokens (<c>+12%</c>, <c>0.5</c>, <c>×2</c>, <c>-10%</c>) outside rich-text tags in
        /// <c>&lt;color=#hex&gt;</c> so the effect of a card reads at a glance. Runs once per shown card, not per frame.
        /// </summary>
        public static string HighlightNumbers(string text, string hexColor)
        {
            if (string.IsNullOrEmpty(text)) return text;
            StringBuilder sb = HighlightBuilder;
            sb.Clear();
            int i = 0;
            int n = text.Length;
            bool inTag = false;
            while (i < n)
            {
                char c = text[i];
                if (inTag)
                {
                    sb.Append(c);
                    if (c == '>') inTag = false;
                    i++;
                    continue;
                }
                if (c == '<')
                {
                    inTag = true;
                    sb.Append(c);
                    i++;
                    continue;
                }

                // A number (optionally signed or "×"-prefixed) only counts when not glued to a word: "x2" yes, "box2" / "Lv2" no.
                bool gluedToWord = i > 0 && char.IsLetterOrDigit(text[i - 1]);
                bool signed = (c == '+' || c == '-' || c == '−' || c == '×' || c == 'x') && i + 1 < n && char.IsDigit(text[i + 1]);
                if (!gluedToWord && (signed || char.IsDigit(c)))
                {
                    int start = i;
                    int j = signed ? i + 1 : i;
                    while (j < n && char.IsDigit(text[j])) j++;
                    if (j + 1 < n && (text[j] == '.' || text[j] == ',') && char.IsDigit(text[j + 1]))
                    {
                        j++;
                        while (j < n && char.IsDigit(text[j])) j++;
                    }
                    if (j < n && (text[j] == '%' || text[j] == '×' || text[j] == 'x')) j++;
                    sb.Append("<color=#").Append(hexColor).Append('>').Append(text, start, j - start).Append("</color>");
                    i = j;
                    continue;
                }

                sb.Append(c);
                i++;
            }
            return sb.ToString();
        }

        public void SetDimmed(bool dimmed)
        {
            if (canvasGroup != null) canvasGroup.alpha = dimmed ? 0.3f : 1f;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            Activate();
        }

        public void OnSubmit(BaseEventData eventData)
        {
            Activate();
        }

        public void Activate()
        {
            if (isInputLockedCheck != null && isInputLockedCheck()) return;
            if (!isInteractable)
            {
                UiAudio.Error();
                UiTween.Shake(transform as RectTransform);
                return;
            }
            onCardClicked?.Invoke(currentData);
        }

        private void Update()
        {
            if (!shineActive || shine == null) return;
            shineTime += Time.unscaledDeltaTime;
            var parentRect = shine.parent as RectTransform;
            float width = parentRect != null ? parentRect.rect.width : 600f;
            float t = Mathf.Repeat(shineTime / 2.2f, 1f);
            float x = Mathf.Lerp(-width * 0.7f, width * 0.7f, Mathf.Clamp01(t * 1.6f));
            shine.anchoredPosition = new Vector2(x, 0f);
        }
    }
}

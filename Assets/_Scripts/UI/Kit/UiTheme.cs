using System;
using UnityEngine;
using TMPro;
using ProjectB.LevelUp;

namespace ProjectB.UI
{
    /// <summary>Semantic colour tokens of <see cref="UiTheme"/>. Components bind to a token instead of a literal colour.</summary>
    public enum UiColor
    {
        Background = 0,
        Surface = 1,
        SurfaceRaised = 2,
        Outline = 3,
        TextPrimary = 4,
        TextSecondary = 5,
        TextDisabled = 6,
        Accent = 7,
        Success = 8,
        Danger = 9,
        Warning = 10,
        Gold = 11,
        Shard = 12,
        Ad = 13,
        Overlay = 14,
        RarityCommon = 15,
        RarityRare = 16,
        RarityEpic = 17,
        RarityLegendary = 18,
        ActiveSlot = 19,
        PassiveSlot = 20,
        HpFill = 21,
        XpFill = 22,
        Ghost = 23,
        SurfaceSunken = 24,
        White = 25,
        TextDark = 26,
        BadgeTimeText = 27,
        BadgeGoldText = 28,
        StatRowKills = 29,
        StatRowLevel = 30,
        StatRowCombo = 31,
        StatRowCoins = 32,
        StatRowShards = 33,
        StatRowAchievement = 34,
        BreakdownRimLight = 35,
        BreakdownRimDark = 36,
        ShareBarDark = 37,
        ShareBarLight = 38,
        ShareBarRim = 39,
        GoldButtonText = 45,
        LevelUpPillFill = 46,
        LevelUpPillRim = 47,
        LevelUpTitleOutline = 48,
        LevelUpFreeRim = 49,
        LevelUpFreeText = 50,
        LevelUpNewRim = 51
    }

    /// <summary>
    /// Typographic scale (sizes at the 1080×1920 reference resolution). Weights: Display / H1 / Number — Russo One with
    /// the Title / Number presets; H2 and Button — Rubik Bold; Body / Caption / Micro — Rubik Medium. Material weights
    /// (dilate, shadow; no outlines) live in one place — <c>UiFontBuilder.TextWeightSpec</c>.
    /// </summary>
    public enum UiTextStyle
    {
        Display = 0,
        H1 = 1,
        H2 = 2,
        Body = 3,
        Caption = 4,
        Number = 5,
        Button = 6,
        Micro = 7
    }

    public enum ButtonStyle
    {
        Primary = 0,
        Secondary = 1,
        Danger = 2,
        Ad = 3,
        Icon = 4,
        Success = 5,
        Accent = 6
    }

    /// <summary>
    /// How a <see cref="ThemedButton"/> draws its face. <see cref="Gradient"/> — the flat face, rim and glow of the
    /// author's mockup (16.12.2026, <see cref="GradientButtonSkin"/>); <see cref="Toy"/> — the kit sprite with a 3D lip
    /// and its shader. A button's <see cref="Default"/> takes <see cref="UiTheme.defaultButtonLook"/>.
    /// </summary>
    public enum ButtonLook
    {
        Default = 0,
        Gradient = 1,
        Toy = 2
    }

    /// <summary>Which 9-slice / icon sprite of the kit a component wants.</summary>
    public enum UiSprite
    {
        None = 0,
        Panel = 1,
        Card = 2,
        Row = 3,
        Button = 4,
        ButtonPressed = 5,
        Pill = 6,
        Circle = 7,
        SlotFrame = 8,
        BarFrame = 9,
        BarFill = 10,
        Solid = 11,
        Glow = 12,
        Outline = 13,
        Knob = 14,
        RingThin = 15,
        Vignette = 16,
        Starfield = 17,
        Squircle = 18,
        SlotDashed = 19,
        CardHeader = 20,
        Shine = 21,
        RibbonTail = 22,
        MenuBg = 23,
        Pip = 24,
        LevelRibbon = 25,
        Disc = 26,
        HpFrame = 27,
        HpFill = 28,
        BossHpFrame = 29,
        BossHpFill = 30,
        TrackFrame = 31,
        BossBadge = 32,
        BossPing = 33,
        Twinkle = 34,
        TrackFill = 35,
        TimePill = 36,
        BestPill = 37,
        TipOrnament = 38,
        Info = 39,
        BestShine = 40,
        Stopwatch = 41,
        BadgeStar = 42,
        BestGlow = 43,
        BestRimLight = 44,
        StatsPanel = 45,
        StatsBandMask = 46,
        Stripes = 47,
        StatsTab = 48,
        StatRow = 49,
        Medal = 50,
        BreakdownPanel = 51,
        BreakdownRim = 52,
        Halftone = 53,
        ShareBar = 54,
        ShareBarRim = 55,
        ShareBarGlow = 56,
        GradientButtonFace = 57,
        GradientButtonRim = 58,
        GradientButtonGlow = 59,
        RestartIcon = 60,
        GradientButtonCircleFace = 61,
        GradientButtonCircleRim = 62,
        LevelUpFace = 63,
        LevelUpRim = 64,
        LevelUpSparkle = 65,
        LevelUpBanner = 66,
        LevelUpBannerWing = 67
    }

    [Serializable]
    public struct ButtonStyleColors
    {
        public UiColor face;
        public UiColor label;
    }

    /// <summary>
    /// Colours of a <see cref="ButtonStyle"/> in the gradient look (<see cref="GradientButtonSkin"/>, author's mockup
    /// 16.12.2026): face and rim run top to bottom, the rim a couple of tones lighter than the face; the glow colour
    /// carries its own alpha (0 — no glow).
    /// </summary>
    [Serializable]
    public struct GradientButtonColors
    {
        public Color faceTop;
        public Color faceBottom;
        public Color rimTop;
        public Color rimBottom;
        public Color glow;
        public UiColor label;

        public GradientButtonColors(int faceTop, int faceBottom, int rimTop, int rimBottom, UiColor label,
            int glow = 0, float glowAlpha = 0f)
        {
            this.faceTop = UiTheme.Hex(faceTop);
            this.faceBottom = UiTheme.Hex(faceBottom);
            this.rimTop = UiTheme.Hex(rimTop);
            this.rimBottom = UiTheme.Hex(rimBottom);
            this.glow = UiTheme.Hex(glow, glowAlpha);
            this.label = label;
        }

        public bool HasGlow => glow.a > 0f;
    }

    /// <summary>
    /// Colours of one rarity's LevelUp card by the author's mockup (16.12.2026): rim, body gradient, header strip and its
    /// label tab, icon frame, the key / element badges and the level pips. <c>CardUI</c> tints the white
    /// <c>kit_lu_*</c> sprites with them.
    /// </summary>
    [Serializable]
    public struct LevelUpCardPalette
    {
        [Tooltip("The card's rim; the soft glow round the card takes glow.")]
        public Color rim;
        public Color glow;
        public Color bodyTop;
        public Color bodyBottom;
        [Tooltip("Wide diagonal stripes over the body (alpha = strength; 0 — none).")]
        public Color bodyStripes;
        public Color headerFill;
        [Tooltip("Thin diagonal stripes over the header strip (alpha = strength); the strip's bottom line takes the same "
                 + "colour, and the label tab's rim takes the card's rim (author 17.12.2026).")]
        public Color headerStripes;
        public Color tabFill;
        public Color tabText;
        [Tooltip("The \"Lv a → b\" text in the header strip.")]
        public Color levelText;
        public Color iconRim;
        public Color iconFill;
        [Tooltip("Soft glow round the icon frame (alpha = strength).")]
        public Color iconGlow;
        public Color badgeFill;
        public Color badgeRim;
        [Tooltip("Levels the ability already has.")]
        public Color pipOwned;
        public Color pipEmptyFill;
        public Color pipEmptyRim;

        public static LevelUpCardPalette Build(int rim, int glow, float glowAlpha, int bodyTop, int bodyBottom, float bodyStripes,
            int headerFill, float headerStripes, int tabFill, int tabText, int levelText,
            int iconRim, int iconFill, float iconGlow, int badgeFill, int badgeRim, int pipOwned, int pipEmptyFill,
            int pipEmptyRim)
        {
            return new LevelUpCardPalette
            {
                rim = UiTheme.Hex(rim), glow = UiTheme.Hex(glow, glowAlpha),
                bodyTop = UiTheme.Hex(bodyTop), bodyBottom = UiTheme.Hex(bodyBottom),
                // Stripes in the rim's colour: a white overlay on a dark face reads far too bright in linear space.
                bodyStripes = UiTheme.Hex(rim, bodyStripes),
                headerFill = UiTheme.Hex(headerFill), headerStripes = UiTheme.Hex(rim, headerStripes),
                tabFill = UiTheme.Hex(tabFill),
                tabText = UiTheme.Hex(tabText), levelText = UiTheme.Hex(levelText),
                iconRim = UiTheme.Hex(iconRim), iconFill = UiTheme.Hex(iconFill), iconGlow = UiTheme.Hex(iconRim, iconGlow),
                badgeFill = UiTheme.Hex(badgeFill), badgeRim = UiTheme.Hex(badgeRim),
                pipOwned = UiTheme.Hex(pipOwned), pipEmptyFill = UiTheme.Hex(pipEmptyFill), pipEmptyRim = UiTheme.Hex(pipEmptyRim)
            };
        }
    }

    /// <summary>
    /// Size token of a <see cref="ThemedButton"/>: height + label size from <see cref="UiTheme"/>. Buttons in one stack or
    /// row share one token, so they never drift apart. <see cref="Custom"/> keeps the hand-set size (hub tiles, icons).
    /// </summary>
    public enum UiButtonSize
    {
        Custom = 0,
        Small = 1,
        Medium = 2,
        Large = 3
    }

    [Serializable]
    public struct ButtonSizeSpec
    {
        [Tooltip("Button height, canvas units (reference short side 1080).")]
        public float height;
        [Tooltip("Label font size, canvas units.")]
        public float labelSize;
        [Tooltip("Icon size next to the label, canvas units.")]
        public float iconSize;
    }

    /// <summary>
    /// Single source of truth for the UI look (Sprint 13.1): palette, rarity colours, typography, spacing, durations,
    /// kit sprites and icons. Lives at <c>Resources/UiTheme.asset</c>; every UI script reads colours from here
    /// (no new <c>new Color(...)</c> literals in UI code). Generated and wired by <c>ProjectB/UI/Apply Theme</c>.
    /// </summary>
    [CreateAssetMenu(fileName = "UiTheme", menuName = "ProjectB/UI/Ui Theme")]
    public class UiTheme : ScriptableObject
    {
        public const string RESOURCE_PATH = "UiTheme";

        [Header("Palette — night surfaces")]
        public Color background = Hex(0x13122E);
        public Color surface = Hex(0x2B2A60);
        public Color surfaceRaised = Hex(0x3A397A);
        public Color surfaceSunken = Hex(0x161538);
        public Color outline = Hex(0x52509A);
        public Color overlay = new Color(0.03f, 0.03f, 0.08f, 0.80f);

        [Header("Palette — text")]
        public Color textPrimary = Hex(0xF4F1FF);
        public Color textSecondary = Hex(0xA9A6D6);
        public Color textDisabled = Hex(0x625F8E);
        public Color textDark = Hex(0x1F1606);

        [Header("Palette — accents")]
        public Color accent = Hex(0x7C5CFF);
        public Color success = Hex(0x2EB86B);
        public Color danger = Hex(0xE84563);
        public Color warning = Hex(0xFFA23A);
        public Color gold = Hex(0xFFCB32);
        public Color shard = Hex(0x3FE0D0);
        public Color ad = Hex(0x2B9EF5);
        public Color white = Color.white;

        [Header("Rarity (cards, HUD slots, collection, constellation)")]
        public Color rarityCommon = Hex(0xB9C2D0);
        public Color rarityRare = Hex(0x3D9BFF);
        public Color rarityEpic = Hex(0xB65CFF);
        public Color rarityLegendary = Hex(0xFFCB32);

        [Header("LevelUp screen (author's mockup 16.12.2026)")]
        public LevelUpCardPalette levelUpCommon = DefaultLevelUpCard(CardRarity.Common);
        public LevelUpCardPalette levelUpRare = DefaultLevelUpCard(CardRarity.Rare);
        public LevelUpCardPalette levelUpEpic = DefaultLevelUpCard(CardRarity.Epic);
        public LevelUpCardPalette levelUpLegendary = DefaultLevelUpCard(CardRarity.Legendary);
        [Tooltip("Numbers in a card's description.")]
        public Color levelUpNumber = Hex(0xF2C96A);
        [Tooltip("The LEVEL UP! letters: gold, lighter at the top; their brown outline is levelUpTitleOutline (BannerTitle material).")]
        public Color levelUpTitleTop = Hex(0xFFE58A);
        public Color levelUpTitleBottom = Hex(0xF5AA36);
        public Color levelUpTitleOutline = Hex(0x5A2E0C);
        [Tooltip("Dark pills of the screen: the subtitle, the auto-pick toggle, the build strip.")]
        public Color levelUpPillFill = Hex(0x23263D);
        public Color levelUpPillRim = Hex(0x4C5075);
        [Tooltip("The reroll button's FREE pill: green, lighter at the top, a darker rim, dark text.")]
        public Color levelUpFreeTop = Hex(0x8BE85E);
        public Color levelUpFreeBottom = Hex(0x52C241);
        public Color levelUpFreeRim = Hex(0x2F8A1F);
        public Color levelUpFreeText = Hex(0x164A0C);
        [Tooltip("Rim of the red NEW! capsule on LevelUp cards (author 17.12.2026).")]
        public Color levelUpNewRim = Hex(0xEE788D);
        [Tooltip("Key badge on the gold reroll button.")]
        public Color levelUpRerollKeyFill = Hex(0x845716);
        public Color levelUpRerollKeyRim = Hex(0x6B4310);
        public Color levelUpRerollKeyText = Hex(0xFCE9B4);

        [Header("Gameplay HUD")]
        public Color activeSlot = Hex(0xFF9640);
        public Color passiveSlot = Hex(0x3CC8E0);
        public Color hpFill = Hex(0xFF4F78);
        public Color xpFill = Hex(0x6EE042);
        public Color ghost = Hex(0xFFE3A3);
        [Tooltip("Overdrive tiers: Lv 10 (gold), Lv 20 (glow), Lv 30+ (iridescent base).")]
        public Color overdriveTier1 = Hex(0xFFCB32);
        public Color overdriveTier2 = Hex(0x5CF4FF);
        public Color overdriveTier3 = Hex(0xFF6AE6);

        [Header("Game Over run time badge (author's colours 16.12.2026)")]
        [Tooltip("Text and stopwatch on the dark time pill.")]
        public Color badgeTimeText = Hex(0xF3CB85);
        [Tooltip("Text on the gold NEW BEST pill.")]
        public Color badgeGoldText = Hex(0x75480F);

        [Header("Game Over run stats rows (author's mockup 16.12.2026): rim colour; the fill is 0.72 of it")]
        public Color statRowKills = Hex(0x4B4A73);
        public Color statRowLevel = Hex(0x405574);
        public Color statRowCombo = Hex(0x583E4C);
        public Color statRowCoins = Hex(0x6F6452);
        public Color statRowShards = Hex(0x3C6670);
        [Tooltip("Rows of the achievements unlocked this run, at the bottom of the RUN STATS panel.")]
        public Color statRowAchievement = Hex(0x56487E);

        [Header("Game Over damage breakdown (author's colours 16.12.2026)")]
        [Tooltip("Panel rim, corner to corner: top-left and bottom-right.")]
        public Color breakdownRimLight = Hex(0x7F6F5A);
        [Tooltip("Panel rim, corner to corner: top-right and bottom-left.")]
        public Color breakdownRimDark = Hex(0x504A5F);
        [Tooltip("Share bar fill, left (dark) to right (light).")]
        public Color shareBarDark = Hex(0xD28C31);
        public Color shareBarLight = Hex(0xFCE37D);
        [Tooltip("Rim round the share bar's fill.")]
        public Color shareBarRim = Hex(0xFCE37D);

        [Tooltip("Dark brown label of the gold gradient button (author's mockup 16.12.2026).")]
        public Color goldButtonText = Hex(0x543205);

        [Header("Constellation branches (Sprint 21.6)")]
        public Color branchAttack = Hex(0xFF8A4C);
        public Color branchDefense = Hex(0x4FD1C5);
        public Color branchLoot = Hex(0xF5C542);
        public Color branchAbilities = Hex(0xA78BFA);

        [Header("Buttons")]
        [Tooltip("Primary = the one main action of a screen (START, CLAIM, RESUME): warm gold face, dark label.")]
        public ButtonStyleColors primaryButton = new ButtonStyleColors { face = UiColor.Gold, label = UiColor.TextDark };
        public ButtonStyleColors secondaryButton = new ButtonStyleColors { face = UiColor.SurfaceRaised, label = UiColor.TextPrimary };
        public ButtonStyleColors dangerButton = new ButtonStyleColors { face = UiColor.Danger, label = UiColor.White };
        public ButtonStyleColors adButton = new ButtonStyleColors { face = UiColor.Ad, label = UiColor.White };
        public ButtonStyleColors iconButton = new ButtonStyleColors { face = UiColor.SurfaceRaised, label = UiColor.TextPrimary };
        [Tooltip("Success = an affordable coin purchase (upgrade buy, coin unlock). Unaffordable buys switch to Secondary.")]
        public ButtonStyleColors successButton = new ButtonStyleColors { face = UiColor.Success, label = UiColor.White };
        [Tooltip("Accent = active segmented toggle selection (language, damage numbers, shake, menu bg).")]
        public ButtonStyleColors accentButton = new ButtonStyleColors { face = UiColor.Accent, label = UiColor.White };

        [Header("Button look (author's mockup 16.12.2026)")]
        [Tooltip("Look of every ThemedButton left at ButtonLook.Default. Toy brings the old 3D-lip buttons back everywhere; a button can override it.")]
        public ButtonLook defaultButtonLook = ButtonLook.Gradient;
        [Tooltip("Gradient look colours per style, each in the tone of the style's toy face. Primary — the author's gold.")]
        public GradientButtonColors primaryGradientButton = DefaultGradientButton(ButtonStyle.Primary);
        public GradientButtonColors secondaryGradientButton = DefaultGradientButton(ButtonStyle.Secondary);
        public GradientButtonColors dangerGradientButton = DefaultGradientButton(ButtonStyle.Danger);
        public GradientButtonColors adGradientButton = DefaultGradientButton(ButtonStyle.Ad);
        public GradientButtonColors iconGradientButton = DefaultGradientButton(ButtonStyle.Icon);
        public GradientButtonColors successGradientButton = DefaultGradientButton(ButtonStyle.Success);
        public GradientButtonColors accentGradientButton = DefaultGradientButton(ButtonStyle.Accent);
        [Range(0.8f, 1f)] public float pressScale = 0.94f;
        public Color disabledTint = new Color(0.55f, 0.55f, 0.62f, 0.85f);
        public Color hoverTint = new Color(0.94f, 0.95f, 1f, 1f);
        public Color pressedTint = new Color(0.82f, 0.82f, 0.86f, 1f);
        [Tooltip("Keyboard / gamepad focus ring (shown only for :focus-visible, never on mouse hover).")]
        public Color focusRing = new Color(1f, 1f, 1f, 0.7f);

        [Header("Button sizes (UiButtonSize tokens)")]
        [Tooltip("Segmented toggles, Back, compact dialog actions.")]
        public ButtonSizeSpec buttonSmall = new ButtonSizeSpec { height = 96f, labelSize = 32f, iconSize = 40f };
        [Tooltip("Dialog actions (confirm / cancel), secondary rows.")]
        public ButtonSizeSpec buttonMedium = new ButtonSizeSpec { height = 112f, labelSize = 36f, iconSize = 46f };
        [Tooltip("Main modal stacks (Pause: Resume / Settings / Quit).")]
        public ButtonSizeSpec buttonLarge = new ButtonSizeSpec { height = 136f, labelSize = 40f, iconSize = 52f };

        [Header("Typography (reference 1080×1920)")]
        public TMP_FontAsset displayFont;
        public TMP_FontAsset bodyFont;
        public TMP_FontAsset bodyBoldFont;
        public Material titleMaterial;
        public Material numberMaterial;
        public Material bodyMaterial;
        public Material cardTitleMaterial;
        public Material heavyFlatMaterial;
        [Tooltip("Russo One with a black outline, thicker at the bottom: the boss's name over its HP bar (author 16.12.2026). ThemedText.outlined picks it.")]
        public Material outlinedTitleMaterial;
        public float displaySize = 96f;
        public float h1Size = 64f;
        public float h2Size = 44f;
        public float bodySize = 32f;
        public float captionSize = 24f;
        public float numberSize = 40f;
        public float buttonSize = 40f;
        public float microSize = 24f;
        /// <summary>
        /// Smallest screen text in reference units. The landscape canvas is 1920×1080 matched by the short side, so the
        /// 800×450 CrazyGames iframe draws it at ×0.417: 24 units = 10 physical px, the portal's QA bar at DPR 1.
        /// <see cref="ThemedText"/> never renders below it; code-built texts use <see cref="ReadableSize"/>.
        /// </summary>
        [Tooltip("Smallest screen text (reference units). 24 = 10 px in the 800×450 iframe.")]
        public float minTextSize = 24f;

        [Header("Spacing & shape")]
        public float gridUnit = 8f;
        public float cornerRadius = 24f;
        [Min(48f)] public float minTouchSize = 120f;

        [Header("Motion (unscaled time)")]
        public float durationFast = 0.12f;
        public float durationNormal = 0.2f;
        public float durationSlow = 0.35f;
        public float staggerDelay = 0.06f;

        [Header("Kit sprites (9-slice, white, tinted at runtime)")]
        public Sprite panelSprite;
        public Sprite cardSprite;
        public Sprite rowSprite;
        public Sprite buttonSprite;
        public Sprite buttonPressedSprite;
        public Sprite pillSprite;
        public Sprite circleSprite;
        public Sprite slotFrameSprite;
        public Sprite barFrameSprite;
        public Sprite barFillSprite;
        [Tooltip("Bar to the boss (kit_track_frame): black outline around a dark two-shade track with round ends, like the boss HP bar's track; colours baked, 9-sliced.")]
        public Sprite trackFrameSprite;
        [Tooltip("Fill of the bar to the boss (kit_track_fill): the track's rounded shape inside the outline, tinted; 9-sliced and grown by width.")]
        public Sprite trackFillSprite;
        public Sprite solidSprite;
        public Sprite glowSprite;
        public Sprite outlineSprite;
        public Sprite knobSprite;
        public Sprite ringThinSprite;
        public Sprite vignetteSprite;
        public Sprite starfieldSprite;
        public Sprite squircleSprite;
        public Sprite slotDashedSprite;
        public Sprite cardHeaderSprite;
        public Sprite shineSprite;
        public Sprite ribbonTailSprite;
        public Sprite menuBgSprite;
        public Sprite pipSprite;
        public Sprite discSprite;
        [Tooltip("Frame of the HP bar under the hero (kit_hp_frame), drawn at the bar's size: small rounded corners.")]
        public Sprite hpFrameSprite;
        [Tooltip("Fill of the HP bar under the hero (kit_hp_fill): the frame's track, cropped by HP.")]
        public Sprite hpFillSprite;
        [Tooltip("Steel frame of the boss HP bar at the top of the screen (kit_boss_frame): pointed ends, dark track, 9-sliced.")]
        public Sprite bossHpFrameSprite;
        [Tooltip("Fill of the boss HP bar for mini-bosses and bosses without their own fill (kit_boss_fill). Map bosses take BossData.hpBarFill.")]
        public Sprite bossHpFillSprite;
        [Tooltip("The boss's badge at the end of the bar to the boss (kit_boss_badge): red disc, four spikes, glow; colours baked, drawn untinted.")]
        public Sprite bossBadgeSprite;
        [Tooltip("The badge's ring without its centre (kit_boss_ping): the ping that closes on a boss moment of the bar to the boss.")]
        public Sprite bossPingSprite;
        [Tooltip("White four-point glint (kit_twinkle).")]
        public Sprite twinkleSprite;
        [Tooltip("Game Over run time pill (kit_time_pill): #272A44 fill, #5D5E82 rim; colours baked, 9-sliced.")]
        public Sprite timePillSprite;
        [Tooltip("Game Over NEW BEST pill (kit_best_pill): #DD973D fill, #F2CE71 rim; colours baked, 9-sliced. Glow and rim colours lie over it.")]
        public Sprite bestPillSprite;
        [Tooltip("Glow across the NEW BEST pill (kit_best_glow): #FEEFA4 in the middle fading to nothing at the ends, stretched.")]
        public Sprite bestGlowSprite;
        [Tooltip("Top and bottom rim colours of the NEW BEST pill (kit_best_rim): bands over the middle of its long edges, stretched.")]
        public Sprite bestRimLightSprite;
        [Tooltip("Light streak that sweeps across the NEW BEST pill (kit_best_shine), white.")]
        public Sprite bestShineSprite;
        [Tooltip("Smooth stopwatch outline (kit_icon_stopwatch), white: the run time pill's icon.")]
        public Sprite stopwatchSprite;
        [Tooltip("Smooth star, light rim round a gold fill (kit_icon_star), colours baked: the NEW BEST pill's icon.")]
        public Sprite badgeStarSprite;
        [Tooltip("Right half of the death tip's ornament (kit_tip_ornament): double chevron and a fading line; white, 9-sliced, mirrored for the left half.")]
        public Sprite tipOrnamentSprite;
        [Tooltip("Ring with an \"i\" (kit_info), white: the death tip's icon.")]
        public Sprite infoSprite;
        [Tooltip("Game Over RUN STATS panel (kit_stats_panel): rim, striped band with a line under it, dark body; colours baked, 9-sliced.")]
        public Sprite statsPanelSprite;
        [Tooltip("Mask of the RUN STATS band (kit_stats_band_mask): the panel's inner shape with rounded top corners, white.")]
        public Sprite statsBandMaskSprite;
        [Tooltip("Faint diagonal stripes (kit_stripes), a seamless tile for Image.Type.Tiled.")]
        public Sprite stripesSprite;
        [Tooltip("The RUN STATS title tab (kit_stats_tab): slanted sides, rounded bottom corners, shadow under it; colours baked.")]
        public Sprite statsTabSprite;
        [Tooltip("A RUN STATS row (kit_stat_row): white rim round a grey fill, tinted by the row's colour.")]
        public Sprite statRowSprite;
        [Tooltip("Smooth medal for the RUN STATS title (kit_icon_medal); colours baked.")]
        public Sprite medalSprite;
        [Tooltip("Game Over DAMAGE BREAKDOWN panel fill (kit_breakdown_panel); colour baked, 9-sliced.")]
        public Sprite breakdownPanelSprite;
        [Tooltip("Its rim (kit_breakdown_rim), white: UiCornerGradient tints it corner to corner.")]
        public Sprite breakdownRimSprite;
        [Tooltip("Halftone dots shrinking from both sides to the middle (kit_halftone); its side borders hold the dots, Image.Type.Tiled repeats them down.")]
        public Sprite halftoneSprite;
        [Tooltip("Share bar capsule (kit_share_bar), white: the track and the gradient fill.")]
        public Sprite shareBarSprite;
        [Tooltip("Rim of the share bar's fill (kit_share_rim), white.")]
        public Sprite shareBarRimSprite;
        [Tooltip("Soft warm glow round the share bar's fill (kit_share_glow); colour baked.")]
        public Sprite shareBarGlowSprite;
        [Tooltip("Gradient button face (kit_gbutton_face), white rounded rect: tinted top to bottom by UiCornerGradient; 9-sliced.")]
        public Sprite gradientButtonFaceSprite;
        [Tooltip("Gradient button rim (kit_gbutton_rim), white ring along the face's edge; 9-sliced.")]
        public Sprite gradientButtonRimSprite;
        [Tooltip("Soft glow round a gradient button (kit_gbutton_glow), white, empty inside the face; 9-sliced.")]
        public Sprite gradientButtonGlowSprite;
        [Tooltip("Smooth clockwise arrow (kit_icon_restart), white: the RESTART icon, tinted with the label.")]
        public Sprite restartIconSprite;
        [Tooltip("Round gradient button face (kit_gbutton_circle_face), white disc: round icon buttons in the gradient look.")]
        public Sprite gradientButtonCircleFaceSprite;
        [Tooltip("Rim of the round gradient button (kit_gbutton_circle_rim), white ring.")]
        public Sprite gradientButtonCircleRimSprite;
        [Tooltip("Texture pixels per reference unit of the sliced kit_gbutton_* sprites (GradientButtonSpec.Scale).")]
        public float gradientButtonSpriteScale = 2f;
        [Tooltip("How far the glow reaches out of the button, reference units: left, bottom, right, top (GradientButtonSpec).")]
        public Vector4 gradientButtonGlowReach = new Vector4(28f, 33f, 28f, 23f);
        [Tooltip("LevelUp card body (kit_lu_face), white rounded rect, 9-sliced at LevelUpScreenSpec.Scale.")]
        public Sprite levelUpFaceSprite;
        [Tooltip("LevelUp card rim (kit_lu_rim), white ring along the face's edge.")]
        public Sprite levelUpRimSprite;
        [Tooltip("Card header strip (kit_lu_header), white, rounded top corners.")]
        public Sprite levelUpHeaderSprite;
        [Tooltip("Card label tab (kit_lu_tab) and its rim (kit_lu_tab_rim), white: the top-left corner, a slanted right side.")]
        public Sprite levelUpTabSprite;
        public Sprite levelUpTabRimSprite;
        [Tooltip("Wide diagonal stripes of rare and better cards (kit_lu_wide_stripes), a seamless tile.")]
        public Sprite levelUpWideStripesSprite;
        [Tooltip("Thin diagonal stripes of the card's header strip (kit_lu_thin_stripes), a seamless tile.")]
        public Sprite levelUpThinStripesSprite;
        [Tooltip("Soft rarity glow round a card and its icon frame (kit_lu_glow), white, empty inside; 9-sliced.")]
        public Sprite levelUpGlowSprite;
        [Tooltip("How far kit_lu_glow reaches out of the shape it surrounds, in reference units.")]
        public float levelUpGlowReach = 60f;
        [Tooltip("Thin bright ring of the card's icon frame (kit_lu_icon_rim).")]
        public Sprite levelUpIconRimSprite;
        [Tooltip("Small rounded square (kit_lu_small_face) and its rim (kit_lu_small_rim): key / element badges, level pips.")]
        public Sprite levelUpSmallFaceSprite;
        public Sprite levelUpSmallRimSprite;
        [Tooltip("Four-point sparkle (kit_lu_sparkle), white.")]
        public Sprite levelUpSparkleSprite;
        [Tooltip("LEVEL UP! plate (kit_lu_banner) and its ribbon wing (kit_lu_banner_wing); colours baked.")]
        public Sprite levelUpBannerSprite;
        public Sprite levelUpBannerWingSprite;
        [Tooltip("Texture pixels per reference unit of the kit_lu_* sprites (LevelUpScreenSpec.Scale).")]
        public float levelUpSpriteScale = 2f;
        [Tooltip("Russo One with a brown outline under the face: the LEVEL UP! title (author's mockup 16.12.2026).")]
        public Material bannerTitleMaterial;
        [Tooltip("The game's logo picture (hub and loading screen), drawn as is: no tint, no surface material.")]
        public Sprite logoSprite;
        [Tooltip("The logo's art inside logoSprite (normalized, bottom-up): layouts size to it, the glow around it reaches past (UiLogoArt).")]
        public Rect logoArtRect = new Rect(0f, 0f, 1f, 1f);
        [Tooltip("Flat plate with soft edges (kit_soft_plate), tinted with the colour behind it to knock out lines under labels.")]
        public Sprite softPlateSprite;
        [Tooltip("Bookmark ribbon with swallowtail bottom notch hanging from the full-width XP bar.")]
        public Sprite levelRibbonSprite;
        public Material surfaceMaterial;
        public Material buttonMaterial;
        [Tooltip("ProjectB/UI/Channel: UI/Default plus per-frame fill and tint values (UiChannelImage) for HUD images that animate every frame (cooldowns, the ultimate charge ring, Overdrive glows), shared with their neighbours so they still batch. A running cooldown or a pulse never re-batches the HUD canvas.")]
        public Material channelMaterial;

        [Header("Icons")]
        public Sprite iconCoin;
        public Sprite iconShard;
        public Sprite iconTicket;
        public Sprite iconAd;
        public Sprite iconGear;
        public Sprite iconPause;
        public Sprite iconLock;
        public Sprite iconCheck;
        public Sprite iconChevronLeft;
        public Sprite iconChevronRight;
        public Sprite iconHeart;
        public Sprite iconSpeed;
        public Sprite iconSword;
        public Sprite iconClock;
        public Sprite iconSkull;
        public Sprite iconStar;
        public Sprite iconPlus;
        public Sprite iconMinus;
        public Sprite iconTarget;
        public Sprite iconClose;
        public Sprite iconPlay;
        public Sprite iconReroll;
        public Sprite iconFlame;
        public Sprite iconMusic;
        public Sprite iconSound;
        public Sprite iconGlobe;
        [Tooltip("Banish (Sprint 21.6d): LevelUp \"remove card\" button.")]
        public Sprite iconBan;
        [Tooltip("Sprint 21.7e: reaction codex button (open book with a spark)")]
        public Sprite iconCodex;

        [Header("Controls hint of the first run (plan 21.16, ControlsHintArtGenerator)")]
        [Tooltip("Figure-eight path of the move gesture; pivot at its centre (FtueControlsHint.LoopPoint).")]
        public Sprite controlsLoop;
        [Tooltip("Pointing hand that travels along the loop on touch screens; pivot at the fingertip.")]
        public Sprite controlsHand;
        [Tooltip("Mouse pointer that travels along the loop on desktop; pivot at the tip.")]
        public Sprite controlsCursor;
        [Tooltip("Gamepad thumbstick seen from above.")]
        public Sprite controlsStick;
        [Tooltip("Keyboard keycap for W A S D and the arrow keys; pivot at the centre of its face.")]
        public Sprite controlsKeycap;
        [Tooltip("Arrow glyph of the arrow keys, pointing right (tinted, rotated per key).")]
        public Sprite controlsKeyArrow;

        [Header("Main menu tab icons")]
        public Sprite tabUpgrades;
        public Sprite tabConstellations;
        public Sprite tabAbilities;
        public Sprite tabPlay;
        public Sprite tabAchievements;
        public Sprite tabBonus;
        public Sprite tabWheel;
        public Sprite tabQuests;
        public Sprite iconPointer;

        [Header("TMP inline sprites (<sprite name=coin>)")]
        public TMP_SpriteAsset iconSpriteAsset;

        private static UiTheme cached;

        /// <summary>The active theme: <c>Resources/UiTheme</c>, or an in-memory default (never null).</summary>
        public static UiTheme Current
        {
            get
            {
                if (cached == null)
                {
                    cached = Resources.Load<UiTheme>(RESOURCE_PATH);
                    if (cached == null)
                    {
                        cached = CreateInstance<UiTheme>();
                        cached.hideFlags = HideFlags.DontSave;
                        cached.name = "UiTheme (Default)";
                    }
                }
                return cached;
            }
        }

        /// <summary>Drops the cached instance (editor tooling / tests).</summary>
        public static void ResetCache()
        {
            cached = null;
        }

        public Color GetColor(UiColor token)
        {
            switch (token)
            {
                case UiColor.Background: return background;
                case UiColor.Surface: return surface;
                case UiColor.SurfaceRaised: return surfaceRaised;
                case UiColor.SurfaceSunken: return surfaceSunken;
                case UiColor.Outline: return outline;
                case UiColor.TextPrimary: return textPrimary;
                case UiColor.TextSecondary: return textSecondary;
                case UiColor.TextDisabled: return textDisabled;
                case UiColor.Accent: return accent;
                case UiColor.Success: return success;
                case UiColor.Danger: return danger;
                case UiColor.Warning: return warning;
                case UiColor.Gold: return gold;
                case UiColor.Shard: return shard;
                case UiColor.Ad: return ad;
                case UiColor.Overlay: return overlay;
                case UiColor.RarityCommon: return rarityCommon;
                case UiColor.RarityRare: return rarityRare;
                case UiColor.RarityEpic: return rarityEpic;
                case UiColor.RarityLegendary: return rarityLegendary;
                case UiColor.ActiveSlot: return activeSlot;
                case UiColor.PassiveSlot: return passiveSlot;
                case UiColor.HpFill: return hpFill;
                case UiColor.XpFill: return xpFill;
                case UiColor.Ghost: return ghost;
                case UiColor.White: return white;
                case UiColor.TextDark: return textDark;
                case UiColor.BadgeTimeText: return badgeTimeText;
                case UiColor.BadgeGoldText: return badgeGoldText;
                case UiColor.StatRowKills: return statRowKills;
                case UiColor.StatRowLevel: return statRowLevel;
                case UiColor.StatRowCombo: return statRowCombo;
                case UiColor.StatRowCoins: return statRowCoins;
                case UiColor.StatRowShards: return statRowShards;
                case UiColor.StatRowAchievement: return statRowAchievement;
                case UiColor.BreakdownRimLight: return breakdownRimLight;
                case UiColor.BreakdownRimDark: return breakdownRimDark;
                case UiColor.ShareBarDark: return shareBarDark;
                case UiColor.ShareBarLight: return shareBarLight;
                case UiColor.ShareBarRim: return shareBarRim;
                case UiColor.GoldButtonText: return goldButtonText;
                case UiColor.LevelUpPillFill: return levelUpPillFill;
                case UiColor.LevelUpPillRim: return levelUpPillRim;
                case UiColor.LevelUpTitleOutline: return levelUpTitleOutline;
                case UiColor.LevelUpFreeRim: return levelUpFreeRim;
                case UiColor.LevelUpFreeText: return levelUpFreeText;
                case UiColor.LevelUpNewRim: return levelUpNewRim;
                default: return Color.magenta;
            }
        }

        public LevelUpCardPalette GetLevelUpCard(CardRarity rarity)
        {
            switch (rarity)
            {
                case CardRarity.Rare: return levelUpRare;
                case CardRarity.Epic: return levelUpEpic;
                case CardRarity.Legendary: return levelUpLegendary;
                default: return levelUpCommon;
            }
        }

        /// <summary>
        /// Starting card colours. Common and Rare are picked from the author's mockup (16.12.2026); Epic and Legendary
        /// follow the Rare card in the rarity's hue (the mockup has none).
        /// </summary>
        public static LevelUpCardPalette DefaultLevelUpCard(CardRarity rarity)
        {
            switch (rarity)
            {
                case CardRarity.Rare:
                    return LevelUpCardPalette.Build(0x5891D9, 0x3D9BFF, 0.15f, 0x223767, 0x272155, 0.07f,
                        0x1F3D6A, 0.17f, 0x2A90D0, 0xFFFFFF, 0xD7ECFF, 0x55ABEC,
                        0x1D3256, 0.35f, 0x1C406D, 0x539AE0, 0x8CC4F2, 0x1A1E41, 0x475280);
                case CardRarity.Epic:
                    return LevelUpCardPalette.Build(0xA672E6, 0xB65CFF, 0.17f, 0x33236A, 0x2A1C55, 0.07f,
                        0x3A2470, 0.17f, 0x8E4FD6, 0xFFFFFF, 0xEBDCFF, 0xB47BF2,
                        0x2C1F5C, 0.35f, 0x3A2470, 0xA670E6, 0xC9A4F7, 0x1D1A42, 0x574A86);
                case CardRarity.Legendary:
                    return LevelUpCardPalette.Build(0xE8B23A, 0xFFCB32, 0.2f, 0x3A2F3A, 0x2A2046, 0.07f,
                        0x4A3820, 0.17f, 0xD99A26, 0x3A2506, 0xFFE9B0, 0xF2C14E,
                        0x392C2A, 0.4f, 0x4A3818, 0xE8B23A, 0xF5D27A, 0x221C38, 0x6A5A48);
                default:
                    return LevelUpCardPalette.Build(0x525E7C, 0x000000, 0f, 0x1E233B, 0x1D2239, 0f,
                        0x262D47, 0.17f, 0x45516B, 0xF2F4FA, 0xC9CFDE, 0x8A95AA,
                        0x252D44, 0.22f, 0x2F364F, 0x7C88A1, 0x919AB7, 0x1A1F39, 0x474F6F);
            }
        }

        public Color GetRarityColor(CardRarity rarity)
        {
            switch (rarity)
            {
                case CardRarity.Common: return rarityCommon;
                case CardRarity.Rare: return rarityRare;
                case CardRarity.Epic: return rarityEpic;
                case CardRarity.Legendary: return rarityLegendary;
                default: return rarityCommon;
            }
        }

        public static UiColor RarityToken(CardRarity rarity)
        {
            switch (rarity)
            {
                case CardRarity.Rare: return UiColor.RarityRare;
                case CardRarity.Epic: return UiColor.RarityEpic;
                case CardRarity.Legendary: return UiColor.RarityLegendary;
                default: return UiColor.RarityCommon;
            }
        }

        /// <summary>Overdrive tier colour (tier 0 → <paramref name="fallback"/>).</summary>
        public Color GetOverdriveColor(int tier, Color fallback)
        {
            if (tier >= 3) return overdriveTier3;
            if (tier == 2) return overdriveTier2;
            if (tier == 1) return overdriveTier1;
            return fallback;
        }

        public ButtonStyleColors GetButtonStyle(ButtonStyle style)
        {
            switch (style)
            {
                case ButtonStyle.Secondary: return secondaryButton;
                case ButtonStyle.Danger: return dangerButton;
                case ButtonStyle.Ad: return adButton;
                case ButtonStyle.Icon: return iconButton;
                case ButtonStyle.Success: return successButton;
                case ButtonStyle.Accent: return accentButton;
                default: return primaryButton;
            }
        }

        /// <summary>Gradient-look colours of <paramref name="style"/> (<see cref="GradientButtonSkin"/>).</summary>
        public GradientButtonColors GetGradientButton(ButtonStyle style)
        {
            switch (style)
            {
                case ButtonStyle.Secondary: return secondaryGradientButton;
                case ButtonStyle.Danger: return dangerGradientButton;
                case ButtonStyle.Ad: return adGradientButton;
                case ButtonStyle.Icon: return iconGradientButton;
                case ButtonStyle.Success: return successGradientButton;
                case ButtonStyle.Accent: return accentGradientButton;
                default: return primaryGradientButton;
            }
        }

        /// <summary>
        /// Starting gradient colours of <paramref name="style"/>: Primary — the author's gold (16.12.2026), Secondary and
        /// Icon — the mockup's MENU indigo, the rest lifted from their toy face colours (face a little lighter on top,
        /// rim a couple of tones lighter than the face). Glow only round Primary — the one main action of a screen.
        /// </summary>
        public static GradientButtonColors DefaultGradientButton(ButtonStyle style)
        {
            switch (style)
            {
                case ButtonStyle.Secondary:
                case ButtonStyle.Icon:
                    return new GradientButtonColors(0x4E3D8D, 0x352961, 0x6F60B0, 0x4F4282, UiColor.TextPrimary);
                case ButtonStyle.Danger:
                    return new GradientButtonColors(0xE75570, 0xCD3D58, 0xFF8299, 0xE75872, UiColor.White);
                case ButtonStyle.Ad:
                    return new GradientButtonColors(0x3FA5F3, 0x268CD9, 0x6CC0FF, 0x43A7F3, UiColor.White);
                case ButtonStyle.Success:
                    return new GradientButtonColors(0x3CB973, 0x28A05D, 0x66D898, 0x3FB975, UiColor.White);
                case ButtonStyle.Accent:
                    return new GradientButtonColors(0x886BFC, 0x6E52E3, 0xA38DFF, 0x8A6EFC, UiColor.White);
                default:
                    return new GradientButtonColors(0xF2C848, 0xE09C2A, 0xFCDD7E, 0xF3BB4E, UiColor.GoldButtonText,
                        0xE89530, 0.08f);
            }
        }

        /// <summary>Look a button draws with: its own, or the theme's when it is left at <see cref="ButtonLook.Default"/>.</summary>
        public ButtonLook ResolveButtonLook(ButtonLook look)
        {
            if (look != ButtonLook.Default) return look;
            return defaultButtonLook == ButtonLook.Toy ? ButtonLook.Toy : ButtonLook.Gradient;
        }

        /// <summary>Height / label / icon size of a button size token (<see cref="UiButtonSize.Custom"/> → height 0).</summary>
        public ButtonSizeSpec GetButtonSize(UiButtonSize size)
        {
            switch (size)
            {
                case UiButtonSize.Small: return buttonSmall;
                case UiButtonSize.Medium: return buttonMedium;
                case UiButtonSize.Large: return buttonLarge;
                default: return default;
            }
        }

        /// <summary>
        /// Shared hover / press / disabled tints for every <see cref="UnityEngine.UI.Selectable"/> (ThemedButton and raw
        /// buttons alike). Selection never tints the face: keyboard focus is shown by the focus ring only.
        /// </summary>
        public UnityEngine.UI.ColorBlock GetInteractionColors(UnityEngine.UI.ColorBlock block)
        {
            block.normalColor = Color.white;
            block.highlightedColor = hoverTint;
            block.selectedColor = Color.white;
            block.pressedColor = pressedTint;
            block.disabledColor = disabledTint;
            block.colorMultiplier = 1f;
            block.fadeDuration = durationFast * 0.5f;
            return block;
        }

        /// <summary>Constellation branch colour (star rings, lit lines, branch labels). Core / Origin is white.</summary>
        public Color GetBranchColor(ProjectB.Data.TalentBranch branch)
        {
            switch (branch)
            {
                case ProjectB.Data.TalentBranch.Attack: return branchAttack;
                case ProjectB.Data.TalentBranch.Defense: return branchDefense;
                case ProjectB.Data.TalentBranch.Loot: return branchLoot;
                case ProjectB.Data.TalentBranch.Abilities: return branchAbilities;
                default: return white;
            }
        }

        public float GetFontSize(UiTextStyle style)
        {
            switch (style)
            {
                case UiTextStyle.Display: return displaySize;
                case UiTextStyle.H1: return h1Size;
                case UiTextStyle.H2: return h2Size;
                case UiTextStyle.Caption: return captionSize;
                case UiTextStyle.Number: return numberSize;
                case UiTextStyle.Button: return buttonSize;
                case UiTextStyle.Micro: return microSize;
                default: return bodySize;
            }
        }

        /// <summary><paramref name="size"/> raised to <see cref="minTextSize"/> (screen-space texts only).</summary>
        public float ReadableSize(float size) => Mathf.Max(size, minTextSize);

        public TMP_FontAsset GetFont(UiTextStyle style)
        {
            switch (style)
            {
                case UiTextStyle.Display:
                case UiTextStyle.H1:
                case UiTextStyle.Number:
                    return displayFont != null ? displayFont : bodyFont;
                case UiTextStyle.Button:
                case UiTextStyle.H2:
                    return bodyBoldFont != null ? bodyBoldFont : displayFont;
                default:
                    return bodyFont;
            }
        }

        /// <summary>Material preset: Title / Number (hard drop shadow, no outline), CardTitle (soft shadow), Button (heavy flat), or Body (plain). Weights — <c>UiFontBuilder.TextWeightSpec</c>.</summary>
        public Material GetMaterial(UiTextStyle style)
        {
            switch (style)
            {
                case UiTextStyle.Display:
                case UiTextStyle.H1:
                    return titleMaterial;
                case UiTextStyle.Number:
                    return numberMaterial;
                case UiTextStyle.Button:
                    return heavyFlatMaterial != null && bodyBoldFont != null ? heavyFlatMaterial : bodyMaterial;
                case UiTextStyle.H2:
                    return cardTitleMaterial != null ? cardTitleMaterial : titleMaterial;
                default:
                    return bodyMaterial;
            }
        }

        public Sprite GetSprite(UiSprite sprite)
        {
            switch (sprite)
            {
                case UiSprite.Panel: return panelSprite;
                case UiSprite.Card: return cardSprite;
                case UiSprite.Row: return rowSprite;
                case UiSprite.Button: return buttonSprite;
                case UiSprite.ButtonPressed: return buttonPressedSprite;
                case UiSprite.Pill: return pillSprite;
                case UiSprite.Circle: return circleSprite;
                case UiSprite.SlotFrame: return slotFrameSprite;
                case UiSprite.BarFrame: return barFrameSprite;
                case UiSprite.BarFill: return barFillSprite;
                case UiSprite.TrackFrame: return trackFrameSprite;
                case UiSprite.TrackFill: return trackFillSprite;
                case UiSprite.Solid: return solidSprite;
                case UiSprite.Glow: return glowSprite;
                case UiSprite.Outline: return outlineSprite;
                case UiSprite.Knob: return knobSprite;
                case UiSprite.RingThin: return ringThinSprite;
                case UiSprite.Vignette: return vignetteSprite;
                case UiSprite.Starfield: return starfieldSprite;
                case UiSprite.Squircle: return squircleSprite;
                case UiSprite.SlotDashed: return slotDashedSprite;
                case UiSprite.CardHeader: return cardHeaderSprite;
                case UiSprite.Shine: return shineSprite;
                case UiSprite.RibbonTail: return ribbonTailSprite;
                case UiSprite.MenuBg: return menuBgSprite;
                case UiSprite.Pip: return pipSprite;
                case UiSprite.LevelRibbon: return levelRibbonSprite;
                case UiSprite.Disc: return discSprite;
                case UiSprite.HpFrame: return hpFrameSprite;
                case UiSprite.HpFill: return hpFillSprite;
                case UiSprite.BossHpFrame: return bossHpFrameSprite;
                case UiSprite.BossHpFill: return bossHpFillSprite;
                case UiSprite.BossBadge: return bossBadgeSprite;
                case UiSprite.BossPing: return bossPingSprite;
                case UiSprite.Twinkle: return twinkleSprite;
                case UiSprite.TimePill: return timePillSprite;
                case UiSprite.BestPill: return bestPillSprite;
                case UiSprite.BestShine: return bestShineSprite;
                case UiSprite.BestGlow: return bestGlowSprite;
                case UiSprite.BestRimLight: return bestRimLightSprite;
                case UiSprite.Stopwatch: return stopwatchSprite;
                case UiSprite.BadgeStar: return badgeStarSprite;
                case UiSprite.TipOrnament: return tipOrnamentSprite;
                case UiSprite.Info: return infoSprite;
                case UiSprite.StatsPanel: return statsPanelSprite;
                case UiSprite.StatsBandMask: return statsBandMaskSprite;
                case UiSprite.Stripes: return stripesSprite;
                case UiSprite.StatsTab: return statsTabSprite;
                case UiSprite.StatRow: return statRowSprite;
                case UiSprite.Medal: return medalSprite;
                case UiSprite.BreakdownPanel: return breakdownPanelSprite;
                case UiSprite.BreakdownRim: return breakdownRimSprite;
                case UiSprite.Halftone: return halftoneSprite;
                case UiSprite.ShareBar: return shareBarSprite;
                case UiSprite.ShareBarRim: return shareBarRimSprite;
                case UiSprite.ShareBarGlow: return shareBarGlowSprite;
                case UiSprite.GradientButtonFace: return gradientButtonFaceSprite;
                case UiSprite.GradientButtonRim: return gradientButtonRimSprite;
                case UiSprite.GradientButtonGlow: return gradientButtonGlowSprite;
                case UiSprite.RestartIcon: return restartIconSprite;
                case UiSprite.GradientButtonCircleFace: return gradientButtonCircleFaceSprite;
                case UiSprite.GradientButtonCircleRim: return gradientButtonCircleRimSprite;
                case UiSprite.LevelUpFace: return levelUpFaceSprite;
                case UiSprite.LevelUpRim: return levelUpRimSprite;
                case UiSprite.LevelUpSparkle: return levelUpSparkleSprite;
                case UiSprite.LevelUpBanner: return levelUpBannerSprite;
                case UiSprite.LevelUpBannerWing: return levelUpBannerWingSprite;
                default: return null;
            }
        }

        public static bool IsButtonSurface(UiSprite sprite)
        {
            switch (sprite)
            {
                case UiSprite.Button:
                case UiSprite.ButtonPressed:
                case UiSprite.Pill:
                case UiSprite.Circle:
                case UiSprite.Knob:
                case UiSprite.Squircle:
                    return true;
                default:
                    return false;
            }
        }

        public bool IsButtonSurface(Sprite sprite)
        {
            if (sprite == null) return false;
            return sprite == buttonSprite
                || sprite == buttonPressedSprite
                || sprite == pillSprite
                || sprite == circleSprite
                || sprite == knobSprite
                || sprite == squircleSprite;
        }

        public Material GetSurfaceMaterial(UiSprite sprite)
        {
            if (IsButtonSurface(sprite)) return buttonMaterial != null ? buttonMaterial : surfaceMaterial;
            return UsesSurfaceMaterial(sprite) ? surfaceMaterial : null;
        }

        public Material GetSurfaceMaterial(Sprite sprite)
        {
            if (IsButtonSurface(sprite)) return buttonMaterial != null ? buttonMaterial : surfaceMaterial;
            return UsesSurfaceMaterial(sprite) ? surfaceMaterial : null;
        }

        public static bool UsesSurfaceMaterial(UiSprite sprite)
        {
            switch (sprite)
            {
                case UiSprite.Panel:
                case UiSprite.Card:
                case UiSprite.Row:
                case UiSprite.Button:
                case UiSprite.ButtonPressed:
                case UiSprite.Pill:
                case UiSprite.Circle:
                case UiSprite.Knob:
                case UiSprite.Squircle:
                case UiSprite.CardHeader:
                case UiSprite.BarFrame:
                case UiSprite.BarFill:
                case UiSprite.HpFrame:
                case UiSprite.HpFill:
                case UiSprite.RibbonTail:
                case UiSprite.Pip:
                case UiSprite.LevelRibbon:
                    return true;
                default:
                    return false;
            }
        }

        public bool UsesSurfaceMaterial(Sprite sprite)
        {
            if (sprite == null) return false;
            return sprite == panelSprite
                || sprite == cardSprite
                || sprite == rowSprite
                || sprite == buttonSprite
                || sprite == buttonPressedSprite
                || sprite == pillSprite
                || sprite == circleSprite
                || sprite == knobSprite
                || sprite == squircleSprite
                || sprite == cardHeaderSprite
                || sprite == barFrameSprite
                || sprite == barFillSprite
                || sprite == hpFrameSprite
                || sprite == hpFillSprite
                || sprite == ribbonTailSprite
                || sprite == pipSprite
                || sprite == levelRibbonSprite;
        }

        public static Color Hex(int rgb, float alpha = 1f)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);
        }

        public static Color WithAlpha(Color c, float alpha)
        {
            c.a = alpha;
            return c;
        }

        /// <summary>Darkens a colour towards black (used for locked / pressed variants).</summary>
        public static Color Shade(Color c, float factor)
        {
            return new Color(c.r * factor, c.g * factor, c.b * factor, c.a);
        }
    }
}

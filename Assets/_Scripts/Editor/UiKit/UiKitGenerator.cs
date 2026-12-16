using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using TMPro;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// Sprint 13.1 — generates the procedural UI kit into <c>Assets/_UI/Kit/</c>:
    /// white 9-slice frames (rounded, bevelled, with a toy-like bottom "step"), pixel icons (coin, shard, ad, gear…),
    /// redrawn main-menu tab icons, one SpriteAtlas for everything, a TMP Sprite Asset (<c>&lt;sprite name=coin&gt;</c>)
    /// and three synthesized UI sounds. Idempotent: files are rewritten in place (GUIDs are preserved).
    /// </summary>
    public static class UiKitGenerator
    {
        public const string KIT_DIR = "Assets/_UI/Kit";
        public const string FRAMES_DIR = KIT_DIR + "/Frames";
        /// <summary>
        /// Frames kept out of the UI atlas: the full-screen scrims stretch 8-128 px textures over the whole screen, and in
        /// the atlas bilinear sampling at their edges reads the transparent padding, so the scrim faded out in a strip at
        /// the screen edge (author 15.12.2026). Outside the atlas the clamped texture keeps its edge value.
        /// </summary>
        public const string STANDALONE_FRAMES_DIR = KIT_DIR + "/FramesStandalone";
        private static readonly HashSet<string> StandaloneFrames = new HashSet<string> { "kit_grad_left", "kit_grad_top", "kit_grad_bottom" };

        /// <summary>Asset path of a generated frame (<see cref="STANDALONE_FRAMES_DIR"/> for frames outside the atlas).</summary>
        public static string FramePath(string name) =>
            $"{(StandaloneFrames.Contains(name) ? STANDALONE_FRAMES_DIR : FRAMES_DIR)}/{name}.png";
        public const string ICONS_DIR = KIT_DIR + "/Icons";
        public const string ATLAS_PATH = KIT_DIR + "/UiKit.spriteatlasv2";
        public const string SPRITE_SHEET_PATH = KIT_DIR + "/UiIconSheet.png";
        public const string SPRITE_ASSET_PATH = KIT_DIR + "/UiIconSheet.asset";
        public const string SURFACE_MATERIAL_PATH = KIT_DIR + "/UiToySurface.mat";
        public const string BUTTON_MATERIAL_PATH = KIT_DIR + "/UiButtonSurface.mat";
        public const string AUDIO_DIR = "Assets/_Audio/SFX";

        /// <summary>
        /// Single geometric specification for ALL buttons in the game (rectangle CTAs, square squircles, pills,
        /// circular icon buttons, and slider knobs). Adjust here and run <c>GenerateFramesOnly</c> to update every
        /// button shape globally while keeping color styling in <see cref="ProjectB.UI.UiTheme"/>.
        /// </summary>
        public static class ButtonKitSpec
        {
            public const float CornerRadius = 18f;
            public const float PillCornerRadius = 16f;
            public const float Outline = 0f;
            public const float Ledge = 8f;
            public const float PillLedge = 6f;
            public const float PressedLedge = 3f;
            public const float KnobLedge = 5f;
            public const float ShadowHeight = 10f;
            public const float PillShadowHeight = 7f;
            public const float PressedShadowHeight = 4f;
            public const float CircleShadowHeight = 9f;
            public const float KnobShadowHeight = 6f;
            public const float ShadowOffsetY = 5f;
            public const float PillShadowOffsetY = 3.5f;
            public const float ShadowBlur = 4f;
            public const float ShadowAlpha = 0.38f;
            public const float HighlightHeight = 3.0f;
            public const float HighlightStrength = 0.45f;
            public const float PadX = 3f;
            public const float PadTop = 2f;
        }

        /// <summary>Shape of one container surface sprite (encoded for <c>ProjectB/UI/ToySurface</c>).</summary>
        public struct SurfaceShape
        {
            public float radius;
            /// <summary>Dark outline width (0 = none).</summary>
            public float outline;
            /// <summary>Height of the darker 3D bottom lip (0 = flat).</summary>
            public float ledge;
            /// <summary>Height of the light band along the top inner edge.</summary>
            public float highlight;
            /// <summary>0..1 — how far the top band brightens towards the shader highlight colour.</summary>
            public float highlightStrength;
            /// <summary>Texels reserved below the body for the drop shadow.</summary>
            public float shadowSpace;
            public float shadowOffsetY;
            public float shadowBlur;
            public float shadowAlpha;
            public float padX;
            public float padTop;
        }

        /// <summary>
        /// Single geometric specification for ALL containers (<c>kit_panel</c> screens / popups, <c>kit_card</c> cards and
        /// icon frames, <c>kit_row</c> list rows, <c>kit_card_header</c>, <c>kit_pip</c>) — the counterpart of
        /// <see cref="ButtonKitSpec"/>. Containers are deliberately calmer than buttons: no dark outline, no 3D lip and only
        /// a soft ambient shadow, so the raised buttons read as the interactive layer. Edit here and run
        /// <c>GenerateFramesOnly</c>; colours come from <see cref="ProjectB.UI.UiTheme"/>, shading from <c>UiToySurface.mat</c>.
        /// </summary>
        public static class SurfaceKitSpec
        {
            public static readonly SurfaceShape Panel = new SurfaceShape
            {
                radius = 30f, outline = 0f, ledge = 0f, highlight = 3f, highlightStrength = 0.3f,
                shadowSpace = 12f, shadowOffsetY = 4f, shadowBlur = 9f, shadowAlpha = 0.24f, padX = 4f, padTop = 2f
            };

            public static readonly SurfaceShape Card = new SurfaceShape
            {
                radius = 24f, outline = 0f, ledge = 0f, highlight = 2.5f, highlightStrength = 0.3f,
                shadowSpace = 10f, shadowOffsetY = 3f, shadowBlur = 7f, shadowAlpha = 0.22f, padX = 4f, padTop = 2f
            };

            public static readonly SurfaceShape Row = new SurfaceShape
            {
                radius = 20f, outline = 0f, ledge = 0f, highlight = 2f, highlightStrength = 0.25f,
                shadowSpace = 8f, shadowOffsetY = 2.5f, shadowBlur = 6f, shadowAlpha = 0.2f, padX = 4f, padTop = 2f
            };

            public static readonly SurfaceShape Pip = new SurfaceShape
            {
                radius = 7f, outline = 0f, ledge = 0f, highlight = 0f, highlightStrength = 0f,
                shadowSpace = 0f, shadowOffsetY = 0f, shadowBlur = 1f, shadowAlpha = 0f, padX = 1.5f, padTop = 1f
            };

            /// <summary>Header band on top of a card (top corners = <see cref="Card"/> radius); outline 0 also drops the bottom separator line.</summary>
            public const float CardHeaderOutline = 0f;
        }

        /// <summary>
        /// Single geometric specification for the <c>kit_level_ribbon</c> bookmark hanging flush from the top edge
        /// over the full-width XP bar: flat top, straight sides, swallowtail bottom notch, 3D lip and soft drop shadow
        /// decoded by <c>ProjectB/UI/ToySurface</c>. Edit here and run <c>GenerateFramesOnly</c>.
        /// </summary>
        public static class BookmarkRibbonSpec
        {
            public const int Width = 84;
            public const int Height = 96;
            public const float PadX = 4f;
            public const float PadTop = 0f;
            public const float NotchDepth = 14f;
            public const float Ledge = 6f;
            public const float TopFoldShadow = 0f;
            public const float ShadowSpace = 8f;
            public const float ShadowOffsetY = 4f;
            public const float ShadowBlur = 5f;
            public const float ShadowAlpha = 0.34f;
        }

        /// <summary>
        /// Shape of the full-bleed menu scrims (<c>kit_grad_left</c> / <c>_top</c> / <c>_bottom</c>): darkest at the screen
        /// edge, then a smoothstep ease (zero slope at both ends) to fully transparent, so there is never a visible border.
        /// FadeStart = share of the scrim that keeps <see cref="MaxAlpha"/> under the menu content before the ease begins.
        /// </summary>
        public static class ScrimSpec
        {
            public const float MaxAlpha = 0.88f;
            /// <summary>
            /// The landscape left scrim under the hub column (author 15.12.2026): at most 0.9 at the screen edge, no solid
            /// plateau and no clamp (they read as a hard wall). Alpha = <see cref="LeftMaxAlpha"/> · (1 − t^Hold)^Fade,
            /// t = 0 at the screen edge, 1 at the scrim's far end: a gentle fall under the column (t ≈ 0.45 at 16:9 —
            /// ≈ 0.74 there), then a quicker one to 0; zero slope at both ends. Larger Hold keeps the column darker longer,
            /// larger Fade makes the outer fall steeper and its tail longer.
            /// </summary>
            public const float LeftMaxAlpha = 0.9f;
            public const float LeftHoldPower = 3f;
            public const float LeftFadePower = 2f;
            public const float TopFadeStart = 0.25f;
            public const float BottomFadeStart = 0.40f;
        }

        /// <summary>
        /// <c>kit_soft_plate</c>: flat centre with a smoothstep fade to transparent on every side, 9-sliced so the fade keeps
        /// its width at any size. Tinted with the colour behind it, it knocks out map lines under labels without a visible
        /// edge (Constellation star labels, plan 21.12). <see cref="Fade"/> = fade width in pixels and reference units.
        /// </summary>
        public static class SoftPlateSpec
        {
            public const int Size = 64;
            public const int Fade = 24;
        }

        /// <summary>
        /// HP bar under the hero (author 15.12.2026): <c>kit_hp_frame</c> and <c>kit_hp_fill</c> are drawn at the bar's
        /// size (Simple images, not 9-sliced), so the corners keep their radius and the horizontal Filled crop of the fill
        /// always stays inside the frame. The fill has <see cref="FillCornerRadius"/>; the frame's corners are concentric
        /// with it, <see cref="Outline"/> further out. The fill rect is <see cref="Outline"/> in from both sides, full
        /// height. Change here, then run <c>GenerateFramesOnly</c>, <c>UiThemeApplier.EnsureThemeAsset</c> and
        /// <c>UiRedesignHudTool.ApplyHpBarSprites</c>.
        /// </summary>
        public static class HpBarSpec
        {
            public const float BarWidth = 168f;
            public const float BarHeight = 28f;
            /// <summary>Dark ring around the fill, reference units.</summary>
            public const float Outline = 4f;
            public const float FillCornerRadius = 5f;
            /// <summary>Inner top shadow of the empty track, reference units.</summary>
            public const float TrackTopShadow = 3f;
            /// <summary>Texture pixels per reference unit (crisp edge on dense screens).</summary>
            public const int Scale = 2;
            public const int FramePixelWidth = (int)(BarWidth * Scale);
            public const int FillPixelWidth = (int)((BarWidth - 2f * Outline) * Scale);
            public const int PixelHeight = (int)(BarHeight * Scale);
        }

        private const int ICON_SCALE = 8;
        private static readonly string[] InlineSpriteIcons =
        {
            "coin", "shard", "ticket", "ad", "heart", "speed", "sword", "clock", "skull", "star", "flame", "lock", "check", "play", "reroll",
            // Sprint 21.7e: element glyphs for reaction lines (<sprite name="el_fire" color=#...>).
            "el_physical", "el_fire", "el_water", "el_frost", "el_lightning", "el_poison", "el_tar", "el_air", "el_surface"
        };

        // Blender-rendered 3D voxel icons live directly at Assets/_UI/Kit/Icons/icon_<name>.png
        // (ArtSources/Blender/render_menu_tab_icons.py) and must not be overwritten by 24x24 pixel art.
        private static readonly HashSet<string> BlenderAuthoredIcons = new HashSet<string>
        {
            "tab_upgrades", "tab_constellations", "tab_abilities", "tab_play", "tab_achievements", "tab_bonus", "tab_wheel", "tab_quests"
        };

        public struct FrameSpec
        {
            public string name;
            public int width;
            public int height;
            public Vector4 border; // left, bottom, right, top
        }

        public static readonly FrameSpec[] Frames =
        {
            new FrameSpec { name = "kit_panel", width = 112, height = 128, border = new Vector4(36, 63, 36, 34) },
            new FrameSpec { name = "kit_card", width = 96, height = 108, border = new Vector4(30, 53, 30, 28) },
            new FrameSpec { name = "kit_row", width = 84, height = 96, border = new Vector4(26, 44, 26, 24) },
            new FrameSpec { name = "kit_button", width = 96, height = 112, border = new Vector4(24, 40, 24, 24) },
            new FrameSpec { name = "kit_button_pressed", width = 96, height = 96, border = new Vector4(24, 30, 24, 24) },
            new FrameSpec { name = "kit_pill", width = 84, height = 64, border = new Vector4(22, 30, 22, 20) },
            new FrameSpec { name = "kit_circle", width = 128, height = 128, border = Vector4.zero },
            new FrameSpec { name = "kit_slot_frame", width = 80, height = 80, border = new Vector4(26, 26, 26, 26) },
            new FrameSpec { name = "kit_bar_frame", width = 64, height = 40, border = new Vector4(20, 20, 20, 20) },
            new FrameSpec { name = "kit_bar_fill", width = 16, height = 32, border = Vector4.zero },
            new FrameSpec { name = "kit_hp_frame", width = HpBarSpec.FramePixelWidth, height = HpBarSpec.PixelHeight, border = Vector4.zero },
            new FrameSpec { name = "kit_hp_fill", width = HpBarSpec.FillPixelWidth, height = HpBarSpec.PixelHeight, border = Vector4.zero },
            // Boss HP bar at the top of the screen (author's mockup 16.12.2026): steel frame and a fill per map boss.
            new FrameSpec
            {
                name = BossHpBarSpec.FrameName, width = BossHpBarSpec.FramePixelWidth, height = BossHpBarSpec.FramePixelHeight,
                border = new Vector4(BossHpBarSpec.SliceBorder * BossHpBarSpec.Scale, 0f, BossHpBarSpec.SliceBorder * BossHpBarSpec.Scale, 0f)
            },
            BossFill(BossHpBarSpec.DefaultFillName),
            // The boss's badge at the end of the bar to the boss and its ping ring (author's mockup 16.12.2026).
            new FrameSpec { name = BossBadgeSpec.BadgeName, width = BossBadgeSpec.Size, height = BossBadgeSpec.Size, border = Vector4.zero },
            new FrameSpec { name = BossBadgeSpec.PingName, width = BossBadgeSpec.Size, height = BossBadgeSpec.Size, border = Vector4.zero },
            new FrameSpec { name = BossBadgeSpec.TwinkleName, width = BossBadgeSpec.TwinkleSize, height = BossBadgeSpec.TwinkleSize, border = Vector4.zero },
            new FrameSpec
            {
                name = BossTrackBarSpec.FrameName, width = BossTrackBarSpec.PixelWidth, height = BossTrackBarSpec.PixelHeight,
                border = new Vector4(BossTrackBarSpec.SliceBorderPixels, 0f, BossTrackBarSpec.SliceBorderPixels, 0f)
            },
            new FrameSpec
            {
                name = BossTrackBarSpec.FillName, width = BossTrackBarSpec.FillPixelWidth, height = BossTrackBarSpec.FillPixelHeight,
                border = new Vector4(BossTrackBarSpec.FillSliceBorderPixels, 0f, BossTrackBarSpec.FillSliceBorderPixels, 0f)
            },
            // Game Over: the run time pill, the NEW BEST pill with its shine and icons, the death tip's ornament (author's mockups 16.12.2026).
            new FrameSpec
            {
                name = TimeBadgeSpec.TimePillName, width = TimeBadgeSpec.PillPixelWidth, height = TimeBadgeSpec.PillPixelHeight,
                border = new Vector4(TimeBadgeSpec.PillSlice * TimeBadgeSpec.Scale, 0f, TimeBadgeSpec.PillSlice * TimeBadgeSpec.Scale, 0f)
            },
            new FrameSpec
            {
                name = TimeBadgeSpec.BestPillName, width = TimeBadgeSpec.PillPixelWidth, height = TimeBadgeSpec.PillPixelHeight,
                border = new Vector4(TimeBadgeSpec.PillSlice * TimeBadgeSpec.Scale, 0f, TimeBadgeSpec.PillSlice * TimeBadgeSpec.Scale, 0f)
            },
            new FrameSpec { name = TimeBadgeSpec.GlowName, width = TimeBadgeSpec.OverlayPixelWidth, height = 4, border = Vector4.zero },
            new FrameSpec { name = TimeBadgeSpec.RimLightName, width = TimeBadgeSpec.OverlayPixelWidth, height = TimeBadgeSpec.PillPixelHeight, border = Vector4.zero },
            new FrameSpec { name = TimeBadgeSpec.ShineName, width = TimeBadgeSpec.ShinePixelWidth, height = TimeBadgeSpec.ShinePixelHeight, border = Vector4.zero },
            new FrameSpec { name = TimeBadgeSpec.StopwatchName, width = TimeBadgeSpec.IconPixelSize, height = TimeBadgeSpec.IconPixelSize, border = Vector4.zero },
            new FrameSpec { name = TimeBadgeSpec.StarName, width = TimeBadgeSpec.IconPixelSize, height = TimeBadgeSpec.IconPixelSize, border = Vector4.zero },
            new FrameSpec
            {
                name = TipOrnamentSpec.OrnamentName, width = TipOrnamentSpec.PixelWidth, height = TipOrnamentSpec.PixelHeight,
                border = new Vector4(TipOrnamentSpec.SliceLeft * TipOrnamentSpec.Scale, 0f, TipOrnamentSpec.Fade * TipOrnamentSpec.Scale, 0f)
            },
            new FrameSpec { name = TipOrnamentSpec.InfoName, width = TipOrnamentSpec.InfoPixelSize, height = TipOrnamentSpec.InfoPixelSize, border = Vector4.zero },
            new FrameSpec
            {
                name = RunStatsSpec.PanelName, width = RunStatsSpec.PanelPixelWidth, height = RunStatsSpec.PanelPixelHeight,
                border = new Vector4(RunStatsSpec.PanelSide, RunStatsSpec.PanelSide, RunStatsSpec.PanelSide, RunStatsSpec.PanelTop) * RunStatsSpec.Scale
            },
            new FrameSpec
            {
                name = RunStatsSpec.MaskName, width = RunStatsSpec.MaskPixelWidth, height = RunStatsSpec.MaskPixelHeight,
                border = new Vector4(RunStatsSpec.MaskSlice, 0f, RunStatsSpec.MaskSlice, RunStatsSpec.MaskSlice) * RunStatsSpec.Scale
            },
            new FrameSpec { name = RunStatsSpec.StripesName, width = RunStatsSpec.StripePixelSize, height = RunStatsSpec.StripePixelSize, border = Vector4.zero },
            new FrameSpec
            {
                name = RunStatsSpec.TabName, width = RunStatsSpec.TabPixelWidth, height = RunStatsSpec.TabPixelHeight,
                border = new Vector4(RunStatsSpec.TabSide * RunStatsSpec.Scale, 0f, RunStatsSpec.TabSide * RunStatsSpec.Scale, 0f)
            },
            new FrameSpec
            {
                name = RunStatsSpec.RowName, width = RunStatsSpec.RowPixelSize, height = RunStatsSpec.RowPixelSize,
                border = Vector4.one * (RunStatsSpec.RowSlice * RunStatsSpec.Scale)
            },
            new FrameSpec { name = RunStatsSpec.MedalName, width = RunStatsSpec.MedalPixelSize, height = RunStatsSpec.MedalPixelSize, border = Vector4.zero },
            new FrameSpec
            {
                name = BreakdownSpec.PanelName, width = BreakdownSpec.PanelPixelSize, height = BreakdownSpec.PanelPixelSize,
                border = Vector4.one * (BreakdownSpec.PanelSlice * BreakdownSpec.Scale)
            },
            new FrameSpec
            {
                name = BreakdownSpec.RimName, width = BreakdownSpec.PanelPixelSize, height = BreakdownSpec.PanelPixelSize,
                border = Vector4.one * (BreakdownSpec.PanelSlice * BreakdownSpec.Scale)
            },
            new FrameSpec
            {
                name = BreakdownSpec.HalftoneName, width = BreakdownSpec.HalftonePixelWidth, height = BreakdownSpec.HalftonePixelHeight,
                border = new Vector4(BreakdownSpec.HalftoneSide * BreakdownSpec.HalftoneScale, 0f, BreakdownSpec.HalftoneSide * BreakdownSpec.HalftoneScale, 0f)
            },
            new FrameSpec
            {
                name = BreakdownSpec.BarName, width = BreakdownSpec.BarPixelWidth, height = BreakdownSpec.BarPixelHeight,
                border = new Vector4(BreakdownSpec.BarCap * BreakdownSpec.Scale, 0f, BreakdownSpec.BarCap * BreakdownSpec.Scale, 0f)
            },
            new FrameSpec
            {
                name = BreakdownSpec.BarRimName, width = BreakdownSpec.BarPixelWidth, height = BreakdownSpec.BarPixelHeight,
                border = new Vector4(BreakdownSpec.BarCap * BreakdownSpec.Scale, 0f, BreakdownSpec.BarCap * BreakdownSpec.Scale, 0f)
            },
            new FrameSpec
            {
                name = BreakdownSpec.BarGlowName, width = BreakdownSpec.GlowPixelWidth, height = BreakdownSpec.GlowPixelHeight,
                border = new Vector4(BreakdownSpec.GlowCap * BreakdownSpec.Scale, 0f, BreakdownSpec.GlowCap * BreakdownSpec.Scale, 0f)
            },
            // Gradient button by the author's mockup (16.12.2026): face, rim and glow, white, tinted per style.
            new FrameSpec
            {
                name = GradientButtonSpec.FaceName, width = GradientButtonSpec.PixelSize, height = GradientButtonSpec.PixelSize,
                border = Vector4.one * (GradientButtonSpec.Slice * GradientButtonSpec.Scale)
            },
            new FrameSpec
            {
                name = GradientButtonSpec.RimName, width = GradientButtonSpec.PixelSize, height = GradientButtonSpec.PixelSize,
                border = Vector4.one * (GradientButtonSpec.Slice * GradientButtonSpec.Scale)
            },
            new FrameSpec
            {
                name = GradientButtonSpec.GlowName, width = GradientButtonSpec.GlowPixelWidth, height = GradientButtonSpec.GlowPixelHeight,
                border = new Vector4(GradientButtonSpec.GlowSideSlice, GradientButtonSpec.GlowBottomSlice,
                    GradientButtonSpec.GlowSideSlice, GradientButtonSpec.GlowTopSlice) * GradientButtonSpec.Scale
            },
            new FrameSpec { name = GradientButtonSpec.CircleFaceName, width = GradientButtonSpec.CirclePixelSize, height = GradientButtonSpec.CirclePixelSize, border = Vector4.zero },
            new FrameSpec { name = GradientButtonSpec.CircleRimName, width = GradientButtonSpec.CirclePixelSize, height = GradientButtonSpec.CirclePixelSize, border = Vector4.zero },
            new FrameSpec { name = RestartIconSpec.Name, width = RestartIconSpec.PixelSize, height = RestartIconSpec.PixelSize, border = Vector4.zero },
            LevelUpSliced(LevelUpScreenSpec.FaceName, LevelUpScreenSpec.CardPixelSize, LevelUpScreenSpec.CardSlice),
            LevelUpSliced(LevelUpScreenSpec.RimName, LevelUpScreenSpec.CardPixelSize, LevelUpScreenSpec.CardSlice),
            LevelUpSliced(LevelUpScreenSpec.IconRimName, LevelUpScreenSpec.IconPixelSize, LevelUpScreenSpec.IconSlice),
            LevelUpSliced(LevelUpScreenSpec.GlowName, LevelUpScreenSpec.GlowPixelSize, LevelUpScreenSpec.GlowSlice),
            LevelUpSliced(LevelUpScreenSpec.SmallFaceName, LevelUpScreenSpec.SmallPixelSize, LevelUpScreenSpec.SmallSlice),
            LevelUpSliced(LevelUpScreenSpec.SmallRimName, LevelUpScreenSpec.SmallPixelSize, LevelUpScreenSpec.SmallSlice),
            new FrameSpec
            {
                name = LevelUpScreenSpec.HeaderName, width = LevelUpScreenSpec.HeaderPixelWidth, height = LevelUpScreenSpec.HeaderPixelHeight,
                border = new Vector4(LevelUpScreenSpec.HeaderSlice, 0f, LevelUpScreenSpec.HeaderSlice, LevelUpScreenSpec.HeaderSlice) * LevelUpScreenSpec.Scale
            },
            LevelUpTab(LevelUpScreenSpec.TabName),
            LevelUpTab(LevelUpScreenSpec.TabRimName),
            new FrameSpec
            {
                name = LevelUpScreenSpec.WideStripesName, width = LevelUpScreenSpec.WideStripePixelWidth,
                height = LevelUpScreenSpec.WideStripePixelHeight, border = Vector4.zero
            },
            new FrameSpec
            {
                name = LevelUpScreenSpec.ThinStripesName, width = LevelUpScreenSpec.ThinStripePixelSize,
                height = LevelUpScreenSpec.ThinStripePixelSize, border = Vector4.zero
            },
            new FrameSpec { name = LevelUpScreenSpec.SparkleName, width = LevelUpScreenSpec.SparklePixelSize, height = LevelUpScreenSpec.SparklePixelSize, border = Vector4.zero },
            new FrameSpec
            {
                name = LevelUpScreenSpec.BannerName, width = LevelUpScreenSpec.BannerPixelWidth, height = LevelUpScreenSpec.BannerPixelHeight,
                border = new Vector4(LevelUpScreenSpec.BannerSlice, 0f, LevelUpScreenSpec.BannerSlice, 0f) * LevelUpScreenSpec.Scale
            },
            new FrameSpec { name = LevelUpScreenSpec.WingName, width = LevelUpScreenSpec.WingPixelWidth, height = LevelUpScreenSpec.WingPixelHeight, border = Vector4.zero },
            BossFill(BossHpBarSpec.FillName("golem")),
            BossFill(BossHpBarSpec.FillName("necromancer")),
            BossFill(BossHpBarSpec.FillName("frost_lich")),
            BossFill(BossHpBarSpec.FillName("demon_lord")),
            new FrameSpec { name = "kit_solid", width = 8, height = 8, border = new Vector4(2, 2, 2, 2) },
            new FrameSpec { name = "kit_glow", width = 128, height = 128, border = Vector4.zero },
            new FrameSpec { name = "kit_outline", width = 96, height = 96, border = new Vector4(32, 32, 32, 32) },
            new FrameSpec { name = "kit_knob", width = 96, height = 96, border = Vector4.zero },
            new FrameSpec { name = "kit_ring_thin", width = 128, height = 128, border = Vector4.zero },
            new FrameSpec { name = "kit_vignette", width = 128, height = 128, border = Vector4.zero },
            new FrameSpec { name = "kit_starfield", width = 256, height = 256, border = Vector4.zero },
            new FrameSpec { name = "kit_squircle", width = 88, height = 96, border = new Vector4(24, 40, 24, 24) },
            new FrameSpec { name = "kit_slot_dashed", width = 80, height = 80, border = new Vector4(26, 26, 26, 26) },
            new FrameSpec { name = "kit_card_header", width = 96, height = 64, border = new Vector4(30, 8, 30, 28) },
            new FrameSpec { name = "kit_shine", width = 128, height = 128, border = Vector4.zero },
            new FrameSpec { name = "kit_ribbon_tail", width = 64, height = 64, border = Vector4.zero },
            new FrameSpec { name = "kit_menu_bg", width = 256, height = 256, border = Vector4.zero },
            new FrameSpec { name = "kit_pip", width = 48, height = 28, border = new Vector4(12, 13, 12, 11) },
            // 22.7c: plain smooth disc — the lucky wheel's sectors (radial fill), rim and hub.
            new FrameSpec { name = "kit_disc", width = 256, height = 256, border = Vector4.zero },
            new FrameSpec { name = "kit_grad_left", width = 256, height = 8, border = Vector4.zero },
            new FrameSpec { name = "kit_grad_top", width = 8, height = 128, border = Vector4.zero },
            new FrameSpec { name = "kit_grad_bottom", width = 8, height = 128, border = Vector4.zero },
            new FrameSpec
            {
                name = "kit_soft_plate", width = SoftPlateSpec.Size, height = SoftPlateSpec.Size,
                border = new Vector4(SoftPlateSpec.Fade, SoftPlateSpec.Fade, SoftPlateSpec.Fade, SoftPlateSpec.Fade)
            },
            new FrameSpec
            {
                name = "kit_level_ribbon", width = BookmarkRibbonSpec.Width, height = BookmarkRibbonSpec.Height,
                border = Vector4.zero
            }
        };

        private static FrameSpec BossFill(string name) => new FrameSpec
        {
            name = name, width = BossHpBarSpec.FillPixelWidth, height = BossHpBarSpec.FillPixelHeight, border = Vector4.zero
        };

        /// <summary>A square LevelUp sprite 9-sliced at <paramref name="slice"/> units on every side.</summary>
        private static FrameSpec LevelUpSliced(string name, int pixelSize, float slice) => new FrameSpec
        {
            name = name, width = pixelSize, height = pixelSize, border = Vector4.one * (slice * LevelUpScreenSpec.Scale)
        };

        /// <summary>The card's label tab (fill or rim): sliced across only, drawn at its full height.</summary>
        private static FrameSpec LevelUpTab(string name) => new FrameSpec
        {
            name = name, width = LevelUpScreenSpec.TabPixelWidth, height = LevelUpScreenSpec.TabPixelHeight,
            border = new Vector4(LevelUpScreenSpec.TabLeftSlice, 0f, LevelUpScreenSpec.TabRightSlice, 0f) * LevelUpScreenSpec.Scale
        };

        /// <summary>Writes and imports one frame of <see cref="Frames"/> (the folder-packed atlas picks it up).</summary>
        public static Sprite GenerateSingleFrame(string frameName)
        {
            foreach (FrameSpec spec in Frames)
            {
                if (spec.name != frameName) continue;
                EnsureFolder(KIT_DIR);
                EnsureFolder(FRAMES_DIR);
                EnsureFolder(STANDALONE_FRAMES_DIR);
                string path = FramePath(spec.name);
                WritePng(path, spec.width, spec.height, DrawFrame(spec));
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                ConfigureSprite(path, spec.border, false);
                return LoadFrame(spec.name);
            }
            return null;
        }

        [MenuItem("ProjectB/UI/Generate UI Kit (Frames Only)")]
        public static void GenerateFramesOnly()
        {
            EnsureFolder(KIT_DIR);
            EnsureFolder(FRAMES_DIR);
            EnsureFolder(STANDALONE_FRAMES_DIR);

            foreach (FrameSpec spec in Frames)
            {
                WritePng(FramePath(spec.name), spec.width, spec.height, DrawFrame(spec));
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            foreach (FrameSpec spec in Frames)
            {
                ConfigureSprite(FramePath(spec.name), spec.border, spec.name == "kit_starfield");
            }

            BuildSpriteAtlas();
            EnsureSurfaceMaterial();
            EnsureButtonMaterial();
            AssetDatabase.SaveAssets();
            Debug.Log($"[UiKitGenerator] Regenerated {Frames.Length} frames and atlas (icons/audio untouched).");
        }

        [MenuItem("ProjectB/UI/Generate UI Kit (Icons Only)")]
        public static void GenerateIconsOnly()
        {
            EnsureFolder(KIT_DIR);
            EnsureFolder(ICONS_DIR);

            var iconPixels = new Dictionary<string, Color32[]>();
            var iconSizes = new Dictionary<string, int>();
            var writtenFiles = new List<string>();
            foreach (UiKitIcons.IconDef def in UiKitIcons.All())
            {
                string file = $"{ICONS_DIR}/icon_{def.name}.png";
                if (BlenderAuthoredIcons.Contains(def.name) && File.Exists(file))
                {
                    continue;
                }

                var canvas = new PixelCanvas(def.grid);
                def.draw(canvas);
                canvas.Bevel(def.mono ? 0f : 0.28f, def.mono ? 0.18f : 0.3f);
                canvas.Outline(PixelCanvas.OutlineColor);
                Color32[] pixels = canvas.ToPixels(ICON_SCALE, out int size);
                iconPixels[def.name] = pixels;
                iconSizes[def.name] = size;

                if (WritePngIfChanged(file, size, size, pixels))
                {
                    writtenFiles.Add(file);
                }
            }

            if (writtenFiles.Count > 0)
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                foreach (string file in writtenFiles)
                {
                    ConfigureSprite(file, Vector4.zero, false);
                }
            }

            bool recreateAsset = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>(SPRITE_ASSET_PATH) == null;
            WriteInlineSpriteSheet(iconPixels, iconSizes, recreateAsset);
            BuildSpriteAtlas();
            AssetDatabase.SaveAssets();
            Debug.Log($"[UiKitGenerator] Regenerated icons ({writtenFiles.Count} PNG file(s) updated) and inline sprite sheet.");
        }

        [MenuItem("ProjectB/UI/Generate UI Kit (Sprites, Icons, Atlas)")]
        public static void GenerateAll()
        {
            EnsureFolder(KIT_DIR);
            EnsureFolder(FRAMES_DIR);
            EnsureFolder(STANDALONE_FRAMES_DIR);
            EnsureFolder(ICONS_DIR);

            foreach (FrameSpec spec in Frames)
            {
                WritePng(FramePath(spec.name), spec.width, spec.height, DrawFrame(spec));
            }

            var iconPixels = new Dictionary<string, Color32[]>();
            var iconSizes = new Dictionary<string, int>();
            var allIconNames = new List<string>();
            foreach (UiKitIcons.IconDef def in UiKitIcons.All())
            {
                string file = $"{ICONS_DIR}/icon_{def.name}.png";
                allIconNames.Add(def.name);
                if (BlenderAuthoredIcons.Contains(def.name) && File.Exists(file))
                {
                    continue;
                }

                var canvas = new PixelCanvas(def.grid);
                def.draw(canvas);
                canvas.Bevel(def.mono ? 0f : 0.28f, def.mono ? 0.18f : 0.3f);
                canvas.Outline(PixelCanvas.OutlineColor);
                Color32[] pixels = canvas.ToPixels(ICON_SCALE, out int size);
                WritePng(file, size, size, pixels);
                iconPixels[def.name] = pixels;
                iconSizes[def.name] = size;
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            foreach (FrameSpec spec in Frames)
            {
                ConfigureSprite(FramePath(spec.name), spec.border, spec.name == "kit_starfield");
            }
            foreach (string name in allIconNames)
            {
                ConfigureSprite($"{ICONS_DIR}/icon_{name}.png", Vector4.zero, false);
            }

            BuildSpriteAtlas();
            EnsureSurfaceMaterial();
            EnsureButtonMaterial();
            BuildInlineSpriteAsset(iconPixels, iconSizes);
            GenerateUiSounds();

            AssetDatabase.SaveAssets();
            Debug.Log($"[UiKitGenerator] Generated {Frames.Length} frames, {iconPixels.Count} icons, atlas and TMP sprite asset.");
        }

        public static Sprite LoadFrame(string name) => AssetDatabase.LoadAssetAtPath<Sprite>(FramePath(name));
        public static Sprite LoadIcon(string name) => AssetDatabase.LoadAssetAtPath<Sprite>($"{ICONS_DIR}/icon_{name}.png");

        public static Material EnsureSurfaceMaterial()
        {
            Shader shader = Shader.Find("ProjectB/UI/ToySurface");
            if (shader == null)
            {
                Debug.LogWarning("[UiKitGenerator] ProjectB/UI/ToySurface shader not found.");
                return null;
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(SURFACE_MATERIAL_PATH);
            bool isNew = mat == null;
            if (isNew)
            {
                mat = new Material(shader) { name = "UiToySurface" };
                AssetDatabase.CreateAsset(mat, SURFACE_MATERIAL_PATH);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static Material EnsureButtonMaterial()
        {
            Shader shader = Shader.Find("ProjectB/UI/ToySurface");
            if (shader == null)
            {
                Debug.LogWarning("[UiKitGenerator] ProjectB/UI/ToySurface shader not found.");
                return null;
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(BUTTON_MATERIAL_PATH);
            bool isNew = mat == null;
            if (isNew)
            {
                mat = new Material(shader) { name = "UiButtonSurface" };
                AssetDatabase.CreateAsset(mat, BUTTON_MATERIAL_PATH);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.SetColor("_ShadowColor", new Color(0.020f, 0.022f, 0.075f, 1f));
            mat.SetFloat("_ShadowOpacity", 1.0f);
            mat.SetFloat("_LedgeDepth", 1.08f);
            mat.SetFloat("_FaceGradient", 1.15f);
            mat.SetFloat("_HighlightStrength", 0.85f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ frames

        private static Color32[] DrawFrame(FrameSpec spec)
        {
            int w = spec.width, h = spec.height;
            var buf = new Color32[w * h];
            switch (spec.name)
            {
                case "kit_panel": FillSurfaceBlock(buf, w, h, SurfaceKitSpec.Panel); break;
                case "kit_card": FillSurfaceBlock(buf, w, h, SurfaceKitSpec.Card); break;
                case "kit_row": FillSurfaceBlock(buf, w, h, SurfaceKitSpec.Row); break;
                case "kit_button":
                    FillButtonBlock(buf, w, h, ButtonKitSpec.CornerRadius, ButtonKitSpec.Ledge, ButtonKitSpec.ShadowHeight, ButtonKitSpec.ShadowOffsetY);
                    break;
                case "kit_button_pressed":
                    FillButtonBlock(buf, w, h, ButtonKitSpec.CornerRadius, ButtonKitSpec.PressedLedge, ButtonKitSpec.PressedShadowHeight, ButtonKitSpec.PillShadowOffsetY);
                    break;
                case "kit_pill":
                    FillButtonBlock(buf, w, h, ButtonKitSpec.PillCornerRadius, ButtonKitSpec.PillLedge, ButtonKitSpec.PillShadowHeight, ButtonKitSpec.PillShadowOffsetY);
                    break;
                case "kit_circle":
                    FillButtonCircle(buf, w, h, ButtonKitSpec.Ledge, ButtonKitSpec.CircleShadowHeight, ButtonKitSpec.ShadowOffsetY);
                    break;
                case "kit_slot_frame": FillRing(buf, w, h, 20f, 5.5f); break;
                case "kit_bar_frame": FillBarFrame(buf, w, h); break;
                case "kit_bar_fill": FillBarFill(buf, w, h); break;
                case "kit_hp_frame": FillHpBarFrame(buf, w, h); break;
                case "kit_hp_fill": FillHpBarFill(buf, w, h); break;
                case "kit_solid": Fill(buf, new Color32(255, 255, 255, 255)); break;
                case "kit_glow": FillGlow(buf, w, h, 0.5f); break;
                case "kit_outline": FillRing(buf, w, h, 26f, 6.5f); break;
                case "kit_knob":
                    FillButtonCircle(buf, w, h, ButtonKitSpec.KnobLedge, ButtonKitSpec.KnobShadowHeight, ButtonKitSpec.PillShadowOffsetY);
                    break;
                case "kit_ring_thin": FillCircleRing(buf, w, h, 12f); break;
                case "kit_disc": FillDisc(buf, w, h); break;
                case "kit_vignette": FillVignette(buf, w, h); break;
                case "kit_starfield": FillStarfield(buf, w, h); break;
                case "kit_squircle":
                    FillButtonBlock(buf, w, h, ButtonKitSpec.CornerRadius, ButtonKitSpec.Ledge, ButtonKitSpec.ShadowHeight, ButtonKitSpec.ShadowOffsetY);
                    break;
                case "kit_slot_dashed": FillDashedSlot(buf, w, h, 20f, 4.0f); break;
                case "kit_card_header": FillCardHeader(buf, w, h, SurfaceKitSpec.Card.radius, SurfaceKitSpec.CardHeaderOutline); break;
                case "kit_shine": FillShine(buf, w, h); break;
                case "kit_ribbon_tail": FillRibbonTail(buf, w, h); break;
                case "kit_menu_bg": FillMenuBg(buf, w, h); break;
                case "kit_pip": FillSurfaceBlock(buf, w, h, SurfaceKitSpec.Pip); break;
                case "kit_grad_left": FillScrimGradientLeft(buf, w, h); break;
                case "kit_grad_top": FillScrimGradientTop(buf, w, h); break;
                case "kit_grad_bottom": FillScrimGradientBottom(buf, w, h); break;
                case "kit_soft_plate": FillSoftPlate(buf, w, h, SoftPlateSpec.Fade); break;
                case "kit_level_ribbon": FillBookmarkRibbon(buf, w, h); break;
                case BossHpBarSpec.FrameName: BossHpBarArt.DrawFrame(buf, w, h); break;
                case BossBadgeSpec.BadgeName: BossTrackArt.DrawBadge(buf, w, h, false); break;
                case BossBadgeSpec.PingName: BossTrackArt.DrawBadge(buf, w, h, true); break;
                case BossBadgeSpec.TwinkleName: BossTrackArt.DrawTwinkle(buf, w, h); break;
                case BossTrackBarSpec.FrameName: BossTrackArt.DrawTrackFrame(buf, w, h); break;
                case BossTrackBarSpec.FillName: BossTrackArt.DrawTrackFill(buf, w, h); break;
                case TimeBadgeSpec.TimePillName: GameOverBadgeArt.DrawTimePill(buf, w, h); break;
                case TimeBadgeSpec.BestPillName: GameOverBadgeArt.DrawBestPill(buf, w, h); break;
                case TimeBadgeSpec.ShineName: GameOverBadgeArt.DrawShine(buf, w, h); break;
                case TimeBadgeSpec.GlowName: GameOverBadgeArt.DrawGlow(buf, w, h); break;
                case TimeBadgeSpec.RimLightName: GameOverBadgeArt.DrawRimLight(buf, w, h); break;
                case TimeBadgeSpec.StopwatchName: GameOverBadgeArt.DrawStopwatch(buf, w, h); break;
                case TimeBadgeSpec.StarName: GameOverBadgeArt.DrawStar(buf, w, h); break;
                case TipOrnamentSpec.OrnamentName: GameOverBadgeArt.DrawOrnament(buf, w, h); break;
                case TipOrnamentSpec.InfoName: GameOverBadgeArt.DrawInfo(buf, w, h); break;
                case RunStatsSpec.PanelName: RunStatsArt.DrawPanel(buf, w, h); break;
                case RunStatsSpec.MaskName: RunStatsArt.DrawBandMask(buf, w, h); break;
                case RunStatsSpec.StripesName: RunStatsArt.DrawStripes(buf, w, h); break;
                case RunStatsSpec.TabName: RunStatsArt.DrawTab(buf, w, h); break;
                case RunStatsSpec.RowName: RunStatsArt.DrawRow(buf, w, h); break;
                case RunStatsSpec.MedalName: RunStatsArt.DrawMedal(buf, w, h); break;
                case LevelUpScreenSpec.FaceName: LevelUpScreenArt.DrawFace(buf, w, h, LevelUpScreenSpec.CardRadius); break;
                case LevelUpScreenSpec.RimName: LevelUpScreenArt.DrawRing(buf, w, h, LevelUpScreenSpec.CardRadius, LevelUpScreenSpec.CardRim); break;
                case LevelUpScreenSpec.IconRimName: LevelUpScreenArt.DrawRing(buf, w, h, LevelUpScreenSpec.IconRadius, LevelUpScreenSpec.IconRim); break;
                case LevelUpScreenSpec.SmallFaceName: LevelUpScreenArt.DrawFace(buf, w, h, LevelUpScreenSpec.SmallRadius); break;
                case LevelUpScreenSpec.SmallRimName: LevelUpScreenArt.DrawRing(buf, w, h, LevelUpScreenSpec.SmallRadius, LevelUpScreenSpec.SmallRim); break;
                case LevelUpScreenSpec.HeaderName: LevelUpScreenArt.DrawHeader(buf, w, h); break;
                case LevelUpScreenSpec.TabName: LevelUpScreenArt.DrawTab(buf, w, h); break;
                case LevelUpScreenSpec.TabRimName: LevelUpScreenArt.DrawTabRim(buf, w, h); break;
                case LevelUpScreenSpec.WideStripesName: LevelUpScreenArt.DrawWideStripes(buf, w, h); break;
                case LevelUpScreenSpec.ThinStripesName: LevelUpScreenArt.DrawThinStripes(buf, w, h); break;
                case LevelUpScreenSpec.SparkleName: LevelUpScreenArt.DrawSparkle(buf, w, h); break;
                case LevelUpScreenSpec.BannerName: LevelUpScreenArt.DrawBanner(buf, w, h); break;
                case LevelUpScreenSpec.WingName: LevelUpScreenArt.DrawWing(buf, w, h); break;
                case LevelUpScreenSpec.GlowName: LevelUpScreenArt.DrawGlow(buf, w, h); break;
                case BreakdownSpec.PanelName: BreakdownArt.DrawPanel(buf, w, h); break;
                case BreakdownSpec.RimName: BreakdownArt.DrawRim(buf, w, h); break;
                case BreakdownSpec.HalftoneName: BreakdownArt.DrawHalftone(buf, w, h); break;
                case BreakdownSpec.BarName: BreakdownArt.DrawBar(buf, w, h); break;
                case BreakdownSpec.BarRimName: BreakdownArt.DrawBarRim(buf, w, h); break;
                case BreakdownSpec.BarGlowName: BreakdownArt.DrawBarGlow(buf, w, h); break;
                case GradientButtonSpec.FaceName: GradientButtonArt.DrawFace(buf, w, h); break;
                case GradientButtonSpec.RimName: GradientButtonArt.DrawRim(buf, w, h); break;
                case GradientButtonSpec.GlowName: GradientButtonArt.DrawGlow(buf, w, h); break;
                case GradientButtonSpec.CircleFaceName: GradientButtonArt.DrawCircle(buf, w, h, rim: false); break;
                case GradientButtonSpec.CircleRimName: GradientButtonArt.DrawCircle(buf, w, h, rim: true); break;
                case RestartIconSpec.Name: RestartIconArt.Draw(buf, w, h); break;
                default:
                    foreach (BossFillPalette palette in BossHpBarArt.Palettes)
                    {
                        string fillName = palette.bossId == null ? BossHpBarSpec.DefaultFillName : BossHpBarSpec.FillName(palette.bossId);
                        if (fillName == spec.name) BossHpBarArt.DrawFill(buf, w, h, palette);
                    }
                    break;
            }
            return buf;
        }

        /// <summary><see cref="ScrimSpec"/> alpha at <paramref name="t"/> (0 = screen edge, 1 = far end of the scrim).</summary>
        private static float ScrimAlpha(float t, float fadeStart)
        {
            float u = Mathf.Clamp01((t - fadeStart) / Mathf.Max(0.01f, 1f - fadeStart));
            return ScrimSpec.MaxAlpha * (1f - u * u * (3f - 2f * u));
        }

        private static void FillSoftPlate(Color32[] buf, int w, int h, float fade)
        {
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float ex = Mathf.Clamp01(Mathf.Min(x + 0.5f, w - x - 0.5f) / fade);
                float ey = Mathf.Clamp01(Mathf.Min(y + 0.5f, h - y - 0.5f) / fade);
                float a = ex * ex * (3f - 2f * ex) * (ey * ey * (3f - 2f * ey));
                buf[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }

        private static void FillScrimGradientLeft(Color32[] buf, int w, int h)
        {
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float t = w > 1 ? x / (w - 1f) : 0f;
                float a = ScrimSpec.LeftMaxAlpha
                    * Mathf.Pow(1f - Mathf.Pow(t, ScrimSpec.LeftHoldPower), ScrimSpec.LeftFadePower);
                buf[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
            }
        }

        private static void FillScrimGradientTop(Color32[] buf, int w, int h)
        {
            for (int y = 0; y < h; y++)
            {
                float fromTop = h > 1 ? 1f - y / (h - 1f) : 0f;
                float a = ScrimAlpha(fromTop, ScrimSpec.TopFadeStart);
                Color32 c = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
                for (int x = 0; x < w; x++) buf[y * w + x] = c;
            }
        }

        private static void FillScrimGradientBottom(Color32[] buf, int w, int h)
        {
            for (int y = 0; y < h; y++)
            {
                float fromBottom = h > 1 ? y / (h - 1f) : 0f;
                float a = ScrimAlpha(fromBottom, ScrimSpec.BottomFadeStart);
                Color32 c = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
                for (int x = 0; x < w; x++) buf[y * w + x] = c;
            }
        }

        /// <summary>
        /// Clean modern PLAY-style toy button 9-slice encoded for <c>ProjectB/UI/ToySurface</c> using
        /// <see cref="ButtonKitSpec"/>: soft drop shadow (0.00), optional outline (0.05), rich 3D bottom lip (0.38),
        /// smooth face gradient (0.72..0.78), and subtle top specular bevel (0.78..1.00).
        /// </summary>
        private static void FillButtonBlock(Color32[] buf, int w, int h, float r, float ledge, float shadowHeight, float shadowOffsetY)
        {
            float padX = ButtonKitSpec.PadX;
            float padTop = ButtonKitSpec.PadTop;
            float outline = ButtonKitSpec.Outline;
            float bodyBottom = shadowHeight + 2f;
            float bodyW = w - padX * 2f;
            float bodyH = h - padTop - bodyBottom;
            r = Mathf.Min(r, Mathf.Min(bodyW, bodyH) * 0.5f);

            const float outlineLum = 0.05f;
            const float ledgeLum = 0.38f;
            const float botGradLum = 0.72f;
            const float topGradLum = 0.78f;

            float faceBottom = bodyBottom + outline + ledge;
            float faceTop = h - padTop - outline;
            float faceW = Mathf.Max(1f, bodyW - outline * 2f);
            float faceH = Mathf.Max(1f, faceTop - faceBottom);
            float faceR = Mathf.Max(1f, r - outline);
            float hiHeight = ButtonKitSpec.HighlightHeight;
            float hiPeakLum = Mathf.Lerp(topGradLum, 1.00f, ButtonKitSpec.HighlightStrength);
            float blur = Mathf.Max(1f, ButtonKitSpec.ShadowBlur);

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float px = x + 0.5f;
                float py = y + 0.5f;

                float dOuter = RoundedRectSdf(px - padX, py - bodyBottom, bodyW, bodyH, r);
                float bodyAlpha = Mathf.Clamp01(0.5f - dOuter);

                float dShadow = RoundedRectSdf(px - padX, py - (bodyBottom - shadowOffsetY), bodyW, bodyH, r);
                float sT = Mathf.Clamp01(1f - dShadow / blur);
                float edgeFadeY = Mathf.Clamp01(py / 2f);
                float edgeFadeX = Mathf.Clamp01(Mathf.Min(px, w - px) / 2f);
                float shadowAlpha = sT * sT * ButtonKitSpec.ShadowAlpha * edgeFadeY * edgeFadeX;

                if (bodyAlpha <= 0f)
                {
                    buf[y * w + x] = shadowAlpha > 0.005f ? Lum(0.00f, shadowAlpha) : default;
                    continue;
                }

                float innerAlpha = 1f;
                if (outline > 0.01f)
                {
                    float dInner = RoundedRectSdf(px - padX - outline, py - (bodyBottom + outline), faceW, bodyH - outline * 2f, faceR);
                    innerAlpha = Mathf.Clamp01(0.5f - dInner);
                }

                float dFace = RoundedRectSdf(px - padX - outline, py - faceBottom, faceW, faceH, faceR);
                float faceAlpha = Mathf.Clamp01(0.5f - dFace);

                float tY = Mathf.Clamp01((py - faceBottom) / faceH);
                float faceLum = Mathf.Lerp(botGradLum, topGradLum, tY);

                float topDist = faceTop - py;
                if (topDist < hiHeight)
                {
                    float rim = 1f - Mathf.Clamp01(topDist / hiHeight);
                    faceLum = Mathf.Lerp(faceLum, hiPeakLum, rim);
                }

                float interiorLum = Mathf.Lerp(ledgeLum, faceLum, faceAlpha);
                float l = outline > 0.01f ? Mathf.Lerp(outlineLum, interiorLum, innerAlpha) : interiorLum;

                float outAlpha = Mathf.Max(bodyAlpha, shadowAlpha);
                float outLum = Mathf.Lerp(0.00f, l, bodyAlpha / Mathf.Max(0.001f, outAlpha));
                buf[y * w + x] = Lum(outLum, outAlpha);
            }
        }

        private static void FillButtonCircle(Color32[] buf, int w, int h, float ledge, float shadowHeight, float shadowOffsetY)
        {
            float cx = w * 0.5f;
            float r = Mathf.Min(w, h) * 0.5f - shadowHeight * 0.5f - ButtonKitSpec.PadX;
            float cy = h - ButtonKitSpec.PadTop - r;
            float outline = ButtonKitSpec.Outline;
            float innerR = Mathf.Max(1f, r - outline);
            float faceR = Mathf.Max(1f, innerR - ledge * 0.45f);
            float faceCy = cy + ledge * 0.45f;
            float hiHeight = ButtonKitSpec.HighlightHeight;
            float hiPeakLum = Mathf.Lerp(0.78f, 1.00f, ButtonKitSpec.HighlightStrength);
            float blur = Mathf.Max(1f, ButtonKitSpec.ShadowBlur);

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float px = x + 0.5f;
                float py = y + 0.5f;
                float dx = px - cx;
                float dy = py - cy;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float bodyAlpha = Mathf.Clamp01(0.5f - (dist - r));

                float sdy = py - (cy - shadowOffsetY);
                float dShadow = Mathf.Sqrt(dx * dx + sdy * sdy) - r;
                float sT = Mathf.Clamp01(1f - dShadow / blur);
                float edgeFadeY = Mathf.Clamp01(py / 2f);
                float edgeFadeX = Mathf.Clamp01(Mathf.Min(px, w - px) / 2f);
                float shadowAlpha = sT * sT * ButtonKitSpec.ShadowAlpha * edgeFadeY * edgeFadeX;

                if (bodyAlpha <= 0f)
                {
                    buf[y * w + x] = shadowAlpha > 0.005f ? Lum(0.00f, shadowAlpha) : default;
                    continue;
                }

                float innerAlpha = outline > 0.01f ? Mathf.Clamp01(0.5f - (dist - innerR)) : 1f;
                float fdy = py - faceCy;
                float dFace = Mathf.Sqrt(dx * dx + fdy * fdy) - faceR;
                float faceAlpha = Mathf.Clamp01(0.5f - dFace);

                float tY = Mathf.Clamp01((py - (faceCy - faceR)) / Mathf.Max(1f, faceR * 2f));
                float faceLum = Mathf.Lerp(0.72f, 0.78f, tY);
                float topDist = faceCy + faceR - py;
                if (topDist < hiHeight)
                {
                    faceLum = Mathf.Lerp(faceLum, hiPeakLum, 1f - Mathf.Clamp01(topDist / hiHeight));
                }

                float interiorLum = Mathf.Lerp(0.38f, faceLum, faceAlpha);
                float l = outline > 0.01f ? Mathf.Lerp(0.05f, interiorLum, innerAlpha) : interiorLum;
                float outAlpha = Mathf.Max(bodyAlpha, shadowAlpha);
                float outLum = Mathf.Lerp(0.00f, l, bodyAlpha / Mathf.Max(0.001f, outAlpha));
                buf[y * w + x] = Lum(outLum, outAlpha);
            }
        }

        private static float RoundedRectSdf(float px, float py, float w, float h, float r)
        {
            float cx = Mathf.Abs(px - w * 0.5f) - (w * 0.5f - r);
            float cy = Mathf.Abs(py - h * 0.5f) - (h * 0.5f - r);
            float ox = Mathf.Max(cx, 0f), oy = Mathf.Max(cy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(cx, cy), 0f) - r;
        }

        private static Color32 Lum(float l, float a)
        {
            byte v = (byte)Mathf.RoundToInt(Mathf.Clamp01(l) * 255f);
            return new Color32(v, v, v, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
        }

        private static void Fill(Color32[] buf, Color32 c)
        {
            for (int i = 0; i < buf.Length; i++) buf[i] = c;
        }

        // Glossy toy-vector 9-slice block for containers (UI Kit v4, decoded by ProjectB/UI/ToySurface):
        // Perceptual luminance anchors: 0.00 shadow, 0.05 outline, 0.38 3D bottom ledge, 0.72..0.77 face, 0.78..1.00 top bevel.
        /// <summary>Container surface from a <see cref="SurfaceShape"/> (see <see cref="SurfaceKitSpec"/>).</summary>
        private static void FillSurfaceBlock(Color32[] buf, int w, int h, SurfaceShape spec)
        {
            float padX = spec.padX;
            float padTop = spec.padTop;
            float outline = spec.outline;
            float ledge = spec.ledge;
            float bodyBottom = spec.shadowSpace + (spec.shadowSpace > 0f ? 2f : padTop);
            float bodyH = h - padTop - bodyBottom;
            float bodyW = w - padX * 2f;
            float r = Mathf.Min(spec.radius, Mathf.Min(bodyW, bodyH) * 0.5f);

            const float outlineLum = 0.05f;
            const float ledgeLum = 0.38f;
            const float botGradLum = 0.72f;
            const float topGradLum = 0.77f;

            float faceBottom = bodyBottom + outline + ledge;
            float faceTop = h - padTop - outline;
            float faceH = Mathf.Max(1f, faceTop - faceBottom);
            float faceR = Mathf.Max(1f, r - outline);
            float blur = Mathf.Max(1f, spec.shadowBlur);
            // Inset the shadow sideways so it lives below the body and never clips at the texture's side edges.
            float shadowInset = Mathf.Min(blur * 0.6f, bodyW * 0.25f);

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;

                float dOuter = RoundedRectSdf(px - padX, py - bodyBottom, bodyW, bodyH, r);
                float bodyAlpha = Mathf.Clamp01(0.5f - dOuter);

                float shadowAlpha = 0f;
                if (spec.shadowAlpha > 0f)
                {
                    float dShadow = RoundedRectSdf(px - padX - shadowInset, py - (bodyBottom - spec.shadowOffsetY),
                        bodyW - shadowInset * 2f, bodyH, r);
                    float sT = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((dShadow + blur * 0.35f) / blur));
                    float edgeFadeY = Mathf.Clamp01(py / 2.0f);
                    shadowAlpha = sT * spec.shadowAlpha * edgeFadeY;
                }

                if (bodyAlpha <= 0f)
                {
                    buf[y * w + x] = shadowAlpha > 0.004f ? Lum(0.00f, shadowAlpha) : default;
                    continue;
                }

                float dInner = RoundedRectSdf(px - padX - outline, py - (bodyBottom + outline), bodyW - outline * 2f, bodyH - outline * 2f, faceR);
                float innerAlpha = outline > 0f ? Mathf.Clamp01(0.5f - dInner) : 1f;

                float dFace = RoundedRectSdf(px - padX - outline, py - faceBottom, bodyW - outline * 2f, faceH, faceR);
                float faceAlpha = ledge > 0f ? Mathf.Clamp01(0.5f - dFace) : 1f;

                float tY = Mathf.Clamp01((py - faceBottom) / faceH);
                float faceLum = Mathf.Lerp(botGradLum, topGradLum, tY);

                // Thin, soft light along the top inner edge (no side bevel — keeps containers calm).
                if (spec.highlight > 0f && spec.highlightStrength > 0f)
                {
                    float topDist = faceTop - py;
                    if (topDist < spec.highlight)
                    {
                        float rim = (1f - Mathf.Clamp01(topDist / spec.highlight)) * spec.highlightStrength;
                        faceLum = Mathf.Lerp(faceLum, 1.00f, rim);
                    }
                }

                float interiorLum = Mathf.Lerp(ledgeLum, faceLum, faceAlpha);
                float l = Mathf.Lerp(outlineLum, interiorLum, innerAlpha);

                float outAlpha = Mathf.Max(bodyAlpha, shadowAlpha);
                float outLum = Mathf.Lerp(0.00f, l, bodyAlpha / Mathf.Max(0.001f, outAlpha));
                buf[y * w + x] = Lum(outLum, outAlpha);
            }
        }

        private static void FillDashedSlot(Color32[] buf, int w, int h, float r, float thickness)
        {
            float pad = 2f;
            float bw = w - pad * 2f;
            float bh = h - pad * 2f;
            float halfW = w * 0.5f;
            float halfH = h * 0.5f;
            float straightLimitX = bw * 0.5f - r;
            float straightLimitY = bh * 0.5f - r;

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float d = RoundedRectSdf(px - pad, py - pad, bw, bh, r);
                float ring = Mathf.Min(Mathf.Clamp01(0.5f - d), Mathf.Clamp01(0.5f + d + thickness));
                if (ring <= 0f) { buf[y * w + x] = default; continue; }

                float ax = Mathf.Abs(px - halfW);
                float ay = Mathf.Abs(py - halfH);
                float dashMask = 1f;
                // Keep corners solid; dash straight sides cleanly so 9-slice tiles evenly.
                if (ax < straightLimitX && ay >= straightLimitY - thickness)
                {
                    float phase = Mathf.Repeat(px, 10f);
                    dashMask = phase < 6f ? 1f : 0f;
                }
                else if (ay < straightLimitY && ax >= straightLimitX - thickness)
                {
                    float phase = Mathf.Repeat(py, 10f);
                    dashMask = phase < 6f ? 1f : 0f;
                }
                buf[y * w + x] = ring * dashMask > 0.01f ? Lum(1f, ring * dashMask) : default;
            }
        }

        private static void FillCardHeader(Color32[] buf, int w, int h, float r, float outline)
        {
            float padX = 4f;
            float padTop = 2f;
            float bw = w - padX * 2f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                // Top-rounded, bottom-flat SDF matching kit_card outer width (padX = 4, padTop = 2).
                float testY = py < h * 0.5f ? h * 0.5f : py;
                float dTop = RoundedRectSdf(px - padX, testY - padTop, bw, h - padTop * 2f, r);
                float dBottom = -py;
                float d = Mathf.Max(dTop, dBottom);
                float alpha = Mathf.Clamp01(0.5f - d);
                if (alpha <= 0f) { buf[y * w + x] = default; continue; }

                bool bottomLine = outline > 0f && py < 5.5f;
                float dInnerTop = RoundedRectSdf(px - padX - outline, testY - padTop, bw - outline * 2f, h - padTop - outline, Mathf.Max(1f, r - outline));
                float innerAlpha = bottomLine ? 0f : Mathf.Clamp01(0.5f - dInnerTop);

                float tY = Mathf.Clamp01(py / (h - padTop - outline));
                float faceLum = Mathf.Lerp(0.72f, 0.78f, tY);
                float topDist = (h - padTop - outline) - py;
                float hi = Mathf.Max(0.5f, SurfaceKitSpec.Card.highlight);
                if (topDist < hi) faceLum = Mathf.Lerp(faceLum, 1.00f, (1f - Mathf.Clamp01(topDist / hi)) * SurfaceKitSpec.Card.highlightStrength);

                float l = Mathf.Lerp(0.05f, faceLum, innerAlpha);
                buf[y * w + x] = Lum(l, alpha);
            }
        }

        private static void FillShine(Color32[] buf, int w, int h)
        {
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float nx = (x + 0.5f) / w - 0.5f;
                float ny = (y + 0.5f) / h - 0.5f;
                float u = nx * 0.84f + ny * 0.54f;
                float beam = Mathf.Exp(-(u * u) / 0.045f);
                float edgeFade = Mathf.Clamp01(1f - Mathf.Abs(nx) * 2f) * Mathf.Clamp01(1f - Mathf.Abs(ny) * 0.4f);
                float a = beam * Mathf.Sqrt(edgeFade) * 0.34f;
                buf[y * w + x] = a > 0.005f ? Lum(1f, a) : default;
            }
        }

        private static void FillBookmarkRibbon(Color32[] buf, int w, int h)
        {
            float cx = w * 0.5f;
            float halfW = (w - BookmarkRibbonSpec.PadX * 2f) * 0.5f;
            float yTop = h - BookmarkRibbonSpec.PadTop;
            float yBotTip = BookmarkRibbonSpec.ShadowSpace + 2f;
            float yNotch = yBotTip + BookmarkRibbonSpec.NotchDepth;
            float segLen = Mathf.Sqrt(halfW * halfW + BookmarkRibbonSpec.NotchDepth * BookmarkRibbonSpec.NotchDepth);

            float BookmarkSdf(float px, float py, out float dSlantOut)
            {
                float dx = Mathf.Abs(px - cx);
                float dSide = dx - halfW;
                float dTop = py - yTop;
                dSlantOut = ((yNotch - py) * halfW - dx * BookmarkRibbonSpec.NotchDepth) / segLen;
                return Mathf.Max(Mathf.Max(dSide, dTop), dSlantOut);
            }

            float blur = Mathf.Max(1f, BookmarkRibbonSpec.ShadowBlur);
            float faceRange = Mathf.Max(1f, yTop - (yBotTip + BookmarkRibbonSpec.Ledge));

            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float px = x + 0.5f;
                float py = y + 0.5f;

                float dOuter = BookmarkSdf(px, py, out float dSlant);
                float bodyAlpha = Mathf.Clamp01(0.5f - dOuter);

                float dShadow = BookmarkSdf(px, py + BookmarkRibbonSpec.ShadowOffsetY, out _);
                float sT = Mathf.Clamp01(1f - dShadow / blur);
                float edgeFadeY = Mathf.Clamp01(py / 2f);
                float edgeFadeX = Mathf.Clamp01(Mathf.Min(px, w - px) / 2f);
                float shadowAlpha = sT * sT * BookmarkRibbonSpec.ShadowAlpha * edgeFadeY * edgeFadeX;

                if (bodyAlpha <= 0f)
                {
                    buf[y * w + x] = shadowAlpha > 0.005f ? Lum(0.00f, shadowAlpha) : default;
                    continue;
                }

                float faceAlpha = Mathf.Clamp01(0.5f - (dSlant + BookmarkRibbonSpec.Ledge));
                float tY = Mathf.Clamp01((py - (yBotTip + BookmarkRibbonSpec.Ledge)) / faceRange);
                float faceLum = Mathf.Lerp(0.72f, 0.78f, tY);

                float topDist = yTop - py;
                if (BookmarkRibbonSpec.TopFoldShadow > 0f && topDist < BookmarkRibbonSpec.TopFoldShadow)
                {
                    faceLum = Mathf.Lerp(0.60f, faceLum, Mathf.Clamp01(topDist / BookmarkRibbonSpec.TopFoldShadow));
                }

                float l = Mathf.Lerp(0.38f, faceLum, faceAlpha);
                float outAlpha = Mathf.Max(bodyAlpha, shadowAlpha);
                float outLum = Mathf.Lerp(0.00f, l, bodyAlpha / Mathf.Max(0.001f, outAlpha));
                buf[y * w + x] = Lum(outLum, outAlpha);
            }
        }

        private static void FillRibbonTail(Color32[] buf, int w, int h)
        {
            // Right-pointing swallowtail banner wing with top/bottom dark outline and darker inner fold triangle.
            float padY = 8f;
            float left = 0f;
            float right = w - 2f;
            float notchX = w * 0.72f;
            float midY = h * 0.5f;
            float top = h - padY;
            float bot = padY;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float dyMid = Mathf.Abs(py - midY);
                float maxX = Mathf.Lerp(notchX, right, Mathf.Clamp01(dyMid / (midY - padY)));
                float dX = px - maxX;
                float dTop = py - top;
                float dBot = bot - py;
                float dLeft = left - px;
                float d = Mathf.Max(Mathf.Max(dX, dLeft), Mathf.Max(dTop, dBot));
                float alpha = Mathf.Clamp01(0.5f - d);
                if (alpha <= 0f) { buf[y * w + x] = default; continue; }

                bool onOutline = d > -5.5f && px > 2f;
                bool foldShadow = py < bot + 14f && px < w * 0.35f;
                float l = onOutline ? 0.05f : (foldShadow ? 0.38f : 0.76f);
                buf[y * w + x] = Lum(l, alpha);
            }
        }

        private static void FillMenuBg(Color32[] buf, int w, int h)
        {
            Color center = new Color(0.184f, 0.192f, 0.447f, 1f); // #2F3172
            Color mid = new Color(0.110f, 0.110f, 0.286f, 1f);    // #1C1C49
            Color edge = new Color(0.067f, 0.063f, 0.169f, 1f);   // #11102B
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float nx = (x + 0.5f) / w - 0.5f;
                float ny = (y + 0.5f) / h - 0.52f;
                float r = Mathf.Clamp01(Mathf.Sqrt(nx * nx * 1.15f + ny * ny * 0.95f) * 1.45f);
                Color c = r < 0.48f
                    ? Color.Lerp(center, mid, r / 0.48f)
                    : Color.Lerp(mid, edge, (r - 0.48f) / 0.52f);
                buf[y * w + x] = new Color32(
                    (byte)Mathf.RoundToInt(c.r * 255f),
                    (byte)Mathf.RoundToInt(c.g * 255f),
                    (byte)Mathf.RoundToInt(c.b * 255f),
                    255);
            }
            // Subtle sparse dust stars matching mockup.
            var rng = new System.Random(4242);
            for (int i = 0; i < 42; i++)
            {
                int sx = rng.Next(4, w - 4);
                int sy = rng.Next(4, h - 4);
                float a = 0.12f + (float)rng.NextDouble() * 0.25f;
                Color32 cur = buf[sy * w + sx];
                buf[sy * w + sx] = new Color32(
                    (byte)Mathf.Min(255, cur.r + Mathf.RoundToInt(a * 200f)),
                    (byte)Mathf.Min(255, cur.g + Mathf.RoundToInt(a * 200f)),
                    (byte)Mathf.Min(255, cur.b + Mathf.RoundToInt(a * 240f)),
                    255);
            }
        }

        private static void FillRing(Color32[] buf, int w, int h, float r, float thickness)
        {
            float pad = 1f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = RoundedRectSdf(x + 0.5f - pad, y + 0.5f - pad, w - pad * 2, h - pad * 2, r);
                float outer = Mathf.Clamp01(0.5f - d);
                float inner = Mathf.Clamp01(0.5f + d + thickness);
                float alpha = Mathf.Min(outer, inner);
                buf[y * w + x] = alpha > 0f ? Lum(1f, alpha) : default;
            }
        }

        private static void FillDisc(Color32[] buf, int w, int h)
        {
            float cx = w * 0.5f, cy = h * 0.5f, r = w * 0.5f - 1f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                float alpha = Mathf.Clamp01(0.5f - (Mathf.Sqrt(dx * dx + dy * dy) - r));
                buf[y * w + x] = alpha > 0f ? Lum(1f, alpha) : default;
            }
        }

        private static void FillCircleRing(Color32[] buf, int w, int h, float thickness)
        {
            float cx = w * 0.5f, cy = h * 0.5f, r = w * 0.5f - 1f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                float d = Mathf.Sqrt(dx * dx + dy * dy) - r;
                float alpha = Mathf.Min(Mathf.Clamp01(0.5f - d), Mathf.Clamp01(0.5f + d + thickness));
                buf[y * w + x] = alpha > 0f ? Lum(1f, alpha) : default;
            }
        }

        private static void FillBarFrame(Color32[] buf, int w, int h)
        {
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = BarFrameSdf(x + 0.5f, y + 0.5f, w, h);
                float alpha = Mathf.Clamp01(0.5f - d);
                if (alpha <= 0f) { buf[y * w + x] = default; continue; }
                // Dark outline (matches the block kit) + recessed track with an inner top shadow.
                float l = -d < 5.5f ? Mathf.Lerp(0.72f, 0.05f, Mathf.Clamp01(5.8f + d)) : (y > h - 11 ? 0.38f : 0.72f);
                buf[y * w + x] = Lum(l, alpha);
            }
        }

        /// <summary>Signed distance to the edge of <c>kit_bar_frame</c> in its own pixels (negative inside).</summary>
        private static float BarFrameSdf(float px, float py, float w, float h) =>
            RoundedRectSdf(px - 1f, py - 1f, w - 2f, h - 2f, h * 0.5f - 1f);

        /// <summary>Fill shading of every bar: flat face with a bright top band; <paramref name="t"/> is 0 at the bottom.</summary>
        internal static float BarFillLum(float t) => t >= 0.70f ? 0.95f : Mathf.Lerp(0.72f, 0.77f, t / 0.70f);

        private static void FillBarFill(Color32[] buf, int w, int h)
        {
            for (int y = 0; y < h; y++)
            {
                float l = BarFillLum((float)y / (h - 1));
                for (int x = 0; x < w; x++) buf[y * w + x] = Lum(l, 1f);
            }
        }

        /// <summary>Signed distance (reference units) to the HP fill's rounded rect, in bar coordinates.</summary>
        private static float HpFillSdf(float barX, float barY)
        {
            const float o = HpBarSpec.Outline;
            return RoundedRectSdf(barX - o, barY - o, HpBarSpec.BarWidth - 2f * o, HpBarSpec.BarHeight - 2f * o,
                HpBarSpec.FillCornerRadius);
        }

        private static void FillHpBarFrame(Color32[] buf, int w, int h)
        {
            const float s = HpBarSpec.Scale;
            const float outerRadius = HpBarSpec.FillCornerRadius + HpBarSpec.Outline;
            float shadowFrom = HpBarSpec.BarHeight - HpBarSpec.Outline - HpBarSpec.TrackTopShadow;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float bx = (x + 0.5f) / s, by = (y + 0.5f) / s;
                float d = RoundedRectSdf(bx, by, HpBarSpec.BarWidth, HpBarSpec.BarHeight, outerRadius);
                float alpha = Mathf.Clamp01(0.5f - d * s);
                if (alpha <= 0f) { buf[y * w + x] = default; continue; }
                // Same luminance code as kit_bar_frame: dark outline, recessed track with an inner top shadow.
                float track = by > shadowFrom ? 0.38f : 0.72f;
                float l = Mathf.Lerp(track, 0.05f, Mathf.Clamp01(0.5f + HpFillSdf(bx, by) * s));
                buf[y * w + x] = Lum(l, alpha);
            }
        }

        private static void FillHpBarFill(Color32[] buf, int w, int h)
        {
            const float s = HpBarSpec.Scale;
            const float o = HpBarSpec.Outline;
            float trackHeight = HpBarSpec.BarHeight - 2f * o;
            for (int y = 0; y < h; y++)
            {
                float by = (y + 0.5f) / s;
                float l = BarFillLum(Mathf.Clamp01((by - o) / trackHeight));
                for (int x = 0; x < w; x++)
                {
                    float alpha = Mathf.Clamp01(0.5f - HpFillSdf(o + (x + 0.5f) / s, by) * s);
                    buf[y * w + x] = alpha > 0f ? Lum(l, alpha) : default;
                }
            }
        }

        private static void FillGlow(Color32[] buf, int w, int h, float power)
        {
            float cx = w * 0.5f, cy = h * 0.5f, r = w * 0.5f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                float t = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) / r);
                buf[y * w + x] = Lum(1f, Mathf.Pow(t, 1f / power) * t);
            }
        }

        private static void FillVignette(Color32[] buf, int w, int h)
        {
            float cx = w * 0.5f, cy = h * 0.5f, r = w * 0.72f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                float t = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / r);
                buf[y * w + x] = Lum(1f, t * t);
            }
        }

        private static void FillStarfield(Color32[] buf, int w, int h)
        {
            var rng = new System.Random(1313);
            for (int i = 0; i < 140; i++)
            {
                int x = rng.Next(w), y = rng.Next(h);
                float a = 0.25f + (float)rng.NextDouble() * 0.75f;
                bool big = rng.NextDouble() < 0.12;
                Plot(buf, w, h, x, y, a);
                if (big)
                {
                    Plot(buf, w, h, x + 1, y, a * 0.6f);
                    Plot(buf, w, h, x - 1, y, a * 0.6f);
                    Plot(buf, w, h, x, y + 1, a * 0.6f);
                    Plot(buf, w, h, x, y - 1, a * 0.6f);
                }
            }
        }

        private static void Plot(Color32[] buf, int w, int h, int x, int y, float a)
        {
            x = (x + w) % w;
            y = (y + h) % h;
            byte alpha = (byte)Mathf.Max(buf[y * w + x].a, Mathf.RoundToInt(a * 255f));
            buf[y * w + x] = new Color32(255, 255, 255, alpha);
        }

        // ------------------------------------------------------------------ import

        private static bool WritePngIfChanged(string assetPath, int w, int h, Color32[] pixels)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);

            if (File.Exists(assetPath))
            {
                byte[] existing = File.ReadAllBytes(assetPath);
                if (existing.Length == png.Length)
                {
                    bool identical = true;
                    for (int i = 0; i < png.Length; i++)
                    {
                        if (existing[i] != png[i])
                        {
                            identical = false;
                            break;
                        }
                    }
                    if (identical) return false;
                }
            }

            File.WriteAllBytes(assetPath, png);
            return true;
        }

        private static void WritePng(string assetPath, int w, int h, Color32[] pixels)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void ConfigureSprite(string assetPath, Vector4 border, bool repeat)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.spritePixelsPerUnit = 100f;
            importer.spriteBorder = border;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteGenerateFallbackPhysicsShape = false;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }

        private static void BuildSpriteAtlas()
        {
            try
            {
                if (EditorSettings.spritePackerMode != SpritePackerMode.SpriteAtlasV2)
                {
                    EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;
                }

                var atlas = new SpriteAtlasAsset();
                var folders = new UnityEngine.Object[]
                {
                    AssetDatabase.LoadAssetAtPath<DefaultAsset>(FRAMES_DIR),
                    AssetDatabase.LoadAssetAtPath<DefaultAsset>(ICONS_DIR)
                };
                atlas.Add(folders);
                SpriteAtlasAsset.Save(atlas, ATLAS_PATH);
                AssetDatabase.ImportAsset(ATLAS_PATH, ImportAssetOptions.ForceSynchronousImport);

                var importer = AssetImporter.GetAtPath(ATLAS_PATH) as SpriteAtlasImporter;
                if (importer != null)
                {
                    importer.includeInBuild = true;
                    importer.packingSettings = new SpriteAtlasPackingSettings
                    {
                        blockOffset = 1,
                        padding = 4,
                        enableRotation = false,
                        enableTightPacking = false,
                        enableAlphaDilation = true
                    };
                    importer.textureSettings = new SpriteAtlasTextureSettings
                    {
                        filterMode = FilterMode.Bilinear,
                        generateMipMaps = false,
                        readable = false,
                        sRGB = true
                    };
                    importer.SaveAndReimport();
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[UiKitGenerator] SpriteAtlas creation failed: {e.Message}");
            }
        }

        /// <summary>Packs the inline icons into one sheet and builds a TMP Sprite Asset (names = icon names).</summary>
        private static void BuildInlineSpriteAsset(Dictionary<string, Color32[]> iconPixels, Dictionary<string, int> iconSizes)
        {
            WriteInlineSpriteSheet(iconPixels, iconSizes, recreateAsset: true);
        }

        private static void WriteInlineSpriteSheet(Dictionary<string, Color32[]> iconPixels, Dictionary<string, int> iconSizes, bool recreateAsset)
        {
            const int cell = 128;
            int count = InlineSpriteIcons.Length;
            int columns = 4;
            int rows = Mathf.CeilToInt(count / (float)columns);
            int sheetW = columns * cell, sheetH = rows * cell;
            var sheet = new Color32[sheetW * sheetH];
            var rects = new List<KeyValuePair<string, Rect>>();

            for (int i = 0; i < count; i++)
            {
                string name = InlineSpriteIcons[i];
                if (!iconPixels.TryGetValue(name, out Color32[] src)) continue;
                int size = iconSizes[name];
                int col = i % columns, row = i / columns;
                int ox = col * cell, oy = sheetH - (row + 1) * cell;
                for (int y = 0; y < cell; y++)
                for (int x = 0; x < cell; x++)
                {
                    int sx = x * size / cell, sy = y * size / cell;
                    sheet[(oy + y) * sheetW + ox + x] = src[sy * size + sx];
                }
                rects.Add(new KeyValuePair<string, Rect>(name, new Rect(ox, oy, cell, cell)));
            }

            WritePng(SPRITE_SHEET_PATH, sheetW, sheetH, sheet);
            AssetDatabase.ImportAsset(SPRITE_SHEET_PATH, ImportAssetOptions.ForceSynchronousImport);

            var importer = AssetImporter.GetAtPath(SPRITE_SHEET_PATH) as TextureImporter;
            if (importer == null) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
#pragma warning disable 618
            importer.spritesheet = rects.Select(kv => new SpriteMetaData
            {
                name = kv.Key,
                rect = kv.Value,
                alignment = (int)SpriteAlignment.Custom,
                pivot = new Vector2(0f, 0.2f)
            }).ToArray();
#pragma warning restore 618
            importer.SaveAndReimport();

            if (!recreateAsset)
            {
                UpdateInlineSpriteAssetInPlace();
                AssetDatabase.SaveAssets();
                return;
            }

            var existing = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>(SPRITE_ASSET_PATH);
            if (existing != null) AssetDatabase.DeleteAsset(SPRITE_ASSET_PATH);

            Type menuType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("TMPro.EditorUtilities.TMP_SpriteAssetMenu", false))
                .FirstOrDefault(t => t != null);
            MethodInfo create = menuType?.GetMethod("CreateSpriteAssetFromSelectedObject", BindingFlags.NonPublic | BindingFlags.Static);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(SPRITE_SHEET_PATH);
            if (create == null || texture == null)
            {
                Debug.LogWarning("[UiKitGenerator] Could not create TMP sprite asset (TMP API changed).");
                return;
            }
            create.Invoke(null, new object[] { texture });
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Sprint 21.7e: brings the existing TMP sprite asset in line with the re-laid sheet without recreating it, so
        /// its GUID (TMP Settings, <c>UiTheme.iconSpriteAsset</c>) survives. Glyphs are matched by sprite name; new
        /// names get new glyphs. (TMP's own "Update Sprite Asset" adds a duplicate when a sprite is re-linked by name.)
        /// </summary>
        public static void UpdateInlineSpriteAssetInPlace()
        {
            var asset = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>(SPRITE_ASSET_PATH);
            if (asset == null) return;
            Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(SPRITE_SHEET_PATH).OfType<Sprite>().ToArray();
            if (sprites.Length == 0) return;

            List<TMP_SpriteGlyph> glyphs = asset.spriteGlyphTable;
            List<TMP_SpriteCharacter> characters = asset.spriteCharacterTable;
            uint nextIndex = 0;
            foreach (TMP_SpriteGlyph g in glyphs) nextIndex = Math.Max(nextIndex, g.index + 1);

            foreach (Sprite sprite in sprites)
            {
                var metrics = new UnityEngine.TextCore.GlyphMetrics(sprite.rect.width, sprite.rect.height,
                    -sprite.pivot.x, sprite.rect.height - sprite.pivot.y, sprite.rect.width);
                var rect = new UnityEngine.TextCore.GlyphRect(sprite.rect);
                TMP_SpriteCharacter character = characters.FirstOrDefault(c => c.name == sprite.name);
                TMP_SpriteGlyph glyph = character != null ? glyphs.FirstOrDefault(g => g.index == character.glyphIndex) : null;
                if (glyph != null)
                {
                    glyph.sprite = sprite;
                    glyph.glyphRect = rect;
                    glyph.metrics = metrics;
                    continue;
                }

                glyph = new TMP_SpriteGlyph { index = nextIndex++, metrics = metrics, glyphRect = rect, scale = 1f, sprite = sprite };
                glyphs.Add(glyph);
                character = new TMP_SpriteCharacter(0xFFFE, glyph) { name = sprite.name, scale = 1f };
                characters.Add(character);
            }

            asset.SortGlyphTable();
            asset.UpdateLookupTables();
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }

        // ------------------------------------------------------------------ audio

        public static void GenerateUiSounds()
        {
            WriteWav($"{AUDIO_DIR}/sfx_ui_confirm.wav", SynthConfirm());
            WriteWav($"{AUDIO_DIR}/sfx_ui_error.wav", SynthError());
            WriteWav($"{AUDIO_DIR}/sfx_ult_ready.wav", SynthUltReady());
            WriteWav($"{AUDIO_DIR}/sfx_hero_death.wav", SynthHeroDeath());
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        private const int SAMPLE_RATE = 44100;

        private static float[] SynthConfirm()
        {
            int n = (int)(SAMPLE_RATE * 0.16f);
            var s = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SAMPLE_RATE;
                float f = t < 0.06f ? 880f : 1318.5f;
                float local = t < 0.06f ? t : t - 0.06f;
                float env = Mathf.Exp(-local * 38f) * Mathf.Clamp01(local * 400f);
                s[i] = Mathf.Sin(2f * Mathf.PI * f * t) * env * 0.5f + Mathf.Sin(4f * Mathf.PI * f * t) * env * 0.12f;
            }
            return s;
        }

        private static float[] SynthError()
        {
            int n = (int)(SAMPLE_RATE * 0.2f);
            var s = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SAMPLE_RATE;
                float f = Mathf.Lerp(190f, 120f, t / 0.2f);
                phase += f / SAMPLE_RATE;
                float p = 2f * Mathf.PI * phase;
                float tone = (Mathf.Sin(p) + 0.26f * Mathf.Sin(3f * p) + 0.08f * Mathf.Sin(5f * p)) / 1.15f;
                float attack = Mathf.Clamp01(t / 0.008f);
                attack = 0.5f - 0.5f * Mathf.Cos(attack * Mathf.PI);
                float release = Mathf.Clamp01((0.2f - t) / 0.045f);
                release = 0.5f - 0.5f * Mathf.Cos(release * Mathf.PI);
                float cycle = (t % 0.08f) / 0.08f;
                float pulse = 0.5f + 0.5f * Mathf.Cos(2f * Mathf.PI * (cycle - 0.30f));
                float wobble = 0.42f + 0.58f * pulse;
                s[i] = tone * attack * release * wobble * 0.33f;
            }
            return s;
        }

        private static float[] SynthUltReady()
        {
            int n = (int)(SAMPLE_RATE * 0.42f);
            var s = new float[n];
            float[] notes = { 659.3f, 880f, 1318.5f };
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SAMPLE_RATE;
                float v = 0f;
                for (int k = 0; k < notes.Length; k++)
                {
                    float start = k * 0.07f;
                    if (t < start) continue;
                    float lt = t - start;
                    float env = Mathf.Exp(-lt * 9f) * Mathf.Clamp01(lt * 300f);
                    v += (Mathf.Sin(2f * Mathf.PI * notes[k] * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * notes[k] * 2.01f * t)) * env;
                }
                s[i] = v * 0.26f;
            }
            return s;
        }

        /// <summary>Sprint 20.10e: low thud, then a falling minor triad (A4 - F4 - D4) that fades over ~1.3 s.</summary>
        private static float[] SynthHeroDeath()
        {
            const float length = 1.3f;
            int n = (int)(SAMPLE_RATE * length);
            var s = new float[n];
            float[] notes = { 440f, 349.2f, 293.7f };
            float thudPhase = 0f;
            var noise = new System.Random(2010);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SAMPLE_RATE;
                float thudFreq = Mathf.Lerp(120f, 42f, Mathf.Clamp01(t / 0.25f));
                thudPhase += thudFreq / SAMPLE_RATE;
                float thudEnv = Mathf.Exp(-t * 14f) * Mathf.Clamp01(t * 600f);
                float thud = Mathf.Sin(2f * Mathf.PI * thudPhase) * thudEnv * 0.75f;
                float crack = ((float)noise.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 60f) * 0.25f;

                float chord = 0f;
                for (int k = 0; k < notes.Length; k++)
                {
                    float start = 0.08f + k * 0.16f;
                    if (t < start) continue;
                    float lt = t - start;
                    float env = Mathf.Exp(-lt * 2.6f) * Mathf.Clamp01(lt * 120f);
                    float f = notes[k] * (1f - 0.012f * lt);
                    chord += (Mathf.Sin(2f * Mathf.PI * f * t) + 0.35f * Mathf.Sin(2f * Mathf.PI * f * 0.5f * t)
                        + 0.12f * Mathf.Sin(2f * Mathf.PI * f * 2f * t)) * env;
                }
                float tail = Mathf.Clamp01((length - t) / 0.25f);
                s[i] = (thud + crack + chord * 0.22f) * tail * 0.8f;
            }
            return s;
        }

        private static void WriteWav(string path, float[] samples)
        {
            using (var stream = new FileStream(path, FileMode.Create))
            using (var w = new BinaryWriter(stream))
            {
                int dataSize = samples.Length * 2;
                w.Write(new[] { 'R', 'I', 'F', 'F' });
                w.Write(36 + dataSize);
                w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(SAMPLE_RATE);
                w.Write(SAMPLE_RATE * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(new[] { 'd', 'a', 't', 'a' });
                w.Write(dataSize);
                for (int i = 0; i < samples.Length; i++)
                {
                    w.Write((short)Mathf.RoundToInt(Mathf.Clamp(samples[i], -1f, 1f) * 32000f));
                }
            }
        }

        public static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string parent = Path.GetDirectoryName(assetPath).Replace('\\', '/');
            string leaf = Path.GetFileName(assetPath);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}

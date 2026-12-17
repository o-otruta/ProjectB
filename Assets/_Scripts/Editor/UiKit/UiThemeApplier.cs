using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using ProjectB.Data;
using ProjectB.UI;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// Sprint 13.1 — <c>ProjectB/UI/Apply Theme</c>: creates / refreshes <c>Resources/UiTheme.asset</c> from the
    /// generated kit and fonts, makes the theme fonts the TMP defaults, then repaints and re-fonts both scenes and all
    /// UI prefabs in one click: every Themed* component re-applies the theme, LiberationSans texts move to the theme
    /// fonts and builtin <c>UISprite</c> / <c>Background</c> / <c>Knob</c> images move to kit sprites.
    /// </summary>
    public static class UiThemeApplier
    {
        public const string THEME_PATH = "Assets/Resources/" + UiTheme.RESOURCE_PATH + ".asset";
        public const string TMP_SETTINGS_PATH = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        public const string AUDIO_CATALOG_PATH = "Assets/Resources/AudioCatalog.asset";
        public static readonly string[] ScenePaths = { "Assets/_Scenes/MainMenu.unity", "Assets/_Scenes/Gameplay.unity" };
        public const string UI_PREFAB_DIR = "Assets/_Prefabs/UI";

        [MenuItem("ProjectB/UI/Apply Theme")]
        public static void ApplyThemeMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string previous = SceneManager.GetActiveScene().path;
            UiTheme theme = EnsureThemeAsset();
            int prefabs = ApplyToPrefabs(theme);
            int scenes = 0;
            foreach (string path in ScenePaths)
            {
                Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                // Opening a scene in Single mode can unload the theme asset; a destroyed reference compares equal to null
                // and every ApplyTheme(theme) would silently skip. Load it again for each scene.
                if (theme == null) theme = AssetDatabase.LoadAssetAtPath<UiTheme>(THEME_PATH);
                ApplyToScene(scene, theme);
                EditorSceneManager.SaveScene(scene);
                scenes++;
            }
            if (!string.IsNullOrEmpty(previous) && File.Exists(previous)) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
            Debug.Log($"[UiThemeApplier] Theme applied to {scenes} scene(s) and {prefabs} prefab(s).");
        }

        /// <summary>Creates or updates the theme asset with the generated kit sprites, icons, fonts and presets.</summary>
        public static UiTheme EnsureThemeAsset()
        {
            var theme = AssetDatabase.LoadAssetAtPath<UiTheme>(THEME_PATH);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<UiTheme>();
                AssetDatabase.CreateAsset(theme, THEME_PATH);
            }

            theme.panelSprite = UiKitGenerator.LoadFrame("kit_panel");
            theme.cardSprite = UiKitGenerator.LoadFrame("kit_card");
            theme.rowSprite = UiKitGenerator.LoadFrame("kit_row");
            theme.buttonSprite = UiKitGenerator.LoadFrame("kit_button");
            theme.buttonPressedSprite = UiKitGenerator.LoadFrame("kit_button_pressed");
            theme.pillSprite = UiKitGenerator.LoadFrame("kit_pill");
            theme.circleSprite = UiKitGenerator.LoadFrame("kit_circle");
            theme.slotFrameSprite = UiKitGenerator.LoadFrame("kit_slot_frame");
            theme.barFrameSprite = UiKitGenerator.LoadFrame("kit_bar_frame");
            theme.barFillSprite = UiKitGenerator.LoadFrame("kit_bar_fill");
            theme.trackFrameSprite = UiKitGenerator.LoadFrame(BossTrackBarSpec.FrameName);
            theme.trackFillSprite = UiKitGenerator.LoadFrame(BossTrackBarSpec.FillName);
            theme.bossBadgeSprite = UiKitGenerator.LoadFrame(BossBadgeSpec.BadgeName);
            theme.bossPingSprite = UiKitGenerator.LoadFrame(BossBadgeSpec.PingName);
            theme.twinkleSprite = UiKitGenerator.LoadFrame(BossBadgeSpec.TwinkleName);
            theme.timePillSprite = UiKitGenerator.LoadFrame(TimeBadgeSpec.TimePillName);
            theme.bestPillSprite = UiKitGenerator.LoadFrame(TimeBadgeSpec.BestPillName);
            theme.bestShineSprite = UiKitGenerator.LoadFrame(TimeBadgeSpec.ShineName);
            theme.bestGlowSprite = UiKitGenerator.LoadFrame(TimeBadgeSpec.GlowName);
            theme.bestRimLightSprite = UiKitGenerator.LoadFrame(TimeBadgeSpec.RimLightName);
            theme.stopwatchSprite = UiKitGenerator.LoadFrame(TimeBadgeSpec.StopwatchName);
            theme.badgeStarSprite = UiKitGenerator.LoadFrame(TimeBadgeSpec.StarName);
            theme.tipOrnamentSprite = UiKitGenerator.LoadFrame(TipOrnamentSpec.OrnamentName);
            theme.infoSprite = UiKitGenerator.LoadFrame(TipOrnamentSpec.InfoName);
            theme.statsPanelSprite = UiKitGenerator.LoadFrame(RunStatsSpec.PanelName);
            theme.statsBandMaskSprite = UiKitGenerator.LoadFrame(RunStatsSpec.MaskName);
            theme.stripesSprite = UiKitGenerator.LoadFrame(RunStatsSpec.StripesName);
            theme.statsTabSprite = UiKitGenerator.LoadFrame(RunStatsSpec.TabName);
            theme.statRowSprite = UiKitGenerator.LoadFrame(RunStatsSpec.RowName);
            theme.medalSprite = UiKitGenerator.LoadFrame(RunStatsSpec.MedalName);
            theme.breakdownPanelSprite = UiKitGenerator.LoadFrame(BreakdownSpec.PanelName);
            theme.breakdownRimSprite = UiKitGenerator.LoadFrame(BreakdownSpec.RimName);
            theme.halftoneSprite = UiKitGenerator.LoadFrame(BreakdownSpec.HalftoneName);
            theme.shareBarSprite = UiKitGenerator.LoadFrame(BreakdownSpec.BarName);
            theme.shareBarRimSprite = UiKitGenerator.LoadFrame(BreakdownSpec.BarRimName);
            theme.shareBarGlowSprite = UiKitGenerator.LoadFrame(BreakdownSpec.BarGlowName);
            theme.gradientButtonFaceSprite = UiKitGenerator.LoadFrame(GradientButtonSpec.FaceName);
            theme.gradientButtonRimSprite = UiKitGenerator.LoadFrame(GradientButtonSpec.RimName);
            theme.gradientButtonGlowSprite = UiKitGenerator.LoadFrame(GradientButtonSpec.GlowName);
            theme.gradientButtonCircleFaceSprite = UiKitGenerator.LoadFrame(GradientButtonSpec.CircleFaceName);
            theme.gradientButtonCircleRimSprite = UiKitGenerator.LoadFrame(GradientButtonSpec.CircleRimName);
            theme.restartIconSprite = UiKitGenerator.LoadFrame(RestartIconSpec.Name);
            theme.levelUpFaceSprite = UiKitGenerator.LoadFrame(LevelUpScreenSpec.FaceName);
            theme.levelUpRimSprite = UiKitGenerator.LoadFrame(LevelUpScreenSpec.RimName);
            theme.levelUpHeaderSprite = UiKitGenerator.LoadFrame(LevelUpScreenSpec.HeaderName);
            theme.levelUpTabSprite = UiKitGenerator.LoadFrame(LevelUpScreenSpec.TabName);
            theme.levelUpTabRimSprite = UiKitGenerator.LoadFrame(LevelUpScreenSpec.TabRimName);
            theme.levelUpWideStripesSprite = UiKitGenerator.LoadFrame(LevelUpScreenSpec.WideStripesName);
            theme.levelUpThinStripesSprite = UiKitGenerator.LoadFrame(LevelUpScreenSpec.ThinStripesName);
            theme.levelUpIconRimSprite = UiKitGenerator.LoadFrame(LevelUpScreenSpec.IconRimName);
            theme.levelUpGlowSprite = UiKitGenerator.LoadFrame(LevelUpScreenSpec.GlowName);
            theme.levelUpGlowReach = LevelUpScreenSpec.GlowReach;
            theme.levelUpSmallFaceSprite = UiKitGenerator.LoadFrame(LevelUpScreenSpec.SmallFaceName);
            theme.levelUpSmallRimSprite = UiKitGenerator.LoadFrame(LevelUpScreenSpec.SmallRimName);
            theme.levelUpSparkleSprite = UiKitGenerator.LoadFrame(LevelUpScreenSpec.SparkleName);
            theme.levelUpBannerSprite = UiKitGenerator.LoadFrame(LevelUpScreenSpec.BannerName);
            theme.levelUpBannerWingSprite = UiKitGenerator.LoadFrame(LevelUpScreenSpec.WingName);
            theme.levelUpSpriteScale = LevelUpScreenSpec.Scale;
            theme.solidSprite = UiKitGenerator.LoadFrame("kit_solid");
            theme.glowSprite = UiKitGenerator.LoadFrame("kit_glow");
            theme.outlineSprite = UiKitGenerator.LoadFrame("kit_outline");
            theme.knobSprite = UiKitGenerator.LoadFrame("kit_knob");
            theme.ringThinSprite = UiKitGenerator.LoadFrame("kit_ring_thin");
            theme.vignetteSprite = UiKitGenerator.LoadFrame("kit_vignette");
            theme.starfieldSprite = UiKitGenerator.LoadFrame("kit_starfield");
            theme.squircleSprite = UiKitGenerator.LoadFrame("kit_squircle");
            theme.slotDashedSprite = UiKitGenerator.LoadFrame("kit_slot_dashed");
            theme.cardHeaderSprite = UiKitGenerator.LoadFrame("kit_card_header");
            theme.shineSprite = UiKitGenerator.LoadFrame("kit_shine");
            theme.ribbonTailSprite = UiKitGenerator.LoadFrame("kit_ribbon_tail");
            theme.menuBgSprite = UiKitGenerator.LoadFrame("kit_menu_bg");
            theme.pipSprite = UiKitGenerator.LoadFrame("kit_pip");
            theme.discSprite = UiKitGenerator.LoadFrame("kit_disc");
            theme.hpFrameSprite = UiKitGenerator.LoadFrame("kit_hp_frame");
            theme.hpFillSprite = UiKitGenerator.LoadFrame("kit_hp_fill");
            theme.bossHpFrameSprite = UiKitGenerator.LoadFrame(BossHpBarSpec.FrameName);
            theme.bossHpFillSprite = UiKitGenerator.LoadFrame(BossHpBarSpec.DefaultFillName);
            AssignBossHpFills();
            theme.logoSprite = LogoAsset.Ensure();
            theme.logoArtRect = LogoAsset.ART_RECT;
            theme.softPlateSprite = UiKitGenerator.LoadFrame("kit_soft_plate");
            theme.levelRibbonSprite = UiKitGenerator.LoadFrame("kit_level_ribbon");
            theme.surfaceMaterial = UiKitGenerator.EnsureSurfaceMaterial();
            theme.buttonMaterial = UiKitGenerator.EnsureButtonMaterial();

            // Sync v4 palette tokens onto the serialized asset.
            theme.background = UiTheme.Hex(0x13122E);
            theme.surface = UiTheme.Hex(0x2B2A60);
            theme.surfaceRaised = UiTheme.Hex(0x3A397A);
            theme.surfaceSunken = UiTheme.Hex(0x161538);
            theme.outline = UiTheme.Hex(0x52509A);
            theme.overlay = new Color(0.03f, 0.03f, 0.08f, 0.80f);
            theme.textDark = UiTheme.Hex(0x1F1606);
            theme.badgeTimeText = UiTheme.Hex(0xF3CB85);
            theme.badgeGoldText = UiTheme.Hex(0x75480F);
            // LevelUp screen (author's mockup 16.12.2026): the starting colours live in UiTheme.DefaultLevelUpCard.
            theme.levelUpCommon = UiTheme.DefaultLevelUpCard(ProjectB.LevelUp.CardRarity.Common);
            theme.levelUpRare = UiTheme.DefaultLevelUpCard(ProjectB.LevelUp.CardRarity.Rare);
            theme.levelUpEpic = UiTheme.DefaultLevelUpCard(ProjectB.LevelUp.CardRarity.Epic);
            theme.levelUpLegendary = UiTheme.DefaultLevelUpCard(ProjectB.LevelUp.CardRarity.Legendary);
            theme.statRowKills = UiTheme.Hex(0x4B4A73);
            theme.statRowLevel = UiTheme.Hex(0x405574);
            theme.statRowCombo = UiTheme.Hex(0x583E4C);
            theme.statRowCoins = UiTheme.Hex(0x6F6452);
            theme.statRowShards = UiTheme.Hex(0x3C6670);
            theme.statRowAchievement = UiTheme.Hex(0x56487E);
            theme.breakdownRimLight = UiTheme.Hex(0x7F6F5A);
            theme.breakdownRimDark = UiTheme.Hex(0x504A5F);
            theme.shareBarDark = UiTheme.Hex(0xD28C31);
            theme.shareBarLight = UiTheme.Hex(0xFCE37D);
            theme.shareBarRim = UiTheme.Hex(0xFCE37D);
            theme.goldButtonText = UiTheme.Hex(0x543205);
            theme.primaryGradientButton = UiTheme.DefaultGradientButton(ButtonStyle.Primary);
            theme.secondaryGradientButton = UiTheme.DefaultGradientButton(ButtonStyle.Secondary);
            theme.dangerGradientButton = UiTheme.DefaultGradientButton(ButtonStyle.Danger);
            theme.adGradientButton = UiTheme.DefaultGradientButton(ButtonStyle.Ad);
            theme.iconGradientButton = UiTheme.DefaultGradientButton(ButtonStyle.Icon);
            theme.successGradientButton = UiTheme.DefaultGradientButton(ButtonStyle.Success);
            theme.accentGradientButton = UiTheme.DefaultGradientButton(ButtonStyle.Accent);
            theme.gradientButtonSpriteScale = GradientButtonSpec.Scale;
            theme.gradientButtonGlowReach = new Vector4(GradientButtonSpec.Glow, GradientButtonSpec.GlowBottom,
                GradientButtonSpec.Glow, GradientButtonSpec.GlowTop);
            theme.accent = UiTheme.Hex(0x7C5CFF);
            theme.success = UiTheme.Hex(0x2EB86B);
            theme.danger = UiTheme.Hex(0xE84563);
            theme.gold = UiTheme.Hex(0xFFCB32);
            theme.rarityCommon = UiTheme.Hex(0xC6CFDE);
            theme.rarityRare = UiTheme.Hex(0x4BA8FF);
            theme.rarityLegendary = UiTheme.Hex(0xFFCB32);
            theme.overdriveTier1 = UiTheme.Hex(0xFFCB32);
            theme.hpFill = UiTheme.Hex(0xFF4F78);
            theme.xpFill = UiTheme.Hex(0x6EE042);
            theme.ad = UiTheme.Hex(0x2B9EF5);
            theme.primaryButton = new ButtonStyleColors { face = UiColor.Gold, label = UiColor.TextDark };
            theme.accentButton = new ButtonStyleColors { face = UiColor.Accent, label = UiColor.White };

            theme.iconCoin = UiKitGenerator.LoadIcon("coin");
            theme.iconShard = UiKitGenerator.LoadIcon("shard");
            theme.iconTicket = UiKitGenerator.LoadIcon("ticket");
            theme.iconAd = UiKitGenerator.LoadIcon("ad");
            theme.iconGear = UiKitGenerator.LoadIcon("gear");
            theme.iconPause = UiKitGenerator.LoadIcon("pause");
            theme.iconLock = UiKitGenerator.LoadIcon("lock");
            theme.iconCheck = UiKitGenerator.LoadIcon("check");
            theme.iconChevronLeft = UiKitGenerator.LoadIcon("chevron_left");
            theme.iconChevronRight = UiKitGenerator.LoadIcon("chevron_right");
            theme.iconHeart = UiKitGenerator.LoadIcon("heart");
            theme.iconSpeed = UiKitGenerator.LoadIcon("speed");
            theme.iconSword = UiKitGenerator.LoadIcon("sword");
            theme.iconClock = UiKitGenerator.LoadIcon("clock");
            theme.iconSkull = UiKitGenerator.LoadIcon("skull");
            theme.iconStar = UiKitGenerator.LoadIcon("star");
            theme.iconPlus = UiKitGenerator.LoadIcon("plus");
            theme.iconMinus = UiKitGenerator.LoadIcon("minus");
            theme.iconTarget = UiKitGenerator.LoadIcon("target");
            theme.iconClose = UiKitGenerator.LoadIcon("close");
            theme.iconPlay = UiKitGenerator.LoadIcon("play");
            theme.iconReroll = UiKitGenerator.LoadIcon("reroll");
            theme.iconFlame = UiKitGenerator.LoadIcon("flame");
            theme.iconMusic = UiKitGenerator.LoadIcon("music");
            theme.iconSound = UiKitGenerator.LoadIcon("sound");
            theme.iconGlobe = UiKitGenerator.LoadIcon("globe");
            // Sprint 21.6d: Constellation line icon (Assets/_UI/Icons/Constellation/ban.png).
            theme.iconBan = ProjectB.Editor.ConstellationTreeBuilder.LoadIcon("ban");
            theme.iconCodex = UiKitGenerator.LoadIcon("codex");
            // Plan 21.16: smooth vector art of the first-run controls picture (ControlsHintArtGenerator).
            theme.controlsLoop = ControlsHintArtGenerator.Load("ctl_loop");
            theme.controlsHand = ControlsHintArtGenerator.Load("ctl_hand");
            theme.controlsCursor = ControlsHintArtGenerator.Load("ctl_cursor");
            theme.controlsStick = ControlsHintArtGenerator.Load("ctl_stick");
            theme.controlsKeycap = ControlsHintArtGenerator.Load("ctl_keycap");
            theme.controlsKeyArrow = ControlsHintArtGenerator.Load("ctl_key_arrow");

            theme.tabUpgrades = UiKitGenerator.LoadIcon("tab_upgrades");
            theme.tabConstellations = UiKitGenerator.LoadIcon("tab_constellations");
            theme.tabAbilities = UiKitGenerator.LoadIcon("tab_abilities");
            theme.tabPlay = UiKitGenerator.LoadIcon("tab_play");
            theme.tabAchievements = UiKitGenerator.LoadIcon("tab_achievements");
            theme.tabBonus = UiKitGenerator.LoadIcon("tab_bonus");
            theme.tabWheel = UiKitGenerator.LoadIcon("tab_wheel");
            theme.tabQuests = UiKitGenerator.LoadIcon("tab_quests");
            theme.iconPointer = UiKitGenerator.LoadIcon("pointer");

            theme.displayFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(UiFontBuilder.DISPLAY_ASSET);
            theme.bodyFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(UiFontBuilder.BODY_ASSET);
            theme.bodyBoldFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(UiFontBuilder.BODY_BOLD_ASSET);
            theme.titleMaterial = AssetDatabase.LoadAssetAtPath<Material>(UiFontBuilder.TITLE_MATERIAL);
            theme.numberMaterial = AssetDatabase.LoadAssetAtPath<Material>(UiFontBuilder.NUMBER_MATERIAL);
            theme.bodyMaterial = AssetDatabase.LoadAssetAtPath<Material>(UiFontBuilder.BODY_MATERIAL);
            theme.cardTitleMaterial = AssetDatabase.LoadAssetAtPath<Material>(UiFontBuilder.CARD_TITLE_MATERIAL);
            theme.heavyFlatMaterial = AssetDatabase.LoadAssetAtPath<Material>(UiFontBuilder.HEAVY_FLAT_MATERIAL);
            theme.outlinedTitleMaterial = AssetDatabase.LoadAssetAtPath<Material>(UiFontBuilder.OUTLINED_TITLE_MATERIAL);
            theme.bannerTitleMaterial = AssetDatabase.LoadAssetAtPath<Material>(UiFontBuilder.BANNER_TITLE_MATERIAL);
            theme.iconSpriteAsset = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>(UiKitGenerator.SPRITE_ASSET_PATH);

            EditorUtility.SetDirty(theme);
            ConfigureTmpSettings(theme);
            ConfigureAudioCatalog();
            AssetDatabase.SaveAssets();
            UiTheme.ResetCache();
            return theme;
        }

        /// <summary>
        /// Every map boss takes its own HP bar fill <c>kit_boss_fill_&lt;bossId&gt;</c> (<see cref="BossHpBarSpec"/>); a boss
        /// without a generated fill keeps the field empty and falls back to <c>UiTheme.bossHpFillSprite</c>.
        /// </summary>
        public static void AssignBossHpFills()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:BossData"))
            {
                var boss = AssetDatabase.LoadAssetAtPath<ProjectB.Data.Enemies.BossData>(AssetDatabase.GUIDToAssetPath(guid));
                if (boss == null || string.IsNullOrEmpty(boss.bossId)) continue;
                Sprite fill = UiKitGenerator.LoadFrame(BossHpBarSpec.FillName(boss.bossId));
                if (boss.hpBarFill == fill) continue;
                boss.hpBarFill = fill;
                EditorUtility.SetDirty(boss);
            }
        }

        /// <summary>Body font becomes the TMP default (runtime-created texts), the icon sheet the default sprite asset.</summary>
        private static void ConfigureTmpSettings(UiTheme theme)
        {
            var settings = AssetDatabase.LoadAssetAtPath<TMP_Settings>(TMP_SETTINGS_PATH);
            if (settings == null) return;
            var so = new SerializedObject(settings);
            if (theme.bodyFont != null)
            {
                SerializedProperty font = so.FindProperty("m_defaultFontAsset");
                if (font != null) font.objectReferenceValue = theme.bodyFont;
            }
            if (theme.iconSpriteAsset != null)
            {
                SerializedProperty sprite = so.FindProperty("m_defaultSpriteAsset");
                if (sprite != null) sprite.objectReferenceValue = theme.iconSpriteAsset;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ConfigureAudioCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<AudioCatalog>(AUDIO_CATALOG_PATH);
            if (catalog == null) return;
            catalog.SetEntryClips(SfxType.UiConfirm, AssetDatabase.LoadAssetAtPath<AudioClip>(UiKitGenerator.AUDIO_DIR + "/sfx_ui_confirm.wav"));
            catalog.SetEntryClips(SfxType.UiError, AssetDatabase.LoadAssetAtPath<AudioClip>(UiKitGenerator.AUDIO_DIR + "/sfx_ui_error.wav"));
            catalog.SetEntryClips(SfxType.UltReady, AssetDatabase.LoadAssetAtPath<AudioClip>(UiKitGenerator.AUDIO_DIR + "/sfx_ult_ready.wav"));
            catalog.SetEntryClips(SfxType.HeroDeath, AssetDatabase.LoadAssetAtPath<AudioClip>(UiKitGenerator.AUDIO_DIR + "/sfx_hero_death.wav"));
            catalog.RebuildLookup();
            EditorUtility.SetDirty(catalog);
        }

        public static int ApplyToPrefabs(UiTheme theme)
        {
            int count = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { UI_PREFAB_DIR }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    ApplyToHierarchy(root.transform, theme);
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    count++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
            return count;
        }

        public static void ApplyToScene(Scene scene, UiTheme theme)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                ApplyToHierarchy(root.transform, theme);
            }
            EditorSceneManager.MarkSceneDirty(scene);
        }

        public static void ApplyToHierarchy(Transform root, UiTheme theme)
        {
            TMP_FontAsset liberation = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(UiFontBuilder.LIBERATION_PATH);

            foreach (var t in root.GetComponentsInChildren<ThemedGraphic>(true)) { t.ApplyTheme(theme); EditorUtility.SetDirty(t); }
            foreach (var t in root.GetComponentsInChildren<ThemedText>(true)) { t.ApplyTheme(theme); EditorUtility.SetDirty(t); }
            foreach (var t in root.GetComponentsInChildren<ThemedButton>(true)) { t.ApplyTheme(theme); EditorUtility.SetDirty(t); }
            foreach (var t in root.GetComponentsInChildren<CurrencyLabel>(true)) { t.ApplyTheme(theme); EditorUtility.SetDirty(t); }
            foreach (var t in root.GetComponentsInChildren<BadgeUI>(true)) { t.ApplyTheme(theme); EditorUtility.SetDirty(t); }
            foreach (var t in root.GetComponentsInChildren<ProgressBarUI>(true)) { t.ApplyTheme(theme); EditorUtility.SetDirty(t); }
            foreach (var t in root.GetComponentsInChildren<KeyHintBadgeUI>(true)) { t.ApplyTheme(); EditorUtility.SetDirty(t); }

            // Any remaining LiberationSans text (scripts that build rows at runtime keep their own) → theme fonts.
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (text.GetComponent<ThemedText>() != null) continue;
                if (text.font != null && text.font != liberation) continue;
                bool display = (text.fontStyle & FontStyles.Bold) != 0 || text.fontSize >= 40f;
                TMP_FontAsset font = display ? theme.displayFont : theme.bodyFont;
                if (font == null) continue;
                text.font = font;
                text.fontSharedMaterial = font.material;
                if (display) text.fontStyle &= ~FontStyles.Bold;
                if (theme.iconSpriteAsset != null) text.spriteAsset = theme.iconSpriteAsset;
                EditorUtility.SetDirty(text);
            }

            // Builtin UI sprites → kit sprites + assign ToySurface shader material to opaque kit shapes.
            foreach (var image in root.GetComponentsInChildren<Image>(true))
            {
                Sprite replacement = MapBuiltinSprite(image.sprite, theme);
                if (replacement != null)
                {
                    image.sprite = replacement;
                    image.type = replacement.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                    EditorUtility.SetDirty(image);
                }

                // Abilities filter chips deliberately stay flat without ToySurface per MainMenuNavigationTests.
                bool isAbilitiesFilterChip = image.transform.parent != null
                    && image.transform.parent.name == "Filter"
                    && image.name.StartsWith("Filter");

                Material desiredSurfaceMat = !isAbilitiesFilterChip ? theme.GetSurfaceMaterial(image.sprite) : null;
                if (desiredSurfaceMat != null)
                {
                    Material desired = image.color.a >= 0.85f ? desiredSurfaceMat : null;
                    if (image.material != desired)
                    {
                        image.material = desired;
                        EditorUtility.SetDirty(image);
                    }
                }
                else if (image.material == theme.surfaceMaterial || (theme.buttonMaterial != null && image.material == theme.buttonMaterial))
                {
                    image.material = null;
                    EditorUtility.SetDirty(image);
                }
            }
        }

        public static bool IsBuiltinUiSprite(Sprite sprite)
        {
            if (sprite == null) return false;
            string path = AssetDatabase.GetAssetPath(sprite);
            return path == "Resources/unity_builtin_extra" &&
                   (sprite.name == "UISprite" || sprite.name == "Background" || sprite.name == "Knob" || sprite.name == "InputFieldBackground" || sprite.name == "UIMask" || sprite.name == "Checkmark" || sprite.name == "DropdownArrow");
        }

        private static Sprite MapBuiltinSprite(Sprite sprite, UiTheme theme)
        {
            if (!IsBuiltinUiSprite(sprite)) return null;
            switch (sprite.name)
            {
                case "Knob": return theme.knobSprite;
                case "Background": return theme.barFrameSprite;
                case "Checkmark": return theme.iconCheck;
                default: return theme.rowSprite;
            }
        }

        public static List<string> FindLiberationTexts(Transform root)
        {
            var result = new List<string>();
            TMP_FontAsset liberation = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(UiFontBuilder.LIBERATION_PATH);
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
            {
                if (text.font == null || text.font == liberation) result.Add(text.name);
            }
            return result;
        }
    }
}

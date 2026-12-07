using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Data.Platform;
using ProjectB.Meta;
using ProjectB.UI;
using static ProjectB.EditorScripts.UiKit.UiBuilder;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// Sprint 21.4 — Rebuilds <c>MainMenu.unity</c> into Variant A (Landscape PC portal hub) +
    /// shared Portrait dock layout over the live/static attract arena, adds overlay Back headers,
    /// Settings "Menu Background: Live / Static" row, and raises item prefab typography & buttons
    /// to meet the 800x450 DPR 1 minimum pixel contract (14 / 12 / 40 px).
    /// </summary>
    public static class Sprint21MenuHubTool
    {
        public const string MAIN_MENU_SCENE = "Assets/_Scenes/MainMenu.unity";
        public const string BOOT_SCENE = "Assets/_Scenes/Boot.unity";
        public const string UPGRADE_ITEM_PREFAB = "Assets/_Prefabs/UI/UpgradeItem.prefab";
        public const string ABILITY_ITEM_PREFAB = "Assets/_Prefabs/UI/AbilityCollectionItem.prefab";
        public const string ACHIEVEMENT_ITEM_PREFAB = "Assets/_Prefabs/UI/AchievementItem.prefab";

        private static readonly Color LogoGoldColor = new Color(1f, 229f / 255f, 138f / 255f, 1f);
        private static readonly Color PlayLabelColor = new Color(27f / 255f, 20f / 255f, 6f / 255f, 1f);
        private static readonly Color CardBgColor = new Color(12f / 255f, 16f / 255f, 34f / 255f, 0.88f);
        private static readonly Color CardBorderColor = new Color(44f / 255f, 53f / 255f, 102f / 255f, 1f);
        private static readonly Color IconBtnBgColor = new Color(34f / 255f, 42f / 255f, 82f / 255f, 0.94f);
        private static readonly Color NavBtnBgColor = new Color(42f / 255f, 51f / 255f, 102f / 255f, 0.94f);
        private static readonly Color ScrimColor = new Color(8f / 255f, 10f / 255f, 22f / 255f, 1f);
        private static readonly Color OverlayDimColor = new Color(8f / 255f, 11f / 255f, 22f / 255f, 0.86f);
        private static readonly Color GreenPillColor = new Color(47f / 255f, 143f / 255f, 78f / 255f, 1f);
        private static readonly Color GreenPillTextColor = new Color(126f / 255f, 224f / 255f, 143f / 255f, 1f);

        [MenuItem("ProjectB/UI/Rebuild Main Menu Hub (Sprint 21.4)")]
        public static void RebuildAll()
        {
            UpdateItemPrefabs();

            Scene menuScene = EditorSceneManager.OpenScene(MAIN_MENU_SCENE, OpenSceneMode.Single);
            RebuildScene(menuScene);
            EditorSceneManager.SaveScene(menuScene);
            AssetDatabase.SaveAssets();

            // Always return to clean Boot scene so batch tests have no dirty/unexpected scenes.
            EditorSceneManager.OpenScene(BOOT_SCENE, OpenSceneMode.Single);
            Debug.Log("[Sprint21MenuHubTool] Rebuilt MainMenu hub & item prefabs cleanly (saved in Portrait default).");
        }

        public static void RebuildScene(Scene scene)
        {
            CleanupObsoleteSceneObjects(scene);

            GameObject canvasGo = FindRoot(scene, "Canvas");
            if (canvasGo == null)
            {
                Debug.LogError("[Sprint21MenuHubTool] Canvas not found in MainMenu.");
                return;
            }

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            EditorUtility.SetDirty(canvas);

            var scaler = GetOrAdd<AdaptiveCanvasScaler>(canvasGo);
            EditorUtility.SetDirty(scaler);

            Transform safe = canvasGo.transform.Find("SafeAreaRoot");
            if (safe == null)
            {
                Debug.LogError("[Sprint21MenuHubTool] SafeAreaRoot not found in MainMenu.");
                return;
            }

            // Capture existing catalog / goal references before replacing old PlayScreenPanel & TopBar.
            var oldGoal = FindComponentInScene<PlayGoalCardUI>(scene);
            var oldPlayPanel = safe.Find("PlayScreenPanel");
            var oldHeroSel = oldPlayPanel != null ? oldPlayPanel.GetComponent<HeroSelectionUI>() : FindComponentInScene<HeroSelectionUI>(scene);

            // Rebuild full-bleed backdrop + scrims outside SafeAreaRoot (always index 0..4 behind SafeAreaRoot).
            var backdropBundle = BuildBackdropAndScrims(canvasGo.transform, safe);

            // Extract AbilityCatalog reference from old PlayGoalCardUI before destroying old PlayScreenPanel.
            UnityEngine.Object goalCatalogRef = null;
            if (oldGoal != null)
            {
                var soOldGoal = new SerializedObject(oldGoal);
                goalCatalogRef = soOldGoal.FindProperty("abilityCatalog")?.objectReferenceValue;
            }

            // Destroy obsolete top bar, bottom bar, and old play screen panel cleanly.
            DestroyImmediateIfFound(safe, "TopBar");
            DestroyImmediateIfFound(safe, "BottomBar");
            DestroyImmediateIfFound(safe, "PlayScreenPanel");
            DestroyImmediateIfFound(safe, "HubRoot");
            DestroyImmediateIfFound(safe, "OverlayDimBackdrop");

            // Dimmed overlay backdrop sits behind overlay panels.
            GameObject overlayDimGo = BuildOverlayDimBackdrop(safe);
            overlayDimGo.SetActive(false);

            // Single-instance responsive Portal Hub inside SafeAreaRoot.
            HubRefs hub = BuildHubRoot(safe, goalCatalogRef, oldHeroSel != null ? oldHeroSel : null);

            // Restyle overlays (Upgrades, Constellation, Abilities, Achievements) with Back button + non-clipping 2-col grids.
            Button upgradesBack = RestyleOverlayWithHeader(safe.Find("UpgradesPanel"), "UpgradesBackButton", "ui.menu.back", "Back");
            RestyleUpgradesGrid(safe.Find("UpgradesPanel"));

            Button constBack = RestyleConstellationHeader(safe.Find("ConstellationScreen/ConstellationPanel"));

            Button abilitiesBack = RestyleOverlayWithHeader(safe.Find("AbilitiesPanel"), "AbilitiesBackButton", "ui.menu.back", "Back");
            RestyleAbilitiesGrid(safe.Find("AbilitiesPanel"));

            Button achievementsBack = RestyleOverlayWithHeader(safe.Find("AchievementsPanel"), "AchievementsBackButton", "ui.menu.back", "Back");
            RestyleAchievementsGrid(safe.Find("AchievementsPanel"));

            // Add Live / Static toggle to SettingsPopupUI.
            AddSettingsBackgroundRow(safe.Find("SettingsPopup"));

            // Enforce sibling layering order inside SafeAreaRoot:
            // OverlayDimBackdrop -> Overlays -> HubRoot -> Popups -> AchievementPopup -> FtueUpgradesHint
            OrderSafeAreaChildren(safe, overlayDimGo.transform, hub.hubRoot.transform);

            // Configure MenuAttractHost on Canvas and register in MainMenuLifetimeScope.
            Camera mainCam = FindRoot(scene, "Main Camera")?.GetComponent<Camera>();
            var attractHost = GetOrAdd<MenuAttractHost>(canvasGo);
            var soHost = new SerializedObject(attractHost);
            soHost.FindProperty("fallbackCamera").objectReferenceValue = mainCam;
            soHost.FindProperty("staticBackdropImage").objectReferenceValue = backdropBundle.staticBackdrop;
            soHost.FindProperty("fadeVeilGroup").objectReferenceValue = backdropBundle.fadeVeil;
            soHost.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(attractHost);

            EnsureLifetimeScopeIncludesAttractHost(scene, attractHost);

            // Wire MainMenuUI references cleanly (MainMenuUI.Awake binds clicks dynamically -> clear persistent click events).
            WireMainMenuUI(scene, canvasGo.GetComponent<MainMenuUI>(), safe, hub, overlayDimGo, attractHost,
                upgradesBack, constBack, abilitiesBack, achievementsBack);

            // Default saved scene layout to Portrait (per AGENTS.md).
            ApplyLayoutConsumersInScene(scene, LayoutMode.Portrait);
        }

        private static void CleanupObsoleteSceneObjects(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root == null) continue;
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(root);
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null) GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
                }

                if (root.name == "Hero" || root.name == "HeroPodium" || root.name == "HeroPreviewStage" || root.name == "MenuBackdrop")
                {
                    UnityEngine.Object.DestroyImmediate(root);
                    continue;
                }

                if (root.name == "Main Camera")
                {
                    // Reset camera defaults cleanly when used as static fallback.
                    root.SetActive(true);
                }
            }
        }

        private struct BackdropBundle
        {
            public Image staticBackdrop;
            public CanvasGroup fadeVeil;
        }

        private static BackdropBundle BuildBackdropAndScrims(Transform canvasTransform, Transform safeAreaRoot)
        {
            DestroyImmediateIfFound(canvasTransform, "StaticBackdrop");
            DestroyImmediateIfFound(canvasTransform, "AttractFadeVeil");
            DestroyImmediateIfFound(canvasTransform, "ScrimLeft");
            DestroyImmediateIfFound(canvasTransform, "ScrimTop");
            DestroyImmediateIfFound(canvasTransform, "ScrimBottom");

            var cfg = AssetDatabase.LoadAssetAtPath<ProjectB.Data.AttractModeConfig>("Assets/Resources/AttractModeConfig.asset");
            Sprite staticSprite = cfg != null && cfg.staticFallbackSprite != null
                ? cfg.staticFallbackSprite
                : AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_UI/MenuStaticBackdrop.png");

            // 1. Static pre-rendered backdrop image behind everything.
            var staticGo = Go("StaticBackdrop", canvasTransform, typeof(Image), typeof(AspectRatioFitter));
            Stretch(Rt(staticGo));
            var staticImg = staticGo.GetComponent<Image>();
            staticImg.sprite = staticSprite;
            staticImg.color = Color.white;
            staticImg.raycastTarget = false;
            var arf = staticGo.GetComponent<AspectRatioFitter>();
            arf.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            arf.aspectRatio = 16f / 9f;
            staticGo.transform.SetAsFirstSibling();

            // 2. Smooth 0.45s fade veil above backdrop/3D fight, behind HUD scrims & UI.
            var veilGo = Go("AttractFadeVeil", canvasTransform, typeof(Image), typeof(CanvasGroup));
            Stretch(Rt(veilGo));
            var veilImg = veilGo.GetComponent<Image>();
            veilImg.color = new Color(7f / 255f, 10f / 255f, 20f / 255f, 1f);
            veilImg.raycastTarget = false;
            var veilGroup = veilGo.GetComponent<CanvasGroup>();
            veilGroup.alpha = 0f;
            veilGroup.interactable = false;
            veilGroup.blocksRaycasts = false;
            veilGo.transform.SetSiblingIndex(1);

            // 3. Landscape left gradient scrim (~44% width so 30% nav column sits over rich dark backdrop).
            Sprite gradLeft = LoadFrameSprite("kit_grad_left");
            var scrimLeftGo = Go("ScrimLeft", canvasTransform, typeof(Image), typeof(LayoutModeVisibility));
            var leftRt = Rt(scrimLeftGo);
            leftRt.anchorMin = new Vector2(0f, 0f);
            leftRt.anchorMax = new Vector2(0.44f, 1f);
            leftRt.offsetMin = Vector2.zero;
            leftRt.offsetMax = Vector2.zero;
            var leftImg = scrimLeftGo.GetComponent<Image>();
            leftImg.sprite = gradLeft;
            leftImg.color = ScrimColor;
            leftImg.raycastTarget = false;
            scrimLeftGo.GetComponent<LayoutModeVisibility>().Configure(portrait: false, landscape: true);
            scrimLeftGo.transform.SetSiblingIndex(2);

            // 4. Portrait top gradient scrim.
            Sprite gradTop = LoadFrameSprite("kit_grad_top");
            var scrimTopGo = Go("ScrimTop", canvasTransform, typeof(Image), typeof(LayoutModeVisibility));
            var topRt = Rt(scrimTopGo);
            topRt.anchorMin = new Vector2(0f, 0.72f);
            topRt.anchorMax = new Vector2(1f, 1f);
            topRt.offsetMin = Vector2.zero;
            topRt.offsetMax = Vector2.zero;
            var topImg = scrimTopGo.GetComponent<Image>();
            topImg.sprite = gradTop;
            topImg.color = ScrimColor;
            topImg.raycastTarget = false;
            scrimTopGo.GetComponent<LayoutModeVisibility>().Configure(portrait: true, landscape: false);
            scrimTopGo.transform.SetSiblingIndex(3);

            // 5. Portrait bottom gradient scrim.
            Sprite gradBottom = LoadFrameSprite("kit_grad_bottom");
            var scrimBottomGo = Go("ScrimBottom", canvasTransform, typeof(Image), typeof(LayoutModeVisibility));
            var botRt = Rt(scrimBottomGo);
            botRt.anchorMin = new Vector2(0f, 0f);
            botRt.anchorMax = new Vector2(1f, 0.44f);
            botRt.offsetMin = Vector2.zero;
            botRt.offsetMax = Vector2.zero;
            var botImg = scrimBottomGo.GetComponent<Image>();
            botImg.sprite = gradBottom;
            botImg.color = ScrimColor;
            botImg.raycastTarget = false;
            scrimBottomGo.GetComponent<LayoutModeVisibility>().Configure(portrait: true, landscape: false);
            scrimBottomGo.transform.SetSiblingIndex(4);

            safeAreaRoot.SetSiblingIndex(5);

            return new BackdropBundle { staticBackdrop = staticImg, fadeVeil = veilGroup };
        }

        private static GameObject BuildOverlayDimBackdrop(Transform safe)
        {
            var go = Go("OverlayDimBackdrop", safe, typeof(Image));
            Stretch(Rt(go));
            var img = go.GetComponent<Image>();
            img.sprite = Theme.solidSprite;
            img.color = OverlayDimColor;
            img.raycastTarget = true;
            return go;
        }

        private struct HubRefs
        {
            public GameObject hubRoot;
            public Button playButton;
            public Button upgradesButton;
            public Button constellationButton;
            public Button abilitiesButton;
            public Button achievementsButton;
            public Button dailyBonusButton;
            public Button settingsButton;
            public GameObject upgradesCanBuyPill;
            public BadgeUI constellationShardBadge;
            public BadgeUI achievementsDotBadge;
            public BadgeUI dailyBonusBadge;
            public CurrencyLabel coinsLabel;
            public CurrencyLabel shardsLabel;
        }

        private static HubRefs BuildHubRoot(Transform safe, UnityEngine.Object abilityCatalogObj, HeroSelectionUI _)
        {
            var hubGo = Go("HubRoot", safe);
            Stretch(Rt(hubGo));

            // 1. LogoBlock (STARLIT / HORDE)
            var logoGo = Go("LogoBlock", hubGo.transform);
            Presets(Rt(logoGo),
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -168f), new Vector2(860f, 150f)),
                P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -34f), new Vector2(504f, 178f)));
            var logoVl = logoGo.AddComponent<VerticalLayoutGroup>();
            logoVl.spacing = -8f;
            logoVl.childAlignment = TextAnchor.MiddleCenter;
            logoVl.childControlWidth = true;
            logoVl.childControlHeight = false;

            CreateLogoLine(logoGo.transform, "TitleTop", "STARLIT", 68f);
            CreateLogoLine(logoGo.transform, "TitleBottom", "HORDE", 88f);

            // 2. Primary Gold PLAY Button
            ThemedButton playThemed = Btn(hubGo.transform, "PlayButton", "PLAY", ButtonStyle.Primary, null, 0f, UiTextStyle.Display, 0.56f, ButtonSound.Confirm);
            GetOrAdd<LocalizedText>(playThemed.Label.gameObject).SetKey("ui.menu.play", applyImmediately: false);
            playThemed.GetComponent<Button>().onClick.RemoveAllListeners();
            ClearPersistentListeners(playThemed.GetComponent<Button>());
            if (playThemed.Label != null)
            {
                playThemed.Label.color = PlayLabelColor;
                ConfigureFixedText(playThemed.Label, Theme.displayFont, Theme.heavyFlatMaterial, 54f, PlayLabelColor);
            }
            Presets(Rt(playThemed),
                P(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(984f, 144f)),
                P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -242f), new Vector2(504f, 128f)));

            // 3. Upgrades Button + green "can buy" pill
            (Button upgBtn, GameObject canBuyPill) = BuildSecondaryNavButton(
                hubGo.transform, "UpgradesButton", Theme.tabUpgrades, "ui.menu.upgrades", "Upgrades", withCanBuyPill: true);
            Presets(Rt(upgBtn),
                P(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-251f, 198f), new Vector2(482f, 114f)),
                P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -396f), new Vector2(504f, 108f)));

            // 4. Constellation Button + numeric shard badge
            (Button constBtn, BadgeUI constBadge) = BuildConstellationNavButton(hubGo.transform);
            Presets(Rt(constBtn),
                P(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(251f, 198f), new Vector2(482f, 114f)),
                P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -522f), new Vector2(504f, 108f)));

            // 5. Four Small Icon Buttons (Abilities, Achievements, DailyBonus, Settings)
            var iconRowGo = Go("IconRow", hubGo.transform, typeof(HorizontalLayoutGroup));
            var iconHl = iconRowGo.GetComponent<HorizontalLayoutGroup>();
            iconHl.spacing = 14f;
            iconHl.childAlignment = TextAnchor.MiddleLeft;
            iconHl.childControlWidth = false;
            iconHl.childControlHeight = false;
            Presets(Rt(iconRowGo),
                P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-36f, -32f), new Vector2(434f, 100f)),
                P(new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(48f, 44f), new Vector2(434f, 100f)));

            Button abilitiesBtn = BuildSquareIconButton(iconRowGo.transform, "AbilitiesButton", Theme.tabAbilities,
                new Color(201f / 255f, 182f / 255f, 1f, 1f), "ui.menu.abilities", "Abilities", out BadgeUI _unused1);
            Button achievementsBtn = BuildSquareIconButton(iconRowGo.transform, "AchievementsButton", Theme.tabAchievements,
                UiTheme.Hex(0xFFD54A), "ui.menu.achievements", "Achievements", out BadgeUI achBadge, withBadge: true);
            Button dailyBtn = BuildSquareIconButton(iconRowGo.transform, "DailyBonusButton", Theme.tabBonus,
                new Color(1f, 159f / 255f, 122f / 255f, 1f), "ui.menu.daily_bonus", "Daily Bonus", out BadgeUI dailyBadge, withBadge: true);
            Button settingsBtn = BuildSquareIconButton(iconRowGo.transform, "SettingsButton", Theme.iconGear,
                new Color(199f / 255f, 204f / 255f, 230f / 255f, 1f), "ui.menu.settings", "Settings", out BadgeUI _unused2);

            // 6. CurrencyPill (Top-Right Landscape horizontal / Top-Left Portrait vertical)
            (CurrencyLabel coinsLbl, CurrencyLabel shardsLbl) = BuildCurrencyPill(hubGo.transform);

            // 7. Compact HeroCard (HeroSelectionUI + PlayGoalCardUI)
            BuildCompactHeroCard(hubGo.transform, abilityCatalogObj);

            return new HubRefs
            {
                hubRoot = hubGo,
                playButton = playThemed.GetComponent<Button>(),
                upgradesButton = upgBtn,
                constellationButton = constBtn,
                abilitiesButton = abilitiesBtn,
                achievementsButton = achievementsBtn,
                dailyBonusButton = dailyBtn,
                settingsButton = settingsBtn,
                upgradesCanBuyPill = canBuyPill,
                constellationShardBadge = constBadge,
                achievementsDotBadge = achBadge,
                dailyBonusBadge = dailyBadge,
                coinsLabel = coinsLbl,
                shardsLabel = shardsLbl
            };
        }

        private static void CreateLogoLine(Transform parent, string name, string text, float fontSize)
        {
            var go = Go(name, parent, typeof(TextMeshProUGUI), typeof(LayoutElement));
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            ConfigureFixedText(tmp, Theme.displayFont, Theme.titleMaterial ?? Theme.displayFont.material, fontSize, LogoGoldColor);
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = fontSize + 4f;
        }

        private static (Button btn, GameObject pill) BuildSecondaryNavButton(
            Transform parent, string name, Sprite iconSprite, string locKey, string fallback, bool withCanBuyPill)
        {
            var go = Go(name, parent, typeof(Image), typeof(Button), typeof(ThemedButton), typeof(Outline), typeof(HorizontalLayoutGroup));
            var img = go.GetComponent<Image>();
            img.sprite = Theme.buttonSprite ?? Theme.panelSprite;
            img.type = Image.Type.Sliced;
            img.color = NavBtnBgColor;

            var outline = go.GetComponent<Outline>();
            outline.effectColor = CardBorderColor;
            outline.effectDistance = new Vector2(2f, -2f);

            var hl = go.GetComponent<HorizontalLayoutGroup>();
            hl.padding = new RectOffset(20, 18, 10, 10);
            hl.spacing = 12f;
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;

            var iconGo = Go("Icon", go.transform, typeof(Image), typeof(LayoutElement));
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = iconSprite;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            var iconLe = iconGo.GetComponent<LayoutElement>();
            iconLe.minWidth = 46f;
            iconLe.preferredWidth = 46f;
            iconLe.preferredHeight = 46f;
            iconLe.flexibleWidth = 0f;
            iconLe.flexibleHeight = 0f;

            var labelGo = Go("Label", go.transform, typeof(TextMeshProUGUI), typeof(LocalizedText), typeof(LayoutElement));
            var tmp = labelGo.GetComponent<TextMeshProUGUI>();
            tmp.text = fallback;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            ConfigureFixedText(tmp, Theme.bodyBoldFont ?? Theme.bodyFont, null, 36f, Theme.textPrimary);
            labelGo.GetComponent<LocalizedText>().SetKey(locKey, applyImmediately: false);
            var labelLe = labelGo.GetComponent<LayoutElement>();
            labelLe.minWidth = 175f;
            labelLe.flexibleWidth = 1f;
            labelLe.preferredHeight = 48f;
            labelLe.flexibleHeight = 0f;

            GameObject pillGo = null;
            if (withCanBuyPill)
            {
                pillGo = Go("CanBuyPill", go.transform, typeof(Image), typeof(LayoutElement), typeof(HorizontalLayoutGroup));
                Rt(pillGo).sizeDelta = new Vector2(146f, 44f);
                var pImg = pillGo.GetComponent<Image>();
                pImg.sprite = Theme.pillSprite ?? Theme.solidSprite;
                pImg.type = pImg.sprite != null && pImg.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                pImg.color = GreenPillColor;
                pImg.raycastTarget = false;
                var pHl = pillGo.GetComponent<HorizontalLayoutGroup>();
                pHl.padding = new RectOffset(12, 12, 2, 2);
                pHl.childAlignment = TextAnchor.MiddleCenter;
                pHl.childControlWidth = true;
                pHl.childControlHeight = true;
                pHl.childForceExpandWidth = false;
                pHl.childForceExpandHeight = false;
                var pLe = pillGo.GetComponent<LayoutElement>();
                pLe.preferredWidth = 146f;
                pLe.preferredHeight = 44f;
                pLe.minWidth = 132f;
                pLe.flexibleWidth = 0f;
                pLe.flexibleHeight = 0f;

                var pTxtGo = Go("Text", pillGo.transform, typeof(TextMeshProUGUI), typeof(LocalizedText));
                var pTmp = pTxtGo.GetComponent<TextMeshProUGUI>();
                pTmp.text = "can buy";
                pTmp.alignment = TextAlignmentOptions.Center;
                pTmp.textWrappingMode = TextWrappingModes.NoWrap;
                pTmp.raycastTarget = false;
                ConfigureFixedText(pTmp, Theme.bodyBoldFont ?? Theme.bodyFont, null, 30f, GreenPillTextColor);
                pTxtGo.GetComponent<LocalizedText>().SetKey("ui.menu.can_buy", applyImmediately: false);
            }

            var tb = go.GetComponent<ThemedButton>();
            tb.EditorSetup(ButtonStyle.Secondary, img, tmp, iconImg, ButtonSound.Click, customSprite: true);
            go.GetComponent<Button>().onClick.RemoveAllListeners();
            ClearPersistentListeners(go.GetComponent<Button>());
            return (go.GetComponent<Button>(), pillGo);
        }

        private static (Button btn, BadgeUI badge) BuildConstellationNavButton(Transform parent)
        {
            (Button btn, _) = BuildSecondaryNavButton(
                parent, "ConstellationButton", Theme.tabConstellations, "ui.menu.constellation", "Constellation", withCanBuyPill: false);

            var badgeGo = Go("ConstellationBadge", btn.transform, typeof(Image), typeof(BadgeUI), typeof(LayoutElement));
            Rt(badgeGo).sizeDelta = new Vector2(52f, 52f);
            var bImg = badgeGo.GetComponent<Image>();
            bImg.sprite = Theme.circleSprite;
            bImg.color = Theme.gold;
            bImg.raycastTarget = false;
            var bLe = badgeGo.GetComponent<LayoutElement>();
            bLe.minWidth = 52f;
            bLe.preferredWidth = 52f;
            bLe.preferredHeight = 52f;
            bLe.flexibleWidth = 0f;
            bLe.flexibleHeight = 0f;

            var countGo = Go("Count", badgeGo.transform, typeof(TextMeshProUGUI));
            Stretch(Rt(countGo));
            var countTmp = countGo.GetComponent<TextMeshProUGUI>();
            countTmp.text = "1";
            countTmp.alignment = TextAlignmentOptions.Center;
            countTmp.raycastTarget = false;
            ConfigureFixedText(countTmp, Theme.bodyBoldFont ?? Theme.bodyFont, null, 30f, PlayLabelColor);

            var badge = badgeGo.GetComponent<BadgeUI>();
            badge.EditorSetup(bImg, countTmp);
            badgeGo.SetActive(false);

            return (btn, badge);
        }

        private static Button BuildSquareIconButton(
            Transform parent, string name, Sprite iconSprite, Color iconTint, string locKey, string fallback,
            out BadgeUI badge, bool withBadge = false)
        {
            var go = Go(name, parent, typeof(Image), typeof(Button), typeof(ThemedButton), typeof(Outline), typeof(MenuHoverTooltip));
            Rt(go).sizeDelta = new Vector2(98f, 98f); // >= 40 px even at 800x450

            var img = go.GetComponent<Image>();
            img.sprite = Theme.squircleSprite ?? Theme.buttonSprite;
            img.type = Image.Type.Sliced;
            img.color = IconBtnBgColor;

            var outline = go.GetComponent<Outline>();
            outline.effectColor = CardBorderColor;
            outline.effectDistance = new Vector2(2f, -2f);

            var iconGo = Go("Icon", go.transform, typeof(Image));
            Place(Rt(iconGo), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(54f, 54f));
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = iconSprite;
            iconImg.color = iconTint;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            var tb = go.GetComponent<ThemedButton>();
            tb.EditorSetup(ButtonStyle.Icon, img, null, iconImg, ButtonSound.Click, customSprite: true);

            go.GetComponent<MenuHoverTooltip>().Configure(locKey, fallback, new Vector2(0f, 14f));

            badge = null;
            if (withBadge)
            {
                var badgeGo = Go("Badge", go.transform, typeof(Image), typeof(BadgeUI));
                Place(Rt(badgeGo), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-10f, -10f), new Vector2(42f, 42f));
                var bImg = badgeGo.GetComponent<Image>();
                bImg.sprite = Theme.circleSprite;
                bImg.color = Theme.danger;
                bImg.raycastTarget = false;

                var cGo = Go("Count", badgeGo.transform, typeof(TextMeshProUGUI));
                Stretch(Rt(cGo));
                var cTmp = cGo.GetComponent<TextMeshProUGUI>();
                cTmp.text = "!";
                cTmp.alignment = TextAlignmentOptions.Center;
                cTmp.raycastTarget = false;
                ConfigureFixedText(cTmp, Theme.bodyBoldFont ?? Theme.bodyFont, null, 30f, Color.white);

                badge = badgeGo.GetComponent<BadgeUI>();
                badge.EditorSetup(bImg, cTmp);
                badgeGo.SetActive(false);
            }

            ClearPersistentListeners(go.GetComponent<Button>());
            return go.GetComponent<Button>();
        }

        private static (CurrencyLabel coins, CurrencyLabel shards) BuildCurrencyPill(Transform parent)
        {
            var pillGo = Go("CurrencyPill", parent, typeof(Image), typeof(Outline), typeof(AdaptiveLayoutGroup));
            Presets(Rt(pillGo),
                P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -24f), new Vector2(320f, 124f)),
                P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-44f, -34f), new Vector2(440f, 88f)));

            var img = pillGo.GetComponent<Image>();
            img.sprite = Theme.pillSprite ?? Theme.panelSprite;
            img.type = Image.Type.Sliced;
            img.color = CardBgColor;
            img.raycastTarget = false;

            var outline = pillGo.GetComponent<Outline>();
            outline.effectColor = CardBorderColor;
            outline.effectDistance = new Vector2(2f, -2f);

            var alg = pillGo.GetComponent<AdaptiveLayoutGroup>();
            alg.padding = new RectOffset(22, 22, 10, 10);
            alg.childControlWidth = false;
            alg.childControlHeight = false;
            alg.childForceExpandWidth = false;
            alg.childForceExpandHeight = false;
            alg.SetSettings(LayoutMode.Portrait, new StackModeSettings
            {
                axis = LayoutAxis.Vertical,
                spacing = 6f,
                childAlignment = TextAnchor.MiddleLeft
            });
            alg.SetSettings(LayoutMode.Landscape, new StackModeSettings
            {
                axis = LayoutAxis.Horizontal,
                spacing = 24f,
                childAlignment = TextAnchor.MiddleCenter
            });

            CurrencyLabel coins = CreateCurrencyItem(pillGo.transform, "CoinsPill", Theme.iconCoin, UiColor.Gold);
            CurrencyLabel shards = CreateCurrencyItem(pillGo.transform, "ShardsPill", Theme.iconShard, UiColor.Shard);
            return (coins, shards);
        }

        private static CurrencyLabel CreateCurrencyItem(Transform parent, string name, Sprite iconSprite, UiColor colorToken)
        {
            var go = Go(name, parent, typeof(Image), typeof(CurrencyLabel), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            Rt(go).sizeDelta = new Vector2(180f, 46f);
            var img = go.GetComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0f);
            img.raycastTarget = false;

            var hl = go.GetComponent<HorizontalLayoutGroup>();
            hl.spacing = 10f;
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = false;
            hl.childControlHeight = false;

            var le = go.GetComponent<LayoutElement>();
            le.preferredWidth = 180f;
            le.preferredHeight = 46f;

            var iconGo = Go("Icon", go.transform, typeof(Image));
            Rt(iconGo).sizeDelta = new Vector2(42f, 42f);
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = iconSprite;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            var amtGo = Go("Amount", go.transform, typeof(TextMeshProUGUI));
            Rt(amtGo).sizeDelta = new Vector2(124f, 46f);
            var tmp = amtGo.GetComponent<TextMeshProUGUI>();
            tmp.text = "0";
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.raycastTarget = false;
            ConfigureFixedText(tmp, Theme.bodyBoldFont ?? Theme.bodyFont, null, 36f, Theme.GetColor(colorToken));

            var cl = go.GetComponent<CurrencyLabel>();
            CurrencyType currencyType = colorToken == UiColor.Gold ? CurrencyType.Coins : CurrencyType.Shards;
            cl.EditorSetup(currencyType, tmp, iconImg);
            EditorUtility.SetDirty(cl);

            return cl;
        }

        private static void BuildCompactHeroCard(Transform parent, UnityEngine.Object abilityCatalogObj)
        {
            var cardGo = Go("HeroCard", parent, typeof(Image), typeof(Outline), typeof(HeroSelectionUI));
            Presets(Rt(cardGo),
                P(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 336f), new Vector2(984f, 268f)),
                P(new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-44f, 36f), new Vector2(680f, 276f)));

            var cardImg = cardGo.GetComponent<Image>();
            cardImg.sprite = Theme.cardSprite ?? Theme.panelSprite;
            cardImg.type = Image.Type.Sliced;
            cardImg.color = CardBgColor;

            var outline = cardGo.GetComponent<Outline>();
            outline.effectColor = CardBorderColor;
            outline.effectDistance = new Vector2(2f, -2f);

            // Top row: ‹ HERO NAME › (arrows 96x96 >= 40 px min side @ 800x450)
            var topRow = Go("HeaderRow", cardGo.transform, typeof(HorizontalLayoutGroup));
            var topRt = Rt(topRow);
            topRt.anchorMin = new Vector2(0f, 1f);
            topRt.anchorMax = new Vector2(1f, 1f);
            topRt.pivot = new Vector2(0.5f, 1f);
            topRt.anchoredPosition = new Vector2(0f, -12f);
            topRt.sizeDelta = new Vector2(-28f, 96f);
            var topHl = topRow.GetComponent<HorizontalLayoutGroup>();
            topHl.spacing = 12f;
            topHl.childAlignment = TextAnchor.MiddleCenter;
            topHl.childControlWidth = true;
            topHl.childControlHeight = true;
            topHl.childForceExpandWidth = false;
            topHl.childForceExpandHeight = false;

            Button prevBtn = CreateArrowButton(topRow.transform, "PrevHeroButton", Theme.iconChevronLeft, "‹");

            var nameGo = Go("HeroNameText", topRow.transform, typeof(TextMeshProUGUI), typeof(LayoutElement));
            Rt(nameGo).sizeDelta = new Vector2(320f, 68f);
            var nameTmp = nameGo.GetComponent<TextMeshProUGUI>();
            nameTmp.text = "KNIGHT";
            nameTmp.alignment = TextAlignmentOptions.Center;
            nameTmp.textWrappingMode = TextWrappingModes.NoWrap;
            nameTmp.overflowMode = TextOverflowModes.Ellipsis;
            nameTmp.raycastTarget = false;
            ConfigureFixedText(nameTmp, Theme.displayFont, Theme.titleMaterial ?? Theme.displayFont.material, 42f, Theme.textPrimary);
            var nameLe = nameGo.GetComponent<LayoutElement>();
            nameLe.minWidth = 180f;
            nameLe.preferredWidth = 320f;
            nameLe.preferredHeight = 68f;
            nameLe.flexibleWidth = 1f;
            nameLe.flexibleHeight = 0f;

            Button nextBtn = CreateArrowButton(topRow.transform, "NextHeroButton", Theme.iconChevronRight, "›");

            // Middle summary line (>= 34 pt primary)
            var summaryGo = Go("SummaryText", cardGo.transform, typeof(TextMeshProUGUI));
            var sumRt = Rt(summaryGo);
            sumRt.anchorMin = new Vector2(0f, 0.43f);
            sumRt.anchorMax = new Vector2(1f, 0.59f);
            sumRt.offsetMin = new Vector2(20f, 0f);
            sumRt.offsetMax = new Vector2(-20f, 0f);
            var sumTmp = summaryGo.GetComponent<TextMeshProUGUI>();
            sumTmp.text = "Melee Brawler · Broadsword";
            sumTmp.alignment = TextAlignmentOptions.Center;
            sumTmp.textWrappingMode = TextWrappingModes.NoWrap;
            sumTmp.overflowMode = TextOverflowModes.Ellipsis;
            sumTmp.raycastTarget = false;
            ConfigureFixedText(sumTmp, Theme.bodyFont, null, 34f, Theme.textSecondary);

            // Bottom GoalCard row inside HeroCard
            var goalGo = Go("GoalCard", cardGo.transform, typeof(Image), typeof(Button), typeof(PlayGoalCardUI));
            var goalRt = Rt(goalGo);
            goalRt.anchorMin = new Vector2(0f, 0f);
            goalRt.anchorMax = new Vector2(1f, 0.40f);
            goalRt.offsetMin = new Vector2(18f, 14f);
            goalRt.offsetMax = new Vector2(-18f, 0f);
            var goalImg = goalGo.GetComponent<Image>();
            goalImg.color = new Color(1f, 1f, 1f, 0f);

            var goalVl = goalGo.AddComponent<VerticalLayoutGroup>();
            goalVl.spacing = 8f;
            goalVl.childControlWidth = true;
            goalVl.childControlHeight = true;
            goalVl.childForceExpandWidth = true;
            goalVl.childForceExpandHeight = false;
            goalVl.childAlignment = TextAnchor.LowerCenter;

            var labelsRow = Go("LabelsRow", goalGo.transform, typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            var labelsLe = labelsRow.GetComponent<LayoutElement>();
            labelsLe.minHeight = 38f;
            labelsLe.preferredHeight = 38f;
            labelsLe.flexibleHeight = 0f;
            var lHl = labelsRow.GetComponent<HorizontalLayoutGroup>();
            lHl.spacing = 10f;
            lHl.childAlignment = TextAnchor.MiddleLeft;
            lHl.childControlWidth = true;
            lHl.childControlHeight = true;
            lHl.childForceExpandWidth = false;
            lHl.childForceExpandHeight = false;

            var bestGo = Go("BestValue", labelsRow.transform, typeof(TextMeshProUGUI), typeof(LayoutElement));
            var bestLe = bestGo.GetComponent<LayoutElement>();
            bestLe.minWidth = 188f;
            bestLe.flexibleWidth = 0f;
            var bestTmp = bestGo.GetComponent<TextMeshProUGUI>();
            bestTmp.text = "Best: 0 / 5";
            bestTmp.alignment = TextAlignmentOptions.MidlineLeft;
            bestTmp.textWrappingMode = TextWrappingModes.NoWrap;
            bestTmp.overflowMode = TextOverflowModes.Ellipsis;
            bestTmp.raycastTarget = false;
            ConfigureFixedText(bestTmp, Theme.bodyBoldFont ?? Theme.bodyFont, null, 30f, Theme.textSecondary);

            var rewardRow = Go("RewardRow", labelsRow.transform, typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            var rewardRowLe = rewardRow.GetComponent<LayoutElement>();
            rewardRowLe.flexibleWidth = 1f;
            rewardRowLe.preferredHeight = 38f;
            var rHl = rewardRow.GetComponent<HorizontalLayoutGroup>();
            rHl.spacing = 6f;
            rHl.childAlignment = TextAnchor.MiddleRight;
            rHl.childControlWidth = true;
            rHl.childControlHeight = true;
            rHl.childForceExpandWidth = false;
            rHl.childForceExpandHeight = false;

            var rIconGo = Go("Icon", rewardRow.transform, typeof(Image), typeof(LayoutElement));
            var rIconLe = rIconGo.GetComponent<LayoutElement>();
            rIconLe.minWidth = 30f;
            rIconLe.preferredWidth = 30f;
            rIconLe.preferredHeight = 30f;
            rIconLe.flexibleWidth = 0f;
            var rIcon = rIconGo.GetComponent<Image>();
            rIcon.preserveAspect = true;
            rIcon.raycastTarget = false;

            var rewardGo = Go("Reward", rewardRow.transform, typeof(TextMeshProUGUI), typeof(LayoutElement));
            var rewardLe = rewardGo.GetComponent<LayoutElement>();
            rewardLe.minWidth = 80f;
            rewardLe.preferredHeight = 36f;
            rewardLe.flexibleWidth = 0f;
            var rewardTmp = rewardGo.GetComponent<TextMeshProUGUI>();
            rewardTmp.text = "W5 → Unlock";
            rewardTmp.alignment = TextAlignmentOptions.MidlineRight;
            rewardTmp.textWrappingMode = TextWrappingModes.NoWrap;
            rewardTmp.overflowMode = TextOverflowModes.Ellipsis;
            rewardTmp.raycastTarget = false;
            ConfigureFixedText(rewardTmp, Theme.bodyBoldFont ?? Theme.bodyFont, null, 30f, Theme.gold);

            var barBg = Go("Bar", goalGo.transform, typeof(Image), typeof(LayoutElement));
            var barLe = barBg.GetComponent<LayoutElement>();
            barLe.minHeight = 16f;
            barLe.preferredHeight = 16f;
            barLe.flexibleHeight = 0f;
            var barBgImg = barBg.GetComponent<Image>();
            barBgImg.sprite = Theme.barFrameSprite ?? Theme.solidSprite;
            barBgImg.type = barBgImg.sprite != null && barBgImg.sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            barBgImg.color = new Color(22f / 255f, 27f / 255f, 52f / 255f, 1f);
            barBgImg.raycastTarget = false;

            var fillGo = Go("Fill", barBg.transform, typeof(Image));
            Stretch(Rt(fillGo), 2f, 2f, 2f, 2f);
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.sprite = Theme.barFillSprite ?? Theme.solidSprite;
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillOrigin = 0;
            fillImg.fillAmount = 0.5f;
            fillImg.color = Theme.gold;
            fillImg.raycastTarget = false;

            var goalUi = goalGo.GetComponent<PlayGoalCardUI>();
            goalUi.EditorSetup(bestTmp, fillImg, rewardTmp, rIcon, goalGo.GetComponent<Button>(), abilityCatalogObj as ProjectB.Abilities.AbilityCatalog);
            EditorUtility.SetDirty(goalUi);

            var heroUi = cardGo.GetComponent<HeroSelectionUI>();
            heroUi.EditorConfigureCompactCard(nameTmp, sumTmp, prevBtn, nextBtn);
            EditorUtility.SetDirty(heroUi);
        }

        private static Button CreateArrowButton(Transform parent, string name, Sprite iconSprite, string fallbackGlyph)
        {
            var go = Go(name, parent, typeof(Image), typeof(Button), typeof(ThemedButton), typeof(LayoutElement));
            Rt(go).sizeDelta = new Vector2(96f, 96f);
            var le = go.GetComponent<LayoutElement>();
            le.minWidth = 96f;
            le.preferredWidth = 96f;
            le.preferredHeight = 96f; // >= 40 px min side @ 800x450
            le.flexibleWidth = 0f;
            le.flexibleHeight = 0f;

            var img = go.GetComponent<Image>();
            img.sprite = Theme.buttonSprite ?? Theme.circleSprite;
            img.type = Image.Type.Sliced;
            img.color = IconBtnBgColor;

            Image iconImg = null;
            if (iconSprite != null)
            {
                var iGo = Go("Icon", go.transform, typeof(Image));
                Place(Rt(iGo), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(44f, 44f));
                iconImg = iGo.GetComponent<Image>();
                iconImg.sprite = iconSprite;
                iconImg.color = Theme.textPrimary;
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
            }
            else
            {
                var tGo = Go("Text", go.transform, typeof(TextMeshProUGUI));
                Stretch(Rt(tGo));
                var tmp = tGo.GetComponent<TextMeshProUGUI>();
                tmp.text = fallbackGlyph;
                tmp.alignment = TextAlignmentOptions.Center;
                ConfigureFixedText(tmp, Theme.bodyBoldFont ?? Theme.bodyFont, null, 44f, Theme.textPrimary);
            }

            go.GetComponent<ThemedButton>().EditorSetup(ButtonStyle.Icon, img, null, iconImg, ButtonSound.Click, customSprite: true);
            return go.GetComponent<Button>();
        }

        private static Button RestyleOverlayWithHeader(Transform panel, string backBtnName, string backLocKey, string backFallback)
        {
            if (panel == null) return null;

            // Dimmed glass background over the live battle.
            if (panel.TryGetComponent<ThemedGraphic>(out var tg)) UnityEngine.Object.DestroyImmediate(tg);
            if (panel.TryGetComponent<Image>(out var panelImg))
            {
                panelImg.color = new Color(8f / 255f, 11f / 255f, 22f / 255f, 0.72f);
            }

            // Full-screen inside SafeAreaRoot in both orientations.
            var full = P(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Presets(Rt(panel), full, full);

            // Top-left Back button (>= 96 height = >= 40 px @ 800x450).
            DestroyImmediateIfFound(panel, backBtnName);
            Button backBtn = CreateBackButton(panel, backBtnName, backLocKey, backFallback);
            var fullBackPreset = P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -20f), new Vector2(216f, 96f));
            Presets(Rt(backBtn), fullBackPreset, fullBackPreset);

            // Title pushed cleanly to the right of BackButton so zero overlap at 800x450.
            Transform title = panel.Find("Title");
            if (title != null)
            {
                var pTitle = P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(120f, -24f), new Vector2(-310f, 88f));
                Presets(Rt(title), pTitle, pTitle);
                if (title.TryGetComponent<TMP_Text>(out var titleTmp))
                {
                    titleTmp.alignment = TextAlignmentOptions.MidlineLeft;
                    ConfigureFixedText(titleTmp, Theme.displayFont, Theme.titleMaterial ?? Theme.displayFont.material, 46f, Theme.textPrimary);
                }
            }

            return backBtn;
        }

        private static Button RestyleConstellationHeader(Transform panel)
        {
            if (panel == null) return null;
            var full = P(Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Presets(Rt(panel), full, full);

            Transform header = panel.Find("Header");
            if (header == null) return null;

            DestroyImmediateIfFound(header, "ConstellationBackButton");
            Button backBtn = CreateBackButton(header, "ConstellationBackButton", "ui.menu.back", "Back");
            var backRt = Rt(backBtn);
            backRt.anchorMin = new Vector2(0f, 0.5f);
            backRt.anchorMax = new Vector2(0f, 0.5f);
            backRt.pivot = new Vector2(0f, 0.5f);
            backRt.anchoredPosition = new Vector2(24f, 0f);
            backRt.sizeDelta = new Vector2(216f, 96f);

            Transform title = header.Find("Title");
            if (title != null && title.TryGetComponent<TMP_Text>(out var tTmp))
            {
                Rt(title).anchoredPosition = new Vector2(264f, Rt(title).anchoredPosition.y);
                ConfigureFixedText(tTmp, Theme.displayFont, Theme.titleMaterial ?? Theme.displayFont.material, 42f, Theme.textPrimary);
            }
            return backBtn;
        }

        private static Button CreateBackButton(Transform parent, string name, string locKey, string fallback)
        {
            var go = Go(name, parent, typeof(Image), typeof(Button), typeof(ThemedButton), typeof(Outline), typeof(HorizontalLayoutGroup));
            var img = go.GetComponent<Image>();
            img.sprite = Theme.buttonSprite ?? Theme.pillSprite;
            img.type = Image.Type.Sliced;
            img.color = NavBtnBgColor;

            var outline = go.GetComponent<Outline>();
            outline.effectColor = CardBorderColor;
            outline.effectDistance = new Vector2(2f, -2f);

            var hl = go.GetComponent<HorizontalLayoutGroup>();
            hl.padding = new RectOffset(18, 18, 8, 8);
            hl.spacing = 10f;
            hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = false;
            hl.childControlHeight = false;

            var iGo = Go("Icon", go.transform, typeof(Image));
            Rt(iGo).sizeDelta = new Vector2(38f, 38f);
            var iImg = iGo.GetComponent<Image>();
            iImg.sprite = Theme.iconChevronLeft;
            iImg.color = Theme.textPrimary;
            iImg.preserveAspect = true;
            iImg.raycastTarget = false;

            var lGo = Go("Label", go.transform, typeof(TextMeshProUGUI), typeof(LocalizedText));
            Rt(lGo).sizeDelta = new Vector2(126f, 52f);
            var lTmp = lGo.GetComponent<TextMeshProUGUI>();
            lTmp.text = fallback;
            lTmp.alignment = TextAlignmentOptions.Center;
            lTmp.textWrappingMode = TextWrappingModes.NoWrap;
            lTmp.raycastTarget = false;
            ConfigureFixedText(lTmp, Theme.bodyBoldFont ?? Theme.bodyFont, null, 36f, Theme.textPrimary);
            lGo.GetComponent<LocalizedText>().SetKey(locKey, applyImmediately: false);

            go.GetComponent<ThemedButton>().EditorSetup(ButtonStyle.Secondary, img, lTmp, iImg, ButtonSound.Click, customSprite: true);
            ClearPersistentListeners(go.GetComponent<Button>());
            return go.GetComponent<Button>();
        }

        private static void RestyleUpgradesGrid(Transform upgrades)
        {
            if (upgrades == null) return;
            Transform sv = upgrades.Find("ScrollView");
            if (sv != null)
            {
                var p = P(new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -64f), new Vector2(-48f, -156f));
                Presets(Rt(sv), p, p);
            }

            Transform content = upgrades.Find("ScrollView/Viewport/Content");
            if (content != null && content.TryGetComponent<AdaptiveGridLayout>(out var agl))
            {
                agl.SetSettings(LayoutMode.Portrait, new GridModeSettings { columns = 1, cellSize = new Vector2(980f, 212f), spacing = new Vector2(20f, 18f) });
                agl.SetSettings(LayoutMode.Landscape, new GridModeSettings { columns = 2, cellSize = new Vector2(820f, 212f), spacing = new Vector2(24f, 18f) });
                agl.UltraWideColumns = 3;
                agl.FitCellWidthToContainer = true;
                if (content.TryGetComponent<GridLayoutGroup>(out var g))
                {
                    g.padding = new RectOffset(28, 28, 12, 24);
                }
                EditorUtility.SetDirty(agl);
            }
        }

        private static void RestyleAbilitiesGrid(Transform abilities)
        {
            if (abilities == null) return;
            Transform chips = abilities.Find("HeaderChips");
            if (chips != null)
            {
                var p = P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -124f), new Vector2(-72f, 52f));
                Presets(Rt(chips), p, p);
            }
            Transform filter = abilities.Find("Filter");
            if (filter != null)
            {
                var p = P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -186f), new Vector2(-72f, 72f));
                Presets(Rt(filter), p, p);
            }
            Transform sv = abilities.Find("ScrollView");
            if (sv != null)
            {
                var p = P(new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -134f), new Vector2(-48f, -290f));
                Presets(Rt(sv), p, p);
            }
            Transform content = abilities.Find("ScrollView/Viewport/Content");
            if (content != null && content.TryGetComponent<AdaptiveGridLayout>(out var agl))
            {
                agl.SetSettings(LayoutMode.Portrait, new GridModeSettings { columns = 1, cellSize = new Vector2(980f, 384f), spacing = new Vector2(20f, 18f) });
                agl.SetSettings(LayoutMode.Landscape, new GridModeSettings { columns = 2, cellSize = new Vector2(820f, 384f), spacing = new Vector2(24f, 18f) });
                agl.UltraWideColumns = 3;
                agl.FitCellWidthToContainer = true;
                EditorUtility.SetDirty(agl);
            }
        }

        private static void RestyleAchievementsGrid(Transform achievements)
        {
            if (achievements == null) return;
            Transform summary = achievements.Find("Summary");
            if (summary != null)
            {
                var p = P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -124f), new Vector2(-72f, 52f));
                Presets(Rt(summary), p, p);
                if (summary.TryGetComponent<TMP_Text>(out var sTmp)) ConfigureFixedText(sTmp, Theme.bodyBoldFont ?? Theme.bodyFont, null, 34f, Theme.textSecondary);
            }
            Transform sv = achievements.Find("ScrollView");
            if (sv != null)
            {
                var p = P(new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -84f), new Vector2(-48f, -204f));
                Presets(Rt(sv), p, p);
            }
            Transform content = achievements.Find("ScrollView/Viewport/Content");
            if (content != null && content.TryGetComponent<AdaptiveGridLayout>(out var agl))
            {
                agl.SetSettings(LayoutMode.Portrait, new GridModeSettings { columns = 1, cellSize = new Vector2(980f, 248f), spacing = new Vector2(20f, 18f) });
                agl.SetSettings(LayoutMode.Landscape, new GridModeSettings { columns = 2, cellSize = new Vector2(820f, 248f), spacing = new Vector2(24f, 18f) });
                agl.UltraWideColumns = 3;
                agl.FitCellWidthToContainer = true;
                EditorUtility.SetDirty(agl);
            }
        }

        private static void AddSettingsBackgroundRow(Transform settingsPopupT)
        {
            if (settingsPopupT == null) return;
            var settingsUi = settingsPopupT.GetComponent<SettingsPopupUI>();
            if (settingsUi == null) return;

            Transform window = settingsPopupT.Find("PopupPanel/Window");
            Transform rows = window != null ? window.Find("Rows") : null;
            if (rows == null) return;

            // Ensure CloseButton meets >= 96 min size in landscape too.
            Transform closeBtn = window.Find("CloseButton");
            if (closeBtn != null)
            {
                Vector2 sd = Rt(closeBtn).sizeDelta;
                Rt(closeBtn).sizeDelta = new Vector2(Mathf.Max(96f, sd.x), Mathf.Max(96f, sd.y));
            }
            Transform doneBtn = window.Find("DoneButton");
            if (doneBtn != null)
            {
                Vector2 sd = Rt(doneBtn).sizeDelta;
                Rt(doneBtn).sizeDelta = new Vector2(Mathf.Max(220f, sd.x), Mathf.Max(96f, sd.y));
            }

            DestroyImmediateIfFound(rows, "MenuBackgroundRow");

            var rowGo = Go("MenuBackgroundRow", rows, typeof(VerticalLayoutGroup), typeof(LayoutElement));
            var vl = rowGo.GetComponent<VerticalLayoutGroup>();
            vl.spacing = 10f;
            vl.childControlWidth = true;
            vl.childControlHeight = false;
            rowGo.GetComponent<LayoutElement>().preferredHeight = 152f;

            var headerGo = Go("Header", rowGo.transform, typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            headerGo.GetComponent<LayoutElement>().preferredHeight = 44f;
            var hHl = headerGo.GetComponent<HorizontalLayoutGroup>();
            hHl.childControlWidth = true;
            hHl.childControlHeight = true;

            var labelGo = Go("Label", headerGo.transform, typeof(TextMeshProUGUI), typeof(LocalizedText), typeof(LayoutElement));
            labelGo.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var labelTmp = labelGo.GetComponent<TextMeshProUGUI>();
            labelTmp.text = "Menu Background";
            labelTmp.alignment = TextAlignmentOptions.MidlineLeft;
            ConfigureFixedText(labelTmp, Theme.bodyBoldFont ?? Theme.bodyFont, null, 34f, Theme.textPrimary);
            labelGo.GetComponent<LocalizedText>().SetKey("ui.settings.menu_background", applyImmediately: false);

            var valGo = Go("Value", headerGo.transform, typeof(TextMeshProUGUI), typeof(LayoutElement));
            valGo.GetComponent<LayoutElement>().preferredWidth = 220f;
            var valTmp = valGo.GetComponent<TextMeshProUGUI>();
            valTmp.text = "Live";
            valTmp.alignment = TextAlignmentOptions.MidlineRight;
            ConfigureFixedText(valTmp, Theme.bodyBoldFont ?? Theme.bodyFont, null, 34f, Theme.gold);

            var btnsRow = Go("Buttons", rowGo.transform, typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            btnsRow.GetComponent<LayoutElement>().preferredHeight = 96f;
            var bHl = btnsRow.GetComponent<HorizontalLayoutGroup>();
            bHl.spacing = 16f;
            bHl.childControlWidth = true;
            bHl.childControlHeight = true;
            bHl.childForceExpandWidth = true;

            ThemedButton liveBtn = Btn(btnsRow.transform, "LiveButton", "Live", ButtonStyle.Primary, null, 0f, UiTextStyle.Button, 0.85f, ButtonSound.Click);
            GetOrAdd<LocalizedText>(liveBtn.Label.gameObject).SetKey("ui.settings.menu_background_live", applyImmediately: false);
            ThemedButton staticBtn = Btn(btnsRow.transform, "StaticButton", "Static", ButtonStyle.Secondary, null, 0f, UiTextStyle.Button, 0.85f, ButtonSound.Click);
            GetOrAdd<LocalizedText>(staticBtn.Label.gameObject).SetKey("ui.settings.menu_background_static", applyImmediately: false);
            if (liveBtn.Label != null) ConfigureFixedText(liveBtn.Label, Theme.bodyBoldFont ?? Theme.bodyFont, null, 34f, Theme.textDark);
            if (staticBtn.Label != null) ConfigureFixedText(staticBtn.Label, Theme.bodyBoldFont ?? Theme.bodyFont, null, 34f, Theme.textPrimary);

            var so = new SerializedObject(settingsUi);
            so.FindProperty("menuBackgroundRow").objectReferenceValue = rowGo;
            so.FindProperty("menuBackgroundValueText").objectReferenceValue = valTmp;
            so.FindProperty("menuBackgroundLiveButton").objectReferenceValue = liveBtn;
            so.FindProperty("menuBackgroundStaticButton").objectReferenceValue = staticBtn;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settingsUi);
        }

        private static void OrderSafeAreaChildren(Transform safe, Transform overlayDim, Transform hubRoot)
        {
            DestroyImmediateIfFound(safe, "FtueUpgradesGlow");
            var glowGo = Go("FtueUpgradesGlow", safe, typeof(Image), typeof(PulseUI));
            Place(Rt(glowGo), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(180f, 180f));
            var glowImg = glowGo.GetComponent<Image>();
            glowImg.sprite = Theme.glowSprite;
            glowImg.color = Theme.gold;
            glowImg.raycastTarget = false;
            glowGo.SetActive(false);

            var order = new[]
            {
                overlayDim,
                safe.Find("UpgradesPanel"),
                safe.Find("ConstellationScreen"),
                safe.Find("AbilitiesPanel"),
                safe.Find("AchievementsPanel"),
                hubRoot,
                safe.Find("DailyBonusPopup"),
                safe.Find("SettingsPopup"),
                safe.Find("AchievementPopup"),
                glowGo.transform,
                safe.Find("FtueUpgradesHint")
            };
            int idx = 0;
            for (int i = 0; i < order.Length; i++)
            {
                if (order[i] != null) order[i].SetSiblingIndex(idx++);
            }
        }

        private static void EnsureLifetimeScopeIncludesAttractHost(Scene scene, MenuAttractHost attractHost)
        {
            MainMenuLifetimeScope scope = FindComponentInScene<MainMenuLifetimeScope>(scene);
            if (scope == null) return;
            var so = new SerializedObject(scope);
            SerializedProperty autoInject = so.FindProperty("autoInjectGameObjects");
            if (autoInject != null)
            {
                bool found = false;
                for (int i = 0; i < autoInject.arraySize; i++)
                {
                    if (autoInject.GetArrayElementAtIndex(i).objectReferenceValue == attractHost.gameObject)
                    {
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    int newIdx = autoInject.arraySize;
                    autoInject.InsertArrayElementAtIndex(newIdx);
                    autoInject.GetArrayElementAtIndex(newIdx).objectReferenceValue = attractHost.gameObject;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(scope);
                }
            }
        }

        private static void WireMainMenuUI(
            Scene scene,
            MainMenuUI menu,
            Transform safe,
            HubRefs hub,
            GameObject overlayDimGo,
            MenuAttractHost attractHost,
            Button upgradesBack,
            Button constBack,
            Button abilitiesBack,
            Button achievementsBack)
        {
            if (menu == null) return;

            var so = new SerializedObject(menu);
            so.FindProperty("hubRoot").objectReferenceValue = hub.hubRoot;
            so.FindProperty("overlayDimBackdrop").objectReferenceValue = overlayDimGo;
            so.FindProperty("playScreenPanel").objectReferenceValue = hub.hubRoot;
            so.FindProperty("attractHost").objectReferenceValue = attractHost;

            so.FindProperty("playButton").objectReferenceValue = hub.playButton;
            so.FindProperty("upgradesButton").objectReferenceValue = hub.upgradesButton;
            so.FindProperty("constellationButton").objectReferenceValue = hub.constellationButton;
            so.FindProperty("abilitiesButton").objectReferenceValue = hub.abilitiesButton;
            so.FindProperty("achievementsButton").objectReferenceValue = hub.achievementsButton;
            so.FindProperty("dailyBonusButton").objectReferenceValue = hub.dailyBonusButton;
            so.FindProperty("settingsButton").objectReferenceValue = hub.settingsButton;

            so.FindProperty("coinsLabel").objectReferenceValue = hub.coinsLabel;
            so.FindProperty("shardsLabel").objectReferenceValue = hub.shardsLabel;
            so.FindProperty("upgradesCanBuyPill").objectReferenceValue = hub.upgradesCanBuyPill;
            so.FindProperty("constellationShardBadge").objectReferenceValue = hub.constellationShardBadge;
            so.FindProperty("achievementsDotBadge").objectReferenceValue = hub.achievementsDotBadge;
            so.FindProperty("dailyBonusBadge").objectReferenceValue = hub.dailyBonusBadge;

            so.FindProperty("upgradesBackButton").objectReferenceValue = upgradesBack;
            so.FindProperty("constellationBackButton").objectReferenceValue = constBack;
            so.FindProperty("abilitiesBackButton").objectReferenceValue = abilitiesBack;
            so.FindProperty("achievementsBackButton").objectReferenceValue = achievementsBack;

            so.FindProperty("metaUpgradeUI").objectReferenceValue = FindComponentInScene<MetaUpgradeUI>(scene);
            so.FindProperty("constellationTreeUI").objectReferenceValue = FindComponentInScene<ConstellationTreeUI>(scene);
            so.FindProperty("abilitiesScreenUI").objectReferenceValue = FindComponentInScene<AbilitiesScreenUI>(scene);
            so.FindProperty("achievementScreenUI").objectReferenceValue = FindComponentInScene<AchievementScreenUI>(scene);
            so.FindProperty("dailyBonusScreenUI").objectReferenceValue = FindComponentInScene<DailyBonusScreenUI>(scene);
            so.FindProperty("settingsPopupUI").objectReferenceValue = FindComponentInScene<SettingsPopupUI>(scene);

            Transform ftueGlow = safe.Find("FtueUpgradesGlow");
            if (ftueGlow != null)
            {
                so.FindProperty("ftueUpgradesGlow").objectReferenceValue = ftueGlow.gameObject;
            }
            Transform ftueHint = safe.Find("FtueUpgradesHint");
            if (ftueHint != null)
            {
                so.FindProperty("ftueUpgradesHintRoot").objectReferenceValue = ftueHint.gameObject;
                so.FindProperty("ftueUpgradesHintText").objectReferenceValue = ftueHint.Find("Text")?.GetComponent<TMP_Text>();
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(menu);
        }

        private static void UpdateItemPrefabs()
        {
            UpdatePrefabTypographyAndButtons(UPGRADE_ITEM_PREFAB, isUpgrade: true);
            UpdatePrefabTypographyAndButtons(ABILITY_ITEM_PREFAB, isUpgrade: false);
            UpdatePrefabTypographyAndButtons(ACHIEVEMENT_ITEM_PREFAB, isUpgrade: false);
        }

        private static void UpdatePrefabTypographyAndButtons(string prefabPath, bool isUpgrade)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            if (root == null) return;
            try
            {
                foreach (TMP_Text tmp in root.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (tmp == null) continue;
                    string n = tmp.name;
                    float targetSize = n == "Name" || n == "Title" || n == "Cost"
                        ? 36f
                        : (n == "Description" || n == "Delta" ? 34f : 30f);
                    if (tmp.fontSize < targetSize)
                    {
                        if (tmp.TryGetComponent<ThemedText>(out var tt)) tt.SetFontSize(targetSize);
                        else tmp.fontSize = targetSize;
                    }
                }

                if (isUpgrade)
                {
                    Transform buy = root.transform.Find("BuyButton");
                    if (buy != null)
                    {
                        var rt = (RectTransform)buy;
                        Vector2 sd = rt.sizeDelta;
                        rt.sizeDelta = new Vector2(Mathf.Max(140f, sd.x), Mathf.Max(100f, sd.y));
                    }
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void ApplyLayoutConsumersInScene(Scene scene, LayoutMode mode)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb is ILayoutModeConsumer consumer)
                    {
                        consumer.ApplyLayoutMode(mode);
                        EditorUtility.SetDirty(mb);
                    }
                }
            }
        }

        private static void ConfigureFixedText(TMP_Text tmp, TMP_FontAsset font, Material mat, float size, Color color)
        {
            if (tmp == null) return;
            tmp.enableAutoSizing = false;
            tmp.fontSize = size;
            tmp.color = color;
            if (font != null) tmp.font = font;
            if (mat != null) tmp.fontSharedMaterial = mat;
            else if (font != null) tmp.fontSharedMaterial = font.material;
            if (tmp.TryGetComponent<ThemedText>(out var tt))
            {
                tt.SetFontSize(size);
            }
        }

        private static Sprite LoadFrameSprite(string frameName)
        {
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{UiKitGenerator.FRAMES_DIR}/{frameName}.png");
            if (sprite == null)
            {
                sprite = UiKitGenerator.GenerateSingleFrame(frameName);
            }
            return sprite;
        }

        private static GameObject FindRoot(Scene scene, string name)
        {
            foreach (GameObject r in scene.GetRootGameObjects())
            {
                if (r != null && r.name == name) return r;
            }
            return null;
        }

        private static T FindComponentInScene<T>(Scene scene) where T : Component
        {
            foreach (GameObject r in scene.GetRootGameObjects())
            {
                if (r == null) continue;
                T found = r.GetComponentInChildren<T>(true);
                if (found != null) return found;
            }
            return null;
        }

        private static void DestroyImmediateIfFound(Transform parent, string childName)
        {
            Transform child = parent != null ? parent.Find(childName) : null;
            if (child != null) UnityEngine.Object.DestroyImmediate(child.gameObject);
        }

        private static RectPreset P(Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            return new RectPreset
            {
                captured = true,
                anchorMin = anchorMin,
                anchorMax = anchorMax,
                pivot = pivot,
                anchoredPosition = pos,
                sizeDelta = size
            };
        }

        private static void Presets(RectTransform rt, RectPreset portrait, RectPreset landscape)
        {
            if (rt == null) return;
            var rr = GetOrAdd<ResponsiveRect>(rt.gameObject);
            rr.SetPreset(LayoutMode.Portrait, portrait);
            rr.SetPreset(LayoutMode.Landscape, landscape);
            rr.ApplyLayoutMode(LayoutMode.Portrait);
            EditorUtility.SetDirty(rr);
        }

        private static void ClearPersistentListeners(Button btn)
        {
            if (btn == null) return;
            int count = btn.onClick.GetPersistentEventCount();
            for (int i = count - 1; i >= 0; i--)
            {
                UnityEventTools.RemovePersistentListener(btn.onClick, i);
            }
        }
    }
}

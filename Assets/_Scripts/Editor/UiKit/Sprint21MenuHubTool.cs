using System;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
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
    /// Sprint 21.5 — Rebuilds <c>MainMenu.unity</c> into Variant A (Landscape PC portal hub) +
    /// Portrait dock layout over the live/static attract arena using the unified <see cref="UiTheme"/>
    /// single source of truth (zero literal colors, zero parallel sprites, coherent PLAY-style buttons).
    /// </summary>
    public static class Sprint21MenuHubTool
    {
        public const string MAIN_MENU_SCENE = "Assets/_Scenes/MainMenu.unity";
        public const string BOOT_SCENE = "Assets/_Scenes/Boot.unity";
        /// <summary>The hub icon that opens the playtime gifts (22.7b; was the daily bonus button).</summary>
        public const string GIFTS_BUTTON = "GiftsButton";
        /// <summary>The hub icon that opens the lucky wheel (22.7c).</summary>
        public const string WHEEL_BUTTON = "WheelButton";
        /// <summary>The hub icon that opens the endless quests (22.7d).</summary>
        public const string QUESTS_BUTTON = "QuestsButton";
        /// <summary>Row of the retention icons (22.7c): above the nav icons in landscape, left of them in portrait.</summary>
        public const string RETENTION_ROW = "RetentionRow";
        public const string ABILITY_ITEM_PREFAB = "Assets/_Prefabs/UI/AbilityCollectionItem.prefab";
        public const string ACHIEVEMENT_ITEM_PREFAB = "Assets/_Prefabs/UI/AchievementItem.prefab";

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

            // Capture AbilityCatalog reference before replacing old PlayScreenPanel & TopBar.
            var oldGoal = FindComponentInScene<PlayGoalCardUI>(scene);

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
            HubRefs hub = BuildHubRoot(safe, goalCatalogRef);

            // Sprint 21.6: coin Upgrades live inside the Constellation map now — the old overlay is gone.
            DestroyImmediateIfFound(safe, "UpgradesPanel");

            // Restyle overlays (Constellation, Abilities, Achievements) with Back button + non-clipping 2-col grids.
            Button constBack = RestyleConstellationHeader(safe.Find("ConstellationScreen/ConstellationPanel"));
            RestyleConstellationDetailSheet(safe.Find("ConstellationScreen/ConstellationPanel"));
            BuildConstellationBonusesSheet(safe.Find("ConstellationScreen/ConstellationPanel"));

            Button abilitiesBack = RestyleOverlayWithHeader(safe.Find("AbilitiesPanel"), "AbilitiesBackButton", "ui.menu.back", "Back");
            RestyleAbilitiesGrid(safe.Find("AbilitiesPanel"));

            Button achievementsBack = RestyleOverlayWithHeader(safe.Find("AchievementsPanel"), "AchievementsBackButton", "ui.menu.back", "Back");
            RestyleAchievementsGrid(safe.Find("AchievementsPanel"));

            // Un-squish SettingsPopupUI.
            LayoutSettingsPopup(safe.Find("SettingsPopup"));
            // 22.7: retention windows (built once, kept on later rebuilds); the daily bonus window is gone (22.7b).
            RetentionPopupBuilder.EnsureAll(safe);

            // Enforce sibling layering order inside SafeAreaRoot:
            // OverlayDimBackdrop -> Overlays -> HubRoot -> Popups -> AchievementPopup (the onboarding dim is added at runtime, last)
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
                constBack, abilitiesBack, achievementsBack);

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
                    root.SetActive(true);
                }
            }
        }

        private struct BackdropBundle
        {
            public Image staticBackdrop;
            public CanvasGroup fadeVeil;
        }

        /// <summary>
        /// Landscape left column of the hub: logo, PLAY, Constellation and the icon row share one left edge
        /// and the main buttons share one width.
        /// </summary>
        private const float LANDSCAPE_COLUMN_X = 56f;
        private const float LANDSCAPE_COLUMN_WIDTH = 480f;
        /// <summary>
        /// Landscape column from the top (author 15.12.2026): the logo picture as wide as the column, then PLAY and
        /// Constellation under it, ~36 units below the logo's art (author 17.12.2026). The retention row above the nav
        /// icons tops out at -824 on a 1080-high canvas.
        /// </summary>
        private const float LOGO_LANDSCAPE_TOP = -24f;
        private const float LANDSCAPE_PLAY_TOP = -340f;
        private const float LANDSCAPE_NAV_TOP = LANDSCAPE_PLAY_TOP - LANDSCAPE_PLAY_HEIGHT - 30f;
        /// <summary>Logo picture in portrait: width, top edge (under the currency and the icon row).</summary>
        private const float LOGO_PORTRAIT_WIDTH = 640f;
        private const float LOGO_PORTRAIT_TOP = -150f;
        private const float LANDSCAPE_PLAY_HEIGHT = 124f;
        private const float LANDSCAPE_NAV_HEIGHT = 98f;

        /// <summary>Share of the screen width covered by the landscape left scrim (gradient shape — <c>UiKitGenerator.ScrimSpec</c>).</summary>
        private const float LANDSCAPE_SCRIM_WIDTH = 0.62f;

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

            // 1. Static pre-rendered backdrop image behind everything. MenuStaticBackdropView tints it and lets it drift
            //    slowly (so it never reads as a frozen fight); its own nested Canvas keeps the drift from rebatching the hub.
            var staticGo = Go("StaticBackdrop", canvasTransform, typeof(Image), typeof(AspectRatioFitter),
                typeof(Canvas), typeof(MenuStaticBackdropView));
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
            var veilGo = Go("AttractFadeVeil", canvasTransform, typeof(Image), typeof(CanvasGroup), typeof(ThemedGraphic));
            Stretch(Rt(veilGo));
            var veilImg = veilGo.GetComponent<Image>();
            veilImg.raycastTarget = false;
            veilGo.GetComponent<ThemedGraphic>().Configure(UiColor.Background, 1f, UiSprite.None);
            var veilGroup = veilGo.GetComponent<CanvasGroup>();
            veilGroup.alpha = 0f;
            veilGroup.interactable = false;
            veilGroup.blocksRaycasts = false;
            veilGo.transform.SetSiblingIndex(1);

            // 3. Landscape left gradient scrim: soft borderless fade under the whole menu column.
            Sprite gradLeft = UiKitGenerator.LoadFrame("kit_grad_left");
            var scrimLeftGo = Go("ScrimLeft", canvasTransform, typeof(Image), typeof(ThemedGraphic), typeof(LayoutModeVisibility));
            var leftRt = Rt(scrimLeftGo);
            leftRt.anchorMin = new Vector2(0f, 0f);
            leftRt.anchorMax = new Vector2(LANDSCAPE_SCRIM_WIDTH, 1f);
            leftRt.offsetMin = Vector2.zero;
            leftRt.offsetMax = Vector2.zero;
            var leftImg = scrimLeftGo.GetComponent<Image>();
            leftImg.sprite = gradLeft;
            leftImg.raycastTarget = false;
            scrimLeftGo.GetComponent<ThemedGraphic>().Configure(UiColor.Background, 1f, UiSprite.None);
            scrimLeftGo.GetComponent<LayoutModeVisibility>().Configure(portrait: false, landscape: true);
            scrimLeftGo.transform.SetSiblingIndex(2);

            // 4. Portrait top gradient scrim.
            Sprite gradTop = UiKitGenerator.LoadFrame("kit_grad_top");
            var scrimTopGo = Go("ScrimTop", canvasTransform, typeof(Image), typeof(ThemedGraphic), typeof(LayoutModeVisibility));
            var topRt = Rt(scrimTopGo);
            topRt.anchorMin = new Vector2(0f, 0.70f);
            topRt.anchorMax = new Vector2(1f, 1f);
            topRt.offsetMin = Vector2.zero;
            topRt.offsetMax = Vector2.zero;
            var topImg = scrimTopGo.GetComponent<Image>();
            topImg.sprite = gradTop;
            topImg.raycastTarget = false;
            scrimTopGo.GetComponent<ThemedGraphic>().Configure(UiColor.Background, 1f, UiSprite.None);
            scrimTopGo.GetComponent<LayoutModeVisibility>().Configure(portrait: true, landscape: false);
            scrimTopGo.transform.SetSiblingIndex(3);

            // 5. Portrait bottom gradient scrim.
            Sprite gradBottom = UiKitGenerator.LoadFrame("kit_grad_bottom");
            var scrimBottomGo = Go("ScrimBottom", canvasTransform, typeof(Image), typeof(ThemedGraphic), typeof(LayoutModeVisibility));
            var botRt = Rt(scrimBottomGo);
            botRt.anchorMin = new Vector2(0f, 0f);
            botRt.anchorMax = new Vector2(1f, 0.46f);
            botRt.offsetMin = Vector2.zero;
            botRt.offsetMax = Vector2.zero;
            var botImg = scrimBottomGo.GetComponent<Image>();
            botImg.sprite = gradBottom;
            botImg.raycastTarget = false;
            scrimBottomGo.GetComponent<ThemedGraphic>().Configure(UiColor.Background, 1f, UiSprite.None);
            scrimBottomGo.GetComponent<LayoutModeVisibility>().Configure(portrait: true, landscape: false);
            scrimBottomGo.transform.SetSiblingIndex(4);

            safeAreaRoot.SetSiblingIndex(5);

            return new BackdropBundle { staticBackdrop = staticImg, fadeVeil = veilGroup };
        }

        private static GameObject BuildOverlayDimBackdrop(Transform safe)
        {
            var go = Go("OverlayDimBackdrop", safe, typeof(Image), typeof(ThemedGraphic));
            Stretch(Rt(go));
            go.GetComponent<Image>().raycastTarget = true;
            go.GetComponent<ThemedGraphic>().Configure(UiColor.Overlay, 1f, UiSprite.Solid);
            return go;
        }

        private struct HubRefs
        {
            public GameObject hubRoot;
            public Button playButton;
            public Button constellationButton;
            public Button abilitiesButton;
            public Button achievementsButton;
            public Button settingsButton;
            public BadgeUI constellationShardBadge;
            public BadgeUI achievementsDotBadge;
            public CurrencyLabel coinsLabel;
            public CurrencyLabel shardsLabel;
        }

        private static HubRefs BuildHubRoot(Transform safe, UnityEngine.Object abilityCatalogObj)
        {
            var hubGo = Go("HubRoot", safe);
            Stretch(Rt(hubGo));

            // 1. LogoBlock: the logo picture (22.8)
            var logoGo = Go("LogoBlock", hubGo.transform);
            EnsureLogo(Rt(logoGo));

            // 2. Primary Gold PLAY Button (unified kit_button + UiButtonSurface.mat)
            Button playBtn = BuildPlayButton(hubGo.transform);
            PlacePlayButton(Rt(playBtn));

            // 3. Constellation Button (Sprint 21.6: the single meta button — coin Upgrades merged into the map) +
            //    numeric badge = stars that can be bought right now. Same column and width as PLAY.
            (Button constBtn, BadgeUI constBadge) = BuildConstellationNavButton(hubGo.transform);
            PlaceConstellationButton(Rt(constBtn));

            // 5. Nav icons (Abilities, Achievements, Settings); the retention icons get their own row (EnsureRetentionRow).
            var iconRowGo = Go("IconRow", hubGo.transform, typeof(HorizontalLayoutGroup));
            var iconHl = iconRowGo.GetComponent<HorizontalLayoutGroup>();
            iconHl.spacing = ICON_SPACING;
            iconHl.childAlignment = TextAnchor.MiddleLeft;
            iconHl.childControlWidth = false;
            iconHl.childControlHeight = false;

            Button abilitiesBtn = BuildSquareIconButton(iconRowGo.transform, "AbilitiesButton", Theme.tabAbilities,
                tintIcon: false, 52f, "ui.menu.abilities", "Abilities", out BadgeUI _unused1);
            Button achievementsBtn = BuildSquareIconButton(iconRowGo.transform, "AchievementsButton", Theme.tabAchievements,
                tintIcon: false, 52f, "ui.menu.achievements", "Achievements", out BadgeUI achBadge, withBadge: true);
            Button settingsBtn = BuildSquareIconButton(iconRowGo.transform, "SettingsButton", Theme.iconGear,
                tintIcon: true, 44f, "ui.menu.settings", "Settings", out BadgeUI _unused2);
            LayoutIconRow(Rt(iconRowGo));

            // 6. CurrencyPill (frameless readout: top-right in Landscape, top-left in Portrait)
            (CurrencyLabel coinsLbl, CurrencyLabel shardsLbl) = BuildCurrencyPill(hubGo.transform);

            // 7. Compact HeroCard (HeroSelectionUI + PlayGoalCardUI using UiSprite.Card + UiToySurface.mat)
            BuildCompactHeroCard(hubGo.transform, abilityCatalogObj);
            EnsureMapCard(hubGo.transform);
            EnsureRetentionRow(hubGo.transform);

            return new HubRefs
            {
                hubRoot = hubGo,
                playButton = playBtn,
                constellationButton = constBtn,
                abilitiesButton = abilitiesBtn,
                achievementsButton = achievementsBtn,
                settingsButton = settingsBtn,
                constellationShardBadge = constBadge,
                achievementsDotBadge = achBadge,
                coinsLabel = coinsLbl,
                shardsLabel = shardsLbl
            };
        }

        /// <summary>
        /// The hub's logo (22.8): <see cref="UiTheme.logoSprite"/> as one picture. The block is the art box (its height from
        /// the art's aspect); the picture's glow reaches past it and may be cut by the screen edge (<see cref="UiLogoArt"/>). In
        /// landscape it heads the left column (left edge on <see cref="LANDSCAPE_COLUMN_X"/>, above PLAY); in portrait it is
        /// centred at the top. Replaces the old STARLIT / HORDE type. Idempotent.
        /// </summary>
        private static void EnsureLogo(RectTransform logoBlock)
        {
            Sprite sprite = Theme.logoSprite;
            if (sprite == null)
            {
                Debug.LogError("[Sprint21MenuHubTool] UiTheme.logoSprite missing: run UiThemeApplier.EnsureThemeAsset.");
                return;
            }
            float aspect = UiLogoArt.ArtAspect(sprite, Theme.logoArtRect);
            Presets(logoBlock,
                P(new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, LOGO_PORTRAIT_TOP),
                    new Vector2(LOGO_PORTRAIT_WIDTH, LOGO_PORTRAIT_WIDTH / aspect)),
                P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(LANDSCAPE_COLUMN_X, LOGO_LANDSCAPE_TOP),
                    new Vector2(LANDSCAPE_COLUMN_WIDTH, LANDSCAPE_COLUMN_WIDTH / aspect)));

            if (logoBlock.TryGetComponent(out VerticalLayoutGroup layout)) UnityEngine.Object.DestroyImmediate(layout);
            for (int i = logoBlock.childCount - 1; i >= 0; i--)
            {
                Transform child = logoBlock.GetChild(i);
                if (child.name != "LogoImage") UnityEngine.Object.DestroyImmediate(child.gameObject);
            }

            Transform existing = logoBlock.Find("LogoImage");
            GameObject imageGo = existing != null ? existing.gameObject : Go("LogoImage", logoBlock, typeof(Image));
            UiLogoArt.FitImageToArt(Rt(imageGo), Theme.logoArtRect);
            var image = imageGo.GetComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.raycastTarget = false;
            image.color = Color.white;
            image.material = null;
            EditorUtility.SetDirty(image);
            EditorUtility.SetDirty(logoBlock.gameObject);
        }

        private static void PlacePlayButton(RectTransform play)
        {
            Presets(play,
                P(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 36f), new Vector2(984f, 138f)),
                P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(LANDSCAPE_COLUMN_X, LANDSCAPE_PLAY_TOP), new Vector2(LANDSCAPE_COLUMN_WIDTH, LANDSCAPE_PLAY_HEIGHT)));
        }

        private static void PlaceConstellationButton(RectTransform constellation)
        {
            Presets(constellation,
                P(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 194f), new Vector2(984f, 114f)),
                P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(LANDSCAPE_COLUMN_X, LANDSCAPE_NAV_TOP), new Vector2(LANDSCAPE_COLUMN_WIDTH, LANDSCAPE_NAV_HEIGHT)));
        }

        /// <summary>
        /// Lays out the hub's logo, PLAY and Constellation in <c>MainMenu.unity</c> alone (no full rebuild) and saves the
        /// scene.
        /// </summary>
        public static void ApplyHubColumn()
        {
            Scene scene = SceneManager.GetSceneByPath(MAIN_MENU_SCENE);
            if (!scene.isLoaded) scene = EditorSceneManager.OpenScene(MAIN_MENU_SCENE, OpenSceneMode.Additive);
            Transform logo = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "LogoBlock" && t.parent != null && t.parent.name == "HubRoot") { logo = t; break; }
                }
                if (logo != null) break;
            }
            if (logo == null)
            {
                Debug.LogError("[Sprint21MenuHubTool] HubRoot/LogoBlock not found in MainMenu.");
                return;
            }
            EnsureLogo((RectTransform)logo);
            Transform hub = logo.parent;
            Transform play = hub.Find("PlayButton");
            Transform constellation = hub.Find("ConstellationButton");
            if (play != null) PlacePlayButton((RectTransform)play);
            if (constellation != null) PlaceConstellationButton((RectTransform)constellation);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static Button BuildPlayButton(Transform parent)
        {
            var go = Go("PlayButton", parent, typeof(Image), typeof(Button), typeof(ThemedButton));
            var img = go.GetComponent<Image>();
            img.raycastTarget = true;

            var contentGo = Go("Content", go.transform, typeof(HorizontalLayoutGroup));
            Stretch(Rt(contentGo), 16f, 20f, 16f, 2f);
            var hl = contentGo.GetComponent<HorizontalLayoutGroup>();
            hl.spacing = 18f;
            hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;

            var arrowGo = Go("PlayIcon", contentGo.transform, typeof(Image), typeof(LayoutElement));
            var arrowImg = arrowGo.GetComponent<Image>();
            arrowImg.sprite = Theme.iconPlay;
            arrowImg.preserveAspect = true;
            arrowImg.raycastTarget = false;
            var arrowLe = arrowGo.GetComponent<LayoutElement>();
            arrowLe.minWidth = 38f;
            arrowLe.preferredWidth = 38f;
            arrowLe.preferredHeight = 38f;
            arrowLe.flexibleWidth = 0f;
            arrowLe.flexibleHeight = 0f;

            var textGo = Go("Text", contentGo.transform, typeof(TextMeshProUGUI), typeof(ThemedText), typeof(LocalizedText), typeof(LayoutElement));
            var tmp = textGo.GetComponent<TextMeshProUGUI>();
            tmp.text = "PLAY";
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            tmp.fontSize = 52f;
            textGo.GetComponent<ThemedText>().Configure(UiTextStyle.Button, 52f / Theme.buttonSize, setSize: true, heavyFlat: true);
            textGo.GetComponent<LocalizedText>().SetKey("ui.menu.play", applyImmediately: false);
            var txtLe = textGo.GetComponent<LayoutElement>();
            txtLe.preferredHeight = 64f;
            txtLe.flexibleWidth = 0f;

            var tb = go.GetComponent<ThemedButton>();
            tb.EditorSetup(ButtonStyle.Primary, img, tmp, arrowImg, ButtonSound.Confirm,
                customSprite: false, shouldTintIcon: true, customHoverScale: 1.025f);

            var btn = go.GetComponent<Button>();
            btn.onClick.RemoveAllListeners();
            ClearPersistentListeners(btn);
            return btn;
        }

        private static Button BuildSecondaryNavButton(
            Transform parent, string name, Sprite iconSprite, string locKey, string fallback)
        {
            var go = Go(name, parent, typeof(Image), typeof(Button), typeof(ThemedButton), typeof(HorizontalLayoutGroup), typeof(HubButtonVisual));
            var img = go.GetComponent<Image>();

            var hl = go.GetComponent<HorizontalLayoutGroup>();
            hl.padding = new RectOffset(18, 18, 8, 20);
            hl.spacing = 14f;
            hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;

            var iconGo = Go("Icon", go.transform, typeof(Image), typeof(LayoutElement));
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = iconSprite;
            iconImg.color = Color.white;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            var iconLe = iconGo.GetComponent<LayoutElement>();
            iconLe.minWidth = 46f;
            iconLe.preferredWidth = 46f;
            iconLe.preferredHeight = 46f;
            iconLe.flexibleWidth = 0f;
            iconLe.flexibleHeight = 0f;

            var labelGo = Go("Label", go.transform, typeof(TextMeshProUGUI), typeof(ThemedText), typeof(LocalizedText), typeof(LayoutElement));
            var tmp = labelGo.GetComponent<TextMeshProUGUI>();
            tmp.text = fallback;
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            tmp.fontSize = 36f;
            labelGo.GetComponent<ThemedText>().Configure(UiTextStyle.Button, 36f / Theme.buttonSize, setSize: true, heavyFlat: true);
            labelGo.GetComponent<LocalizedText>().SetKey(locKey, applyImmediately: false);
            var labelLe = labelGo.GetComponent<LayoutElement>();
            labelLe.minWidth = 140f;
            labelLe.flexibleWidth = 0f;
            labelLe.preferredHeight = 48f;
            labelLe.flexibleHeight = 0f;

            var tb = go.GetComponent<ThemedButton>();
            tb.EditorSetup(ButtonStyle.Secondary, img, tmp, iconImg, ButtonSound.Click,
                customSprite: false, shouldTintIcon: false, customHoverScale: 1.02f, enableFocusRing: true);

            go.GetComponent<HubButtonVisual>().EditorConfigure(
                img,
                HubButtonVisual.VisualMode.Solid,
                UiColor.SurfaceRaised,
                UiSprite.Button,
                targetAlpha: 0.94f,
                hlg: hl,
                portraitLayoutSettings: new HubButtonVisual.LayoutSettings
                {
                    padding = new Vector4(18f, 18f, 8f, 20f),
                    spacing = 14f,
                    alignment = TextAnchor.MiddleCenter
                },
                landscapeLayoutSettings: new HubButtonVisual.LayoutSettings
                {
                    padding = new Vector4(22f, 18f, 8f, 20f),
                    spacing = 16f,
                    alignment = TextAnchor.MiddleLeft
                },
                adaptLayout: true);

            var btn = go.GetComponent<Button>();
            btn.onClick.RemoveAllListeners();
            ClearPersistentListeners(btn);
            return btn;
        }

        private static (Button btn, BadgeUI badge) BuildConstellationNavButton(Transform parent)
        {
            Button btn = BuildSecondaryNavButton(
                parent, "ConstellationButton", Theme.tabConstellations, "ui.menu.constellation", "Constellation");

            var badgeGo = Go("ConstellationBadge", btn.transform, typeof(Image), typeof(BadgeUI), typeof(LayoutElement), typeof(HubBadgeLayout));
            Rt(badgeGo).sizeDelta = new Vector2(46f, 46f);
            var bImg = badgeGo.GetComponent<Image>();
            bImg.raycastTarget = false;
            var bLe = badgeGo.GetComponent<LayoutElement>();
            bLe.minWidth = 46f;
            bLe.preferredWidth = 46f;
            bLe.preferredHeight = 46f;
            bLe.flexibleWidth = 0f;
            bLe.flexibleHeight = 0f;

            var countGo = Go("Count", badgeGo.transform, typeof(TextMeshProUGUI), typeof(ThemedText));
            Stretch(Rt(countGo), 0f, 5f, 0f, 0f);
            var countTmp = countGo.GetComponent<TextMeshProUGUI>();
            countTmp.text = "1";
            countTmp.alignment = TextAlignmentOptions.Center;
            countTmp.raycastTarget = false;
            countTmp.fontSize = 30f;
            countGo.GetComponent<ThemedText>().Configure(UiTextStyle.Caption, 30f / Theme.captionSize, setSize: true, heavyFlat: true);

            var badge = badgeGo.GetComponent<BadgeUI>();
            badge.EditorSetup(bImg, countTmp, UiColor.Danger, exclamationInDot: true);
            badgeGo.GetComponent<HubBadgeLayout>().EditorConfigure(
                bLe,
                P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-8f, -4f), new Vector2(46f, 46f)));
            badgeGo.SetActive(false);

            return (btn, badge);
        }

        private static Button BuildSquareIconButton(
            Transform parent, string name, Sprite iconSprite, bool tintIcon, float iconSize, string locKey, string fallback,
            out BadgeUI badge, bool withBadge = false, bool countBadge = false)
        {
            var go = Go(name, parent, typeof(Image), typeof(Button), typeof(ThemedButton), typeof(MenuHoverTooltip));
            Rt(go).sizeDelta = new Vector2(98f, 98f); // >= 40 px even at 800x450

            var img = go.GetComponent<Image>();
            img.sprite = Theme.squircleSprite;
            img.type = Image.Type.Sliced;

            var iconGo = Go("Icon", go.transform, typeof(Image));
            Place(Rt(iconGo), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 7f), new Vector2(iconSize, iconSize));
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = iconSprite;
            iconImg.color = Color.white;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            var tb = go.GetComponent<ThemedButton>();
            tb.EditorSetup(ButtonStyle.Icon, img, null, iconImg, ButtonSound.Click,
                customSprite: true, shouldTintIcon: tintIcon, customHoverScale: 1.04f, enableFocusRing: true);

            go.GetComponent<MenuHoverTooltip>().Configure(locKey, fallback, new Vector2(0f, 14f));

            badge = null;
            if (withBadge)
            {
                var badgeGo = Go("Badge", go.transform, typeof(Image), typeof(BadgeUI));
                // A dot (26) says "something new"; a count badge (44) fits "9+" at the 30-unit caption.
                float badgeSize = countBadge ? 44f : 26f;
                Place(Rt(badgeGo), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-4f, -4f), new Vector2(badgeSize, badgeSize));
                var bImg = badgeGo.GetComponent<Image>();
                bImg.raycastTarget = false;

                var cGo = Go("Count", badgeGo.transform, typeof(TextMeshProUGUI), typeof(ThemedText));
                Stretch(Rt(cGo));
                var cTmp = cGo.GetComponent<TextMeshProUGUI>();
                cTmp.text = "!";
                cTmp.alignment = TextAlignmentOptions.Center;
                cTmp.raycastTarget = false;
                cTmp.fontSize = 30f;
                cGo.GetComponent<ThemedText>().Configure(UiTextStyle.Caption, 30f / Theme.captionSize, setSize: true, heavyFlat: true);
                cGo.SetActive(false);

                badge = badgeGo.GetComponent<BadgeUI>();
                badge.EditorSetup(bImg, cTmp, UiColor.Danger, exclamationInDot: false);
                badgeGo.SetActive(false);
            }

            ClearPersistentListeners(go.GetComponent<Button>());
            return go.GetComponent<Button>();
        }

        private static (CurrencyLabel coins, CurrencyLabel shards) BuildCurrencyPill(Transform parent)
        {
            // Frameless currency readout (see CreateCurrencyItem): no plate behind it in either orientation.
            var pillGo = Go("CurrencyPill", parent, typeof(AdaptiveLayoutGroup), typeof(ContentSizeFitter));
            Presets(Rt(pillGo),
                P(new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -24f), new Vector2(260f, 108f)),
                P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-48f, -36f), new Vector2(340f, 76f)));

            var csf = pillGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            var alg = pillGo.GetComponent<AdaptiveLayoutGroup>();
            alg.padding = new RectOffset(24, 28, 8, 16);
            alg.childControlWidth = true;
            alg.childControlHeight = true;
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
                spacing = CURRENCY_ITEM_SPACING,
                childAlignment = TextAnchor.MiddleRight
            });

            CurrencyLabel coins = CreateCurrencyItem(pillGo.transform, "CoinsPill", Theme.iconCoin, CurrencyType.Coins);
            CurrencyLabel shards = CreateCurrencyItem(pillGo.transform, "ShardsPill", Theme.iconShard, CurrencyType.Shards);
            return (coins, shards);
        }

        /// <summary>Gap between currency items (coins / shards) in every readout.</summary>
        private const float CURRENCY_ITEM_SPACING = 26f;
        /// <summary>Amount text size of every currency readout, canvas units.</summary>
        private const float CURRENCY_AMOUNT_SIZE = 36f;

        /// <summary>Horizontal frameless container for <see cref="CreateCurrencyItem"/>s (page headers).</summary>
        private static GameObject CreateCurrencyReadout(Transform parent, string name)
        {
            var go = Go(name, parent, typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
            var hl = go.GetComponent<HorizontalLayoutGroup>();
            hl.padding = new RectOffset(0, 0, 0, 0);
            hl.spacing = CURRENCY_ITEM_SPACING;
            hl.childAlignment = TextAnchor.MiddleRight;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;

            var csf = go.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
            return go;
        }

        /// <summary>
        /// One currency item (icon + amount) of the shared frameless readout used on the hub, Upgrades and Constellation:
        /// no pill or plate behind it — the amount uses the Number style (hard drop shadow) like the HUD counters.
        /// </summary>
        private static CurrencyLabel CreateCurrencyItem(Transform parent, string name, Sprite iconSprite, CurrencyType currencyType)
        {
            var go = Go(name, parent, typeof(CurrencyLabel), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            Rt(go).sizeDelta = new Vector2(140f, 44f);

            var hl = go.GetComponent<HorizontalLayoutGroup>();
            hl.spacing = 10f;
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = false;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;

            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = 44f;
            le.flexibleWidth = 0f;

            var iconGo = Go("Icon", go.transform, typeof(Image), typeof(LayoutElement));
            Rt(iconGo).sizeDelta = new Vector2(38f, 38f);
            var iconLe = iconGo.GetComponent<LayoutElement>();
            iconLe.minWidth = 38f;
            iconLe.preferredWidth = 38f;
            iconLe.preferredHeight = 38f;
            iconLe.flexibleWidth = 0f;
            var iconImg = iconGo.GetComponent<Image>();
            iconImg.sprite = iconSprite;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            var amtGo = Go("Amount", go.transform, typeof(TextMeshProUGUI), typeof(ThemedText), typeof(ThemedGraphic), typeof(LayoutElement));
            Rt(amtGo).sizeDelta = new Vector2(84f, 44f);
            var amtLe = amtGo.GetComponent<LayoutElement>();
            amtLe.preferredHeight = 44f;
            amtLe.flexibleWidth = 0f;
            var tmp = amtGo.GetComponent<TextMeshProUGUI>();
            tmp.text = "0";
            tmp.alignment = TextAlignmentOptions.MidlineLeft;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            tmp.fontSize = CURRENCY_AMOUNT_SIZE;
            // Number style: Russo One + hard drop shadow, readable over the live arena without a plate.
            amtGo.GetComponent<ThemedText>().Configure(UiTextStyle.Number, CURRENCY_AMOUNT_SIZE / Theme.numberSize, setSize: true);
            amtGo.GetComponent<ThemedGraphic>().Configure(UiColor.TextPrimary);

            var cl = go.GetComponent<CurrencyLabel>();
            var soCl = new SerializedObject(cl);
            soCl.FindProperty("useWhiteText").boolValue = true;
            soCl.ApplyModifiedPropertiesWithoutUndo();
            cl.EditorSetup(currencyType, tmp, iconImg);
            EditorUtility.SetDirty(cl);

            return cl;
        }

        private static void BuildCompactHeroCard(Transform parent, UnityEngine.Object abilityCatalogObj)
        {
            var cardGo = Go("HeroCard", parent, typeof(Image), typeof(ThemedGraphic), typeof(HeroSelectionUI));
            Presets(Rt(cardGo),
                P(new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 332f), new Vector2(984f, 248f)),
                P(new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-48f, 44f), new Vector2(650f, 256f)));

            cardGo.GetComponent<ThemedGraphic>().Configure(UiColor.Surface, 0.96f, UiSprite.Card);

            // Top row: < [KNIGHT / Tank · Wind Cleave] >
            var topRow = Go("HeaderRow", cardGo.transform, typeof(HorizontalLayoutGroup));
            var topRt = Rt(topRow);
            topRt.anchorMin = new Vector2(0f, 1f);
            topRt.anchorMax = new Vector2(1f, 1f);
            topRt.pivot = new Vector2(0.5f, 1f);
            topRt.anchoredPosition = new Vector2(0f, -14f);
            topRt.sizeDelta = new Vector2(-40f, 108f);
            var topHl = topRow.GetComponent<HorizontalLayoutGroup>();
            topHl.spacing = 16f;
            topHl.childAlignment = TextAnchor.MiddleCenter;
            topHl.childControlWidth = true;
            topHl.childControlHeight = true;
            topHl.childForceExpandWidth = false;
            topHl.childForceExpandHeight = false;

            Button prevBtn = CreateArrowButton(topRow.transform, "PrevHeroButton", Theme.iconChevronLeft, "‹");

            var titleStackGo = Go("TitleStack", topRow.transform, typeof(VerticalLayoutGroup), typeof(LayoutElement));
            var stackLe = titleStackGo.GetComponent<LayoutElement>();
            stackLe.minWidth = 200f;
            stackLe.flexibleWidth = 1f;
            stackLe.preferredHeight = 106f;
            var stackVl = titleStackGo.GetComponent<VerticalLayoutGroup>();
            stackVl.spacing = 0f;
            stackVl.childAlignment = TextAnchor.MiddleCenter;
            stackVl.childControlWidth = true;
            stackVl.childControlHeight = true;
            stackVl.childForceExpandWidth = true;
            stackVl.childForceExpandHeight = false;

            var nameGo = Go("HeroNameText", titleStackGo.transform, typeof(TextMeshProUGUI), typeof(ThemedText), typeof(ThemedGraphic), typeof(LayoutElement));
            var nameTmp = nameGo.GetComponent<TextMeshProUGUI>();
            nameTmp.text = "KNIGHT";
            nameTmp.alignment = TextAlignmentOptions.Center;
            nameTmp.textWrappingMode = TextWrappingModes.NoWrap;
            nameTmp.overflowMode = TextOverflowModes.Ellipsis;
            nameTmp.raycastTarget = false;
            nameTmp.fontSize = 42f;
            nameGo.GetComponent<ThemedText>().Configure(UiTextStyle.H2, 42f / Theme.h2Size, setSize: true, heavyFlat: true);
            nameGo.GetComponent<ThemedGraphic>().Configure(UiColor.TextPrimary);
            var nameLe = nameGo.GetComponent<LayoutElement>();
            nameLe.preferredHeight = 58f;
            nameLe.flexibleHeight = 0f;

            var summaryGo = Go("SummaryText", titleStackGo.transform, typeof(TextMeshProUGUI), typeof(ThemedText), typeof(ThemedGraphic), typeof(LayoutElement));
            var sumTmp = summaryGo.GetComponent<TextMeshProUGUI>();
            sumTmp.text = "Tank · Wind Cleave";
            sumTmp.alignment = TextAlignmentOptions.Center;
            sumTmp.textWrappingMode = TextWrappingModes.NoWrap;
            sumTmp.overflowMode = TextOverflowModes.Ellipsis;
            sumTmp.raycastTarget = false;
            sumTmp.fontSize = 34f;
            summaryGo.GetComponent<ThemedText>().Configure(UiTextStyle.Body, 34f / Theme.bodySize, setSize: true);
            summaryGo.GetComponent<ThemedGraphic>().Configure(UiColor.TextSecondary);
            var sumLe = summaryGo.GetComponent<LayoutElement>();
            sumLe.preferredHeight = 46f;
            sumLe.flexibleHeight = 0f;

            Button nextBtn = CreateArrowButton(topRow.transform, "NextHeroButton", Theme.iconChevronRight, "›");

            // Bottom GoalCard row inside HeroCard (y=36 clears kit_card 33px bottom ledge cleanly)
            var goalGo = Go("GoalCard", cardGo.transform, typeof(Image), typeof(Button), typeof(PlayGoalCardUI));
            var goalRt = Rt(goalGo);
            goalRt.anchorMin = new Vector2(0f, 0f);
            goalRt.anchorMax = new Vector2(1f, 0f);
            goalRt.pivot = new Vector2(0.5f, 0f);
            goalRt.anchoredPosition = new Vector2(0f, 36f);
            goalRt.sizeDelta = new Vector2(-44f, 72f);
            var goalImg = goalGo.GetComponent<Image>();
            goalImg.color = new Color(1f, 1f, 1f, 0f);

            var goalVl = goalGo.AddComponent<VerticalLayoutGroup>();
            goalVl.spacing = 12f;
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

            // TextKeepsWidth: the record keeps its width, the reward line gives way with an ellipsis (TMP min width is 0).
            var bestGo = Go("BestValue", labelsRow.transform, typeof(TextMeshProUGUI), typeof(ThemedText), typeof(ThemedGraphic), typeof(LayoutElement),
                typeof(TextKeepsWidth));
            var bestLe = bestGo.GetComponent<LayoutElement>();
            bestLe.flexibleWidth = 0f;
            var bestTmp = bestGo.GetComponent<TextMeshProUGUI>();
            bestTmp.text = "Best wave";
            bestTmp.alignment = TextAlignmentOptions.MidlineLeft;
            bestTmp.textWrappingMode = TextWrappingModes.NoWrap;
            bestTmp.overflowMode = TextOverflowModes.Overflow;
            bestTmp.raycastTarget = false;
            bestTmp.fontSize = 30f;
            bestGo.GetComponent<ThemedText>().Configure(UiTextStyle.Body, 30f / Theme.bodySize, setSize: true);
            bestGo.GetComponent<ThemedGraphic>().Configure(UiColor.TextSecondary);

            var rewardRow = Go("RewardRow", labelsRow.transform, typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            var rewardRowLe = rewardRow.GetComponent<LayoutElement>();
            rewardRowLe.flexibleWidth = 1f;
            rewardRowLe.preferredHeight = 38f;
            var rHl = rewardRow.GetComponent<HorizontalLayoutGroup>();
            rHl.spacing = 8f;
            rHl.childAlignment = TextAnchor.MiddleRight;
            rHl.childControlWidth = true;
            rHl.childControlHeight = true;
            rHl.childForceExpandWidth = false;
            rHl.childForceExpandHeight = false;

            var rIconGo = Go("Icon", rewardRow.transform, typeof(Image), typeof(LayoutElement));
            var rIconLe = rIconGo.GetComponent<LayoutElement>();
            rIconLe.minWidth = 28f;
            rIconLe.preferredWidth = 28f;
            rIconLe.preferredHeight = 28f;
            rIconLe.flexibleWidth = 0f;
            var rIcon = rIconGo.GetComponent<Image>();
            rIcon.preserveAspect = true;
            rIcon.raycastTarget = false;

            var rewardGo = Go("Reward", rewardRow.transform, typeof(TextMeshProUGUI), typeof(ThemedText), typeof(ThemedGraphic), typeof(LayoutElement));
            var rewardLe = rewardGo.GetComponent<LayoutElement>();
            rewardLe.preferredHeight = 36f;
            rewardLe.flexibleWidth = 0f;
            var rewardTmp = rewardGo.GetComponent<TextMeshProUGUI>();
            rewardTmp.text = "0 / 5 · next: +200";
            rewardTmp.alignment = TextAlignmentOptions.MidlineRight;
            rewardTmp.textWrappingMode = TextWrappingModes.NoWrap;
            rewardTmp.overflowMode = TextOverflowModes.Ellipsis;
            rewardTmp.raycastTarget = false;
            rewardTmp.fontSize = 30f;
            rewardGo.GetComponent<ThemedText>().Configure(UiTextStyle.Body, 30f / Theme.bodySize, setSize: true, heavyFlat: true);
            rewardGo.GetComponent<ThemedGraphic>().Configure(UiColor.TextSecondary);

            var barBg = Go("Bar", goalGo.transform, typeof(Image), typeof(ThemedGraphic), typeof(Mask), typeof(LayoutElement));
            var barLe = barBg.GetComponent<LayoutElement>();
            barLe.minHeight = 14f;
            barLe.preferredHeight = 14f;
            barLe.flexibleHeight = 0f;
            barBg.GetComponent<Image>().raycastTarget = false;
            barBg.GetComponent<ThemedGraphic>().Configure(UiColor.SurfaceSunken, 1f, UiSprite.Solid);
            barBg.GetComponent<Mask>().showMaskGraphic = true;

            var fillGo = Go("Fill", barBg.transform, typeof(Image), typeof(ThemedGraphic));
            Stretch(Rt(fillGo));
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillOrigin = 0;
            fillImg.fillAmount = 0.5f;
            fillImg.raycastTarget = false;
            fillGo.GetComponent<ThemedGraphic>().Configure(UiColor.Success, 1f, UiSprite.Solid);

            var goalUi = goalGo.GetComponent<PlayGoalCardUI>();
            goalUi.EditorSetup(bestTmp, fillImg, rewardTmp, rIcon, goalGo.GetComponent<Button>(), abilityCatalogObj as ProjectB.Abilities.AbilityCatalog, compactFormat: true);
            EditorUtility.SetDirty(goalUi);

            var heroUi = cardGo.GetComponent<HeroSelectionUI>();
            heroUi.EditorConfigureCompactCard(nameTmp, sumTmp, prevBtn, nextBtn);
            EditorUtility.SetDirty(heroUi);
        }

        private const float ICON_SIZE = 98f;
        private const float ICON_SPACING = 16f;
        private const int ICONS_PER_ROW = 3;
        private const float ICON_ROW_WIDTH = ICONS_PER_ROW * ICON_SIZE + (ICONS_PER_ROW - 1) * ICON_SPACING;

        /// <summary>
        /// Nav icons: top-right in portrait, bottom of the left column in landscape (three icons since 22.7c).
        /// </summary>
        private static void LayoutIconRow(RectTransform iconRow)
        {
            Presets(iconRow,
                P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-36f, -28f), new Vector2(ICON_ROW_WIDTH, ICON_SIZE)),
                P(new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(LANDSCAPE_COLUMN_X, 44f), new Vector2(ICON_ROW_WIDTH, ICON_SIZE)));
        }

        /// <summary>
        /// 22.7c: the retention icons (Wheel, Gifts, Quests) in their own row — a second row above the nav icons in
        /// landscape, and left of them in portrait, so the six make one top row (author's layout, 13.12.2026). Builds
        /// what is missing and moves the gifts icon out of the nav row; a second run changes nothing. Wires the icons
        /// and their count badges into <see cref="MainMenuUI"/>. Returns true when something changed.
        /// </summary>
        public static bool EnsureRetentionRow(Transform hub)
        {
            if (hub == null) return false;
            bool changed = false;
            Transform iconRow = hub.Find("IconRow");
            if (iconRow != null)
            {
                Transform oldGifts = iconRow.Find(GIFTS_BUTTON);
                if (oldGifts != null)
                {
                    UnityEngine.Object.DestroyImmediate(oldGifts.gameObject);
                    changed = true;
                }
                LayoutIconRow((RectTransform)iconRow);
            }

            Transform row = hub.Find(RETENTION_ROW);
            if (row == null)
            {
                var rowGo = Go(RETENTION_ROW, hub, typeof(AdaptiveLayoutGroup));
                var stack = rowGo.GetComponent<AdaptiveLayoutGroup>();
                stack.childControlWidth = false;
                stack.childControlHeight = false;
                stack.childForceExpandWidth = false;
                stack.childForceExpandHeight = false;
                // Portrait: right-aligned against the nav icons; landscape: left-aligned on the column edge.
                stack.SetSettings(LayoutMode.Portrait, new StackModeSettings
                {
                    axis = LayoutAxis.Horizontal, spacing = ICON_SPACING, childAlignment = TextAnchor.MiddleRight
                });
                stack.SetSettings(LayoutMode.Landscape, new StackModeSettings
                {
                    axis = LayoutAxis.Horizontal, spacing = ICON_SPACING, childAlignment = TextAnchor.MiddleLeft
                });
                stack.ApplyLayoutMode(LayoutMode.Portrait);
                row = rowGo.transform;
                if (iconRow != null) row.SetSiblingIndex(iconRow.GetSiblingIndex());
                changed = true;
            }
            Presets((RectTransform)row,
                P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-36f - ICON_ROW_WIDTH - ICON_SPACING, -28f), new Vector2(ICON_ROW_WIDTH, ICON_SIZE)),
                P(new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(LANDSCAPE_COLUMN_X, 44f + ICON_SIZE + ICON_SPACING), new Vector2(ICON_ROW_WIDTH, ICON_SIZE)));

            changed |= EnsureRetentionIcon(row, WHEEL_BUTTON, 0, Theme.tabWheel, "ui.menu.wheel", "Lucky Wheel");
            changed |= EnsureRetentionIcon(row, GIFTS_BUTTON, 1, Theme.tabBonus, "ui.menu.gifts", "Playtime Gifts");
            changed |= EnsureRetentionIcon(row, QUESTS_BUTTON, 2, Theme.tabQuests, "ui.menu.quests", "Quests");

            MainMenuUI menu = hub.GetComponentInParent<MainMenuUI>(true);
            if (menu != null)
            {
                var so = new SerializedObject(menu);
                WireIcon(so, row, WHEEL_BUTTON, "wheelButton", "wheelBadge");
                WireIcon(so, row, GIFTS_BUTTON, "giftsButton", "giftsBadge");
                WireIcon(so, row, QUESTS_BUTTON, "questsButton", "questsBadge");
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            return changed;
        }

        private static bool EnsureRetentionIcon(Transform row, string name, int index, Sprite icon, string key, string fallback)
        {
            bool changed = false;
            Transform existing = row.Find(name);
            if (existing == null)
            {
                Button button = BuildSquareIconButton(row, name, icon, tintIcon: false, 56f, key, fallback, out BadgeUI _,
                    withBadge: true, countBadge: true);
                existing = button.transform;
                changed = true;
            }
            int target = Mathf.Min(index, row.childCount - 1);
            if (existing.GetSiblingIndex() != target)
            {
                existing.SetSiblingIndex(target);
                changed = true;
            }
            return changed;
        }

        private static void WireIcon(SerializedObject menu, Transform row, string name, string buttonField, string badgeField)
        {
            Transform icon = row.Find(name);
            if (icon == null) return;
            menu.FindProperty(buttonField).objectReferenceValue = icon.GetComponent<Button>();
            menu.FindProperty(badgeField).objectReferenceValue = icon.Find("Badge")?.GetComponent<BadgeUI>();
        }

        public static void EnsureMapCard(Transform hub)
        {
            const float statusSize = 34f;
            var heroLayout = hub.Find("HeroCard").GetComponent<ResponsiveRect>();
            RectPreset portrait = MapCardPreset(heroLayout.Portrait);
            RectPreset landscape = MapCardPreset(heroLayout.Landscape);
            if (hub.Find("MapCard") is RectTransform existing)
            {
                Presets(existing, portrait, landscape);
                existing.Find("Row/BossBadge").GetComponent<LayoutElement>().minWidth = 64f;
                existing.Find("Row/Labels/MapStatus").GetComponent<ThemedText>().SetFontSize(statusSize);
                return;
            }
            var card = Go("MapCard", hub, typeof(Image), typeof(ThemedGraphic), typeof(MapSelectionUI));
            Presets(Rt(card), portrait, landscape);
            card.GetComponent<ThemedGraphic>().Configure(UiColor.Surface, 0.96f, UiSprite.Card);
            card.GetComponent<Image>().raycastTarget = false;

            var row = Go("Row", card.transform, typeof(HorizontalLayoutGroup));
            Stretch(Rt(row), 20f, 28f, 20f, 12f);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 12f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            Button previous = CreateArrowButton(row.transform, "PrevMapButton", Theme.iconChevronLeft, "‹");
            var badge = Go("BossBadge", row.transform, typeof(Image), typeof(LayoutElement));
            var badgeSize = badge.GetComponent<LayoutElement>();
            badgeSize.minWidth = 64f;
            badgeSize.preferredWidth = 64f;
            badgeSize.preferredHeight = 64f;
            var frame = badge.GetComponent<Image>();
            frame.sprite = Theme.squircleSprite;
            frame.type = Image.Type.Sliced;
            frame.raycastTarget = false;
            var bossIcon = Go("BossIcon", badge.transform, typeof(Image)).GetComponent<Image>();
            Stretch(Rt(bossIcon), 4f, 4f, 4f, 4f);
            bossIcon.preserveAspect = true;
            bossIcon.raycastTarget = false;
            var elementIcon = Go("ElementIcon", badge.transform, typeof(Image)).GetComponent<Image>();
            Place(Rt(elementIcon), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(2f, -4f), new Vector2(26f, 26f));
            elementIcon.preserveAspect = true;
            elementIcon.raycastTarget = false;

            var labels = Go("Labels", row.transform, typeof(VerticalLayoutGroup), typeof(LayoutElement));
            labels.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var stack = labels.GetComponent<VerticalLayoutGroup>();
            stack.spacing = 4f;
            stack.childAlignment = TextAnchor.MiddleLeft;
            stack.childControlWidth = true;
            stack.childControlHeight = true;
            stack.childForceExpandWidth = true;
            stack.childForceExpandHeight = false;
            TMP_Text name = CreateMapLabel(labels.transform, "MapName", "Night Forest", UiTextStyle.H2, 36f, UiColor.TextPrimary);
            TMP_Text status = CreateMapLabel(labels.transform, "MapStatus", "Record 0:00", UiTextStyle.Body, statusSize, UiColor.TextSecondary);
            Button next = CreateArrowButton(row.transform, "NextMapButton", Theme.iconChevronRight, "›");

            var fields = new SerializedObject(card.GetComponent<MapSelectionUI>());
            fields.FindProperty("previousButton").objectReferenceValue = previous;
            fields.FindProperty("nextButton").objectReferenceValue = next;
            fields.FindProperty("mapName").objectReferenceValue = name;
            fields.FindProperty("status").objectReferenceValue = status;
            fields.FindProperty("bossIcon").objectReferenceValue = bossIcon;
            fields.FindProperty("elementIcon").objectReferenceValue = elementIcon;
            fields.FindProperty("accent").objectReferenceValue = frame;
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        private static RectPreset MapCardPreset(RectPreset hero)
        {
            hero.anchoredPosition.y += hero.sizeDelta.y + 16f;
            hero.sizeDelta.y = 216f;
            return hero;
        }

        private static TMP_Text CreateMapLabel(Transform parent, string name, string sample,
            UiTextStyle style, float size, UiColor color)
        {
            var go = Go(name, parent, typeof(TextMeshProUGUI), typeof(ThemedText), typeof(ThemedGraphic));
            var text = go.GetComponent<TMP_Text>();
            text.text = sample;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = false;
            go.GetComponent<ThemedText>().Configure(style, size / Theme.GetFontSize(style));
            go.GetComponent<ThemedGraphic>().Configure(color);
            return text;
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
            img.sprite = Theme.squircleSprite;
            img.type = Image.Type.Sliced;

            Image iconImg = null;
            if (iconSprite != null)
            {
                var iGo = Go("Icon", go.transform, typeof(Image));
                Place(Rt(iGo), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 7f), new Vector2(38f, 38f));
                iconImg = iGo.GetComponent<Image>();
                iconImg.sprite = iconSprite;
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
            }
            else
            {
                var tGo = Go("Text", go.transform, typeof(TextMeshProUGUI), typeof(ThemedText));
                Stretch(Rt(tGo), 0f, 16f, 0f, 0f);
                var tmp = tGo.GetComponent<TextMeshProUGUI>();
                tmp.text = fallbackGlyph;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.fontSize = 44f;
                tGo.GetComponent<ThemedText>().Configure(UiTextStyle.Button, 44f / Theme.buttonSize, setSize: true, heavyFlat: true);
            }

            go.GetComponent<ThemedButton>().EditorSetup(ButtonStyle.Icon, img, null, iconImg, ButtonSound.Click,
                customSprite: true, shouldTintIcon: true, customHoverScale: 1.04f, enableFocusRing: true);
            return go.GetComponent<Button>();
        }

        private static Button RestyleOverlayWithHeader(Transform panel, string backBtnName, string backLocKey, string backFallback)
        {
            if (panel == null) return null;

            GetOrAdd<ThemedGraphic>(panel.gameObject).Configure(UiColor.Background, 0.72f, UiSprite.Solid);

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
                    GetOrAdd<ThemedText>(title.gameObject).Configure(UiTextStyle.H1, 46f / Theme.h1Size, setSize: true);
                    GetOrAdd<ThemedGraphic>(title.gameObject).Configure(UiColor.TextPrimary);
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
            DestroyImmediateIfFound(header, "ConstellationCurrencyPill");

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
                Presets(Rt(title),
                    P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(264f, -14f), new Vector2(-620f, 52f)),
                    P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(264f, -14f), new Vector2(-880f, 52f)));
                tTmp.alignment = TextAlignmentOptions.MidlineLeft;
                GetOrAdd<ThemedText>(title.gameObject).Configure(UiTextStyle.H1, 42f / Theme.h1Size, setSize: true);
                GetOrAdd<ThemedGraphic>(title.gameObject).Configure(UiColor.TextPrimary);
            }

            Transform progress = header.Find("ProgressText");
            if (progress != null && progress.TryGetComponent<TMP_Text>(out var pTmp))
            {
                Presets(Rt(progress),
                    P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(264f, -70f), new Vector2(-620f, 36f)),
                    P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(264f, -70f), new Vector2(-880f, 36f)));
                pTmp.alignment = TextAlignmentOptions.MidlineLeft;
                GetOrAdd<ThemedText>(progress.gameObject).Configure(UiTextStyle.Body, 26f / Theme.bodySize, setSize: true);
                GetOrAdd<ThemedGraphic>(progress.gameObject).Configure(UiColor.TextSecondary);
            }

            Transform shardsText = header.Find("ShardsText");
            if (shardsText != null)
            {
                shardsText.gameObject.SetActive(false);
            }

            // Top-right live currency readout inside Constellation header (shared frameless readout).
            var pillGo = CreateCurrencyReadout(header, "ConstellationCurrencyPill");
            var pillRt = Rt(pillGo);
            pillRt.anchorMin = new Vector2(1f, 0.5f);
            pillRt.anchorMax = new Vector2(1f, 0.5f);
            pillRt.pivot = new Vector2(1f, 0.5f);
            pillRt.anchoredPosition = new Vector2(-28f, 0f);
            pillRt.sizeDelta = new Vector2(300f, 74f);

            CurrencyLabel cCoins = CreateCurrencyItem(pillGo.transform, "CoinsPill", Theme.iconCoin, CurrencyType.Coins);
            CurrencyLabel cShards = CreateCurrencyItem(pillGo.transform, "ShardsPill", Theme.iconShard, CurrencyType.Shards);

            // Sprint 21.6: "Bonuses" (Secondary, list icon + label). Landscape — in the header left of the currency;
            // Portrait — bottom-left of the map, mirroring the zoom column on the right.
            DestroyImmediateIfFound(panel, "BonusesButton");
            Button bonusesBtn = CreateIconLabelButton(panel, "BonusesButton", LoadConstellationIcon("list"),
                "ui.constellation.bonuses", "Bonuses", ButtonStyle.Secondary);
            Presets(Rt(bonusesBtn),
                P(new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(28f, 42f), new Vector2(260f, 108f)),
                P(new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-344f, -12f), new Vector2(240f, 96f)));

            var constUi = panel.GetComponentInParent<ConstellationTreeUI>(true);
            if (constUi != null)
            {
                var soConst = new SerializedObject(constUi);
                soConst.FindProperty("headerCoinsLabel").objectReferenceValue = cCoins;
                soConst.FindProperty("headerShardsLabel").objectReferenceValue = cShards;
                soConst.FindProperty("bonusesButton").objectReferenceValue = bonusesBtn;
                soConst.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(constUi);
            }

            return backBtn;
        }

        private static Sprite LoadConstellationIcon(string name)
        {
            return ProjectB.Editor.ConstellationTreeBuilder.LoadIcon(name);
        }

        /// <summary>Icon + label button (same anatomy as Back), any style.</summary>
        private static Button CreateIconLabelButton(Transform parent, string name, Sprite iconSprite, string locKey, string fallback, ButtonStyle style)
        {
            var go = Go(name, parent, typeof(Image), typeof(Button), typeof(ThemedButton), typeof(HorizontalLayoutGroup));
            var img = go.GetComponent<Image>();

            var hl = go.GetComponent<HorizontalLayoutGroup>();
            hl.padding = new RectOffset(18, 18, 4, 20);
            hl.spacing = 10f;
            hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = false;
            hl.childControlHeight = false;

            var iGo = Go("Icon", go.transform, typeof(Image));
            Rt(iGo).sizeDelta = new Vector2(40f, 40f);
            var iImg = iGo.GetComponent<Image>();
            iImg.sprite = iconSprite;
            iImg.preserveAspect = true;
            iImg.raycastTarget = false;

            var lGo = Go("Label", go.transform, typeof(TextMeshProUGUI), typeof(ThemedText), typeof(LocalizedText));
            Rt(lGo).sizeDelta = new Vector2(150f, 52f);
            var lTmp = lGo.GetComponent<TextMeshProUGUI>();
            lTmp.text = fallback;
            lTmp.alignment = TextAlignmentOptions.Center;
            lTmp.textWrappingMode = TextWrappingModes.NoWrap;
            lTmp.overflowMode = TextOverflowModes.Ellipsis;
            lTmp.raycastTarget = false;
            lTmp.fontSize = 34f;
            lGo.GetComponent<ThemedText>().Configure(UiTextStyle.Button, 34f / Theme.buttonSize, setSize: true, heavyFlat: true);
            lGo.GetComponent<LocalizedText>().SetKey(locKey, applyImmediately: false);

            go.GetComponent<ThemedButton>().EditorSetup(style, img, lTmp, iImg, ButtonSound.Click,
                customSprite: false, shouldTintIcon: true, customHoverScale: 1.03f, enableFocusRing: true);
            ClearPersistentListeners(go.GetComponent<Button>());
            return go.GetComponent<Button>();
        }

        /// <summary>
        /// Sprint 21.6 detail sheet: star-shaped icon frame + line glyph, a single buy button (the coin alternative is gone),
        /// rich text with inline coin / shard sprites, wrapping "need a parent" line.
        /// </summary>
        private static void RestyleConstellationDetailSheet(Transform panel)
        {
            Transform detail = panel != null ? panel.Find("DetailSheet") : null;
            if (detail == null) return;
            var constUi = panel.GetComponentInParent<ConstellationTreeUI>(true);

            Transform icon = detail.Find("Icon");
            Image glyph = null;
            if (icon != null)
            {
                var frame = icon.GetComponent<Image>();
                frame.sprite = Theme.circleSprite;
                frame.material = Theme.GetSurfaceMaterial(UiSprite.Circle);
                frame.preserveAspect = false;
                frame.raycastTarget = false;
                DestroyImmediateIfFound(icon, "Glyph");
                var gGo = Go("Glyph", icon, typeof(Image));
                var gRt = Rt(gGo);
                gRt.anchorMin = new Vector2(0.22f, 0.24f);
                gRt.anchorMax = new Vector2(0.78f, 0.80f);
                gRt.offsetMin = Vector2.zero;
                gRt.offsetMax = Vector2.zero;
                glyph = gGo.GetComponent<Image>();
                glyph.preserveAspect = true;
                glyph.raycastTarget = false;
            }

            foreach (string n in new[] { "Type", "Status" })
            {
                Transform t = detail.Find(n);
                if (t != null && t.TryGetComponent<TMP_Text>(out var tmp))
                {
                    tmp.richText = true;
                    tmp.textWrappingMode = n == "Status" ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
                    tmp.overflowMode = n == "Status" ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
                    if (Theme.iconSpriteAsset != null) tmp.spriteAsset = Theme.iconSpriteAsset;
                }
            }
            // Branch · level line at Body size (Caption read ~11 px in the 907×510 iframe). Auto-size lets the longest
            // UK / RU key-star lines shrink to fit. Status moves 8 units lower; in Landscape the description scroll follows,
            // in the short Portrait sheet the Status row is 4 units shorter so the description keeps its height.
            // Absolute preset values keep reruns idempotent.
            Transform typeLine = detail.Find("Type");
            if (typeLine != null && typeLine.TryGetComponent<TMP_Text>(out var typeTmp))
            {
                typeTmp.enableAutoSizing = true;
                if (typeLine.TryGetComponent<ThemedText>(out var typeThemed)) typeThemed.Configure(UiTextStyle.Body);
                EditorUtility.SetDirty(typeTmp);
            }
            SetDetailRowPreset(typeLine, LayoutMode.Portrait, new Vector2(164f, -78f), new Vector2(760f, 44f));
            SetDetailRowPreset(typeLine, LayoutMode.Landscape, new Vector2(24f, -138f), new Vector2(-48f, 44f));
            Transform statusLine = detail.Find("Status");
            SetDetailRowPreset(statusLine, LayoutMode.Portrait, new Vector2(164f, -124f), new Vector2(760f, 30f));
            SetDetailRowPreset(statusLine, LayoutMode.Landscape, new Vector2(24f, -184f), new Vector2(-48f, 34f));
            Transform descScroll = detail.Find("DescriptionScroll");
            SetDetailRowPreset(descScroll, LayoutMode.Portrait, new Vector2(0f, -16f), new Vector2(-48f, -292f));
            SetDetailRowPreset(descScroll, LayoutMode.Landscape, new Vector2(0f, -49f), new Vector2(-48f, -362f));

            Transform desc = detail.Find("DescriptionScroll/Viewport/Content/Description");
            if (desc != null && desc.TryGetComponent<TMP_Text>(out var dTmp))
            {
                dTmp.richText = true;
                if (Theme.iconSpriteAsset != null) dTmp.spriteAsset = Theme.iconSpriteAsset;
            }

            Transform actions = detail.Find("ActionButtons");
            DestroyImmediateIfFound(actions, "UnlockCoinsButton");
            Transform buy = actions != null ? actions.Find("UnlockButton") : null;
            if (buy != null)
            {
                if (buy.TryGetComponent<LayoutElement>(out var le)) le.flexibleWidth = 1f;
                Transform text = buy.Find("Text");
                if (text != null && text.TryGetComponent<TMP_Text>(out var bTmp))
                {
                    bTmp.richText = true;
                    if (Theme.iconSpriteAsset != null) bTmp.spriteAsset = Theme.iconSpriteAsset;
                }
                if (buy.TryGetComponent<ThemedButton>(out var tb))
                {
                    var soTb = new SerializedObject(tb);
                    soTb.FindProperty("style").intValue = (int)ButtonStyle.Success;
                    soTb.ApplyModifiedPropertiesWithoutUndo();
                    tb.ApplyTheme(Theme);
                }
            }

            if (constUi != null)
            {
                var so = new SerializedObject(constUi);
                so.FindProperty("detailGlyph").objectReferenceValue = glyph;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(constUi);
            }
        }

        /// <summary>Moves / resizes one layout preset of a detail-sheet row, keeping its anchors and pivot.</summary>
        private static void SetDetailRowPreset(Transform row, LayoutMode mode, Vector2 anchoredPosition, Vector2 sizeDelta)
        {
            if (row == null || !row.TryGetComponent<ResponsiveRect>(out var rr) || !rr.HasPreset(mode)) return;
            RectPreset preset = rr.GetPreset(mode);
            preset.anchoredPosition = anchoredPosition;
            preset.sizeDelta = sizeDelta;
            rr.SetPreset(mode, preset);
            // The scene is saved in Portrait, so the Portrait preset is also the live rect.
            if (mode == LayoutMode.Portrait) rr.ApplyLayoutMode(LayoutMode.Portrait);
            EditorUtility.SetDirty(rr);
        }

        /// <summary>
        /// Sprint 21.6 "Active in every run" sheet: full-panel invisible blocker (tap outside closes) + panel —
        /// right drawer in Landscape, bottom sheet in Portrait. Rows are created at runtime by <see cref="ConstellationTreeUI"/>.
        /// </summary>
        private static void BuildConstellationBonusesSheet(Transform panel)
        {
            if (panel == null) return;
            DestroyImmediateIfFound(panel, "BonusesSheet");

            var sheetGo = Go("BonusesSheet", panel);
            Stretch(Rt(sheetGo));

            var blockerGo = Go("Blocker", sheetGo.transform, typeof(InvisibleRaycastTarget), typeof(Button));
            Stretch(Rt(blockerGo));
            var blocker = blockerGo.GetComponent<Button>();
            blocker.transition = Selectable.Transition.None;
            var blockerNav = blocker.navigation;
            blockerNav.mode = Navigation.Mode.None;
            blocker.navigation = blockerNav;
            ClearPersistentListeners(blocker);

            var boxGo = Go("Panel", sheetGo.transform, typeof(Image), typeof(ThemedGraphic));
            boxGo.GetComponent<ThemedGraphic>().Configure(UiColor.Surface, 1f, UiSprite.Panel);
            boxGo.GetComponent<Image>().type = Image.Type.Sliced;
            Presets(Rt(boxGo),
                P(new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(-24f, 980f)),
                P(new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-16f, -60f), new Vector2(840f, -152f)));

            var titleGo = Go("Title", boxGo.transform, typeof(TextMeshProUGUI), typeof(ThemedText), typeof(ThemedGraphic), typeof(LocalizedText));
            var titleRt = Rt(titleGo);
            titleRt.anchorMin = new Vector2(0f, 1f);
            titleRt.anchorMax = new Vector2(1f, 1f);
            titleRt.pivot = new Vector2(0f, 1f);
            titleRt.anchoredPosition = new Vector2(32f, -30f);
            titleRt.sizeDelta = new Vector2(-150f, 56f);
            var titleTmp = titleGo.GetComponent<TextMeshProUGUI>();
            titleTmp.text = "ACTIVE IN EVERY RUN";
            titleTmp.alignment = TextAlignmentOptions.MidlineLeft;
            titleTmp.textWrappingMode = TextWrappingModes.NoWrap;
            titleTmp.overflowMode = TextOverflowModes.Ellipsis;
            titleTmp.raycastTarget = false;
            titleGo.GetComponent<ThemedText>().Configure(UiTextStyle.H2, 36f / Theme.h2Size, setSize: true);
            titleGo.GetComponent<ThemedGraphic>().Configure(UiColor.TextPrimary);
            titleGo.GetComponent<LocalizedText>().SetKey("ui.constellation.bonuses_title", applyImmediately: false);

            var closeGo = Go("CloseButton", boxGo.transform, typeof(Image), typeof(Button), typeof(ThemedButton));
            var closeRt = Rt(closeGo);
            closeRt.anchorMin = new Vector2(1f, 1f);
            closeRt.anchorMax = new Vector2(1f, 1f);
            closeRt.pivot = new Vector2(1f, 1f);
            closeRt.anchoredPosition = new Vector2(-18f, -18f);
            closeRt.sizeDelta = new Vector2(84f, 84f);
            var closeIconGo = Go("Icon", closeGo.transform, typeof(Image));
            Rt(closeIconGo).sizeDelta = new Vector2(40f, 40f);
            Rt(closeIconGo).anchoredPosition = new Vector2(0f, 3f);
            var closeIcon = closeIconGo.GetComponent<Image>();
            closeIcon.sprite = Theme.iconClose;
            closeIcon.preserveAspect = true;
            closeIcon.raycastTarget = false;
            closeGo.GetComponent<ThemedButton>().EditorSetup(ButtonStyle.Icon, closeGo.GetComponent<Image>(), null, closeIcon,
                ButtonSound.Click, customSprite: false, shouldTintIcon: true, customHoverScale: 1.05f, enableFocusRing: true);
            var closeBtn = closeGo.GetComponent<Button>();
            ClearPersistentListeners(closeBtn);

            var scrollGo = Go("Scroll", boxGo.transform, typeof(RectMask2D), typeof(ScrollRect), typeof(InvisibleRaycastTarget));
            var scrollRt = Rt(scrollGo);
            scrollRt.anchorMin = Vector2.zero;
            scrollRt.anchorMax = Vector2.one;
            scrollRt.offsetMin = new Vector2(24f, 24f);
            scrollRt.offsetMax = new Vector2(-24f, -118f);
            var contentGo = Go("Content", scrollGo.transform, typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            var contentRt = Rt(contentGo);
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;
            var vl = contentGo.GetComponent<VerticalLayoutGroup>();
            vl.spacing = 6f;
            vl.padding = new RectOffset(8, 8, 0, 8);
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.content = contentRt;
            scroll.viewport = scrollRt;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;

            var emptyGo = Go("EmptyText", boxGo.transform, typeof(TextMeshProUGUI), typeof(ThemedText), typeof(ThemedGraphic));
            var emptyRt = Rt(emptyGo);
            emptyRt.anchorMin = new Vector2(0f, 1f);
            emptyRt.anchorMax = new Vector2(1f, 1f);
            emptyRt.pivot = new Vector2(0.5f, 1f);
            emptyRt.anchoredPosition = new Vector2(0f, -130f);
            emptyRt.sizeDelta = new Vector2(-64f, 120f);
            var emptyTmp = emptyGo.GetComponent<TextMeshProUGUI>();
            emptyTmp.text = "Buy stars to get bonuses in every run.";
            emptyTmp.alignment = TextAlignmentOptions.Top;
            emptyTmp.textWrappingMode = TextWrappingModes.Normal;
            emptyTmp.raycastTarget = false;
            emptyGo.GetComponent<ThemedText>().Configure(UiTextStyle.Body, 30f / Theme.bodySize, setSize: true);
            emptyGo.GetComponent<ThemedGraphic>().Configure(UiColor.TextSecondary);

            sheetGo.SetActive(false);

            var constUi = panel.GetComponentInParent<ConstellationTreeUI>(true);
            if (constUi != null)
            {
                var so = new SerializedObject(constUi);
                so.FindProperty("bonusesSheet").objectReferenceValue = sheetGo;
                so.FindProperty("bonusesBlocker").objectReferenceValue = blocker;
                so.FindProperty("bonusesCloseButton").objectReferenceValue = closeBtn;
                so.FindProperty("bonusesContent").objectReferenceValue = contentRt;
                so.FindProperty("bonusesEmptyText").objectReferenceValue = emptyTmp;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(constUi);
            }
        }

        private static Button CreateBackButton(Transform parent, string name, string locKey, string fallback)
        {
            var go = Go(name, parent, typeof(Image), typeof(Button), typeof(ThemedButton), typeof(HorizontalLayoutGroup));
            var img = go.GetComponent<Image>();

            var hl = go.GetComponent<HorizontalLayoutGroup>();
            hl.padding = new RectOffset(18, 18, 4, 20);
            hl.spacing = 10f;
            hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = false;
            hl.childControlHeight = false;

            var iGo = Go("Icon", go.transform, typeof(Image));
            Rt(iGo).sizeDelta = new Vector2(36f, 36f);
            var iImg = iGo.GetComponent<Image>();
            iImg.sprite = Theme.iconChevronLeft;
            iImg.preserveAspect = true;
            iImg.raycastTarget = false;

            var lGo = Go("Label", go.transform, typeof(TextMeshProUGUI), typeof(ThemedText), typeof(LocalizedText));
            Rt(lGo).sizeDelta = new Vector2(126f, 52f);
            var lTmp = lGo.GetComponent<TextMeshProUGUI>();
            lTmp.text = fallback;
            lTmp.alignment = TextAlignmentOptions.Center;
            lTmp.textWrappingMode = TextWrappingModes.NoWrap;
            lTmp.raycastTarget = false;
            lTmp.fontSize = 36f;
            lGo.GetComponent<ThemedText>().Configure(UiTextStyle.Button, 36f / Theme.buttonSize, setSize: true, heavyFlat: true);
            lGo.GetComponent<LocalizedText>().SetKey(locKey, applyImmediately: false);

            go.GetComponent<ThemedButton>().EditorSetup(ButtonStyle.Secondary, img, lTmp, iImg, ButtonSound.Click,
                customSprite: false, shouldTintIcon: true, customHoverScale: 1.03f, enableFocusRing: true);
            ClearPersistentListeners(go.GetComponent<Button>());
            return go.GetComponent<Button>();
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

        private const float ACHIEVEMENT_CARD_HEIGHT = 272f;

        private static void RestyleAchievementsGrid(Transform achievements)
        {
            if (achievements == null) return;
            Transform summary = achievements.Find("Summary");
            if (summary != null)
            {
                var p = P(new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -124f), new Vector2(-72f, 52f));
                Presets(Rt(summary), p, p);
                if (summary.TryGetComponent<TMP_Text>(out _))
                {
                    GetOrAdd<ThemedText>(summary.gameObject).Configure(UiTextStyle.Caption, 34f / Theme.captionSize, setSize: true, heavyFlat: true);
                    GetOrAdd<ThemedGraphic>(summary.gameObject).Configure(UiColor.TextSecondary);
                }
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
                agl.SetSettings(LayoutMode.Portrait, new GridModeSettings { columns = 1, cellSize = new Vector2(980f, ACHIEVEMENT_CARD_HEIGHT), spacing = new Vector2(20f, 18f) });
                agl.SetSettings(LayoutMode.Landscape, new GridModeSettings { columns = 2, cellSize = new Vector2(820f, ACHIEVEMENT_CARD_HEIGHT), spacing = new Vector2(24f, 18f) });
                agl.UltraWideColumns = 3;
                agl.FitCellWidthToContainer = true;
                EditorUtility.SetDirty(agl);
            }
        }

        private static void RestorePopupWindowSurface(Transform window)
        {
            if (window == null) return;
            DestroyImmediateIfFound(window, "Border");
            if (window.TryGetComponent<Image>(out var img))
            {
                img.raycastTarget = true;
            }
            GetOrAdd<ThemedGraphic>(window.gameObject).Configure(UiColor.Surface, 1f, UiSprite.Panel);
        }

        private static void LayoutSettingsPopup(Transform settingsPopupT)
        {
            if (settingsPopupT == null) return;
            if (!settingsPopupT.TryGetComponent<SettingsPopupUI>(out _)) return;

            Transform window = settingsPopupT.Find("PopupPanel/Window");
            Transform rows = window != null ? window.Find("Rows") : null;
            if (rows == null) return;

            RestorePopupWindowSurface(window);

            // Five rows (music, sound, language, damage numbers, screen shake) between the title and DONE.
            var winPresetPortrait = P(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 1064f));
            var winPresetLandscape = P(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960f, 914f));
            Presets(Rt(window), winPresetPortrait, winPresetLandscape);

            var rowsRt = Rt(rows);
            rowsRt.anchorMin = Vector2.zero;
            rowsRt.anchorMax = Vector2.one;
            rowsRt.offsetMin = new Vector2(48f, 144f);
            rowsRt.offsetMax = new Vector2(-48f, -112f);
            if (rows.TryGetComponent<VerticalLayoutGroup>(out var rowsVl))
            {
                rowsVl.spacing = 12f;
                rowsVl.childControlHeight = true;
                rowsVl.childForceExpandHeight = false;
            }

            // Standard Icon CloseButton matching the hub popups and Gameplay SettingsPopup (>= 96 min size).
            Transform closeBtn = window.Find("CloseButton");
            if (closeBtn != null)
            {
                Vector2 sd = Rt(closeBtn).sizeDelta;
                Rt(closeBtn).sizeDelta = new Vector2(Mathf.Max(96f, sd.x), Mathf.Max(96f, sd.y));
                DestroyImmediateIfFound(closeBtn, "Border");
                Transform closeIcon = closeBtn.Find("Icon");
                if (closeIcon != null)
                {
                    Rt(closeIcon).anchoredPosition = new Vector2(0f, 4f);
                }
                if (closeBtn.TryGetComponent<ThemedButton>(out var cTb))
                {
                    cTb.EditorSetup(ButtonStyle.Icon, closeBtn.GetComponent<Image>(), null, closeIcon?.GetComponent<Image>(),
                        ButtonSound.Click, customSprite: false, shouldTintIcon: true, customHoverScale: 1.04f, enableFocusRing: true);
                }
            }

            // Standard Primary Gold DoneButton.
            Transform doneBtn = window.Find("DoneButton");
            if (doneBtn != null)
            {
                var dRt = Rt(doneBtn);
                dRt.anchoredPosition = new Vector2(0f, 34f);
                dRt.sizeDelta = new Vector2(280f, 96f);
                Transform dTxtT = doneBtn.Find("Text");
                TMP_Text dTmp = dTxtT?.GetComponent<TMP_Text>();
                if (dTmp != null)
                {
                    Stretch(Rt(dTmp), 16f, 20f, 16f, 2f);
                    dTmp.fontSize = 38f;
                    GetOrAdd<ThemedText>(dTxtT.gameObject).Configure(UiTextStyle.Button, 38f / Theme.buttonSize, setSize: true, heavyFlat: true);
                }
                if (doneBtn.TryGetComponent<ThemedButton>(out var dTb))
                {
                    dTb.EditorSetup(ButtonStyle.Primary, doneBtn.GetComponent<Image>(), dTmp, null,
                        ButtonSound.Click, customSprite: false, shouldTintIcon: false, customHoverScale: 1.025f);
                }
            }

            // Normalize existing slider & segmented button rows so every row matches cleanly.
            foreach (string sliderRowName in new[] { "MusicVolumeRow", "SfxVolumeRow" })
            {
                Transform r = rows.Find(sliderRowName);
                if (r == null) continue;
                GetOrAdd<LayoutElement>(r.gameObject).preferredHeight = 102f;
                Transform h = r.Find("Header");
                if (h != null) GetOrAdd<LayoutElement>(h.gameObject).preferredHeight = 40f;
                Transform sl = r.Find("Slider");
                if (sl != null) GetOrAdd<LayoutElement>(sl.gameObject).preferredHeight = 54f;
            }

            var segRows = new (string rowName, string groupName)[]
            {
                ("LanguageRow", "LanguageButtons"),
                ("DamageNumbersRow", "DamageNumberButtons"),
                ("ScreenShakeRow", "DamageNumberButtons")
            };
            foreach (var (rowName, groupName) in segRows)
            {
                Transform r = rows.Find(rowName);
                if (r == null) continue;
                GetOrAdd<LayoutElement>(r.gameObject).preferredHeight = 104f;
                Transform h = r.Find("Header");
                if (h != null) GetOrAdd<LayoutElement>(h.gameObject).preferredHeight = 40f;
                Transform grp = r.Find(groupName);
                if (grp != null)
                {
                    GetOrAdd<LayoutElement>(grp.gameObject).preferredHeight = 56f;
                    if (grp.TryGetComponent<HorizontalLayoutGroup>(out var gHl))
                    {
                        gHl.spacing = 12f;
                        gHl.childControlWidth = true;
                        gHl.childControlHeight = true;
                        gHl.childForceExpandWidth = true;
                        gHl.childForceExpandHeight = true;
                    }
                    for (int i = 0; i < grp.childCount; i++)
                    {
                        Transform b = grp.GetChild(i);
                        ConfigureSegmentedPillButton(b);
                    }
                }
            }
        }

        private static void ConfigureSegmentedPillButton(Transform btnT)
        {
            if (btnT == null) return;
            if (btnT.TryGetComponent<LayoutElement>(out var bLe))
            {
                bLe.minHeight = -1f;
                bLe.preferredHeight = 56f;
                bLe.flexibleHeight = 0f;
            }
            if (btnT.TryGetComponent<Image>(out var bImg) && Theme.pillSprite != null)
            {
                bImg.sprite = Theme.pillSprite;
                bImg.type = Image.Type.Sliced;
                Material mat = Theme.GetSurfaceMaterial(UiSprite.Pill);
                if (mat != null) bImg.material = mat;
            }
            Transform txt = btnT.Find("Text");
            TMP_Text bTmp = null;
            if (txt != null && txt.TryGetComponent(out bTmp))
            {
                Stretch(Rt(txt), 10f, 14f, 10f, 2f);
                bTmp.enableAutoSizing = true;
                bTmp.fontSizeMin = 22f;
                bTmp.fontSizeMax = 30f;
            }
            if (btnT.TryGetComponent<ThemedButton>(out var tb))
            {
                tb.EditorSetup(tb.Style, bImg, bTmp, null, ButtonSound.Click, customSprite: true);
            }
        }

        private static void OrderSafeAreaChildren(Transform safe, Transform overlayDim, Transform hubRoot)
        {
            var order = new[]
            {
                overlayDim,
                safe.Find("ConstellationScreen"),
                safe.Find("AbilitiesPanel"),
                safe.Find("AchievementsPanel"),
                hubRoot,
                safe.Find(RetentionPopupBuilder.GIFTS_POPUP),
                safe.Find(RetentionPopupBuilder.WHEEL_POPUP),
                safe.Find(RetentionPopupBuilder.QUESTS_POPUP),
                safe.Find(RetentionPopupBuilder.OFFLINE_INCOME_POPUP),
                safe.Find("SettingsPopup"),
                safe.Find("AchievementPopup")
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
            so.FindProperty("constellationButton").objectReferenceValue = hub.constellationButton;
            so.FindProperty("abilitiesButton").objectReferenceValue = hub.abilitiesButton;
            so.FindProperty("achievementsButton").objectReferenceValue = hub.achievementsButton;
            so.FindProperty("settingsButton").objectReferenceValue = hub.settingsButton;

            so.FindProperty("coinsLabel").objectReferenceValue = hub.coinsLabel;
            so.FindProperty("shardsLabel").objectReferenceValue = hub.shardsLabel;
            so.FindProperty("constellationShardBadge").objectReferenceValue = hub.constellationShardBadge;
            so.FindProperty("achievementsDotBadge").objectReferenceValue = hub.achievementsDotBadge;

            so.FindProperty("constellationBackButton").objectReferenceValue = constBack;
            so.FindProperty("abilitiesBackButton").objectReferenceValue = abilitiesBack;
            so.FindProperty("achievementsBackButton").objectReferenceValue = achievementsBack;

            so.FindProperty("constellationTreeUI").objectReferenceValue = FindComponentInScene<ConstellationTreeUI>(scene);
            so.FindProperty("abilitiesScreenUI").objectReferenceValue = FindComponentInScene<AbilitiesScreenUI>(scene);
            so.FindProperty("achievementScreenUI").objectReferenceValue = FindComponentInScene<AchievementScreenUI>(scene);
            so.FindProperty("settingsPopupUI").objectReferenceValue = FindComponentInScene<SettingsPopupUI>(scene);

            so.FindProperty("ftueHost").objectReferenceValue = safe as RectTransform;

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(menu);
        }

        private static void UpdateItemPrefabs()
        {
            UpdatePrefabTypographyAndButtons(ABILITY_ITEM_PREFAB);
            UpdatePrefabTypographyAndButtons(ACHIEVEMENT_ITEM_PREFAB);
        }

        /// <summary>Minimum fixed row height for a single-line text, as a multiple of its font size.</summary>
        private const float TEXT_ROW_HEIGHT_FACTOR = 1.25f;

        /// <summary>Pair chip text on ability cards (two icons + arrow + name).</summary>
        private const float CHIP_TEXT_SIZE = 30f;

        private static void UpdateAchievementCardLayout(RectTransform card)
        {
            card.sizeDelta = new Vector2(card.sizeDelta.x, ACHIEVEMENT_CARD_HEIGHT);

            Transform top = card.Find("TopRow");
            Transform progress = card.Find("ProgressRow");
            Transform reward = top.Find("RewardChip");
            if (reward != null) reward.SetParent(progress, false);

            // The description uses the width next to the icon, and the progress and reward stay aligned at the bottom.
            GetOrAdd<LayoutElement>(top.gameObject).flexibleHeight = 1f;
            var title = top.Find("Texts/Title").GetComponent<TMP_Text>();
            title.textWrappingMode = TextWrappingModes.Normal;
            title.overflowMode = TextOverflowModes.Overflow;
            GetOrAdd<TextKeepsWidth>(progress.Find("ProgressText").gameObject);
        }

        private static void UpdatePrefabTypographyAndButtons(string prefabPath)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            if (root == null) return;
            try
            {
                if (prefabPath == ACHIEVEMENT_ITEM_PREFAB) UpdateAchievementCardLayout(Rt(root));

                foreach (TMP_Text tmp in root.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (tmp == null) continue;
                    string n = tmp.name;
                    // Pair chips (ability card) are secondary info: keep them at caption size, below the description.
                    bool inChip = tmp.transform.parent != null && tmp.transform.parent.name.StartsWith("ChipTemplate");
                    float targetSize = inChip
                        ? CHIP_TEXT_SIZE
                        : (n == "Name" || n == "Title" || n == "Cost"
                            ? 36f
                            : (n == "Description" || n == "Delta" ? 34f : 30f));
                    if (tmp.fontSize < targetSize || (inChip && !Mathf.Approximately(tmp.fontSize, targetSize)))
                    {
                        if (tmp.TryGetComponent<ThemedText>(out var tt)) tt.SetFontSize(targetSize);
                        else tmp.fontSize = targetSize;
                    }

                    // A single-line text with Ellipsis / Truncate overflow hides the WHOLE line when its fixed row is
                    // shorter than the font's line height (Rubik ≈ 1.19 × size), so keep the row tall enough.
                    if (tmp.TryGetComponent<LayoutElement>(out var rowLe) && tmp.textWrappingMode == TextWrappingModes.NoWrap)
                    {
                        float minRow = Mathf.Ceil(tmp.fontSize * TEXT_ROW_HEIGHT_FACTOR);
                        if (rowLe.preferredHeight > 0f && rowLe.preferredHeight < minRow) rowLe.preferredHeight = minRow;
                        if (rowLe.minHeight > 0f && rowLe.minHeight < minRow) rowLe.minHeight = minRow;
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

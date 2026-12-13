using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Data.Platform;
using ProjectB.Meta;
using ProjectB.UI;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Constellation detail sheet: title sizing/clearance, description readability on small iframes,
    /// vertical ScrollRect with auto-hiding scrollbar and reset-to-top, and pan/zoom input isolation.
    /// Scene-inspection tests are read-only; behavioural tests use temporary in-memory GameObjects.
    /// </summary>
    public class ConstellationDetailSheetLayoutTests
    {
        private const string MainMenuScene = "Assets/_Scenes/MainMenu.unity";

        private static T GetField<T>(object target, string field) where T : class
        {
            FieldInfo f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(f, $"{target.GetType().Name}.{field} missing");
            return f.GetValue(target) as T;
        }

        private static void SetField(object target, string field, object value)
        {
            FieldInfo f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(f, $"{target.GetType().Name}.{field} missing");
            f.SetValue(target, value);
        }

        /// <summary>Horizontal span [left, right] of a rect preset inside a parent of the given width.</summary>
        private static Vector2 HorizontalSpan(RectPreset p, float parentWidth)
        {
            float width = (p.anchorMax.x - p.anchorMin.x) * parentWidth + p.sizeDelta.x;
            float left = p.anchorMin.x * parentWidth + p.anchoredPosition.x - p.pivot.x * width;
            return new Vector2(left, left + width);
        }

        /// <summary>Vertical span [bottom, top] of a rect preset inside a parent of the given height.</summary>
        private static Vector2 VerticalSpan(RectPreset p, float parentHeight)
        {
            float height = (p.anchorMax.y - p.anchorMin.y) * parentHeight + p.sizeDelta.y;
            float pivotAnchorY = Mathf.Lerp(p.anchorMin.y, p.anchorMax.y, p.pivot.y);
            float bottom = pivotAnchorY * parentHeight + p.anchoredPosition.y - p.pivot.y * height;
            return new Vector2(bottom, bottom + height);
        }

        private static float ComputeCanvasScale(LayoutConfig config, LayoutMode mode, float screenWidth, float screenHeight)
        {
            Vector2 reference = config.GetReferenceResolution(mode);
            float match = AdaptiveLayoutMath.GetMatchWidthOrHeight(mode, screenWidth, screenHeight, reference);
            return Mathf.Lerp(screenWidth / reference.x, screenHeight / reference.y, match);
        }

        private static ConstellationTreeUI FindConstellationUi(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                ConstellationTreeUI ui = root.GetComponentInChildren<ConstellationTreeUI>(true);
                if (ui != null) return ui;
            }
            return null;
        }

        [Test]
        public void DetailTitle_AutoSizes_AndStaysClearOfCloseButton_InBothLayouts()
        {
            Scene loaded = SceneManager.GetSceneByPath(MainMenuScene);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(MainMenuScene, OpenSceneMode.Additive) : loaded;
            try
            {
                ConstellationTreeUI ui = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    ui = root.GetComponentInChildren<ConstellationTreeUI>(true);
                    if (ui != null) break;
                }
                Assert.IsNotNull(ui, "ConstellationTreeUI missing in MainMenu");

                var sheet = GetField<GameObject>(ui, "detailSheet");
                var title = GetField<TextMeshProUGUI>(ui, "detailTitle");
                var close = GetField<Button>(ui, "closeDetailButton");
                Assert.IsNotNull(sheet);
                Assert.IsNotNull(title);
                Assert.IsNotNull(close);

                Assert.IsTrue(title.enableAutoSizing, "Long star names must shrink to fit");
                Assert.LessOrEqual(title.fontSizeMin, title.fontSizeMax * 0.65f);
                Assert.AreNotEqual(TextOverflowModes.Overflow, title.overflowMode, "Title must not spill over the type line");

                var sheetRect = sheet.GetComponent<ResponsiveRect>();
                var titleRect = title.GetComponent<ResponsiveRect>();
                Assert.IsNotNull(sheetRect);
                Assert.IsNotNull(titleRect);

                // The close button is pinned to the sheet's top-right corner in both modes.
                var closeRt = (RectTransform)close.transform;
                Assert.AreEqual(Vector2.one, closeRt.anchorMin);
                Assert.AreEqual(Vector2.one, closeRt.anchorMax);
                float closeInsetFromRight = -closeRt.anchoredPosition.x + closeRt.sizeDelta.x * closeRt.pivot.x;

                var config = Resources.Load<LayoutConfig>(LayoutConfig.RESOURCE_PATH);
                Assert.IsNotNull(config);

                foreach (LayoutMode mode in new[] { LayoutMode.Portrait, LayoutMode.Landscape })
                {
                    RectPreset sheetPreset = mode == LayoutMode.Landscape ? sheetRect.Landscape : sheetRect.Portrait;
                    RectPreset titlePreset = mode == LayoutMode.Landscape ? titleRect.Landscape : titleRect.Portrait;
                    Assert.IsTrue(sheetPreset.captured && titlePreset.captured, $"{mode}: presets not captured");

                    float canvasWidth = config.GetReferenceResolution(mode).x;
                    Vector2 sheetSpan = HorizontalSpan(sheetPreset, canvasWidth);
                    float sheetWidth = sheetSpan.y - sheetSpan.x;
                    Vector2 titleSpan = HorizontalSpan(titlePreset, sheetWidth);
                    float closeLeft = sheetWidth - closeInsetFromRight;

                    Assert.LessOrEqual(titleSpan.y, closeLeft - 8f,
                        $"{mode}: title ends at {titleSpan.y:F0}, close button starts at {closeLeft:F0} (sheet {sheetWidth:F0})");
                    Assert.Greater(titleSpan.y - titleSpan.x, 240f, $"{mode}: title too narrow");
                }
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void DetailDescription_MeetsMinimumScreenFontSize_InSmallLandscapeAndPortrait()
        {
            Scene loaded = SceneManager.GetSceneByPath(MainMenuScene);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(MainMenuScene, OpenSceneMode.Additive) : loaded;
            try
            {
                ConstellationTreeUI ui = FindConstellationUi(scene);
                Assert.IsNotNull(ui, "ConstellationTreeUI missing in MainMenu");

                var desc = GetField<TextMeshProUGUI>(ui, "detailDescription");
                Assert.IsNotNull(desc);
                Assert.IsFalse(desc.enableAutoSizing, "Scrollable description must keep a fixed readable font size");
                Assert.AreEqual(TextOverflowModes.Overflow, desc.overflowMode);
                Assert.AreEqual(TextWrappingModes.Normal, desc.textWrappingMode);

                var themedText = desc.GetComponent<ThemedText>();
                Assert.IsNotNull(themedText);
                UiTheme theme = UiTheme.Current;
                themedText.ApplyTheme(theme);
                Assert.AreEqual(UiTextStyle.Body, themedText.Style);

                var config = Resources.Load<LayoutConfig>(LayoutConfig.RESOURCE_PATH);
                Assert.IsNotNull(config);

                float scale907 = ComputeCanvasScale(config, LayoutMode.Landscape, 907f, 510f);
                float scale800 = ComputeCanvasScale(config, LayoutMode.Landscape, 800f, 450f);
                float scale1080 = ComputeCanvasScale(config, LayoutMode.Portrait, 1080f, 1920f);

                Assert.GreaterOrEqual(desc.fontSize * scale907, 14f, "907x510 screen px must be >= 14");
                Assert.GreaterOrEqual(desc.fontSize * scale800, 13f, "800x450 screen px must be >= 13");
                Assert.GreaterOrEqual(desc.fontSize * scale1080, 24f, "Portrait 1080x1920 must not shrink below previous size");
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void DetailTypeLine_IsBodySize_LongestLineFitsAtCaptionOrLarger_AndStatusStartsBelowIt()
        {
            Scene loaded = SceneManager.GetSceneByPath(MainMenuScene);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(MainMenuScene, OpenSceneMode.Additive) : loaded;
            var loc = LocalizationService.Current;
            SystemLanguage origLang = loc.CurrentLanguage;
            GameObject measureGo = null;
            try
            {
                ConstellationTreeUI ui = FindConstellationUi(scene);
                Assert.IsNotNull(ui, "ConstellationTreeUI missing in MainMenu");
                var sheet = GetField<GameObject>(ui, "detailSheet");
                var type = GetField<TextMeshProUGUI>(ui, "detailType");
                var status = GetField<TextMeshProUGUI>(ui, "detailStatus");
                Assert.IsNotNull(sheet);
                Assert.IsNotNull(type);
                Assert.IsNotNull(status);

                UiTheme theme = UiTheme.Current;
                var themed = type.GetComponent<ThemedText>();
                Assert.IsNotNull(themed);
                themed.ApplyTheme(theme);
                Assert.AreEqual(UiTextStyle.Body, themed.Style, "Branch · level line reads at Body size");
                Assert.IsTrue(type.enableAutoSizing, "Long UK / RU lines shrink to fit instead of being cut");
                Assert.AreEqual(theme.bodySize, type.fontSizeMax, 0.01f);

                var config = Resources.Load<LayoutConfig>(LayoutConfig.RESOURCE_PATH);
                Assert.IsNotNull(config);
                float scale907 = ComputeCanvasScale(config, LayoutMode.Landscape, 907f, 510f);
                Assert.GreaterOrEqual(type.fontSizeMax * scale907, 14f, "907x510 screen px must be >= 14");

                // Every star's type line in every language fits the narrower (Landscape) row at Caption size or larger.
                var sheetRr = sheet.GetComponent<ResponsiveRect>();
                var typeRr = type.GetComponent<ResponsiveRect>();
                var statusRr = status.GetComponent<ResponsiveRect>();
                Assert.IsNotNull(sheetRr);
                Assert.IsNotNull(typeRr);
                Assert.IsNotNull(statusRr);
                Vector2 sheetSpan = HorizontalSpan(sheetRr.Landscape, config.GetReferenceResolution(LayoutMode.Landscape).x);
                Vector2 rowSpan = HorizontalSpan(typeRr.Landscape, sheetSpan.y - sheetSpan.x);
                float rowWidth = rowSpan.y - rowSpan.x;

                measureGo = UnityEditor.EditorUtility.CreateGameObjectWithHideFlags("TypeLineMeasure", HideFlags.HideAndDontSave,
                    typeof(RectTransform), typeof(TextMeshProUGUI));
                var measure = measureGo.GetComponent<TextMeshProUGUI>();
                measure.font = type.font;
                measure.fontSharedMaterial = type.fontSharedMaterial;
                measure.characterSpacing = type.characterSpacing;
                measure.richText = true;
                measure.textWrappingMode = TextWrappingModes.NoWrap;
                measure.fontSize = theme.captionSize;

                MethodInfo buildTypeLine = typeof(ConstellationTreeUI).GetMethod("BuildTypeLine", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(buildTypeLine);
                TalentTreeData tree = Resources.Load<TalentTreeData>(TalentTreeData.RESOURCE_PATH);
                Assert.IsNotNull(tree);
                foreach (SystemLanguage lang in new[] { SystemLanguage.English, SystemLanguage.Ukrainian, SystemLanguage.Russian })
                {
                    loc.SetLanguage(lang, persist: false);
                    float widest = 0f;
                    string widestLine = null;
                    foreach (TalentNodeData node in tree.nodes)
                    {
                        if (node == null || node.IsOrigin) continue;
                        string line = (string)buildTypeLine.Invoke(ui, new object[] { node, node.MaxLevel, Color.white });
                        float width = measure.GetPreferredValues(line).x;
                        if (width > widest) { widest = width; widestLine = line; }
                    }
                    Assert.LessOrEqual(widest, rowWidth, $"{lang}: \"{widestLine}\" is {widest:F0} wide at Caption size, row is {rowWidth:F0}");
                }

                foreach (LayoutMode mode in new[] { LayoutMode.Portrait, LayoutMode.Landscape })
                {
                    float canvasH = config.GetReferenceResolution(mode).y;
                    float panelH = mode == LayoutMode.Portrait ? canvasH - 350f : canvasH - 120f;
                    Vector2 sheetV = VerticalSpan(sheetRr.GetPreset(mode), panelH);
                    float sheetH = sheetV.y - sheetV.x;
                    Vector2 typeV = VerticalSpan(typeRr.GetPreset(mode), sheetH);
                    Vector2 statusV = VerticalSpan(statusRr.GetPreset(mode), sheetH);
                    Assert.GreaterOrEqual(typeV.y - typeV.x, theme.bodySize * 1.2f, $"{mode}: type row too short for Body text");
                    Assert.GreaterOrEqual(typeV.x, statusV.y - 0.5f, $"{mode}: Status top {statusV.y} overlaps type line bottom {typeV.x}");
                }
            }
            finally
            {
                loc.SetLanguage(origLang, persist: false);
                if (measureGo != null) Object.DestroyImmediate(measureGo);
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void DetailDescription_IsWrappedInVerticalScrollRect_WithMaskAndAutoHideScrollbar()
        {
            Scene loaded = SceneManager.GetSceneByPath(MainMenuScene);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(MainMenuScene, OpenSceneMode.Additive) : loaded;
            try
            {
                ConstellationTreeUI ui = FindConstellationUi(scene);
                Assert.IsNotNull(ui, "ConstellationTreeUI missing in MainMenu");

                var sheet = GetField<GameObject>(ui, "detailSheet");
                var status = GetField<TextMeshProUGUI>(ui, "detailStatus");
                var desc = GetField<TextMeshProUGUI>(ui, "detailDescription");
                var scroll = ui.DescriptionScrollRect;
                Assert.IsNotNull(sheet);
                Assert.IsNotNull(status);
                Assert.IsNotNull(desc);
                Assert.IsNotNull(scroll, "ConstellationTreeUI.descriptionScrollRect must be wired");
                Assert.IsTrue(desc.transform.IsChildOf(scroll.transform), "Description must live inside ScrollRect");

                Assert.IsFalse(scroll.horizontal);
                Assert.IsTrue(scroll.vertical);
                Assert.IsNotNull(scroll.viewport);
                Assert.IsNotNull(scroll.viewport.GetComponent<RectMask2D>(), "Viewport needs RectMask2D");
                var vpGraphic = scroll.viewport.GetComponent<Graphic>();
                Assert.IsNotNull(vpGraphic);
                Assert.IsTrue(vpGraphic.raycastTarget, "Viewport must catch wheel and drag events");

                Assert.IsNotNull(scroll.content);
                Assert.IsTrue(desc.transform.IsChildOf(scroll.content), "Description must be inside ScrollRect.content");
                var csf = scroll.content.GetComponent<ContentSizeFitter>();
                Assert.IsNotNull(csf);
                Assert.AreEqual(ContentSizeFitter.FitMode.PreferredSize, csf.verticalFit);

                Assert.IsNotNull(scroll.verticalScrollbar);
                Assert.AreEqual(ScrollRect.ScrollbarVisibility.AutoHide, scroll.verticalScrollbarVisibility);

                // Vertical bounds check between Status and ActionButtons in both layouts
                var sheetRr = sheet.GetComponent<ResponsiveRect>();
                var statusRr = status.GetComponent<ResponsiveRect>();
                var scrollRr = scroll.GetComponent<ResponsiveRect>();
                var actionButtons = sheet.transform.Find("ActionButtons") as RectTransform;
                Assert.IsNotNull(sheetRr);
                Assert.IsNotNull(statusRr);
                Assert.IsNotNull(scrollRr);
                Assert.IsNotNull(actionButtons);

                var config = Resources.Load<LayoutConfig>(LayoutConfig.RESOURCE_PATH);
                Assert.IsNotNull(config);

                foreach (LayoutMode mode in new[] { LayoutMode.Portrait, LayoutMode.Landscape })
                {
                    RectPreset sheetP = sheetRr.GetPreset(mode);
                    RectPreset statusP = statusRr.GetPreset(mode);
                    RectPreset scrollP = scrollRr.GetPreset(mode);
                    Assert.IsTrue(sheetP.captured && statusP.captured && scrollP.captured, $"{mode}: presets not captured");

                    float canvasH = config.GetReferenceResolution(mode).y;
                    float panelH = mode == LayoutMode.Portrait ? canvasH - 350f : canvasH - 120f;
                    Vector2 sheetV = VerticalSpan(sheetP, panelH);
                    float sheetH = sheetV.y - sheetV.x;

                    Vector2 statusV = VerticalSpan(statusP, sheetH);
                    Vector2 scrollV = VerticalSpan(scrollP, sheetH);
                    float actionsTop = actionButtons.anchoredPosition.y + actionButtons.sizeDelta.y;

                    Assert.LessOrEqual(scrollV.y, statusV.x + 1f, $"{mode}: DescriptionScroll top {scrollV.y} overlaps Status bottom {statusV.x}");
                    Assert.GreaterOrEqual(scrollV.x, actionsTop - 1f, $"{mode}: DescriptionScroll bottom {scrollV.x} overlaps ActionButtons top {actionsTop}");
                }

                Assert.IsNotNull(ui.PanZoom);
                Assert.AreSame(sheet.transform, ui.PanZoom.PointerBlocker, "PanZoom must block drag/wheel over DetailSheet");
                var sheetImg = sheet.GetComponent<Image>();
                Assert.IsNotNull(sheetImg);
                Assert.IsTrue(sheetImg.raycastTarget);
                Assert.Greater(sheet.transform.GetSiblingIndex(), ui.PanZoom.transform.GetSiblingIndex());
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void DetailDescription_ScrollsOnOverflow_AutoHidesScrollbar_AndResetsToTopOnNodeSwitch()
        {
            TalentTreeData tree = Resources.Load<TalentTreeData>(TalentTreeData.RESOURCE_PATH);
            Assert.IsNotNull(tree);
            TalentNodeData shortNode = tree.GetById("abl_active_1");
            TalentNodeData longEnNode = tree.GetById("atk_execute");
            TalentNodeData longUkNode = tree.GetById("def_second_wind");
            TalentNodeData longRuNode = tree.GetById("def_second_wind");
            Assert.IsNotNull(shortNode);
            Assert.IsNotNull(longEnNode);
            Assert.IsNotNull(longUkNode);
            Assert.IsNotNull(longRuNode);

            Scene loaded = SceneManager.GetSceneByPath(MainMenuScene);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(MainMenuScene, OpenSceneMode.Additive) : loaded;

            var loc = LocalizationService.Current;
            SystemLanguage origLang = loc.CurrentLanguage;
            GameObject testCanvasGo = null;
            SaveManager save = null;
            TalentTreeManager mgr = null;

            try
            {
                ConstellationTreeUI sceneUi = FindConstellationUi(scene);
                Assert.IsNotNull(sceneUi);
                GameObject sceneDetailSheet = GetField<GameObject>(sceneUi, "detailSheet");

                testCanvasGo = new GameObject("TestConstellationCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                var canvas = testCanvasGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var canvasRt = (RectTransform)testCanvasGo.transform;
                canvasRt.sizeDelta = new Vector2(1920f, 1080f);

                GameObject sheetCopy = Object.Instantiate(sceneDetailSheet, testCanvasGo.transform, false);
                sheetCopy.SetActive(true);

                // Apply Landscape sizing matching MainMenu Landscape layout (660 x 808)
                foreach (var rr in sheetCopy.GetComponentsInChildren<ResponsiveRect>(true))
                {
                    rr.ApplyLayoutMode(LayoutMode.Landscape);
                }
                var sheetCopyRt = (RectTransform)sheetCopy.transform;
                sheetCopyRt.anchorMin = new Vector2(1f, 0.5f);
                sheetCopyRt.anchorMax = new Vector2(1f, 0.5f);
                sheetCopyRt.pivot = new Vector2(1f, 0.5f);
                sheetCopyRt.anchoredPosition = Vector2.zero;
                sheetCopyRt.sizeDelta = new Vector2(660f, 808f);

                var host = new GameObject("ConstellationHost", typeof(RectTransform), typeof(ConstellationTreeUI));
                host.transform.SetParent(testCanvasGo.transform, false);
                var ui = host.GetComponent<ConstellationTreeUI>();

                var nodesRootGo = new GameObject("NodesRoot", typeof(RectTransform));
                nodesRootGo.transform.SetParent(host.transform, false);

                var sr = sheetCopy.GetComponentInChildren<ScrollRect>(true);
                var desc = sr.content.GetComponentInChildren<TextMeshProUGUI>(true);
                var title = sheetCopy.transform.Find("Title").GetComponent<TextMeshProUGUI>();
                var type = sheetCopy.transform.Find("Type").GetComponent<TextMeshProUGUI>();
                var status = sheetCopy.transform.Find("Status").GetComponent<TextMeshProUGUI>();

                SetField(ui, "nodesRoot", (RectTransform)nodesRootGo.transform);
                SetField(ui, "detailSheet", sheetCopy);
                SetField(ui, "detailTitle", title);
                SetField(ui, "detailType", type);
                SetField(ui, "detailStatus", status);
                SetField(ui, "detailDescription", desc);
                SetField(ui, "descriptionScrollRect", sr);

                // Shrink scroll height to test overflow deterministically across fonts/DPI
                var srRt = (RectTransform)sr.transform;
                srRt.anchorMin = new Vector2(0f, 0f);
                srRt.anchorMax = new Vector2(1f, 0f);
                srRt.pivot = new Vector2(0.5f, 0f);
                srRt.anchoredPosition = new Vector2(0f, 132f);
                srRt.sizeDelta = new Vector2(-48f, 240f);

                save = new SaveManager(new InMemorySaveStorage());
                // Fog of war: open each star under test (one level in its parents) so the sheet shows its real text.
                foreach (TalentNodeData target in new[] { shortNode, longEnNode, longUkNode, longRuNode })
                {
                    foreach (string parentId in target.prerequisiteIds)
                    {
                        TalentNodeData parent = tree.GetById(parentId);
                        if (parent != null && !parent.IsOrigin) save.SetTalentLevel(parentId, 1, saveImmediately: false);
                    }
                }
                mgr = new TalentTreeManager(save, tree, null);
                Assert.AreEqual(TalentNodeVisibility.Revealed, mgr.GetVisibility(longEnNode));
                ui.Construct(mgr, save);
                ui.EnsureBuilt();

                // In EditMode, Awake() does not run on newly instantiated components; apply theme & layout explicitly
                foreach (var tt in sheetCopy.GetComponentsInChildren<ThemedText>(true))
                {
                    tt.ApplyTheme(UiTheme.Current);
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate(sheetCopyRt);
                Canvas.ForceUpdateCanvases();

                // 1. Short node: no overflow, scrollbar hidden
                loc.SetLanguage(SystemLanguage.English, persist: false);
                ui.SelectNode(shortNode);
                Canvas.ForceUpdateCanvases();
                Assert.LessOrEqual(sr.content.rect.height, sr.viewport.rect.height + 0.5f, "Short description should fit without scrolling");
                Assert.IsFalse(sr.verticalScrollbar.gameObject.activeSelf, "Scrollbar must hide when description fits");

                // 2. Longest EN / UK / RU nodes: overflow, scrollbar visible, starts at top
                foreach (var (lang, node) in new[]
                {
                    (SystemLanguage.English, longEnNode),
                    (SystemLanguage.Ukrainian, longUkNode),
                    (SystemLanguage.Russian, longRuNode)
                })
                {
                    loc.SetLanguage(lang, persist: false);
                    ui.SelectNode(node);
                    Canvas.ForceUpdateCanvases();
                    Assert.Greater(sr.content.rect.height, sr.viewport.rect.height, $"{lang}: {node.id} should overflow 240px viewport");
                    Assert.IsTrue(sr.verticalScrollbar.gameObject.activeSelf, $"{lang}: scrollbar must be visible on overflow");
                    Assert.AreEqual(1f, sr.verticalNormalizedPosition, 0.01f, $"{lang}: initial scroll position must be at top");
                }

                // 3. Scroll down, then switch node -> resets to top
                sr.verticalNormalizedPosition = 0f;
                Canvas.ForceUpdateCanvases();
                Assert.AreEqual(0f, sr.verticalNormalizedPosition, 0.01f);

                loc.SetLanguage(SystemLanguage.English, persist: false);
                ui.SelectNode(longEnNode);
                Canvas.ForceUpdateCanvases();
                Assert.AreEqual(1f, sr.verticalNormalizedPosition, 0.01f, "Selecting another node must reset scroll to top");
                Assert.AreEqual(0f, sr.content.anchoredPosition.y, 0.5f);
            }
            finally
            {
                loc.SetLanguage(origLang, persist: false);
                mgr?.Dispose();
                save?.Dispose();
                if (testCanvasGo != null) Object.DestroyImmediate(testCanvasGo);
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void ConstellationPanZoom_IgnoresDragAndScroll_WhenPointerIsOverActiveDetailSheet()
        {
            var canvasGo = new GameObject("TestCanvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var canvas = canvasGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var canvasRt = (RectTransform)canvasGo.transform;
                canvasRt.sizeDelta = new Vector2(1920f, 1080f);

                var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(ConstellationPanZoom));
                viewportGo.transform.SetParent(canvasGo.transform, false);
                var vpRt = (RectTransform)viewportGo.transform;
                vpRt.anchorMin = Vector2.zero;
                vpRt.anchorMax = Vector2.one;
                vpRt.sizeDelta = Vector2.zero;

                var contentGo = new GameObject("Content", typeof(RectTransform));
                contentGo.transform.SetParent(viewportGo.transform, false);
                var contentRt = (RectTransform)contentGo.transform;
                contentRt.sizeDelta = new Vector2(2200f, 2200f);

                var blockerGo = new GameObject("DetailSheet", typeof(RectTransform));
                blockerGo.transform.SetParent(canvasGo.transform, false);
                var blockerRt = (RectTransform)blockerGo.transform;
                blockerRt.anchorMin = new Vector2(1f, 0f);
                blockerRt.anchorMax = new Vector2(1f, 1f);
                blockerRt.pivot = new Vector2(1f, 0.5f);
                blockerRt.anchoredPosition = Vector2.zero;
                blockerRt.sizeDelta = new Vector2(660f, 0f);

                Canvas.ForceUpdateCanvases();

                var pz = viewportGo.GetComponent<ConstellationPanZoom>();
                pz.Configure(vpRt, contentRt);
                pz.SetPointerBlocker(blockerRt);
                pz.ResetView();

                var es = EventSystem.current != null ? EventSystem.current : new GameObject("ES", typeof(EventSystem)).GetComponent<EventSystem>();
                bool createdEs = EventSystem.current == es && es.gameObject.name == "ES";
                try
                {
                    Rect screenRect = RectTransformUtility.PixelAdjustRect(blockerRt, canvas);
                    Vector3[] corners = new Vector3[4];
                    blockerRt.GetWorldCorners(corners);
                    Vector2 insidePoint = (corners[0] + corners[2]) * 0.5f;
                    Vector2 outsidePoint = new Vector2(corners[0].x - 100f, insidePoint.y);
                    Vector2 startPos = pz.Position;
                    float startZoom = pz.Zoom;

                    var dragOver = new PointerEventData(es) { position = insidePoint, delta = new Vector2(120f, 80f) };
                    pz.OnBeginDrag(dragOver);
                    pz.OnDrag(dragOver);
                    pz.OnEndDrag(dragOver);
                    var scrollOver = new PointerEventData(es) { position = insidePoint, scrollDelta = new Vector2(0f, 3f) };
                    pz.OnScroll(scrollOver);

                    Assert.IsFalse(pz.IsInteracting);
                    Assert.AreEqual(startPos, pz.Position, "Drag over active DetailSheet must not pan tree");
                    Assert.AreEqual(startZoom, pz.Zoom, 0.0001f, "Wheel over active DetailSheet must not zoom tree");

                    var dragOutside = new PointerEventData(es) { position = outsidePoint, delta = new Vector2(120f, 80f) };
                    pz.OnBeginDrag(dragOutside);
                    pz.OnDrag(dragOutside);
                    pz.OnEndDrag(dragOutside);
                    Assert.AreNotEqual(startPos, pz.Position, "Drag outside DetailSheet must pan tree");

                    var scrollOutside = new PointerEventData(es) { position = outsidePoint, scrollDelta = new Vector2(0f, 3f) };
                    pz.OnScroll(scrollOutside);
                    Assert.AreNotEqual(startZoom, pz.Zoom, "Wheel outside DetailSheet must zoom tree");

                    // When DetailSheet is hidden, points in that area are no longer blocked
                    blockerGo.SetActive(false);
                    Vector2 posAfterHide = pz.Position;
                    pz.OnBeginDrag(dragOver);
                    pz.OnDrag(dragOver);
                    pz.OnEndDrag(dragOver);
                    Assert.AreNotEqual(posAfterHide, pz.Position, "Drag over inactive DetailSheet must pan tree");
                }
                finally
                {
                    if (createdEs && es != null) Object.DestroyImmediate(es.gameObject);
                }
            }
            finally
            {
                Object.DestroyImmediate(canvasGo);
            }
        }
    }
}

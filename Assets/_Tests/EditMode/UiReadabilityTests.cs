using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.LevelUp;
using ProjectB.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Plan 21.12 (CrazyGames QA, DPR 1): no screen text below 10 physical px in the 800×450 iframe. The bar lives in
    /// <see cref="UiTheme.minTextSize"/> (reference units of the 1920×1080 landscape canvas); these tests keep every
    /// themed, built and serialized text on it.
    /// </summary>
    public class UiReadabilityTests
    {
        private const string GameplayPath = "Assets/_Scenes/Gameplay.unity";
        private const string MainMenuPath = "Assets/_Scenes/MainMenu.unity";
        private readonly List<Object> created = new List<Object>();

        private static UiTheme Theme => UiTheme.Current;

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in created) if (o != null) Object.DestroyImmediate(o);
            created.Clear();
        }

        private GameObject Track(GameObject go)
        {
            created.Add(go);
            return go;
        }

        [Test]
        public void Theme_MinTextSize_Is10PxIn800x450_AndNoTextStyleIsSmaller()
        {
            Assert.AreEqual(24f, Theme.minTextSize, 0.001f);
            // Landscape canvas: 1920×1080 matched by the short side, so the 800×450 iframe draws it at 450 / 1080.
            Assert.GreaterOrEqual(Theme.minTextSize * 450f / 1080f, 10f - 0.001f, "10 px at 800×450");
            foreach (UiTextStyle style in Enum.GetValues(typeof(UiTextStyle)))
            {
                Assert.GreaterOrEqual(Theme.GetFontSize(style), Theme.minTextSize, style.ToString());
            }
            Assert.AreEqual(30f, Theme.ReadableSize(30f));
            Assert.AreEqual(Theme.minTextSize, Theme.ReadableSize(12f));
        }

        [Test]
        public void ThemedText_KeepsScreenTextsOnTheFloor_FixedAutoSizedAndCallerSized_ButNotWorldSpace()
        {
            var canvas = Track(new GameObject("Canvas", typeof(RectTransform), typeof(Canvas)));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            TextMeshProUGUI Text(GameObject parent, string name)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
                go.transform.SetParent(parent.transform, false);
                return go.GetComponent<TextMeshProUGUI>();
            }

            TextMeshProUGUI small = Text(canvas, "Small");
            small.gameObject.AddComponent<ThemedText>().Configure(UiTextStyle.Caption, 0.5f);
            Assert.AreEqual(Theme.minTextSize, small.fontSize, 0.001f, "Caption × 0.5 is raised to the floor");

            TextMeshProUGUI auto = Text(canvas, "Auto");
            auto.enableAutoSizing = true;
            auto.fontSizeMin = 12f;
            auto.gameObject.AddComponent<ThemedText>().Configure(UiTextStyle.Body, 1f);
            Assert.AreEqual(Theme.bodySize, auto.fontSizeMax, 0.001f);
            Assert.AreEqual(Theme.minTextSize, auto.fontSizeMin, 0.001f, "Auto-size never shrinks below the floor");

            TextMeshProUGUI callerSized = Text(canvas, "CallerSized");
            callerSized.fontSize = 18f;
            callerSized.gameObject.AddComponent<ThemedText>().Configure(UiTextStyle.H2, 1f, setSize: false);
            Assert.AreEqual(Theme.minTextSize, callerSized.fontSize, 0.001f, "Size owned by the caller still meets the floor");

            var world = Track(new GameObject("World", typeof(RectTransform), typeof(Canvas)));
            world.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            TextMeshProUGUI worldText = Text(world, "WorldText");
            worldText.fontSize = 2f;
            worldText.gameObject.AddComponent<ThemedText>().Configure(UiTextStyle.Caption, 1f, setSize: false);
            Assert.AreEqual(2f, worldText.fontSize, 0.001f, "World units are not reference units");
        }

        [Test]
        public void KeyHintBadge_DrawsTheKeyOnTheFloor_AndGrowsThePillFromTheHostCorner()
        {
            var host = Track(new GameObject("KeyHintHost", typeof(RectTransform), typeof(KeyHintBadgeUI)));
            var hostRt = (RectTransform)host.transform;
            hostRt.anchorMin = hostRt.anchorMax = hostRt.pivot = new Vector2(1f, 1f);
            hostRt.sizeDelta = new Vector2(36f, 24f);
            var pill = new GameObject("Badge", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            pill.transform.SetParent(host.transform, false);
            var pillRt = (RectTransform)pill.transform;
            pillRt.anchorMin = Vector2.zero;
            pillRt.anchorMax = Vector2.one;
            var label = new GameObject("KeyLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
            label.transform.SetParent(pill.transform, false);
            var tmp = label.GetComponent<TextMeshProUGUI>();
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 10f;
            tmp.fontSizeMax = 15f;

            var badge = host.GetComponent<KeyHintBadgeUI>();
            badge.EditorSetup(pill, pill.GetComponent<UnityEngine.UI.Image>(), tmp, "P");
            float height = Theme.minTextSize + KeyHintBadgeUI.PAD_Y * 2f;
            Assert.IsFalse(tmp.enableAutoSizing);
            Assert.AreEqual(Theme.minTextSize, tmp.fontSize, 0.001f);
            float letterWidth = Mathf.Ceil(Mathf.Max(height, tmp.GetPreferredValues("P").x + KeyHintBadgeUI.PAD_X * 2f));
            Assert.AreEqual(new Vector2(letterWidth, height), badge.PillSize, "One letter: about a square pill");
            Assert.Less(badge.PillSize.x, height * 1.25f);
            Assert.AreEqual(new Vector2(1f, 1f), pillRt.pivot, "Pill grows from the host's pivot corner");
            Assert.AreEqual(new Vector2(1f, 1f), pillRt.anchorMin);

            badge.SetKeyLabel("SPACE");
            float spaceWidth = tmp.GetPreferredValues("SPACE").x;
            Assert.GreaterOrEqual(badge.PillSize.x, spaceWidth + KeyHintBadgeUI.PAD_X * 2f - 0.01f, "Long key names fit");
            Assert.AreEqual(height, badge.PillSize.y, 0.001f);
            Assert.AreEqual(new Vector2(36f, 24f), hostRt.sizeDelta, "Host keeps its anchor box (ResponsiveRect owns it)");
        }

        [Test]
        public void GameOverRows_DamageBreakdownAndUnlockedAchievements_UseTheFloor()
        {
            var entry = new DamageSourceEntry { SourceId = "fireball", TotalDamage = 48200, Share = 0.41f, Dps = 7400f };
            var row = Track(DamageBreakdownList.CreateRow(entry, "Thermal Shock", null, Color.red, Color.white));
            var texts = row.GetComponentsInChildren<TMP_Text>(true);
            Assert.GreaterOrEqual(texts.Length, 4, "Initials, name, share and stats");
            foreach (TMP_Text text in texts) AssertReadable(text, row.name);
            // TMP drops a line taller than its box in Ellipsis mode, so the line must hold a full line of text.
            float lineHeight = row.transform.Find("Main/Line").GetComponent<LayoutElement>().minHeight;
            foreach (string line in new[] { "Main/Line/Name", "Main/Line/Share", "Main/Line/Stats" })
            {
                var text = row.transform.Find(line).GetComponent<TMP_Text>();
                Assert.GreaterOrEqual(lineHeight, text.fontSize * 1.2f, line + " fits its line");
                // One size, aligned by line metrics: a name with descenders sits level with the numbers (author 16.12.2026).
                Assert.AreEqual(row.transform.Find("Main/Line/Name").GetComponent<TMP_Text>().fontSize, text.fontSize, line + " size");
                Assert.AreEqual(VerticalAlignmentOptions.Middle, text.verticalAlignment, line + " alignment");
            }
            Assert.AreEqual("41%", row.transform.Find("Main/Line/Share").GetComponent<TMP_Text>().text);
            StringAssert.Contains("48.2K", row.transform.Find("Main/Line/Stats").GetComponent<TMP_Text>().text);

            var data = ScriptableObject.CreateInstance<AchievementData>();
            created.Add(data);
            data.id = "test_readable";
            data.title = "A very long achievement title that will not fit";
            var achRow = Track(RunAchievementsList.CreateRow(data, null, null));
            foreach (TMP_Text text in achRow.GetComponentsInChildren<TMP_Text>(true)) AssertReadable(text, achRow.name);
        }

        [Test]
        public void VictoryBlock_BossFightAndRewardLines_UseTheFloor()
        {
            var canvas = Track(new GameObject("VictoryCanvas", typeof(RectTransform), typeof(Canvas)));
            var panel = new GameObject("Panel", typeof(RectTransform), typeof(UnityEngine.UI.VerticalLayoutGroup));
            panel.transform.SetParent(canvas.transform, false);
            var before = new GameObject("Breakdown", typeof(RectTransform));
            before.transform.SetParent(panel.transform, false);

            var victory = (VictoryPresenter)Activator.CreateInstance(typeof(VictoryPresenter),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { (RectTransform)before.transform }, null);
            var statistics = new RunStatistics();
            statistics.AddCoin(240);
            statistics.RecordVictory(RunScheduleProvider.LoadDefault().boss, 95f, 1.5f);
            victory.Show(statistics);

            Assert.AreEqual(0, victory.Block.GetSiblingIndex(), "the block goes right before its anchor");
            TMP_Text[] texts = victory.Block.GetComponentsInChildren<TMP_Text>(true);
            Assert.AreEqual(3, texts.Length, "boss, fight time and reward");
            foreach (TMP_Text text in texts)
            {
                AssertReadable(text, "Victory");
                Assert.IsTrue(text.gameObject.activeSelf, text.name + " is shown");
                var element = text.GetComponent<UnityEngine.UI.LayoutElement>();
                Assert.GreaterOrEqual(element.minHeight, text.fontSize * 1.2f - 0.01f, text.name + " box holds a full line");
            }
        }

        [Test]
        public void AchievementPopup_CompactLandscapeStrip_KeepsTitleAndSubtitleOnTheFloor()
        {
            var go = Track(new GameObject("AchievementPopup", typeof(RectTransform), typeof(AchievementPopupUI)));
            var popup = go.GetComponent<AchievementPopupUI>();
            TextMeshProUGUI Text(string name)
            {
                var t = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
                t.transform.SetParent(go.transform, false);
                return t.GetComponent<TextMeshProUGUI>();
            }
            TextMeshProUGUI title = Text("Title");
            TextMeshProUGUI subtitle = Text("Subtitle");
            typeof(AchievementPopupUI).GetField("titleText", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(popup, title);
            typeof(AchievementPopupUI).GetField("subtitleText", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(popup, subtitle);

            typeof(AchievementPopupUI).GetMethod("ApplyTextStyle", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(popup, new object[] { true });
            AssertReadable(title, "compact title");
            AssertReadable(subtitle, "compact subtitle");
            Assert.Greater(title.fontSizeMax, subtitle.fontSize, "Title reads above the subtitle");
        }

        [Test]
        public void LevelUpCardHeader_StepsOutFromUnderTheBanishButton_AndWrapsALongLabelInsteadOfShrinking()
        {
            CardUI card = InstantiateGameplayCard();
            var badge = (RectTransform)card.transform.Find("Tag/LevelBadge");
            var label = card.transform.Find("Tag/Text").GetComponent<TMP_Text>();
            var responsive = badge.GetComponent<ResponsiveRect>();
            Assert.IsNotNull(responsive, "The badge keeps its authored position in ResponsiveRect presets");
            Vector2 authored = responsive.GetPreset(responsive.AppliedMode).anchoredPosition;
            float reserve = CardSelectionUI.BanishHeaderReserve;
            badge.gameObject.SetActive(true);
            Transform newTag = card.transform.Find("NewTag");
            if (newTag != null) newTag.gameObject.SetActive(false);

            card.SetHeaderRightReserve(reserve);
            float rightEdge = badge.anchoredPosition.x + (1f - badge.pivot.x) * badge.rect.width;
            Assert.LessOrEqual(rightEdge, -reserve + 0.01f, "Level badge clears the Banish button");
            float shift = authored.x - badge.anchoredPosition.x;
            Assert.Greater(shift, 0f);
            var badgeText = badge.GetComponentInChildren<TMP_Text>(true);
            badgeText.text = "Lv 19 → Lv 20";
            card.SetHeaderRightReserve(0f);
            card.SetHeaderRightReserve(reserve);
            float labelEnd = -label.rectTransform.offsetMax.x + label.margin.z;
            Assert.GreaterOrEqual(labelEnd, CardHeaderFit.LeftEdgeFromRight(badge, badgeText) - 0.01f,
                "The rarity label ends before the level text");

            card.SetHeaderRightReserve(0f);
            card.SetHeaderRightReserve(reserve);
            Assert.AreEqual(authored.x - shift, badge.anchoredPosition.x, 0.01f, "Repeated calls do not add up");

            card.SetHeaderRightReserve(0f);
            Assert.AreEqual(authored, badge.anchoredPosition, "No Banish button: the authored layout");
            float tabRoom = CardUI.BAND_LABEL_GAP + CardUI.TAB_TEXT_PAD + CardUI.TAB_SLANT;
            Assert.AreEqual(CardHeaderFit.LeftEdgeFromRight(badge, badgeText) + tabRoom,
                -label.rectTransform.offsetMax.x + label.margin.z, 0.01f,
                "The label ends before the badge with room for the tab's padding and slant");

            // A long Russian rarity label wraps at the floor instead of shrinking or ending in an ellipsis.
            label.text = "ОБЫЧНАЯ · НОВАЯ АКТИВНАЯ";
            card.SetHeaderRightReserve(reserve);
            Assert.IsTrue(card.IsBandLabelWrapped);
            Assert.GreaterOrEqual(label.rectTransform.rect.height, Theme.minTextSize * 1.2f * 2f, "The band holds two lines");
            label.text = "EPIC";
            card.SetHeaderRightReserve(0f);
            Assert.IsFalse(card.IsBandLabelWrapped, "A label that fits stays on one line");

            // NEW sticker of a new-ability card: its padded end may tuck under the button, the word may not.
            Assert.IsNotNull(newTag);
            badge.gameObject.SetActive(false);
            newTag.gameObject.SetActive(true);
            card.SetHeaderRightReserve(reserve);
            var sticker = (RectTransform)newTag;
            var word = newTag.GetComponentInChildren<TMP_Text>(true);
            float wordRight = sticker.anchoredPosition.x + (1f - sticker.pivot.x) * sticker.rect.width
                - CardHeaderFit.RightPadding(word.rectTransform);
            Assert.LessOrEqual(wordRight, -reserve + 0.01f, "NEW! clears the Banish button");
            Assert.GreaterOrEqual(-label.rectTransform.offsetMax.x + label.margin.z,
                CardHeaderFit.LeftEdgeFromRight(sticker) - 0.01f, "The rarity label ends before the sticker");

            // The label tab grows with a long label right up to the sticker, never under it (author 17.12.2026).
            card.SetHeaderRightReserve(0f);
            var tab = (RectTransform)card.transform.Find("Tag/Tab");
            var band = (RectTransform)tab.parent;
            label.text = "EPIC";
            card.SetHeaderRightReserve(reserve);
            card.SetHeaderRightReserve(0f);
            float shortTab = card.HeaderTabWidth;
            label.text = "LEGENDARY · NEW ACTIVE ABILITY";
            card.SetHeaderRightReserve(reserve);
            card.SetHeaderRightReserve(0f);
            Assert.Greater(card.HeaderTabWidth, shortTab, "A longer label widens the tab");
            float stickerLeft = band.rect.width - CardHeaderFit.LeftEdgeFromRight(sticker);
            Assert.LessOrEqual(card.HeaderTabWidth, stickerLeft + 0.01f, "The tab stops before the sticker");
            Assert.Greater(card.HeaderTabWidth, stickerLeft - 60f, "A long label takes the tab close to the sticker");
        }

        [Test]
        public void CardHeaderFit_WrapsOnlyWhenOneLineDoesNotFitAtTheFloor()
        {
            var canvas = Track(new GameObject("Canvas", typeof(RectTransform), typeof(Canvas)));
            var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(canvas.transform, false);
            var text = go.GetComponent<TextMeshProUGUI>();
            text.font = Theme.GetFont(UiTextStyle.Caption);
            text.enableAutoSizing = true;
            text.fontSizeMin = Theme.minTextSize;
            text.fontSizeMax = 30f;
            text.text = "РЕДКАЯ · НОВАЯ АКТИВНАЯ";

            text.enableAutoSizing = false;
            text.fontSize = Theme.minTextSize;
            float needed = text.GetPreferredValues(text.text, float.PositiveInfinity, float.PositiveInfinity).x;
            text.enableAutoSizing = true;

            text.rectTransform.sizeDelta = new Vector2(needed + 4f, 68f);
            Assert.IsFalse(CardHeaderFit.NeedsSecondLine(text, Theme.minTextSize), "Fits on one line at the floor");
            Assert.IsTrue(text.enableAutoSizing, "The check leaves the label's sizing alone");
            text.margin = new Vector4(0f, 0f, 8f, 0f);
            Assert.IsTrue(CardHeaderFit.NeedsSecondLine(text, Theme.minTextSize), "Margins take width");
        }

        [Test]
        public void LevelUpBuildBar_DropsItsCaption_WhenTheStripIsWiderThanTheScreen()
        {
            var parent = Track(new GameObject("Content", typeof(RectTransform)));
            var bar = new GameObject("BuildBar", typeof(RectTransform), typeof(UnityEngine.UI.HorizontalLayoutGroup),
                typeof(UnityEngine.UI.ContentSizeFitter));
            bar.transform.SetParent(parent.transform, false);
            var layout = bar.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            layout.childControlWidth = true;
            layout.childForceExpandWidth = false;
            layout.spacing = 16f;
            bar.GetComponent<UnityEngine.UI.ContentSizeFitter>().horizontalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;
            GameObject Child(string name, float width)
            {
                var child = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.LayoutElement));
                child.transform.SetParent(bar.transform, false);
                child.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = width;
                return child;
            }
            GameObject caption = Child("Label", 96f);
            Child("Slots", 980f);
            var ui = bar.AddComponent<LevelUpBuildBarUI>();
            MethodInfo fit = typeof(LevelUpBuildBarUI).GetMethod("FitToParentWidth", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(fit);

            ((RectTransform)parent.transform).sizeDelta = new Vector2(1080f, 400f);
            fit.Invoke(ui, null);
            Assert.IsFalse(caption.activeSelf, "6 + 6 slots in portrait: the caption goes, the slots stay full size");

            ((RectTransform)parent.transform).sizeDelta = new Vector2(1920f, 400f);
            fit.Invoke(ui, null);
            Assert.IsTrue(caption.activeSelf, "Room again: the caption is back");
        }

        private CardUI InstantiateGameplayCard()
        {
            Scene loaded = SceneManager.GetSceneByPath(GameplayPath);
            bool openedHere = !loaded.isLoaded;
            Scene scene = openedHere ? EditorSceneManager.OpenScene(GameplayPath, OpenSceneMode.Additive) : loaded;
            try
            {
                CardUI source = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    foreach (CardUI c in root.GetComponentsInChildren<CardUI>(true))
                    {
                        if (c.transform.Find("Tag/LevelBadge") != null) { source = c; break; }
                    }
                    if (source != null) break;
                }
                Assert.IsNotNull(source, "Gameplay has a LevelUp card with a rarity band");

                // Work on a copy so the scene (possibly open in the editor) stays untouched.
                var canvas = Track(new GameObject("Canvas", typeof(RectTransform), typeof(Canvas)));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var copy = Object.Instantiate(source.gameObject, canvas.transform, false);
                var rt = (RectTransform)copy.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(482f, 560f);
                return copy.GetComponent<CardUI>();
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void ScenesAndUiPrefabs_HaveNoScreenTextBelowTheFloor()
        {
            var failures = new List<string>();
            foreach (string path in new[] { GameplayPath, MainMenuPath })
            {
                Scene loaded = SceneManager.GetSceneByPath(path);
                bool openedHere = !loaded.isLoaded;
                Scene scene = openedHere ? EditorSceneManager.OpenScene(path, OpenSceneMode.Additive) : loaded;
                try
                {
                    foreach (GameObject root in scene.GetRootGameObjects()) Collect(root, scene.name, failures);
                }
                finally
                {
                    if (openedHere) EditorSceneManager.CloseScene(scene, true);
                }
            }
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Prefabs" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null) Collect(prefab, path, failures);
            }
            Assert.IsEmpty(failures, "Texts below UiTheme.minTextSize (run ProjectB/UI/Apply Theme after kit changes):\n"
                + string.Join("\n", failures));
        }

        private static void Collect(GameObject root, string source, List<string> failures)
        {
            foreach (TextMeshProUGUI text in root.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                Canvas canvas = text.GetComponentInParent<Canvas>(true);
                if (canvas != null && canvas.rootCanvas.renderMode == RenderMode.WorldSpace) continue;
                float smallest = text.enableAutoSizing ? text.fontSizeMin : text.fontSize;
                if (smallest < Theme.minTextSize - 0.01f) failures.Add($"{source}: {Path(text.transform)} = {smallest:0.##}");
            }
        }

        private static void AssertReadable(TMP_Text text, string context)
        {
            float smallest = text.enableAutoSizing ? text.fontSizeMin : text.fontSize;
            Assert.GreaterOrEqual(smallest, Theme.minTextSize - 0.01f, $"{context}/{text.name}");
        }

        private static string Path(Transform t)
        {
            string path = t.name;
            for (Transform p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
            return path;
        }
    }
}

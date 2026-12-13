#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Core;
using ProjectB.Core.BalanceBot;
using ProjectB.Data;
using ProjectB.Meta;
using ProjectB.UI;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.PlayMode
{
    public class ConstellationDetailSheetLayoutTests
    {
        private const float LayoutTolerance = 0.5f;

        [UnityTest]
        public IEnumerator EveryStarDescriptionFitsAtEveryLevelInAllPortraitLanguages()
        {
            var catalog = Resources.Load<TalentTreeData>(TalentTreeData.RESOURCE_PATH);
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.nodes, Is.Not.Empty);

            yield return SceneManager.LoadSceneAsync("MainMenu");
            Assert.That(RootServices.TryResolve<SaveManager>(out var save), Is.True);
            Assert.That(RootServices.TryResolve<LocalizationService>(out var localization), Is.True);
            using var saveIsolation = new BalanceBotSaveIsolationScope(save);
            var previousLanguage = localization.CurrentLanguage;
            var testSave = new SaveData
            {
                coins = 100000, bossShards = 1000, totalRuns = 10,
                ftueStarterCoinsGranted = true, ftueMenuFlowCompleted = true, musicVolume = 0f, sfxVolume = 0f
            };
            foreach (var node in catalog.nodes)
                if (!node.IsOrigin) testSave.talentLevels[node.id] = node.MaxLevel;
            foreach (var achievement in Resources.LoadAll<AchievementData>("Achievements"))
                testSave.completedAchievements.Add(achievement.id);

            try
            {
                save.ReplaceDataInMemory(testSave, saveToActiveStorage: false);
                yield return new WaitForSecondsRealtime(1f);
                var menu = Object.FindAnyObjectByType<MainMenuUI>();
                var tree = Object.FindAnyObjectByType<ConstellationTreeUI>(FindObjectsInactive.Include);
                menu.OnConstellationClicked();
                Assert.That(tree.IsOpen, Is.True);

                ScrollRect scroll = tree.DescriptionScrollRect;
                RectTransform sheet = tree.PanZoom.PointerBlocker;
                var buy = sheet.Find("ActionButtons/UnlockButton").GetComponent<Button>();
                var description = scroll.content.GetComponentInChildren<TMP_Text>(true);

                foreach (int height in new[] { 1920, 2520 })
                {
                    Assert.That(SelectGameViewSize(1080, height), Is.True);
                    for (int i = 0; i < 8; i++) yield return null;
                    Assert.That((Screen.width, Screen.height), Is.EqualTo((1080, height)));

                    foreach (SystemLanguage language in LocalizationService.SupportedLanguages)
                    {
                        localization.SetLanguage(language, persist: false);
                        foreach (var node in catalog.nodes)
                        {
                            string context = $"{language} 1080x{height} {node.id}";
                            tree.FocusNode(node.id);
                            Assert.That(tree.SelectedNode, Is.SameAs(node), context);
                            Assert.That(tree.IsDetailOpen, Is.True, context);
                            if (node.IsOrigin)
                            {
                                AssertDescriptionFits(description, scroll, context);
                                Assert.That(buy.gameObject.activeInHierarchy, Is.False, context);
                                continue;
                            }

                            // Keep every prerequisite bought, and exercise the real purchase and max-level text.
                            for (int level = 0; level <= node.MaxLevel; level++)
                            {
                                save.SetTalentLevel(node.id, level, saveImmediately: false);
                                string levelContext = $"{context} level {level}";
                                AssertDescriptionFits(description, scroll, levelContext);
                                Assert.That(description.text, Does.StartWith(Loc.Desc(node)), levelContext);
                                Assert.That(description.text, Does.Contain(Loc.Get("ui.constellation.now", "Now")), levelContext);
                                if (level < node.MaxLevel)
                                {
                                    string next = node.IsLeveled
                                        ? Loc.Get("ui.constellation.next", "Next level")
                                        : Loc.Get("ui.constellation.after", "After purchase");
                                    Assert.That(description.text, Does.Contain(next), levelContext);
                                }
                                Assert.That(buy.isActiveAndEnabled, Is.True, levelContext);
                                Assert.That(buy.interactable, Is.EqualTo(level < node.MaxLevel), levelContext);
                                RectTransform buttonRect = (RectTransform)buy.transform;
                                float buttonTop = sheet.InverseTransformPoint(buttonRect.TransformPoint(buttonRect.rect.max)).y;
                                float buttonBottom = sheet.InverseTransformPoint(buttonRect.TransformPoint(buttonRect.rect.min)).y;
                                float viewportBottom = sheet.InverseTransformPoint(scroll.viewport.TransformPoint(scroll.viewport.rect.min)).y;
                                Assert.That(buttonBottom, Is.GreaterThanOrEqualTo(sheet.rect.yMin - LayoutTolerance), levelContext);
                                Assert.That(buttonTop, Is.LessThanOrEqualTo(viewportBottom + LayoutTolerance), levelContext);
                            }
                        }
                    }

                    tree.FocusNode("loot_quests");
                    yield return new WaitWhile(() => tree.PanZoom.IsAnimating);
                    var star = (RectTransform)tree.PanZoom.Content.Find("Nodes/Node_loot_quests");
                    Assert.That(sheet.InverseTransformPoint(star.TransformPoint(star.rect.min)).y,
                        Is.GreaterThan(sheet.rect.yMax), $"Selected star at 1080x{height}");

                    // A longer future translation should stop growing at the cap and remain scrollable.
                    description.text = description.text + new string('\n', 60) + description.text;
                    tree.ResetDescriptionScroll();
                    Canvas.ForceUpdateCanvases();
                    var canvasRect = (RectTransform)sheet.GetComponentInParent<Canvas>().rootCanvas.transform;
                    Assert.That(sheet.rect.height, Is.EqualTo(canvasRect.rect.height * 0.45f).Within(LayoutTolerance));
                    Assert.That(scroll.verticalScrollbar.isActiveAndEnabled, Is.True);
                    scroll.verticalNormalizedPosition = 0f;
                    Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(0f).Within(0.01f));
                    tree.CloseDetail();
                }
            }
            finally
            {
                localization.SetLanguage(previousLanguage, persist: false);
                SelectGameViewSize(1080, 1920);
            }
        }

        private static void AssertDescriptionFits(TMP_Text description, ScrollRect scroll, string context)
        {
            Canvas.ForceUpdateCanvases();
            description.ForceMeshUpdate();
            Assert.That(description.text, Is.Not.Empty, context);
            Assert.That(description.isTextTruncated, Is.False, context);
            Assert.That(description.fontSize, Is.GreaterThanOrEqualTo(UiTheme.Current.minTextSize), context);
            float textHeight = description.GetPreferredValues(description.text, description.rectTransform.rect.width,
                float.PositiveInfinity).y;
            Assert.That(textHeight, Is.LessThanOrEqualTo(scroll.viewport.rect.height + LayoutTolerance), context);
            Assert.That(scroll.content.rect.height, Is.LessThanOrEqualTo(scroll.viewport.rect.height + LayoutTolerance), context);
            Assert.That(scroll.verticalScrollbar.isActiveAndEnabled, Is.False, context);
        }

        private static bool SelectGameViewSize(int width, int height)
        {
            Type presets = Type.GetType("ProjectB.EditorScripts.GameViewPresets, ProjectB.Editor");
            MethodInfo select = presets?.GetMethod("SelectSize", BindingFlags.Public | BindingFlags.Static);
            return select != null && (bool)select.Invoke(null, new object[] { width, height });
        }
    }
}
#endif

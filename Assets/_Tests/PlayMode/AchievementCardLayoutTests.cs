#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text;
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
using Object = UnityEngine.Object;

namespace ProjectB.Tests.PlayMode
{
    public class AchievementCardLayoutTests
    {
        [UnityTest]
        public IEnumerator EveryCardFitsInAllLanguagesAndGameViewSizes()
        {
            yield return SceneManager.LoadSceneAsync("MainMenu");
            Assert.That(RootServices.TryResolve<SaveManager>(out var save), Is.True);
            Assert.That(RootServices.TryResolve<LocalizationService>(out var localization), Is.True);
            using var isolation = new BalanceBotSaveIsolationScope(save);
            SystemLanguage previousLanguage = localization.CurrentLanguage;
            var definitions = Resources.LoadAll<AchievementData>("Achievements");
            Assert.That(definitions, Is.Not.Empty);
            var testSave = new SaveData
            {
                ftueStarterCoinsGranted = true, ftueMenuFlowCompleted = true, totalRuns = 1,
                musicVolume = 0f, sfxVolume = 0f
            };
            foreach (var data in definitions)
                testSave.achievementProgress[data.id] = Mathf.Max(0, data.targetValue - 1);
            var errors = new StringBuilder();

            try
            {
                save.ReplaceDataInMemory(testSave, saveToActiveStorage: false);
                yield return new WaitForSecondsRealtime(1f);
                var menu = Object.FindAnyObjectByType<MainMenuUI>();
                var screen = Object.FindAnyObjectByType<AchievementScreenUI>(FindObjectsInactive.Include);
                Assert.That(menu, Is.Not.Null);
                Assert.That(screen, Is.Not.Null);
                menu.OnAchievementsClicked();
                Assert.That(screen.IsVisible, Is.True);

                foreach (var (width, height) in new[] { (800, 450), (907, 510), (1080, 1920) })
                {
                    Assert.That(SelectGameViewSize(width, height), Is.True);
                    for (int i = 0; i < 8; i++) yield return null;
                    Assert.That((Screen.width, Screen.height), Is.EqualTo((width, height)));

                    foreach (SystemLanguage language in LocalizationService.SupportedLanguages)
                    {
                        localization.SetLanguage(language, persist: false);
                        foreach (bool completed in new[] { false, true })
                        {
                            testSave.completedAchievements.Clear();
                            if (completed) testSave.completedAchievements.AddRange(definitions.Select(data => data.id));
                            save.ReplaceDataInMemory(testSave, saveToActiveStorage: false);
                            screen.RefreshUI();
                            for (int i = 0; i < 20; i++) yield return null;
                            Canvas.ForceUpdateCanvases();

                            var cards = screen.GetComponentsInChildren<AchievementItemUI>();
                            string context = $"{language} {width}x{height}, completed={completed}";
                            Assert.That(cards.Select(card => card.Data.id), Is.EquivalentTo(definitions.Select(data => data.id)), context);
                            foreach (var card in cards) CheckCard(card, context, errors);
                        }
                    }
                }
            }
            finally
            {
                localization.SetLanguage(previousLanguage, persist: false);
                SelectGameViewSize(1080, 1920);
            }

            Assert.That(errors.Length, Is.Zero, errors.ToString());
        }

        private static void CheckCard(AchievementItemUI card, string context, StringBuilder errors)
        {
            var rect = (RectTransform)card.transform;
            var labels = card.GetComponentsInChildren<TMP_Text>();
            Assert.That(labels.Select(label => label.name), Is.EquivalentTo(new[] { "Title", "Description", "ProgressText", "Text" }));
            var regions = new (string name, Rect bounds)[labels.Length + 2];
            int count = 0;
            foreach (TMP_Text label in labels)
            {
                label.ForceMeshUpdate();
                Rect available = label.rectTransform.rect;
                Vector2 needed = label.GetPreferredValues(label.text, available.width, float.PositiveInfinity);
                if (string.IsNullOrWhiteSpace(label.text) || label.textInfo.characterCount == 0 ||
                    label.fontSize < UiTheme.Current.minTextSize || label.isTextTruncated ||
                    needed.x > available.width + 0.2f || needed.y > available.height + 0.2f)
                {
                    errors.AppendLine($"{context} {card.Data.id} {label.name}: '{label.text}' at {label.fontSize:F1}, " +
                        $"needs {needed.x:F1}x{needed.y:F1}, has {available.width:F1}x{available.height:F1}");
                }
                regions[count++] = (label.name, BoundsIn(rect, label.rectTransform));
            }

            var progressBar = card.GetComponentsInChildren<RectTransform>().Single(child => child.name == "ProgressBg");
            var rewardChip = card.GetComponentsInChildren<RectTransform>().Single(child => child.name == "RewardChip");
            regions[count++] = (progressBar.name, BoundsIn(rect, progressBar));
            regions[count++] = (rewardChip.name, BoundsIn(rect, rewardChip));
            for (int i = 0; i < regions.Length; i++)
            {
                var (name, bounds) = regions[i];
                if (bounds.width <= 0f || bounds.height <= 0f || bounds.xMin < rect.rect.xMin - 0.2f ||
                    bounds.xMax > rect.rect.xMax + 0.2f || bounds.yMin < rect.rect.yMin - 0.2f || bounds.yMax > rect.rect.yMax + 0.2f)
                    errors.AppendLine($"{context} {card.Data.id}: {name} ({bounds}) falls outside {rect.rect}");

                for (int j = 0; j < i; j++)
                {
                    var (otherName, other) = regions[j];
                    if (name == "RewardChip" && otherName == "Text") continue;
                    float overlapWidth = Mathf.Min(bounds.xMax, other.xMax) - Mathf.Max(bounds.xMin, other.xMin);
                    float overlapHeight = Mathf.Min(bounds.yMax, other.yMax) - Mathf.Max(bounds.yMin, other.yMin);
                    if (overlapWidth > 0.2f && overlapHeight > 0.2f)
                        errors.AppendLine($"{context} {card.Data.id}: {name} overlaps {otherName}");
                }
            }
        }

        private static Rect BoundsIn(RectTransform card, RectTransform child)
        {
            Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(card, child);
            return Rect.MinMaxRect(bounds.min.x, bounds.min.y, bounds.max.x, bounds.max.y);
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

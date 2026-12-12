#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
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
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.PlayMode
{
    public class ConstellationBonusesLayoutTests
    {
        // Optional: capture the same five-star sheet as the bug report while running the layout check.
        private const string FramesDirectoryPref = "ProjectB.ConstellationBonusesFramesDirectory";

        [UnityTest]
        public IEnumerator EveryPurchasedBonusFitsInAllLanguagesAndGameViewSizes()
        {
            yield return SceneManager.LoadSceneAsync("MainMenu");
            Assert.That(RootServices.TryResolve<SaveManager>(out var save), Is.True);
            using var saveIsolation = new BalanceBotSaveIsolationScope(save);
            Assert.That(RootServices.TryResolve<TalentTreeManager>(out var talents), Is.True);
            Assert.That(RootServices.TryResolve<LocalizationService>(out var localization), Is.True);
            var previousLanguage = localization.CurrentLanguage;
            var testSave = CreateSave();
            var nodes = talents.OrderedNodes.Where(node => !node.IsOrigin).ToArray();
            Assert.That(nodes, Is.Not.Empty);
            foreach (var node in nodes) testSave.talentLevels[node.id] = node.MaxLevel;

            string framesDirectory = EditorPrefs.GetString(FramesDirectoryPref, "");
            SaveData frameSave = null;
            if (!string.IsNullOrEmpty(framesDirectory))
            {
                Directory.CreateDirectory(framesDirectory);
                frameSave = CreateSave();
                frameSave.talentLevels["def_hp"] = 1;
                frameSave.talentLevels["def_armor"] = 1;
                frameSave.talentLevels["def_healing"] = 1;
                frameSave.talentLevels["def_elements"] = 2;
                frameSave.talentLevels["abl_ult_cooldown"] = 1;
            }

            var errors = new StringBuilder();
            try
            {
                save.ReplaceDataInMemory(testSave, saveToActiveStorage: false);
                yield return new WaitForSecondsRealtime(1f);
                var menu = Object.FindAnyObjectByType<MainMenuUI>();
                Assert.That(menu, Is.Not.Null);
                var tree = Object.FindAnyObjectByType<ConstellationTreeUI>(FindObjectsInactive.Include);
                Assert.That(tree, Is.Not.Null);
                menu.OnConstellationClicked();
                Assert.That(tree.IsOpen, Is.True);
                tree.ShowBonuses();
                Assert.That(tree.IsBonusesOpen, Is.True);
                yield return new WaitForSecondsRealtime(0.5f);
                var content = (RectTransform)typeof(ConstellationTreeUI)
                    .GetField("bonusesContent", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tree);

                foreach (var (width, height) in new[] { (800, 450), (907, 510), (1080, 1920) })
                {
                    Assert.That(SelectGameViewSize(width, height), Is.True);
                    for (int i = 0; i < 8; i++) yield return null;
                    Assert.That((Screen.width, Screen.height), Is.EqualTo((width, height)));

                    foreach (SystemLanguage language in LocalizationService.SupportedLanguages)
                    {
                        localization.SetLanguage(language, persist: false);
                        yield return null;
                        Canvas.ForceUpdateCanvases();
                        Assert.That(content.gameObject.activeInHierarchy, Is.True);
                        Assert.That(tree.ActiveBonusRowCount, Is.EqualTo(nodes.Length));

                        for (int i = 0; i < nodes.Length; i++)
                        {
                            Transform row = content.GetChild(i);
                            var name = row.Find("Name").GetComponent<TMP_Text>();
                            var value = row.Find("Value").GetComponent<TMP_Text>();
                            string context = $"{language} {width}x{height} {nodes[i].id}";
                            Assert.That(name.text, Is.EqualTo(Loc.Name(nodes[i])), context);
                            CheckTextFits(name, context, errors);
                            CheckTextFits(value, context, errors);
                            if (value.textInfo.lineCount != 1 || value.alignment != TextAlignmentOptions.MidlineRight)
                                errors.AppendLine($"{context}: value must be one line aligned right");
                        }

                        if (frameSave != null)
                        {
                            save.ReplaceDataInMemory(frameSave, saveToActiveStorage: false);
                            tree.ShowBonuses();
                            yield return new WaitForEndOfFrame();
                            Assert.That(content.gameObject.activeInHierarchy, Is.True);
                            Assert.That(tree.ActiveBonusRowCount, Is.EqualTo(frameSave.talentLevels.Count));
                            var frame = ScreenCapture.CaptureScreenshotAsTexture();
                            string languageCode = LocalizationService.GetLanguageCode(language);
                            File.WriteAllBytes(Path.Combine(framesDirectory, $"bonuses_{languageCode}_{width}x{height}.png"),
                                frame.EncodeToPNG());
                            Object.Destroy(frame);
                            save.ReplaceDataInMemory(testSave, saveToActiveStorage: false);
                            tree.ShowBonuses();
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

        private static SaveData CreateSave()
        {
            var save = new SaveData
            {
                coins = 11627, bossShards = 22, totalRuns = 10, ftueStarterCoinsGranted = true,
                ftueMenuFlowCompleted = true, musicVolume = 0f, sfxVolume = 0f
            };
            foreach (var achievement in Resources.LoadAll<AchievementData>("Achievements"))
                save.completedAchievements.Add(achievement.id);
            return save;
        }

        private static void CheckTextFits(TMP_Text text, string context, StringBuilder errors)
        {
            text.ForceMeshUpdate();
            Rect bounds = text.rectTransform.rect;
            Vector2 needed = text.GetPreferredValues(text.text, bounds.width, float.PositiveInfinity);
            if (text.fontSize < UiTheme.Current.minTextSize || text.isTextTruncated ||
                needed.x > bounds.width + 0.1f || needed.y > bounds.height + 0.1f)
            {
                errors.AppendLine($"{context} {text.name}: '{text.text}' at {text.fontSize:F1}, " +
                    $"needs {needed.x:F1}x{needed.y:F1}, has {bounds.width:F1}x{bounds.height:F1}");
            }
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

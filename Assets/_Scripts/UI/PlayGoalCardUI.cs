using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VContainer;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Meta;

namespace ProjectB.UI
{
    /// <summary>
    /// Play tab goal card (UI redesign, variant A): the time record ("Record: 07:42", 22.1f; it was the best wave),
    /// progress to the next unconstrained "Reach wave N" achievement and its reward, so the player always sees what the
    /// next run is for. The wave achievements move to run time in 22.6; until then the goal line still counts waves.
    /// Refreshed on enable, on save changes and on language change (no per-frame work).
    /// </summary>
    public class PlayGoalCardUI : MonoBehaviour
    {
        [SerializeField] private TMP_Text bestValueText;
        [SerializeField] private Image progressFill;
        [SerializeField] private TMP_Text rewardText;
        [SerializeField] private Image rewardIcon;
        [Tooltip("Whole card: opens the Achievements tab focused on the goal achievement.")]
        [SerializeField] private Button cardButton;
        [SerializeField] private AbilityCatalog abilityCatalog;
        [SerializeField] private bool compactGoalFormat;

        private SaveManager saveManager;
        private AchievementManager achievementManager;
        private MainMenuUI mainMenu;
        private Action cachedRefresh;
        private string currentGoalId;

        /// <summary>Achievement the card points at (null when every wave reward is collected).</summary>
        public string CurrentGoalId => currentGoalId;

        [Inject]
        public void Construct(SaveManager saveManager = null, AchievementManager achievementManager = null, MainMenuUI mainMenu = null)
        {
            Unsubscribe();
            this.saveManager = saveManager;
            this.achievementManager = achievementManager;
            this.mainMenu = mainMenu;
            if (isActiveAndEnabled)
            {
                Subscribe();
                Refresh();
            }
        }

        private void Awake()
        {
            if (cardButton != null) cardButton.onClick.AddListener(OpenGoal);
        }

        private void OnDestroy()
        {
            if (cardButton != null) cardButton.onClick.RemoveListener(OpenGoal);
        }

        private void OnEnable()
        {
            Subscribe();
            Refresh();
        }

        /// <summary>Jumps to the goal achievement (or the Achievements tab when no wave goal is left).</summary>
        public void OpenGoal()
        {
            if (mainMenu == null) return;
            UiAudio.Click();
            UiTween.Punch(transform, 0.04f, 0.2f);
            mainMenu.OpenAchievement(currentGoalId);
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Subscribe()
        {
            cachedRefresh ??= Refresh;
            if (saveManager != null)
            {
                saveManager.OnDataChanged -= cachedRefresh;
                saveManager.OnDataChanged += cachedRefresh;
            }
            LocalizationService.Current.LanguageChanged -= cachedRefresh;
            LocalizationService.Current.LanguageChanged += cachedRefresh;
        }

        private void Unsubscribe()
        {
            if (cachedRefresh == null) return;
            if (saveManager != null) saveManager.OnDataChanged -= cachedRefresh;
            LocalizationService.Current.LanguageChanged -= cachedRefresh;
        }

        /// <summary>"Record: 07:42" — the longest run in whole seconds (22.1f).</summary>
        public static string FormatRecord(float bestRunSeconds)
        {
            return Loc.Format("ui.play.best_time", FormatClock(Mathf.FloorToInt(Mathf.Max(0f, bestRunSeconds))));
        }

        private static string FormatClock(int seconds)
        {
            var buffer = new char[12];
            int len = UiFormat.WriteClock(buffer, 0, seconds);
            return new string(buffer, 0, len);
        }

        public void Refresh()
        {
            SaveData data = saveManager != null ? saveManager.Data : null;
            int best = data != null ? Mathf.Max(0, data.bestWave) : 0;
            string record = FormatRecord(data != null ? data.bestRunSeconds : 0f);
            AchievementData goal = achievementManager != null
                ? FindNextWaveGoal(achievementManager.GetAllAchievements(), achievementManager.IsAchievementCompleted, best)
                : null;
            currentGoalId = goal != null ? goal.id : null;

            if (goal == null)
            {
                if (bestValueText != null) bestValueText.text = record;
                if (progressFill != null) progressFill.fillAmount = best > 0 ? 1f : 0f;
                // The compact card (hero card on the hub) has room for the record only; the long line would be cut.
                if (rewardText != null)
                    rewardText.text = compactGoalFormat ? string.Empty : Loc.Get("ui.play.goals_done", "All wave rewards collected");
                if (rewardIcon != null) rewardIcon.enabled = false;
                return;
            }

            int target = Mathf.Max(1, goal.targetValue);
            if (compactGoalFormat)
            {
                if (bestValueText != null) bestValueText.text = record;
                if (progressFill != null) progressFill.fillAmount = Mathf.Clamp01((float)best / target);
                if (rewardText != null)
                {
                    // The goal is still a "reach wave N" achievement until 22.6 moves achievements to run time.
                    string ratio = $"<color=#F5F7FF>{Loc.Format("ui.play.wave_progress", best, target)}</color>";
                    string rewardColored = $"<color=#{ColorUtility.ToHtmlStringRGB(UiTheme.Current.gold)}>{RewardDisplayFormatter.FormatRewardShort(goal, abilityCatalog)}</color>";
                    rewardText.text = Loc.Format("ui.play.next_goal_compact", ratio, rewardColored);
                }
                if (rewardIcon != null)
                {
                    Sprite icon = RewardDisplayFormatter.ResolveRewardIcon(goal, abilityCatalog);
                    rewardIcon.sprite = icon;
                    rewardIcon.enabled = icon != null;
                }
                return;
            }

            if (bestValueText != null)
            {
                bestValueText.text = Core.LocalizationService.Current.ActiveEntries.ContainsKey("ui.play.wave_progress_dim")
                    ? Loc.Format("ui.play.wave_progress_dim", best, target)
                    : Loc.Format("ui.play.wave_progress", best, target);
            }
            if (progressFill != null) progressFill.fillAmount = Mathf.Clamp01((float)best / target);
            if (rewardText != null)
            {
                rewardText.text = Loc.Format("ui.play.next_reward", target,
                    $"<color=#{ColorUtility.ToHtmlStringRGB(UiTheme.Current.gold)}>{RewardDisplayFormatter.FormatRewardShort(goal, abilityCatalog)}</color>");
            }
            if (rewardIcon != null)
            {
                Sprite icon = RewardDisplayFormatter.ResolveRewardIcon(goal, abilityCatalog);
                rewardIcon.sprite = icon;
                rewardIcon.enabled = icon != null;
            }
        }

        /// <summary>
        /// The nearest not-yet-completed "Reach wave N" achievement without run constraints (hero, ability limits,
        /// no rerolls, time limit), preferring targets above <paramref name="bestWave"/>; null when none is left.
        /// </summary>
        public static AchievementData FindNextWaveGoal(IReadOnlyList<AchievementData> achievements, Func<string, bool> isCompleted, int bestWave)
        {
            if (achievements == null) return null;
            AchievementData above = null;
            AchievementData any = null;
            for (int i = 0; i < achievements.Count; i++)
            {
                AchievementData a = achievements[i];
                if (a == null || a.conditionType != AchievementConditionType.ReachWave) continue;
                if (a.runConstraint != null && a.runConstraint.HasAny) continue;
                if (isCompleted != null && isCompleted(a.id)) continue;

                if (any == null || a.targetValue < any.targetValue) any = a;
                if (a.targetValue > bestWave && (above == null || a.targetValue < above.targetValue)) above = a;
            }
            return above ?? any;
        }

#if UNITY_EDITOR
        public void EditorSetup(TMP_Text best, Image fill, TMP_Text reward, Image icon, Button button, AbilityCatalog catalog = null, bool compactFormat = false)
        {
            bestValueText = best;
            progressFill = fill;
            rewardText = reward;
            rewardIcon = icon;
            cardButton = button;
            compactGoalFormat = compactFormat;
            if (catalog != null) abilityCatalog = catalog;
        }
#endif
    }
}

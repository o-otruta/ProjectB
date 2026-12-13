using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Meta;

namespace ProjectB.UI
{
    /// <summary>Plan 22.7d: the words of a quest, shared by the quests window and the in-run toast.</summary>
    public static class QuestText
    {
        public static string Title(QuestDefinition quest) =>
            quest == null ? string.Empty : Loc.Get(quest.titleKey, quest.titleFallback);

        /// <summary>"120 / 300", "4 / 10 min" or "x12 / x30".</summary>
        public static string Progress(QuestDefinition quest, int shownProgress, int shownTarget)
        {
            string p = shownProgress.ToString(CultureInfo.InvariantCulture);
            string t = shownTarget.ToString(CultureInfo.InvariantCulture);
            switch (quest != null ? quest.progressFormat : QuestProgressFormat.Plain)
            {
                case QuestProgressFormat.Minutes: return Loc.Format("ui.quests.progress_minutes", p, t);
                case QuestProgressFormat.Combo: return "x" + p + " / x" + t;
                default: return p + " / " + t;
            }
        }

        /// <summary>The target alone: "300", "10 min", "x30".</summary>
        public static string Target(QuestDefinition quest, int shownTarget)
        {
            string t = shownTarget.ToString(CultureInfo.InvariantCulture);
            switch (quest != null ? quest.progressFormat : QuestProgressFormat.Plain)
            {
                case QuestProgressFormat.Minutes: return Loc.Format("ui.quests.minutes", t);
                case QuestProgressFormat.Combo: return "x" + t;
                default: return t;
            }
        }

        /// <summary>"+60 (coin)", with "+1 (ticket)" when the quest also gave a ticket.</summary>
        public static string Reward(int coins, int tickets)
        {
            string text = "+" + coins.ToString(CultureInfo.InvariantCulture) + " <sprite name=\"coin\">";
            if (tickets > 0) text += "  +" + tickets.ToString(CultureInfo.InvariantCulture) + " <sprite name=\"ticket\">";
            return text;
        }
    }

    /// <summary>
    /// Plan 22.7d: one quest in the quests window — its icon, plain title (with "In one run" for one-run quests), a
    /// progress bar with "120 / 300" and the coins it pays. A done quest gets a gold frame and a "Claim" button under its
    /// coins (author 13.12.2026); <see cref="QuestsPopupUI"/> listens to <see cref="ClaimClicked"/>.
    /// </summary>
    public sealed class QuestRowUI : MonoBehaviour
    {
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text captionText;
        [SerializeField] private RectTransform progressFill;
        [SerializeField] private TMP_Text progressText;
        [SerializeField] private TMP_Text rewardText;
        [SerializeField] private Button claimButton;
        [SerializeField] private GameObject readyMark;

        private bool wired;

        public int Index { get; private set; } = -1;
        public Button ClaimButton => claimButton;
        public string TitleShown => titleText != null ? titleText.text : string.Empty;
        public string ProgressShown => progressText != null ? progressText.text : string.Empty;
        public float FillShown => progressFill != null ? progressFill.anchorMax.x : 0f;
        public bool CaptionShown => captionText != null && captionText.gameObject.activeSelf;
        public string RewardShown => rewardText != null ? rewardText.text : string.Empty;
        public bool ClaimShown => claimButton != null && claimButton.gameObject.activeSelf;

        /// <summary>Raised with <see cref="Index"/> when the player presses "Claim".</summary>
        public event Action<int> ClaimClicked;

        private void Awake() => Wire();

        private void OnDestroy()
        {
            if (wired && claimButton != null) claimButton.onClick.RemoveListener(HandleClaim);
        }

        private void Wire()
        {
            if (wired) return;
            wired = true;
            if (claimButton != null) claimButton.onClick.AddListener(HandleClaim);
        }

        public void Bind(int index, QuestDefinition quest, int shownProgress, int shownTarget, int coins, bool ready)
        {
            Wire();
            Index = index;
            if (icon != null)
            {
                icon.sprite = quest != null ? quest.icon : null;
                icon.enabled = icon.sprite != null;
            }
            if (titleText != null) titleText.text = QuestText.Title(quest);
            bool oneRun = quest != null && quest.oneRun;
            if (captionText != null && captionText.gameObject.activeSelf != oneRun) captionText.gameObject.SetActive(oneRun);
            if (progressText != null) progressText.text = QuestText.Progress(quest, shownProgress, shownTarget);
            if (progressFill != null)
            {
                float fill = shownTarget > 0 ? Mathf.Clamp01(shownProgress / (float)shownTarget) : 0f;
                Vector2 max = progressFill.anchorMax;
                progressFill.anchorMax = new Vector2(fill, max.y);
            }
            if (rewardText != null) rewardText.text = QuestText.Reward(coins, 0);
            if (claimButton != null && claimButton.gameObject.activeSelf != ready) claimButton.gameObject.SetActive(ready);
            if (readyMark != null && readyMark.activeSelf != ready) readyMark.SetActive(ready);
        }

        private void HandleClaim()
        {
            if (Index >= 0) ClaimClicked?.Invoke(Index);
        }
    }
}

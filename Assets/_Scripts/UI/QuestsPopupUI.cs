using System.Globalization;
using UnityEngine;
using TMPro;
using VContainer;
using ProjectB.Core;
using ProjectB.Meta;

namespace ProjectB.UI
{
    /// <summary>
    /// Plan 22.7d: "Quests" — the three quests on the board (<see cref="QuestRowUI"/>) under the line "Completed: 18 ·
    /// quests to the next ticket: 2". Rewards are paid by themselves when a quest is done, so the window has no claim
    /// button; opening it clears the hub badge.
    /// </summary>
    public sealed class QuestsPopupUI : MenuPopupUI
    {
        [Header("Content")]
        [SerializeField] private QuestRowUI[] rows;
        [SerializeField] private TMP_Text headerText;

        private QuestService quests;
        private InputModeService inputModeService;
        private bool subscribed;

        protected override InputModeService FocusInputMode => inputModeService;

        public string HeaderShown => headerText != null ? headerText.text : string.Empty;

        [Inject]
        public void Construct(QuestService quests, InputModeService inputModeService = null)
        {
            Unsubscribe();
            this.quests = quests;
            this.inputModeService = inputModeService;
            if (IsOpen) Subscribe();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            Unsubscribe();
        }

        protected override void OnShown()
        {
            Subscribe();
            Refresh();
            quests?.MarkSeen();
        }

        protected override void OnHiding() => Unsubscribe();

        private void Subscribe()
        {
            if (subscribed || quests == null) return;
            quests.Changed += Refresh;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            if (quests != null) quests.Changed -= Refresh;
            subscribed = false;
        }

        private void Refresh()
        {
            if (quests == null) return;
            int count = quests.ActiveCount;
            int coins = quests.CoinsPerQuest;
            if (rows != null)
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    QuestRowUI row = rows[i];
                    if (row == null) continue;
                    bool exists = i < count;
                    if (row.gameObject.activeSelf != exists) row.gameObject.SetActive(exists);
                    if (exists) row.Bind(quests.GetQuest(i), quests.ShownProgress(i), quests.ShownTarget(i), coins);
                }
            }
            if (headerText != null)
            {
                string completed = quests.CompletedTotal.ToString(CultureInfo.InvariantCulture);
                headerText.text = quests.GivesTickets
                    ? Loc.Format("ui.quests.header", completed, quests.QuestsToTicket.ToString(CultureInfo.InvariantCulture))
                    : Loc.Format("ui.quests.completed", completed);
            }
        }
    }
}

using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VContainer;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Meta;

namespace ProjectB.UI
{
    /// <summary>
    /// Plan 22.7d: "Quests" — the three quests on the board (<see cref="QuestRowUI"/>) under the line "Completed: 18"
    /// (with the wheel: "· quests to the next ticket: 2"). A done quest waits with a "Claim" button: the claim pays it and
    /// only then brings the next quest (author 13.12.2026).
    /// </summary>
    public sealed class QuestsPopupUI : MenuPopupUI
    {
        [Header("Content")]
        [SerializeField] private QuestRowUI[] rows;
        [SerializeField] private TMP_Text headerText;

        private QuestService quests;
        private InputModeService inputModeService;
        private bool subscribed;
        private bool rowsWired;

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

        protected override void Awake()
        {
            base.Awake();
            WireRows();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            Unsubscribe();
            if (!rowsWired || rows == null) return;
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i] != null) rows[i].ClaimClicked -= OnClaimClicked;
            }
        }

        protected override void OnShown()
        {
            WireRows();
            Subscribe();
            Refresh();
        }

        public override Selectable GetFirstSelectable()
        {
            if (rows != null)
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    Button claim = rows[i] != null ? rows[i].ClaimButton : null;
                    if (claim != null && claim.gameObject.activeInHierarchy && claim.interactable) return claim;
                }
            }
            return base.GetFirstSelectable();
        }

        /// <summary>Claims the quest of row <paramref name="index"/> (its "Claim" button).</summary>
        public bool ClaimRow(int index)
        {
            if (quests == null || !quests.Claim(index)) return false;
            UiAudio.Play(SfxType.CoinPickup);
            UiFocusHelper.SetFirstSelected(GetFirstSelectable(), FocusInputMode);
            return true;
        }

        private void OnClaimClicked(int index) => ClaimRow(index);

        private void WireRows()
        {
            if (rowsWired || rows == null) return;
            rowsWired = true;
            for (int i = 0; i < rows.Length; i++)
            {
                if (rows[i] != null) rows[i].ClaimClicked += OnClaimClicked;
            }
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
                    if (exists) row.Bind(i, quests.GetQuest(i), quests.ShownProgress(i), quests.ShownTarget(i), coins, quests.IsReady(i));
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

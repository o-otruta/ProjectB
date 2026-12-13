using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace ProjectB.UI
{
    /// <summary>
    /// Plan 22.7b: one tile of the playtime gifts window — the minutes, the reward and a progress bar; an opened gift
    /// gets a gold frame and a "Claim" label, a claimed one a check mark. Pressing an opened tile claims it
    /// (<see cref="PlaytimeGiftsPopupUI"/> listens to <see cref="Clicked"/>).
    /// </summary>
    public sealed class PlaytimeGiftTileUI : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private TMP_Text timeText;
        [SerializeField] private TMP_Text rewardText;
        [SerializeField] private GameObject progressRoot;
        [SerializeField] private RectTransform progressFill;
        [SerializeField] private GameObject readyMark;
        [SerializeField] private GameObject claimedMark;
        [SerializeField] private CanvasGroup contentGroup;

        private const float CLAIMED_ALPHA = 0.5f;

        private bool wired;

        public int Index { get; private set; } = -1;
        public Button Button => button;
        public bool IsReadyShown => readyMark != null && readyMark.activeSelf;
        public bool IsClaimedShown => claimedMark != null && claimedMark.activeSelf;

        /// <summary>Raised with <see cref="Index"/> when the player presses the tile.</summary>
        public event Action<int> Clicked;

        private void Awake() => Wire();

        private void OnDestroy()
        {
            if (wired && button != null) button.onClick.RemoveListener(HandleClick);
        }

        private void Wire()
        {
            if (wired) return;
            wired = true;
            if (button != null) button.onClick.AddListener(HandleClick);
        }

        /// <summary>Which gift the tile shows, with its labels (written when the window opens, not every frame).</summary>
        public void Bind(int index, string timeLabel, string rewardLabel)
        {
            Wire();
            Index = index;
            if (timeText != null) timeText.text = timeLabel;
            if (rewardText != null) rewardText.text = rewardLabel;
        }

        /// <summary>Progress 0..1 toward the gift, and whether it is open or claimed.</summary>
        public void SetState(float progress, bool ready, bool claimed)
        {
            bool locked = !ready && !claimed;
            if (progressRoot != null && progressRoot.activeSelf != locked) progressRoot.SetActive(locked);
            if (progressFill != null && locked)
            {
                Vector2 max = progressFill.anchorMax;
                float p = Mathf.Clamp01(progress);
                if (!Mathf.Approximately(max.x, p)) progressFill.anchorMax = new Vector2(p, max.y);
            }
            if (readyMark != null && readyMark.activeSelf != ready) readyMark.SetActive(ready);
            if (claimedMark != null && claimedMark.activeSelf != claimed) claimedMark.SetActive(claimed);
            if (contentGroup != null) contentGroup.alpha = claimed ? CLAIMED_ALPHA : 1f;
            if (button != null && button.interactable != ready) button.interactable = ready;
        }

        private void HandleClick()
        {
            if (Index >= 0) Clicked?.Invoke(Index);
        }
    }
}

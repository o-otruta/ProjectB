using System;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Plan 22.7: shell of a modal hub window — a dim behind it (a click there closes it), a close button, Esc / Back
    /// through <see cref="MainMenuUI"/>, keyboard focus on the first button. The retention windows (offline income, gifts,
    /// wheel, quests) derive from it; <see cref="MainMenuUI"/> finds every one under its canvas, so a new window needs
    /// no field in the menu.
    /// </summary>
    public abstract class MenuPopupUI : MonoBehaviour
    {
        [Header("Popup Shell")]
        [SerializeField] protected GameObject popupPanel;
        [SerializeField] protected Button closeButton;
        [SerializeField] protected Button backgroundButton;

        private bool shellWired;

        public bool IsOpen => popupPanel != null ? popupPanel.activeSelf : gameObject.activeSelf;

        /// <summary>Raised after the window closed (by the player or by code).</summary>
        public event Action OnClosed;

        protected virtual void Awake()
        {
            WireShell();
            if (popupPanel != null) popupPanel.SetActive(false);
        }

        protected virtual void OnDestroy()
        {
            if (!shellWired) return;
            if (closeButton != null) closeButton.onClick.RemoveListener(Hide);
            if (backgroundButton != null) backgroundButton.onClick.RemoveListener(Hide);
        }

        private void WireShell()
        {
            if (shellWired) return;
            shellWired = true;
            if (closeButton != null) closeButton.onClick.AddListener(Hide);
            if (backgroundButton != null) backgroundButton.onClick.AddListener(Hide);
        }

        public void Show()
        {
            WireShell();
            if (popupPanel != null) popupPanel.SetActive(true);
            else if (!gameObject.activeSelf) gameObject.SetActive(true);
            OnShown();
            UiFocusHelper.SetFirstSelected(GetFirstSelectable(), FocusInputMode);
        }

        /// <summary>Closes the window; <see cref="OnHiding"/> runs first (a window that credits a reward does it there).</summary>
        public void Hide()
        {
            if (!IsOpen) return;
            OnHiding();
            UiAudio.Click();
            if (popupPanel != null) popupPanel.SetActive(false);
            else if (gameObject.activeSelf) gameObject.SetActive(false);
            OnClosed?.Invoke();
        }

        /// <summary>Fills the window right after it opens.</summary>
        protected virtual void OnShown() { }

        /// <summary>Runs right before the window closes, by any route (button, dim, Esc).</summary>
        protected virtual void OnHiding() { }

        protected virtual ProjectB.Core.InputModeService FocusInputMode => null;

        public virtual Selectable GetFirstSelectable()
        {
            if (closeButton != null && closeButton.gameObject.activeInHierarchy && closeButton.interactable) return closeButton;
            return UiFocusHelper.FindFirstInteractable(popupPanel != null ? popupPanel.transform : transform);
        }
    }
}

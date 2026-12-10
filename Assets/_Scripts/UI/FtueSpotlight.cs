using System;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Onboarding pointer for menus (21.16): one target in the onboarding spotlight (<see cref="FtueFocusDim"/>) with
    /// its caption above it and the target pulsing (<see cref="PulseUI"/>). A click off the target, or keyboard /
    /// gamepad focus moving to another element, skips the step and runs the owner's callback. Plain helper owned by a
    /// screen; <see cref="LateTick"/> watches the focus. Zero-GC per frame.
    /// </summary>
    public sealed class FtueSpotlight
    {
        private readonly FtueFocusDim dim;
        private readonly Action skipped;
        private readonly Action cachedDimSkipped;

        private RectTransform target;
        private PulseUI targetPulse;
        private bool targetPulseWasEnabled;
        private GameObject focusBaseline;
        private bool hasFocusBaseline;

        public RectTransform Target => target;
        public bool IsVisible => target != null;
        public FtueFocusDim Dim => dim;
        /// <summary>The caption above the target; null when the step has none.</summary>
        public string Text => dim != null && dim.Caption != null && dim.Caption.gameObject.activeSelf ? dim.Caption.text : null;
        public Selectable TargetSelectable => target != null ? target.GetComponent<Selectable>() : null;

        /// <param name="skipped">Runs once when the player skips the step (click off the target or focus moved away).</param>
        public FtueSpotlight(FtueFocusDim dim, Action skipped)
        {
            this.dim = dim;
            this.skipped = skipped;
            cachedDimSkipped = HandleDimSkipped;
        }

        /// <param name="text">Caption above the target; null or empty for a self-explanatory button.</param>
        public void Show(RectTransform newTarget, string text)
        {
            if (newTarget == null)
            {
                Hide();
                return;
            }

            if (target != newTarget)
            {
                ReleaseTargetPulse();
                target = newTarget;
                AttachTargetPulse();
                hasFocusBaseline = false;
            }
            dim?.Show(target, cachedDimSkipped, text);
        }

        public void Hide()
        {
            ReleaseTargetPulse();
            target = null;
            hasFocusBaseline = false;
            if (dim != null) dim.Hide();
        }

        /// <summary>
        /// Watches the keyboard / gamepad focus: the first value after a step starts is its baseline (the screen sets its
        /// default focus in the same frame), a later move to anything outside the target skips the step.
        /// Returns true on the call that skipped.
        /// </summary>
        public bool LateTick(GameObject selected)
        {
            if (target == null) return false;
            if (!hasFocusBaseline)
            {
                focusBaseline = selected;
                hasFocusBaseline = true;
                return false;
            }
            if (selected == focusBaseline) return false;
            focusBaseline = selected;
            if (selected == null || selected.transform.IsChildOf(target)) return false;

            Hide();
            skipped?.Invoke();
            return true;
        }

        private void HandleDimSkipped()
        {
            // The dim has hidden itself already.
            ReleaseTargetPulse();
            target = null;
            hasFocusBaseline = false;
            skipped?.Invoke();
        }

        private void AttachTargetPulse()
        {
            if (target == null || !Application.isPlaying) return;
            if (!target.TryGetComponent(out targetPulse))
            {
                targetPulse = target.gameObject.AddComponent<PulseUI>();
                targetPulseWasEnabled = false;
            }
            else
            {
                targetPulseWasEnabled = targetPulse.enabled;
            }
            targetPulse.enabled = true;
        }

        private void ReleaseTargetPulse()
        {
            if (targetPulse != null && !targetPulseWasEnabled) targetPulse.enabled = false;
            targetPulse = null;
        }
    }
}

using System;
using UnityEngine;
using ProjectB.Data.Platform;

namespace ProjectB.UI
{
    public enum HudStackChannel
    {
        CenterTop = 0,
        RightRail = 1
    }

    /// <summary>
    /// "Notification shade" for the top of the gameplay HUD: visible entries are stacked top-to-bottom in priority
    /// order (boss HP first, then wave events, then toasts); hidden entries take no space and the rest slide up.
    /// In Landscape mode, entries can be routed to <see cref="HudStackChannel.RightRail"/> so only Boss HP stays
    /// in the center-top column while Combo / WaveEvent / Achievement stack along the right edge.
    /// Zero-GC: one pass over a fixed array per frame, unscaled time so it also works under pause / Game Over.
    /// </summary>
    public sealed class HudTopStack : MonoBehaviour, ILayoutModeConsumer
    {
        [Serializable]
        public struct Entry
        {
            [Tooltip("Top-anchored container that is moved (pivot.y = 1)")]
            public RectTransform slot;
            [Tooltip("Child whose active state means the entry is shown")]
            public GameObject content;
            [Tooltip("Optional: entry counts as hidden while this group is faded out (HUD under modals)")]
            public CanvasGroup visibilityGroup;
            [Tooltip("Channel used in Landscape mode (Portrait always stacks in CenterTop).")]
            public HudStackChannel landscapeChannel;
            [Tooltip("When true, this entry is stacked only in Landscape (e.g. ComboHud leading the RightRail while Portrait uses priorityFollowers).")]
            public bool landscapeOnly;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();
        [Tooltip("Placed right below entries[0] when it is visible, otherwise at the top offset")]
        [SerializeField] private RectTransform[] priorityFollowers = Array.Empty<RectTransform>();
        [SerializeField] private float topOffset = -250f;
        [SerializeField] private float landscapeTopOffset = -96f;
        [SerializeField] private float landscapeRightTopOffset = -88f;
        [SerializeField, Min(0f)] private float spacing = 14f;
        [SerializeField, Min(0f)] private float landscapeSpacing = 12f;
        [SerializeField, Min(0f)] private float slideSpeed = 14f;

        [Header("Top-band dynamic bounds (optional, 22.9)")]
        [SerializeField] private RectTransform[] portraitTopBarRefs = Array.Empty<RectTransform>();
        [SerializeField] private RectTransform landscapeTimerRef;
        [SerializeField] private RectTransform bossTrackRef;
        [SerializeField] private GameObject bossTrackContent;
        [SerializeField] private RectTransform landscapeRightTopRef;
        [SerializeField, Min(0f)] private float dynamicTopGap = 12f;
        [SerializeField, Min(0f)] private float bossUnderTimerGap = 6f;
        [SerializeField, Min(0f)] private float portraitBossTopGap = 8f;
        [SerializeField, Min(0f)] private float landscapeRightGap = 12f;

        private bool[] wasVisible;
        private LayoutMode currentMode = LayoutMode.Portrait;
        private LayoutModeBinding layoutBinding;
        private bool pendingSnap;

        public float TopOffset => topOffset;
        public float LandscapeTopOffset => landscapeTopOffset;
        public float LandscapeRightTopOffset => landscapeRightTopOffset;
        public float ActiveTopOffset => currentMode == LayoutMode.Landscape ? landscapeTopOffset : topOffset;
        public float Spacing => spacing;
        public float ActiveSpacing => currentMode == LayoutMode.Landscape && landscapeSpacing > 0f ? landscapeSpacing : spacing;
        public LayoutMode CurrentMode => currentMode;

        internal void AddEntry(Entry entry)
        {
            int index = entries.Length;
            Array.Resize(ref entries, index + 1);
            entries[index] = entry;
        }

        private void OnEnable()
        {
            if (layoutBinding == null) layoutBinding = new LayoutModeBinding(ApplyLayoutMode);
            if (layoutBinding.Enable())
            {
                currentMode = layoutBinding.Service.Mode;
            }
            Relayout(snap: true);
        }

        private void OnDisable()
        {
            layoutBinding?.Disable();
        }

        public void ApplyLayoutMode(LayoutMode mode)
        {
            currentMode = mode;
            pendingSnap = true;
            Relayout(snap: true);
        }

        private void LateUpdate()
        {
            Relayout(snap: pendingSnap);
            pendingSnap = false;
        }

        public static bool IsEntryVisible(in Entry e)
        {
            if (e.slot == null || e.content == null || !e.content.activeInHierarchy) return false;
            return e.visibilityGroup == null || e.visibilityGroup.alpha > 0.01f;
        }

        /// <summary>Recomputes target positions; <paramref name="snap"/> jumps instead of sliding.</summary>
        public void Relayout(bool snap)
        {
            if (wasVisible == null || wasVisible.Length != entries.Length) wasVisible = new bool[entries.Length];

            float t = snap ? 1f : 1f - Mathf.Exp(-slideSpeed * Time.unscaledDeltaTime);
            float gap = ActiveSpacing;
            bool bossVisible = entries.Length > 0 && IsEntryVisible(entries[0]);

            if (currentMode == LayoutMode.Landscape)
            {
                float centerCursor = ResolveLandscapeCenterTop(bossVisible);
                float rightCursor = ResolveLandscapeRightTop();

                for (int i = 0; i < entries.Length; i++)
                {
                    bool visible = IsEntryVisible(entries[i]);
                    if (!visible)
                    {
                        wasVisible[i] = false;
                        continue;
                    }

                    RectTransform slot = entries[i].slot;
                    bool snapThis = snap || !wasVisible[i];
                    ref float cursor = ref (entries[i].landscapeChannel == HudStackChannel.RightRail
                        ? ref rightCursor
                        : ref centerCursor);
                    MoveY(slot, cursor, snapThis ? 1f : t);
                    wasVisible[i] = true;
                    cursor -= slot.rect.height + gap;
                }
                return;
            }

            float baseTop = ResolvePortraitBaseTop(bossVisible);
            float portraitCursor = baseTop;
            float followerY = baseTop;

            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].landscapeOnly)
                {
                    wasVisible[i] = false;
                    continue;
                }

                bool visible = IsEntryVisible(entries[i]);
                if (!visible)
                {
                    wasVisible[i] = false;
                    continue;
                }

                RectTransform slot = entries[i].slot;
                // A freshly shown entry appears in place; already visible ones slide to their new slot.
                bool snapThis = snap || !wasVisible[i];
                MoveY(slot, portraitCursor, snapThis ? 1f : t);
                wasVisible[i] = true;

                portraitCursor -= slot.rect.height + gap;
                if (i == 0) followerY = portraitCursor;
            }

            for (int i = 0; i < priorityFollowers.Length; i++)
            {
                if (priorityFollowers[i] != null) MoveY(priorityFollowers[i], followerY, t);
            }
        }

        public float ResolveLandscapeCenterTop(bool bossVisible)
        {
            if (landscapeTimerRef != null && transform is RectTransform hud)
            {
                if (bossVisible)
                {
                    float timerBottom = HudTopBounds.MeasureBottomFromTop(hud, landscapeTimerRef);
                    if (timerBottom > 0f) return -(timerBottom + bossUnderTimerGap);
                }
                else if (bossTrackRef != null && bossTrackContent != null && bossTrackContent.activeInHierarchy)
                {
                    float trackBottom = HudTopBounds.MeasureBottomFromTop(hud, bossTrackRef);
                    if (trackBottom > 0f) return -(trackBottom + dynamicTopGap);
                }
                else
                {
                    float timerBottom = HudTopBounds.MeasureBottomFromTop(hud, landscapeTimerRef);
                    if (timerBottom > 0f) return -(timerBottom + dynamicTopGap);
                }
            }
            return landscapeTopOffset;
        }

        public float ResolveLandscapeRightTop()
        {
            if (landscapeRightTopRef != null && landscapeRightTopRef.gameObject.activeInHierarchy && transform is RectTransform hud)
            {
                float bottom = HudTopBounds.MeasureBottomFromTop(hud, landscapeRightTopRef);
                if (bottom > 0f) return -(bottom + landscapeRightGap);
            }
            return landscapeRightTopOffset;
        }

        public float ResolvePortraitBaseTop(bool bossVisible)
        {
            if (portraitTopBarRefs != null && portraitTopBarRefs.Length > 0 && transform is RectTransform hud)
            {
                float topRowBottom = HudTopBounds.MeasureActiveBottom(hud, portraitTopBarRefs);
                if (topRowBottom > 0f)
                {
                    if (bossVisible) return -(topRowBottom + portraitBossTopGap);
                    if (bossTrackRef != null && bossTrackContent != null && bossTrackContent.activeInHierarchy)
                    {
                        float trackBottom = HudTopBounds.MeasureBottomFromTop(hud, bossTrackRef);
                        if (trackBottom > topRowBottom) topRowBottom = trackBottom;
                    }
                    return -(topRowBottom + dynamicTopGap);
                }
            }
            return topOffset;
        }

        private static void MoveY(RectTransform rt, float targetY, float t)
        {
            Vector2 p = rt.anchoredPosition;
            float y = t >= 1f ? targetY : Mathf.Lerp(p.y, targetY, t);
            if (Mathf.Abs(y - targetY) < 0.5f) y = targetY;
            if (!Mathf.Approximately(p.y, y)) rt.anchoredPosition = new Vector2(p.x, y);
        }

        public void EditorSetup(Entry[] stackEntries, RectTransform[] followers, float top, float gap)
        {
            entries = stackEntries ?? Array.Empty<Entry>();
            priorityFollowers = followers ?? Array.Empty<RectTransform>();
            topOffset = top;
            spacing = gap;
            wasVisible = null;
        }

        public void EditorSetupLandscape(float centerTop, float rightTop, float gap)
        {
            landscapeTopOffset = centerTop;
            landscapeRightTopOffset = rightTop;
            landscapeSpacing = gap;
            wasVisible = null;
        }

        public void EditorSetupTopBand(
            RectTransform[] portraitTopRefs,
            RectTransform landTimer,
            RectTransform track,
            GameObject trackContent,
            RectTransform landRight,
            float topGap = 12f,
            float bossTimerGap = 6f,
            float portraitBossGap = 8f,
            float rightGap = 12f)
        {
            portraitTopBarRefs = portraitTopRefs ?? Array.Empty<RectTransform>();
            landscapeTimerRef = landTimer;
            bossTrackRef = track;
            bossTrackContent = trackContent;
            landscapeRightTopRef = landRight;
            dynamicTopGap = topGap;
            bossUnderTimerGap = bossTimerGap;
            portraitBossTopGap = portraitBossGap;
            landscapeRightGap = rightGap;
            wasVisible = null;
        }
    }
}

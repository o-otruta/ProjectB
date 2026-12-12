using UnityEngine;

namespace ProjectB.UI
{
    /// <summary>
    /// Measures the lower edge of HUD widgets from the top of the safe-area HUD container without allocating.
    /// Shared by <see cref="HudTopStack"/> and <see cref="SecretCompassIndicatorUI"/> so stacked banners and
    /// compass edge arrows stay below whichever top-bar widgets are currently active.
    /// </summary>
    public static class HudTopBounds
    {
        public static float MeasureBottomFromTop(RectTransform hudRoot, RectTransform target)
        {
            if (hudRoot == null || target == null) return 0f;
            Rect r = target.rect;
            Vector3 worldBottom = target.TransformPoint(new Vector3(r.center.x, r.yMin, 0f));
            Vector3 localInHud = hudRoot.InverseTransformPoint(worldBottom);
            return Mathf.Max(0f, hudRoot.rect.yMax - localInHud.y);
        }

        public static float MeasureActiveBottom(RectTransform hudRoot, RectTransform[] targets)
        {
            if (hudRoot == null || targets == null) return 0f;
            float maxBottom = 0f;
            for (int i = 0; i < targets.Length; i++)
            {
                RectTransform target = targets[i];
                if (target == null || !target.gameObject.activeInHierarchy) continue;
                float bottom = MeasureBottomFromTop(hudRoot, target);
                if (bottom > maxBottom) maxBottom = bottom;
            }
            return maxBottom;
        }
    }
}

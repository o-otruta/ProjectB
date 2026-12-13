using ProjectB.Data.Platform;
using UnityEngine;

namespace ProjectB.UI
{
    /// <summary>Fits the portrait detail sheet to its description, up to a fraction of the screen height.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(ResponsiveRect))]
    public sealed class ConstellationDetailSheetLayout : MonoBehaviour
    {
        [SerializeField, Range(0.1f, 1f)] private float maxPortraitHeightFraction = 0.45f;

        private RectTransform sheet;
        private ResponsiveRect responsiveRect;
        private RectTransform canvasRect;

        private void Awake()
        {
            sheet = (RectTransform)transform;
            responsiveRect = GetComponent<ResponsiveRect>();
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas != null) canvasRect = (RectTransform)canvas.rootCanvas.transform;
        }

        public void FitDescription(RectTransform content, RectTransform viewport)
        {
            if (!isActiveAndEnabled || canvasRect == null || responsiveRect.AppliedMode != LayoutMode.Portrait) return;

            // The portrait viewport stretches with the sheet. Its content height includes the text padding.
            float fixedHeight = sheet.rect.height - viewport.rect.height;
            float minHeight = responsiveRect.Portrait.sizeDelta.y;
            float maxHeight = canvasRect.rect.height * maxPortraitHeightFraction;
            float height = Mathf.Min(Mathf.Max(minHeight, fixedHeight + Mathf.Ceil(content.rect.height)), maxHeight);
            if (!Mathf.Approximately(sheet.rect.height, height))
                sheet.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        }
    }
}

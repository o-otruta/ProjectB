using UnityEngine;
using UnityEngine.UI;
using ProjectB.Data.Platform;

namespace ProjectB.UI
{
    /// <summary>
    /// Switches a secondary nav badge (e.g. "can buy" pill or Constellation count) between inline
    /// layout flow in Landscape and floating top-right badge anchoring in Portrait.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class HubBadgeLayout : MonoBehaviour, ILayoutModeConsumer
    {
        [SerializeField] private LayoutElement layoutElement;
        [SerializeField] private RectPreset portraitFloatingPreset;
        [SerializeField, HideInInspector] private LayoutMode appliedMode = LayoutMode.Portrait;

        private RectTransform rectTransform;
        private LayoutModeBinding binding;

        private RectTransform Rect => rectTransform != null ? rectTransform : (rectTransform = (RectTransform)transform);

        private void OnEnable()
        {
            if (binding == null) binding = new LayoutModeBinding(ApplyLayoutMode);
            if (binding.Enable())
            {
                ApplyLayoutMode(binding.Service.Mode);
            }
            else
            {
                ApplyLayoutMode(appliedMode);
            }
        }

        private void OnDisable()
        {
            binding?.Disable();
        }

        public void ApplyLayoutMode(LayoutMode mode)
        {
            appliedMode = mode;
            if (layoutElement == null) layoutElement = GetComponent<LayoutElement>();

            if (mode == LayoutMode.Landscape)
            {
                if (layoutElement != null) layoutElement.ignoreLayout = false;
            }
            else
            {
                if (layoutElement != null) layoutElement.ignoreLayout = true;
                if (portraitFloatingPreset.captured)
                {
                    portraitFloatingPreset.ApplyTo(Rect);
                }
            }

            if (Rect.parent is RectTransform parentRt)
            {
                LayoutRebuilder.MarkLayoutForRebuild(parentRt);
            }
        }

#if UNITY_EDITOR
        public void EditorConfigure(LayoutElement le, RectPreset portraitPreset)
        {
            layoutElement = le;
            portraitPreset.captured = true;
            portraitFloatingPreset = portraitPreset;
            ApplyLayoutMode(appliedMode);
        }
#endif
    }
}

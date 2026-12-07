using TMPro;
using UnityEngine;
using ProjectB.Data.Platform;

namespace ProjectB.UI
{
    /// <summary>Updates a <see cref="TMP_Text"/> alignment between Portrait and Landscape modes.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TMP_Text))]
    public sealed class ResponsiveTextAlignment : MonoBehaviour, ILayoutModeConsumer
    {
        [SerializeField] private TextAlignmentOptions portraitAlignment = TextAlignmentOptions.Center;
        [SerializeField] private TextAlignmentOptions landscapeAlignment = TextAlignmentOptions.MidlineLeft;
        [SerializeField, HideInInspector] private LayoutMode appliedMode = LayoutMode.Portrait;

        private TMP_Text label;
        private LayoutModeBinding binding;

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
            if (label == null) label = GetComponent<TMP_Text>();
            if (label != null)
            {
                label.alignment = mode == LayoutMode.Landscape ? landscapeAlignment : portraitAlignment;
            }
        }

#if UNITY_EDITOR
        public void EditorConfigure(TextAlignmentOptions portrait, TextAlignmentOptions landscape)
        {
            portraitAlignment = portrait;
            landscapeAlignment = landscape;
            ApplyLayoutMode(appliedMode);
        }
#endif
    }
}

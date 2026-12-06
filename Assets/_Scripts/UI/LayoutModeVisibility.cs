using UnityEngine;
using ProjectB.Data.Platform;

namespace ProjectB.UI
{
    /// <summary>
    /// Shows or hides this GameObject depending on <see cref="LayoutMode"/> (Portrait vs Landscape).
    /// Used for orientation-specific backdrop gradient scrims in MainMenu.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LayoutModeVisibility : MonoBehaviour, ILayoutModeConsumer
    {
        [SerializeField] private bool showInPortrait = true;
        [SerializeField] private bool showInLandscape = true;
        [SerializeField, HideInInspector] private LayoutMode appliedMode = LayoutMode.Portrait;

        private LayoutModeBinding binding;

        public bool ShowInPortrait => showInPortrait;
        public bool ShowInLandscape => showInLandscape;

        public void Configure(bool portrait, bool landscape)
        {
            showInPortrait = portrait;
            showInLandscape = landscape;
            ApplyLayoutMode(appliedMode);
        }

        private void OnEnable()
        {
            if (binding == null) binding = new LayoutModeBinding(ApplyLayoutMode);
            if (binding.Enable())
            {
                ApplyLayoutMode(binding.Service.Mode);
            }
        }

        private void OnDestroy()
        {
            binding?.Disable();
        }

        public void ApplyLayoutMode(LayoutMode mode)
        {
            appliedMode = mode;
            bool visible = mode == LayoutMode.Landscape ? showInLandscape : showInPortrait;
            if (gameObject.activeSelf != visible)
            {
                gameObject.SetActive(visible);
            }
        }
    }
}

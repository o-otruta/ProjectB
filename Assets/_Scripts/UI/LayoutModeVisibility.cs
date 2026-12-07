using UnityEngine;
using UnityEngine.UI;
using ProjectB.Data.Platform;

namespace ProjectB.UI
{
    /// <summary>
    /// Shows or hides the graphics of this GameObject (and its children) depending on <see cref="LayoutMode"/>
    /// (Portrait vs Landscape). Used for orientation-specific backdrop gradient scrims in MainMenu.
    /// The GameObject itself always stays active: deactivating it would also stop the layout-mode subscription, so a
    /// scrim saved hidden (scenes are saved in Portrait) could never come back in Landscape.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LayoutModeVisibility : MonoBehaviour, ILayoutModeConsumer
    {
        [SerializeField] private bool showInPortrait = true;
        [SerializeField] private bool showInLandscape = true;
        [SerializeField, HideInInspector] private LayoutMode appliedMode = LayoutMode.Portrait;

        private LayoutModeBinding binding;
        private bool shown = true;

        public bool ShowInPortrait => showInPortrait;
        public bool ShowInLandscape => showInLandscape;
        public bool IsShown => shown;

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
            shown = mode == LayoutMode.Landscape ? showInLandscape : showInPortrait;
            if (!gameObject.activeSelf) gameObject.SetActive(true);

            Graphic[] graphics = GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                if (graphics[i].enabled != shown) graphics[i].enabled = shown;
            }
        }
    }
}

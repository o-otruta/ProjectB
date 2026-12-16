using ProjectB.Core;
using ProjectB.Data.Platform;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// A scroll viewport as tall as its content, up to a maximum per layout mode, so a list grows with what it holds and
    /// scrolls only past the cap (the Game Over RUN STATS body: short in landscape, where the screen is short). Drives the
    /// viewport's <see cref="LayoutElement"/>; the owner calls <see cref="Refit"/> after it changes the content.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(LayoutElement))]
    public sealed class AdaptiveScrollHeight : MonoBehaviour, ILayoutModeConsumer
    {
        [SerializeField] private RectTransform content;
        [SerializeField] private ScrollRect scroll;
        [SerializeField, Min(0f)] private float portraitMaxHeight = 700f;
        [SerializeField, Min(0f)] private float landscapeMaxHeight = 256f;

        private LayoutElement element;
        private LayoutModeBinding binding;
        private LayoutMode mode = LayoutMode.Portrait;

        public float MaxHeight => mode == LayoutMode.Landscape ? landscapeMaxHeight : portraitMaxHeight;

        private void OnEnable()
        {
            if (binding == null) binding = new LayoutModeBinding(ApplyLayoutMode);
            if (binding.Enable()) ApplyLayoutMode(binding.Service.Mode);
        }

        private void OnDisable()
        {
            binding?.Disable();
        }

        public void ApplyLayoutMode(LayoutMode layoutMode)
        {
            mode = layoutMode;
            Refit(false);
        }

        /// <summary>Sizes the viewport to the content, capped by the mode's maximum; optionally scrolls back to the top.</summary>
        public void Refit(bool toTop)
        {
            if (content == null) return;
            if (element == null) element = GetComponent<LayoutElement>();
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            float height = Mathf.Min(LayoutUtility.GetPreferredHeight(content), MaxHeight);
            element.minHeight = height;
            element.preferredHeight = height;
            if (toTop && scroll != null) scroll.verticalNormalizedPosition = 1f;
        }
    }
}

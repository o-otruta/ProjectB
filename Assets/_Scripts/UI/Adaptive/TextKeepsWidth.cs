using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// A label a layout group must not squeeze: reports the width of its text as the minimum width, so when a row is
    /// too narrow its neighbours give way (the reward line ends with an ellipsis) instead of this text running over
    /// them. TextMeshPro reports a minimum width of 0, and a layout group shrinks every child from its preferred width
    /// towards its minimum in the same proportion: the hub hero card drew "Record: 08:42" under the reward icon.
    /// Only the minimum width comes from here; everything else stays with the text and its <see cref="LayoutElement"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TMP_Text))]
    public sealed class TextKeepsWidth : UIBehaviour, ILayoutElement
    {
        private TMP_Text text;

        private TMP_Text Text => text != null ? text : text = GetComponent<TMP_Text>();

        public float minWidth => Text != null ? Text.preferredWidth : -1f;
        public float preferredWidth => -1f;
        public float flexibleWidth => -1f;
        public float minHeight => -1f;
        public float preferredHeight => -1f;
        public float flexibleHeight => -1f;

        /// <summary>Above <see cref="LayoutElement"/> (1) and TextMeshPro (0): the minimum width is this one's.</summary>
        public int layoutPriority => 2;

        public void CalculateLayoutInputHorizontal() { }

        public void CalculateLayoutInputVertical() { }

        protected override void OnEnable()
        {
            base.OnEnable();
            SetDirty();
        }

        protected override void OnDisable()
        {
            SetDirty();
            base.OnDisable();
        }

        private void SetDirty()
        {
            if (transform is RectTransform rect) LayoutRebuilder.MarkLayoutForRebuild(rect);
        }
    }
}

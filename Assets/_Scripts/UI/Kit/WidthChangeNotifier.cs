using System;
using UnityEngine;

namespace ProjectB.UI
{
    /// <summary>
    /// Raises <see cref="WidthChanged"/> once, in the next <c>LateUpdate</c>, after its rect gets a new width (a turn of
    /// the phone, a resized window). Height changes are ignored, so a listener that re-lays out its content and changes
    /// only its height does not call itself again.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WidthChangeNotifier : MonoBehaviour
    {
        private float lastWidth = -1f;
        private bool pending;

        public event Action WidthChanged;

        private void OnRectTransformDimensionsChange()
        {
            float width = ((RectTransform)transform).rect.width;
            if (Mathf.Abs(width - lastWidth) < 0.5f) return;
            lastWidth = width;
            pending = true;
        }

        private void LateUpdate()
        {
            if (!pending) return;
            pending = false;
            WidthChanged?.Invoke();
        }
    }
}

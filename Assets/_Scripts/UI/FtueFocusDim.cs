using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectB.UI
{
    /// <summary>
    /// Onboarding focus step: a light full-screen dim over a host (a stretched screen panel) with one target left bright
    /// above it. A click or tap anywhere off the target skips the step: the dim goes away and <c>onSkip</c> runs.
    /// The target is raised with a nested sorting-override canvas and a raycaster, both removed again on <see cref="Hide"/>.
    /// The dim is the host's last child and ignores its layout. No per-frame work.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FtueFocusDim : MonoBehaviour, IPointerClickHandler
    {
        /// <summary>
        /// Share of the theme overlay alpha: the step dims the screen lightly, it is not a modal.
        /// UI blends in linear space, so alpha reads stronger than it looks on paper: the modal
        /// overlay (0.8) leaves ~48% brightness, this dim (0.64) leaves ~64% (measured at 907x510).
        /// </summary>
        public const float DIM_ALPHA_SCALE = 0.8f;

        private Image dimImage;
        private RectTransform target;
        private Canvas raisedCanvas;
        private GraphicRaycaster raisedRaycaster;
        private bool targetHadCanvas;
        private bool savedOverrideSorting;
        private int savedSortingOrder;
        private Action onSkip;

        public RectTransform Target => target;
        public bool IsVisible => target != null && gameObject.activeSelf;
        public Image DimImage => dimImage;

        /// <summary>Creates the (hidden) dim as the last child of <paramref name="host"/>, stretched over it.</summary>
        public static FtueFocusDim Create(RectTransform host)
        {
            if (host == null) return null;
            var go = new GameObject("FtueFocusDim", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image),
                typeof(LayoutElement), typeof(FtueFocusDim));
            var rect = (RectTransform)go.transform;
            rect.SetParent(host, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            go.GetComponent<LayoutElement>().ignoreLayout = true;

            var dim = go.GetComponent<FtueFocusDim>();
            dim.dimImage = go.GetComponent<Image>();
            dim.dimImage.raycastTarget = true;
            dim.ApplyTheme();
            go.SetActive(false);
            return dim;
        }

        public void ApplyTheme()
        {
            if (dimImage == null) dimImage = GetComponent<Image>();
            UiTheme theme = UiTheme.Current;
            if (dimImage == null || theme == null) return;
            dimImage.sprite = theme.solidSprite;
            dimImage.type = Image.Type.Sliced;
            dimImage.color = UiTheme.WithAlpha(theme.overlay, theme.overlay.a * DIM_ALPHA_SCALE);
        }

        /// <summary>Dims the host, keeps <paramref name="newTarget"/> bright and clickable above the dim.</summary>
        public void Show(RectTransform newTarget, Action skipped)
        {
            if (newTarget == null)
            {
                Hide();
                return;
            }

            if (target != newTarget)
            {
                LowerTarget();
                target = newTarget;
                RaiseTarget();
            }
            onSkip = skipped;
            transform.SetAsLastSibling();
            if (!gameObject.activeSelf) gameObject.SetActive(true);
        }

        /// <summary>Removes the dim and puts the target back into its canvas. Does not call the skip callback.</summary>
        public void Hide()
        {
            onSkip = null;
            LowerTarget();
            target = null;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!IsVisible) return;
            Action skipped = onSkip;
            Hide();
            skipped?.Invoke();
        }

        private void RaiseTarget()
        {
            if (target == null) return;
            Canvas parentCanvas = transform.parent != null ? transform.parent.GetComponentInParent<Canvas>() : null;
            int order = parentCanvas != null ? parentCanvas.sortingOrder : 0;

            targetHadCanvas = target.TryGetComponent(out raisedCanvas);
            if (!targetHadCanvas) raisedCanvas = target.gameObject.AddComponent<Canvas>();
            savedOverrideSorting = raisedCanvas.overrideSorting;
            // A nested canvas without the override reports its parent's order: switch it on to read its own value.
            raisedCanvas.overrideSorting = true;
            savedSortingOrder = raisedCanvas.sortingOrder;
            if (parentCanvas != null) raisedCanvas.sortingLayerID = parentCanvas.sortingLayerID;
            raisedCanvas.sortingOrder = order + 1;

            raisedRaycaster = target.GetComponent<GraphicRaycaster>();
            if (raisedRaycaster == null) raisedRaycaster = target.gameObject.AddComponent<GraphicRaycaster>();
            else raisedRaycaster = null; // not ours: keep it
        }

        private void LowerTarget()
        {
            if (target == null) return;
            if (raisedRaycaster != null) DestroyComponent(raisedRaycaster);
            raisedRaycaster = null;

            if (raisedCanvas != null)
            {
                if (targetHadCanvas)
                {
                    raisedCanvas.sortingOrder = savedSortingOrder;
                    raisedCanvas.overrideSorting = savedOverrideSorting;
                }
                else
                {
                    DestroyComponent(raisedCanvas);
                }
            }
            raisedCanvas = null;
            targetHadCanvas = false;
        }

        private static void DestroyComponent(Component component)
        {
            if (Application.isPlaying) Destroy(component);
            else DestroyImmediate(component);
        }

        private void OnDestroy()
        {
            LowerTarget();
        }
    }
}

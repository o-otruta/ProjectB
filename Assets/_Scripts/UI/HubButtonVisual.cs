using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Data.Platform;

namespace ProjectB.UI
{
    /// <summary>
    /// Theme-driven responsive visual state adapter for hub elements that change shell visibility between
    /// Portrait and Landscape (<c>ConstellationButton</c> ghosting at rest in Landscape).
    /// The currency readout is frameless in both orientations and no longer uses this component.
    /// Zero literal colors — everything reads from <see cref="UiTheme"/>. On a button in the gradient look
    /// (<see cref="GradientButtonSkin"/>) the skin owns the face colour and material: this keeps only the face's alpha and
    /// centres the layout vertically.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HubButtonVisual : MonoBehaviour,
        ILayoutModeConsumer, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        public enum VisualMode
        {
            GhostInLandscape = 0,
            FramelessInPortrait = 1,
            /// <summary>Always a solid face (same as Portrait); only the adaptive layout changes per orientation.</summary>
            Solid = 2
        }

        [Serializable]
        public struct LayoutSettings
        {
            public Vector4 padding; // left, right, top, bottom
            public float spacing;
            public TextAnchor alignment;
        }

        private const float TRANSITION_DURATION = 0.10f;

        [SerializeField] private VisualMode mode = VisualMode.GhostInLandscape;
        [SerializeField] private Image faceImage;
        [SerializeField] private UiColor faceColor = UiColor.SurfaceRaised;
        [SerializeField] private UiSprite surfaceSprite = UiSprite.Button;
        [SerializeField, Range(0f, 1f)] private float activeAlpha = 0.94f;

        [Header("Optional Adaptive Layout")]
        [SerializeField] private HorizontalLayoutGroup layoutGroup;
        [SerializeField] private bool adaptLayoutGroup;
        [SerializeField] private LayoutSettings portraitLayout;
        [SerializeField] private LayoutSettings landscapeLayout;

        [SerializeField, HideInInspector] private LayoutMode appliedMode = LayoutMode.Portrait;

        private LayoutModeBinding binding;
        private InputModeService inputModeService;
        private bool hovered;
        private bool selected;
        private bool transitioning;
        private float transitionElapsed;
        private Color startFace;
        private Color targetFace;

        public LayoutMode AppliedMode => appliedMode;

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
            hovered = false;
            selected = false;
            transitioning = false;
            binding?.Disable();
            ApplyVisualsImmediate();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (mode != VisualMode.GhostInLandscape || ShouldIgnoreHover()) return;
            hovered = true;
            BeginTransition();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (mode != VisualMode.GhostInLandscape) return;
            hovered = false;
            BeginTransition();
        }

        public void OnSelect(BaseEventData eventData)
        {
            if (mode != VisualMode.GhostInLandscape || ShouldIgnoreHover()) return;
            selected = true;
            BeginTransition();
        }

        public void OnDeselect(BaseEventData eventData)
        {
            if (mode != VisualMode.GhostInLandscape) return;
            selected = false;
            BeginTransition();
        }

        private bool ShouldIgnoreHover()
        {
            if (!Application.isPlaying) return true;
            if (inputModeService == null) RootServices.TryResolve(out inputModeService);
            return inputModeService != null && inputModeService.Mode == InputMode.Touch;
        }

        private void Update()
        {
            if (!transitioning) return;

            transitionElapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(transitionElapsed / TRANSITION_DURATION);
            if (faceImage != null)
            {
                Color c = Color.Lerp(startFace, targetFace, t);
                faceImage.color = c;
                SyncMaterialForAlpha(c.a);
            }

            if (t >= 1f)
            {
                transitioning = false;
            }
        }

        public void ApplyLayoutMode(LayoutMode layoutMode)
        {
            appliedMode = layoutMode;
            if (adaptLayoutGroup && layoutGroup != null)
            {
                LayoutSettings ls = layoutMode == LayoutMode.Landscape ? landscapeLayout : portraitLayout;
                RectOffset pad = layoutGroup.padding;
                pad.left = Mathf.RoundToInt(ls.padding.x);
                pad.right = Mathf.RoundToInt(ls.padding.y);
                int top = Mathf.RoundToInt(ls.padding.z);
                int bottom = Mathf.RoundToInt(ls.padding.w);
                if (IsGradient) GradientButtonSkin.CenterVertically(ref top, ref bottom);
                pad.top = top;
                pad.bottom = bottom;
                layoutGroup.spacing = ls.spacing;
                layoutGroup.childAlignment = ls.alignment;
                LayoutRebuilder.MarkLayoutForRebuild((RectTransform)layoutGroup.transform);
            }
            ApplyVisualsImmediate();
        }

        private bool IsGradient => TryGetComponent(out GradientButtonSkin skin) && skin.IsApplied;

        private void BeginTransition()
        {
            targetFace = GetTargetFaceColor();
            if (!Application.isPlaying || appliedMode != LayoutMode.Landscape)
            {
                ApplyVisualsImmediate();
                return;
            }
            startFace = faceImage != null ? faceImage.color : targetFace;
            transitionElapsed = 0f;
            transitioning = true;
        }

        private void ApplyVisualsImmediate()
        {
            transitioning = false;
            Color face = GetTargetFaceColor();
            if (faceImage != null)
            {
                faceImage.color = face;
                SyncMaterialForAlpha(face.a);
            }
        }

        private Color GetTargetFaceColor()
        {
            UiTheme theme = UiTheme.Current;
            Color baseColor = theme != null && !IsGradient ? theme.GetColor(faceColor) : Color.white;

            if (mode == VisualMode.Solid)
            {
                baseColor.a = 1f;
                return baseColor;
            }

            if (mode == VisualMode.FramelessInPortrait)
            {
                baseColor.a = appliedMode == LayoutMode.Landscape ? activeAlpha : 0f;
                return baseColor;
            }

            if (appliedMode == LayoutMode.Landscape)
            {
                bool active = hovered || selected;
                baseColor.a = active ? activeAlpha : 0f;
            }
            else
            {
                baseColor.a = 1f;
            }
            return baseColor;
        }

        private void SyncMaterialForAlpha(float alpha)
        {
            if (faceImage == null) return;
            UiTheme theme = UiTheme.Current;
            if (theme == null) return;
            Material desired = alpha >= 0.85f && !IsGradient ? theme.GetSurfaceMaterial(surfaceSprite) : null;
            if (faceImage.material != desired)
            {
                faceImage.material = desired;
            }
        }

#if UNITY_EDITOR
        public void EditorConfigure(
            Image face,
            VisualMode visualMode,
            UiColor colorToken,
            UiSprite spriteToken,
            float targetAlpha = 0.94f,
            HorizontalLayoutGroup hlg = null,
            LayoutSettings portraitLayoutSettings = default,
            LayoutSettings landscapeLayoutSettings = default,
            bool adaptLayout = false)
        {
            faceImage = face;
            mode = visualMode;
            faceColor = colorToken;
            surfaceSprite = spriteToken;
            activeAlpha = targetAlpha;
            layoutGroup = hlg;
            portraitLayout = portraitLayoutSettings;
            landscapeLayout = landscapeLayoutSettings;
            adaptLayoutGroup = adaptLayout;
            ApplyLayoutMode(appliedMode);
        }
#endif
    }
}

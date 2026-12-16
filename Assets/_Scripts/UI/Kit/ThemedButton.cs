using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using ProjectB.Core;
using ProjectB.Data.Platform;

namespace ProjectB.UI
{
    public enum ButtonSound
    {
        Click = 0,
        Confirm = 1,
        None = 2
    }

    /// <summary>
    /// Toy-like themed button (Sprint 13.1): face tinted by <see cref="ButtonStyle"/> from <see cref="UiTheme"/>,
    /// press-scale 0.94, hover/select scale (Sprint 14.3), click / confirm SFX, disabled state (dimmed face + label)
    /// and an error buzz + shake when a disabled button is tapped (e.g. not enough coins). Works on top of a regular <see cref="Button"/>.
    /// Focus ring follows web <c>:focus-visible</c>: it is drawn only for keyboard / gamepad focus
    /// (<see cref="InputModeService.FocusVisible"/>), never on mouse hover or after a click; colour — <see cref="UiTheme.focusRing"/>.
    /// Look (<see cref="ButtonLook"/>): the gradient look of the author's mockup (16.12.2026) — a
    /// <see cref="GradientButtonSkin"/>, added on the first theme pass — or the toy kit sprite with its 3D lip. A button
    /// left at <see cref="ButtonLook.Default"/> follows <see cref="UiTheme.defaultButtonLook"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Button))]
    public class ThemedButton : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler,
        ISelectHandler, IDeselectHandler, ISubmitHandler
    {
        [SerializeField] private ButtonStyle style = ButtonStyle.Primary;
        [Tooltip("Gradient (author's mockup 16.12.2026) or Toy (3D lip). Default follows UiTheme.defaultButtonLook.")]
        [SerializeField] private ButtonLook look = ButtonLook.Default;
        [Tooltip("Height / label / icon size from UiTheme. Custom keeps the hand-set size.")]
        [SerializeField] private UiButtonSize size = UiButtonSize.Custom;
        [SerializeField] private Image faceImage;
        [SerializeField] private TMP_Text label;
        [SerializeField] private Image icon;
        [SerializeField] private ButtonSound sound = ButtonSound.Click;
        [SerializeField] private bool errorFeedbackWhenDisabled = true;
        [SerializeField] private bool tintIcon = true;
        [SerializeField] private bool keepCustomSprite;
        [SerializeField, Range(1f, 1.15f)] private float hoverScale = 1.04f;
        [SerializeField] private Image focusRingImage;
        [SerializeField] private bool showFocusRing = true;

        private Button button;
        private GradientButtonSkin gradientSkin;
        private RectTransform rectTransform;
        private InputModeService inputModeService;
        private InputConfig inputConfig;
        private bool lastInteractable = true;
        private bool pressed;
        private bool hovered;
        private bool selected;
        private Vector3 restScale = Vector3.one;
        private bool clickSubscribed;
        private bool validClickPending;
        private int validClickFrame = -1;
        private System.Action<bool> focusVisibleHandler;
        private InputModeService focusVisibleSource;

        public ButtonStyle Style => style;
        public ButtonLook Look => look;
        /// <summary>True while the face is drawn in the gradient look.</summary>
        public bool IsGradient => (gradientSkin != null || TryGetComponent(out gradientSkin)) && gradientSkin.IsApplied;
        public UiButtonSize Size => size;
        public Button Button => button != null ? button : (button = GetComponent<Button>());
        public TMP_Text Label => label;
        public Image Face => faceImage;
        public Image Icon => icon;
        public bool IsHovered => hovered;
        public bool IsSelected => selected;
        public bool LastClickTriggeredError { get; private set; }

        public void SetSound(ButtonSound newSound) => sound = newSound;

        private float EffectiveHoverScale => inputConfig != null ? inputConfig.buttonHoverScale : hoverScale;

        private void Awake()
        {
            button = GetComponent<Button>();
            rectTransform = transform as RectTransform;
            if (faceImage == null) faceImage = button.targetGraphic as Image;
            restScale = transform.localScale == Vector3.zero ? Vector3.one : transform.localScale;
            SubscribeClick();
            ApplyTheme(UiTheme.Current);
        }

        private void OnEnable()
        {
            SubscribeClick();
            if (Application.isPlaying)
            {
                if (inputModeService == null) RootServices.TryResolve(out inputModeService);
                if (inputConfig == null) RootServices.TryResolve(out inputConfig);
                SubscribeFocusVisible();
            }
            lastInteractable = Button.interactable;
            ApplyInteractableVisuals(lastInteractable);
        }

        private void OnDisable()
        {
            UnsubscribeFocusVisible();
            pressed = false;
            hovered = false;
            selected = false;
            transform.localScale = restScale;
            UpdateFocusRingVisual();
        }

        private void OnDestroy()
        {
            UnsubscribeClick();
        }

        private bool FocusVisible => inputModeService != null && inputModeService.FocusVisible;

        /// <summary>Explicit input-mode source (tests / buttons created outside the DI graph).</summary>
        public void BindInputMode(InputModeService service)
        {
            UnsubscribeFocusVisible();
            inputModeService = service;
            if (isActiveAndEnabled) SubscribeFocusVisible();
            UpdateFocusRingVisual();
            if (!pressed) ApplyHoverOrRestScale();
        }

        private void SubscribeFocusVisible()
        {
            if (inputModeService == null || focusVisibleSource == inputModeService) return;
            UnsubscribeFocusVisible();
            if (focusVisibleHandler == null) focusVisibleHandler = HandleFocusVisibleChanged;
            inputModeService.FocusVisibleChanged += focusVisibleHandler;
            focusVisibleSource = inputModeService;
        }

        private void UnsubscribeFocusVisible()
        {
            if (focusVisibleSource == null) return;
            focusVisibleSource.FocusVisibleChanged -= focusVisibleHandler;
            focusVisibleSource = null;
        }

        private void HandleFocusVisibleChanged(bool visible)
        {
            if (!selected) return;
            UpdateFocusRingVisual();
            if (!pressed) ApplyHoverOrRestScale();
        }

        private void SubscribeClick()
        {
            if (clickSubscribed) return;
            if (button == null) button = GetComponent<Button>();
            if (button == null) return;
            button.onClick.AddListener(HandleButtonClick);
            clickSubscribed = true;
        }

        private void UnsubscribeClick()
        {
            if (!clickSubscribed || button == null) return;
            button.onClick.RemoveListener(HandleButtonClick);
            clickSubscribed = false;
        }

        private void HandleButtonClick()
        {
            if (!enabled) return;
            validClickPending = true;
            validClickFrame = Time.frameCount;
        }

        private void LateUpdate()
        {
            bool interactable = button.interactable;
            if (interactable != lastInteractable)
            {
                lastInteractable = interactable;
                ApplyInteractableVisuals(interactable);
            }
        }

        public void SetStyle(ButtonStyle newStyle)
        {
            style = newStyle;
            ApplyTheme(UiTheme.Current);
        }

        /// <summary>Own look of this button; <see cref="ButtonLook.Default"/> follows the theme.</summary>
        public void SetLook(ButtonLook newLook)
        {
            look = newLook;
            ApplyTheme(UiTheme.Current);
        }

        /// <summary>Runtime icon binding (buttons built in code); the icon is tinted with the label colour.</summary>
        public void SetIcon(Image iconImage)
        {
            icon = iconImage;
            ApplyTheme(UiTheme.Current);
        }

        public void SetSize(UiButtonSize newSize)
        {
            size = newSize;
            ApplyTheme(UiTheme.Current);
        }

        /// <summary>
        /// Applies the <see cref="UiButtonSize"/> token: height (through the LayoutElement when the button sits in a
        /// layout group, else the RectTransform), label size (auto-sized labels get it as their maximum) and icon size.
        /// </summary>
        private void ApplySize(UiTheme theme)
        {
            if (size == UiButtonSize.Custom) return;
            ButtonSizeSpec spec = theme.GetButtonSize(size);
            if (spec.height <= 0f) return;

            if (TryGetComponent(out LayoutElement le))
            {
                if (!Mathf.Approximately(le.preferredHeight, spec.height)) le.preferredHeight = spec.height;
                if (le.minHeight > 0f && !Mathf.Approximately(le.minHeight, spec.height)) le.minHeight = spec.height;
            }
            else if (rectTransform != null || (rectTransform = transform as RectTransform) != null)
            {
                bool stretchedY = !Mathf.Approximately(rectTransform.anchorMin.y, rectTransform.anchorMax.y);
                if (!stretchedY && !Mathf.Approximately(rectTransform.sizeDelta.y, spec.height))
                {
                    rectTransform.sizeDelta = new Vector2(rectTransform.sizeDelta.x, spec.height);
                }
            }

            if (label != null && spec.labelSize > 0f)
            {
                if (label.TryGetComponent(out ThemedText themedLabel))
                {
                    themedLabel.SetFontSize(spec.labelSize);
                }
                else if (label.enableAutoSizing)
                {
                    label.fontSizeMax = spec.labelSize;
                }
                else
                {
                    label.fontSize = spec.labelSize;
                }
            }

            if (icon != null && spec.iconSize > 0f)
            {
                if (icon.TryGetComponent(out LayoutElement iconLe))
                {
                    iconLe.preferredWidth = spec.iconSize;
                    iconLe.preferredHeight = spec.iconSize;
                }
                ((RectTransform)icon.transform).sizeDelta = new Vector2(spec.iconSize, spec.iconSize);
            }
        }

        /// <summary>Re-tints face / label / icon from the theme (editor applier and runtime).</summary>
        public void ApplyTheme(UiTheme theme)
        {
            if (theme == null) return;
            if (button == null) button = GetComponent<Button>();
            if (faceImage == null && button != null) faceImage = button.targetGraphic as Image;

            ApplySize(theme);

            ButtonStyleColors colors = theme.GetButtonStyle(style);
            UiColor labelToken = colors.label;
            bool skinned = ApplyLook(theme, ref labelToken);
            if (faceImage != null && !skinned)
            {
                faceImage.color = theme.GetColor(colors.face);
                if (!keepCustomSprite)
                {
                    Sprite faceSprite = style == ButtonStyle.Icon ? theme.circleSprite : theme.buttonSprite;
                    if (faceSprite != null)
                    {
                        faceImage.sprite = faceSprite;
                        faceImage.type = faceSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
                    }
                }
                Material surfaceMat = theme.GetSurfaceMaterial(faceImage.sprite);
                if (surfaceMat != null)
                {
                    faceImage.material = surfaceMat;
                }
            }

            Color labelColor = theme.GetColor(labelToken);
            if (label != null)
            {
                if (label.TryGetComponent(out ThemedText themedLabel))
                {
                    themedLabel.ApplyTheme(theme);
                }
                if (theme.bodyBoldFont != null && label.font != theme.bodyBoldFont)
                {
                    label.font = theme.bodyBoldFont;
                }
                Material flatMat = (theme.heavyFlatMaterial != null && theme.bodyBoldFont != null)
                    ? theme.heavyFlatMaterial
                    : (label.font != null ? label.font.material : null);
                if (flatMat != null && label.fontSharedMaterial != flatMat)
                {
                    label.fontSharedMaterial = flatMat;
                }
                label.color = labelColor;
            }
            if (icon != null && tintIcon) icon.color = labelColor;

            if (button != null)
            {
                button.transition = Selectable.Transition.ColorTint;
                button.colors = theme.GetInteractionColors(button.colors);
                if (faceImage != null) button.targetGraphic = faceImage;
            }

            ApplyInteractableVisuals(button == null || button.interactable);
        }

        /// <summary>Gradient look through the skin (added here on first use); the toy look restores what the skin changed.</summary>
        private bool ApplyLook(UiTheme theme, ref UiColor labelToken)
        {
            if (gradientSkin == null) TryGetComponent(out gradientSkin);
            if (theme.ResolveButtonLook(look) == ButtonLook.Gradient && faceImage != null)
            {
                if (gradientSkin == null) gradientSkin = gameObject.AddComponent<GradientButtonSkin>();
                if (gradientSkin.Apply(theme, style, faceImage, keepCustomSprite, out UiColor gradientLabel))
                {
                    labelToken = gradientLabel;
                    return true;
                }
                return false;
            }
            if (gradientSkin != null) gradientSkin.Restore(faceImage);
            return false;
        }

        private void ApplyInteractableVisuals(bool interactable)
        {
            if (gradientSkin != null) gradientSkin.SetInteractable(interactable);
            if (label != null)
            {
                Color c = label.color;
                c.a = interactable ? 1f : 0.78f;
                label.color = c;
            }
            if (icon != null)
            {
                Color c = icon.color;
                c.a = interactable ? 1f : 0.55f;
                icon.color = c;
            }
            if (!interactable)
            {
                hovered = false;
                selected = false;
                pressed = false;
                transform.localScale = restScale;
                UpdateFocusRingVisual();
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!Button.interactable) return;
            if (inputModeService != null && inputModeService.Mode == InputMode.Touch) return;
            hovered = true;
            UpdateFocusRingVisual();
            if (!pressed) ApplyHoverOrRestScale();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!Button.interactable)
            {
                validClickPending = false;
                return;
            }
            pressed = true;
            float s = UiTheme.Current.pressScale;
            UiTween.KillScale(transform);
            UiTween.Scale(transform, transform.localScale, restScale * s, UiTheme.Current.durationFast * 0.6f, 0f, UiEase.OutCubic);
            if (!Application.isPlaying) transform.localScale = restScale * s;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            Release();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            UpdateFocusRingVisual();
            if (pressed) Release();
            else ApplyHoverOrRestScale();
        }

        public void OnSelect(BaseEventData eventData)
        {
            if (!Button.interactable) return;
            if (inputModeService != null && inputModeService.Mode == InputMode.Touch) return;
            selected = true;
            UpdateFocusRingVisual();
            if (!pressed) ApplyHoverOrRestScale();
        }

        public void OnDeselect(BaseEventData eventData)
        {
            selected = false;
            UpdateFocusRingVisual();
            if (!pressed) ApplyHoverOrRestScale();
        }

        public bool IsFocusRingVisible => focusRingImage != null && focusRingImage.gameObject.activeSelf;

        private void UpdateFocusRingVisual()
        {
            bool visible = showFocusRing && Button != null && Button.interactable && selected && FocusVisible;
            if (!visible)
            {
                if (focusRingImage != null && focusRingImage.gameObject.activeSelf)
                {
                    focusRingImage.gameObject.SetActive(false);
                }
                return;
            }

            if (!EnsureFocusRingVisual()) return;
            UiTheme theme = UiTheme.Current;
            focusRingImage.color = theme != null ? theme.focusRing : Color.white;
            if (!focusRingImage.gameObject.activeSelf)
            {
                focusRingImage.gameObject.SetActive(true);
            }
            focusRingImage.transform.SetAsLastSibling();
        }

        private bool EnsureFocusRingVisual()
        {
            if (focusRingImage != null) return true;
            if (!Application.isPlaying) return false;

            var ringGo = new GameObject("FocusRing", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            ringGo.transform.SetParent(transform, false);
            var rt = (RectTransform)ringGo.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(-6f, -6f);
            rt.offsetMax = new Vector2(6f, 6f);

            var le = ringGo.GetComponent<LayoutElement>();
            le.ignoreLayout = true;

            focusRingImage = ringGo.GetComponent<Image>();
            focusRingImage.raycastTarget = false;

            UiTheme theme = UiTheme.Current;
            bool isCircle = style == ButtonStyle.Icon && !keepCustomSprite
                && (faceImage == null || faceImage.sprite == null || (theme != null
                    && (faceImage.sprite == theme.circleSprite || faceImage.sprite == theme.gradientButtonCircleFaceSprite)));
            Sprite ringSprite = theme != null
                ? (isCircle ? (theme.ringThinSprite ?? theme.outlineSprite) : (theme.outlineSprite ?? theme.ringThinSprite))
                : null;
            if (ringSprite != null)
            {
                focusRingImage.sprite = ringSprite;
                focusRingImage.type = ringSprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            }

            ringGo.SetActive(false);
            return true;
        }

        /// <summary>Hover lift: mouse hover, or keyboard / gamepad focus (a clicked button does not stay lifted).</summary>
        private bool IsLifted => hovered || (selected && FocusVisible);

        private void ApplyHoverOrRestScale()
        {
            Vector3 target = IsLifted ? restScale * EffectiveHoverScale : restScale;
            if (Application.isPlaying)
            {
                UiTween.KillScale(transform);
                UiTween.Scale(transform, transform.localScale, target, UiTheme.Current.durationFast, 0f, UiEase.OutCubic);
            }
            else
            {
                transform.localScale = target;
            }
        }

        private void Release()
        {
            if (!pressed) return;
            pressed = false;
            Vector3 target = IsLifted ? restScale * EffectiveHoverScale : restScale;
            if (Application.isPlaying)
            {
                UiTween.Scale(transform, transform.localScale, target, UiTheme.Current.durationNormal, 0f, UiEase.OutBack);
            }
            else
            {
                transform.localScale = target;
            }
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
            PlayClickFeedback();
        }

        public void OnSubmit(BaseEventData eventData)
        {
            PlayClickFeedback();
        }

        private void PlayClickFeedback()
        {
            bool wasValidClick = validClickPending && (!Application.isPlaying || validClickFrame == Time.frameCount);
            validClickPending = false;

            if (!wasValidClick && !Button.interactable)
            {
                LastClickTriggeredError = errorFeedbackWhenDisabled;
                if (errorFeedbackWhenDisabled)
                {
                    UiAudio.Error();
                    UiTween.Shake(rectTransform);
                }
                return;
            }

            LastClickTriggeredError = false;
            switch (sound)
            {
                case ButtonSound.Click: UiAudio.Click(); break;
                case ButtonSound.Confirm: UiAudio.Confirm(); break;
            }
        }

#if UNITY_EDITOR
        public void EditorSetup(
            ButtonStyle newStyle, Image face, TMP_Text text, Image iconImage,
            ButtonSound buttonSound = ButtonSound.Click, bool customSprite = false,
            Image focusRing = null, bool shouldTintIcon = true,
            float customHoverScale = -1f, bool enableFocusRing = true, ButtonLook? buttonLook = null)
        {
            if (buttonLook.HasValue) look = buttonLook.Value;
            keepCustomSprite = customSprite;
            tintIcon = shouldTintIcon;
            showFocusRing = enableFocusRing;
            if (focusRing != null) focusRingImage = focusRing;
            if (customHoverScale > 0f) hoverScale = customHoverScale;
            style = newStyle;
            faceImage = face;
            label = text;
            icon = iconImage;
            sound = buttonSound;
            ApplyTheme(UiTheme.Current);
        }
#endif
    }
}

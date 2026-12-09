using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using VContainer;
using ProjectB.Core;
using ProjectB.Data.Platform;

namespace ProjectB.UI
{
    /// <summary>
    /// Floating touch joystick. Its zone (an <see cref="InvisibleRaycastTarget"/> on this object) covers the whole
    /// screen under the HUD (21.14); HUD buttons drawn above it take their taps first. Outside Touch mode the zone
    /// stops catching raycasts, so mouse clicks reach the arena (mouse-hold movement) and the EventSystem does not
    /// report the pointer as over UI. The CanvasGroup on this object belongs to <see cref="HudVisibilityController"/>
    /// (modal fade), so the joystick switches only its own raycast target.
    /// </summary>
    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        [Header("Components")]
        [SerializeField] private RectTransform background;
        [SerializeField] private RectTransform handle;

        [Header("Limit & Sensitivity Settings")]
        [Tooltip("Автоматически рассчитывать лимит хода ручки из радиуса фона (background.rect.width * 0.5f).")]
        [SerializeField] private bool autoHandleLimit = true;

        [Tooltip("Базовый лимит хода ручки (в единицах Canvas/пикселях). Используется при выключенном autoHandleLimit или отсутствии background.")]
        [SerializeField] private float handleLimit = 100f;

        [Tooltip("Коэффициент максимального отклонения ручки (1.0 = до края подложки).")]
        [Range(0.1f, 2.0f)]
        [SerializeField] private float handleRange = 1.0f;

        [Tooltip("Мертвая зона джойстика (0..0.5), в пределах которой Direction равен нулю.")]
        [Range(0f, 0.5f)]
        [SerializeField] private float deadZone = 0f;

        [Tooltip("Учитывать DPI экрана для нормализации физической чувствительности (если Canvas не масштабируется).")]
        [SerializeField] private bool normalizeWithDpi = false;

        [Tooltip("Базовый DPI экрана для нормализации (160 DPI — baseline Android mdpi).")]
        [SerializeField] private float referenceDpi = 160f;

        [Header("Behavior")]
        [SerializeField] private bool isFloating = true;

        private Canvas parentCanvas;
        private Graphic raycastGraphic;
        private InputModeService inputModeService;
        private LayoutModeService layoutModeService;
        private InputConfig inputConfig;
        private Action<InputMode> cachedInputModeHandler;
        private Action<LayoutMode> cachedLayoutModeHandler;

        public Vector2 Direction { get; private set; }
        public bool IsFloating => isFloating || (layoutModeService != null && layoutModeService.IsLandscape && (inputConfig == null || inputConfig.floatingJoystickInLandscape));
        public bool IsVisibleForTouch => inputModeService == null || inputModeService.Mode == InputMode.Touch;

        [Inject]
        public void Construct(
            InputModeService inputModeService = null,
            LayoutModeService layoutModeService = null,
            InputConfig inputConfig = null)
        {
            BindServices(inputModeService, layoutModeService, inputConfig);
        }

        public void BindServices(
            InputModeService inputMode,
            LayoutModeService layoutMode = null,
            InputConfig config = null)
        {
            UnsubscribeServices();
            inputModeService = inputMode;
            layoutModeService = layoutMode;
            if (config != null) inputConfig = config;
            if (isActiveAndEnabled) SubscribeServices();
            ApplyVisibilityAndMode();
        }

        private float VisualHandleLimit
        {
            get
            {
                float limit = handleLimit;
                if (autoHandleLimit && background != null)
                {
                    float bgRadius = Mathf.Min(background.rect.width, background.rect.height) * 0.5f;
                    if (bgRadius <= 0f)
                    {
                        bgRadius = Mathf.Min(Mathf.Abs(background.sizeDelta.x), Mathf.Abs(background.sizeDelta.y)) * 0.5f;
                    }

                    if (bgRadius > 0f)
                    {
                        limit = bgRadius;
                    }
                }

                return Mathf.Max(limit * handleRange, 1f);
            }
        }

        /// <summary>
        /// Текущий эффективный лимит хода ручки с учетом радиуса фона, коэффициента диапазона и DPI.
        /// </summary>
        public float CurrentHandleLimit
        {
            get
            {
                float limit = VisualHandleLimit;

                if (normalizeWithDpi && Screen.dpi > 0f)
                {
                    Canvas canvas = GetCanvas();
                    float canvasScale = canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
                    float dpiScale = Screen.dpi / Mathf.Max(referenceDpi, 1f);
                    limit *= (dpiScale / canvasScale);
                }

                return Mathf.Max(limit, 1f);
            }
        }

        private void Awake()
        {
            parentCanvas = GetComponentInParent<Canvas>();
            raycastGraphic = GetComponent<Graphic>();
        }

        private void OnEnable()
        {
            if (Application.isPlaying)
            {
                if (inputModeService == null) RootServices.TryResolve(out inputModeService);
                if (layoutModeService == null) RootServices.TryResolve(out layoutModeService);
                if (inputConfig == null) RootServices.TryResolve(out inputConfig);
            }
            SubscribeServices();
            ApplyVisibilityAndMode();
        }

        private Canvas GetCanvas()
        {
            if (parentCanvas == null)
            {
                parentCanvas = GetComponentInParent<Canvas>();
            }
            return parentCanvas;
        }

        private void Start()
        {
            ApplyVisibilityAndMode();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!IsVisibleForTouch) return;

            if (IsFloating && background != null)
            {
                background.gameObject.SetActive(true);
                
                // Position the background exactly at the touch position
                RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    GetComponent<RectTransform>(), 
                    eventData.position, 
                    eventData.pressEventCamera, 
                    out Vector2 localPoint);
                    
                background.localPosition = localPoint;
            }
            
            OnDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!IsVisibleForTouch) return;
            if (background == null || handle == null) return;

            // Преобразуем координаты экрана в локальные координаты фона джойстика
            RectTransformUtility.ScreenPointToLocalPointInRectangle(background, eventData.position, eventData.pressEventCamera, out Vector2 position);
            
            float limit = CurrentHandleLimit;

            // Нормализованное отклонение (1 = край подложки)
            Vector2 rawInput = position / limit;
            Vector2 analog = ResolveAnalog(rawInput, deadZone);

            bool fullSpeed = inputConfig == null || inputConfig.joystickAlwaysFullSpeed;
            float minDeflection = inputConfig != null ? inputConfig.joystickMinDeflection : 0.12f;
            Direction = ResolveDirection(rawInput, deadZone, fullSpeed, minDeflection);

            // Ручка следует за пальцем (аналогово) строго в пределах визуального радиуса подложки
            handle.anchoredPosition = analog * VisualHandleLimit;
        }

        /// <summary>Analog stick value: radial deadzone rescale, clamped to the unit circle.</summary>
        public static Vector2 ResolveAnalog(Vector2 rawInput, float deadZone)
        {
            float magnitude = rawInput.magnitude;
            if (magnitude <= deadZone || magnitude <= 1e-5f) return Vector2.zero;
            if (magnitude > 1f) return rawInput / magnitude;
            if (deadZone <= 0f) return rawInput;
            return rawInput * ((magnitude - deadZone) / ((1f - deadZone) * magnitude));
        }

        /// <summary>
        /// Movement direction fed to the hero. With <paramref name="fullSpeed"/> any deflection beyond
        /// max(<paramref name="deadZone"/>, <paramref name="minDeflection"/>) yields a unit vector, so the hero always runs.
        /// </summary>
        public static Vector2 ResolveDirection(Vector2 rawInput, float deadZone, bool fullSpeed, float minDeflection)
        {
            if (!fullSpeed) return ResolveAnalog(rawInput, deadZone);

            float threshold = Mathf.Max(deadZone, minDeflection);
            float magnitude = rawInput.magnitude;
            if (magnitude <= threshold || magnitude <= 1e-5f) return Vector2.zero;
            return rawInput / magnitude;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            ResetJoystick();
        }

        private void OnDisable()
        {
            UnsubscribeServices();
            ResetJoystick();
        }

        private void SubscribeServices()
        {
            if (inputModeService != null)
            {
                cachedInputModeHandler ??= HandleInputModeChanged;
                inputModeService.InputModeChanged -= cachedInputModeHandler;
                inputModeService.InputModeChanged += cachedInputModeHandler;
            }
            if (layoutModeService != null)
            {
                cachedLayoutModeHandler ??= HandleLayoutModeChanged;
                layoutModeService.LayoutModeChanged -= cachedLayoutModeHandler;
                layoutModeService.LayoutModeChanged += cachedLayoutModeHandler;
            }
        }

        private void UnsubscribeServices()
        {
            if (inputModeService != null && cachedInputModeHandler != null)
            {
                inputModeService.InputModeChanged -= cachedInputModeHandler;
            }
            if (layoutModeService != null && cachedLayoutModeHandler != null)
            {
                layoutModeService.LayoutModeChanged -= cachedLayoutModeHandler;
            }
        }

        private void HandleInputModeChanged(InputMode _)
        {
            ApplyVisibilityAndMode();
        }

        private void HandleLayoutModeChanged(LayoutMode _)
        {
            ApplyVisibilityAndMode();
        }

        public void ApplyVisibilityAndMode()
        {
            bool visible = IsVisibleForTouch;
            if (!visible)
            {
                ResetJoystick();
            }

            if (raycastGraphic == null) raycastGraphic = GetComponent<Graphic>();
            if (raycastGraphic != null) raycastGraphic.raycastTarget = visible;

            if (background != null)
            {
                if (!visible || IsFloating)
                {
                    background.gameObject.SetActive(false);
                }
                else
                {
                    background.gameObject.SetActive(true);
                }
            }
        }

        public void ResetJoystick()
        {
            Direction = Vector2.zero;
            
            if (handle != null)
            {
                handle.anchoredPosition = Vector2.zero;
            }

            if ((IsFloating || !IsVisibleForTouch) && background != null)
            {
                background.gameObject.SetActive(false);
            }
        }
    }
}

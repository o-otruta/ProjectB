using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Data.Platform;

namespace ProjectB.UI
{
    /// <summary>
    /// Shared lightweight pill tooltip shown when hovering or focusing an icon-only button on desktop/mouse.
    /// Automatically hidden on <see cref="InputMode.Touch"/> and clamped inside the root Canvas rect.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MenuHoverTooltip : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        private static readonly Color BackgroundColor = new Color(11f / 255f, 15f / 255f, 26f / 255f, 0.94f);
        private static readonly Color BorderColor = new Color(58f / 255f, 70f / 255f, 133f / 255f, 1f);
        private static readonly Color TextColor = new Color(238f / 255f, 241f / 255f, 255f / 255f, 1f);

        private static RectTransform sharedRoot;
        private static RectTransform sharedCanvasRect;
        private static TMP_Text sharedLabel;
        private static MenuHoverTooltip activeOwner;

        [SerializeField] private string localizationKey;
        [SerializeField] private string fallbackText;
        [SerializeField] private Vector2 offset = new Vector2(0f, 14f);

        private InputModeService inputModeService;
        private LocalizationService localization;

        public string LocalizationKey => localizationKey;
        public static bool IsTooltipVisible => sharedRoot != null && sharedRoot.gameObject.activeSelf;

        public void Configure(string locKey, string fallback, Vector2 tooltipOffset = default)
        {
            localizationKey = locKey;
            fallbackText = fallback;
            if (tooltipOffset != default) offset = tooltipOffset;
        }

        public void OnPointerEnter(PointerEventData eventData) => Show();
        public void OnPointerExit(PointerEventData eventData) => HideIfOwner();
        public void OnSelect(BaseEventData eventData) => Show();
        public void OnDeselect(BaseEventData eventData) => HideIfOwner();

        private void OnDisable()
        {
            HideIfOwner();
        }

        private void OnDestroy()
        {
            HideIfOwner();
            if (activeOwner == this) activeOwner = null;
        }

        public void Show()
        {
            if (!Application.isPlaying) return;
            if (inputModeService == null) RootServices.TryResolve(out inputModeService);
            if (inputModeService != null && inputModeService.Mode == InputMode.Touch) return;

            if (localization == null) RootServices.TryResolve(out localization);
            string text = !string.IsNullOrEmpty(localizationKey)
                ? Loc.Get(localizationKey, fallbackText)
                : fallbackText;
            if (string.IsNullOrEmpty(text)) return;

            if (!EnsureSharedVisuals()) return;

            activeOwner = this;
            sharedLabel.text = text;
            sharedLabel.ForceMeshUpdate();

            float prefW = Mathf.Clamp(sharedLabel.preferredWidth + 32f, 140f, 420f);
            float prefH = Mathf.Max(54f, sharedLabel.preferredHeight + 20f);
            sharedRoot.sizeDelta = new Vector2(prefW, prefH);
            sharedRoot.gameObject.SetActive(true);
            sharedRoot.SetAsLastSibling();

            PositionAboveTarget(prefW, prefH);
        }

        private void HideIfOwner()
        {
            if (activeOwner == this && sharedRoot != null)
            {
                sharedRoot.gameObject.SetActive(false);
                activeOwner = null;
            }
        }

        private bool EnsureSharedVisuals()
        {
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return false;
            Canvas rootCanvas = canvas.rootCanvas;
            RectTransform canvasRt = rootCanvas.transform as RectTransform;
            if (canvasRt == null) return false;

            if (sharedRoot != null && sharedCanvasRect == canvasRt)
            {
                return true;
            }

            if (sharedRoot != null)
            {
                Destroy(sharedRoot.gameObject);
            }

            sharedCanvasRect = canvasRt;

            var rootGo = new GameObject("MenuHoverTooltip", typeof(RectTransform), typeof(Image), typeof(Outline));
            rootGo.transform.SetParent(canvasRt, false);
            sharedRoot = (RectTransform)rootGo.transform;
            sharedRoot.anchorMin = new Vector2(0.5f, 0.5f);
            sharedRoot.anchorMax = new Vector2(0.5f, 0.5f);
            sharedRoot.pivot = new Vector2(0.5f, 0f);

            var bg = rootGo.GetComponent<Image>();
            bg.color = BackgroundColor;
            bg.raycastTarget = false;
            UiTheme theme = UiTheme.Current;
            if (theme != null && theme.pillSprite != null)
            {
                bg.sprite = theme.pillSprite;
                bg.type = Image.Type.Sliced;
            }

            var outline = rootGo.GetComponent<Outline>();
            outline.effectColor = BorderColor;
            outline.effectDistance = new Vector2(2f, -2f);

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(sharedRoot, false);
            var labelRt = (RectTransform)labelGo.transform;
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = new Vector2(14f, 6f);
            labelRt.offsetMax = new Vector2(-14f, -6f);

            sharedLabel = labelGo.GetComponent<TextMeshProUGUI>();
            sharedLabel.color = TextColor;
            sharedLabel.fontSize = 30f; // >= 12.5 px at 800x450
            sharedLabel.alignment = TextAlignmentOptions.Center;
            sharedLabel.textWrappingMode = TextWrappingModes.NoWrap;
            sharedLabel.raycastTarget = false;
            if (theme != null && theme.bodyBoldFont != null)
            {
                sharedLabel.font = theme.bodyBoldFont;
            }

            sharedRoot.gameObject.SetActive(false);
            return true;
        }

        private void PositionAboveTarget(float width, float height)
        {
            if (sharedCanvasRect == null || !(transform is RectTransform targetRt)) return;

            Vector3[] corners = new Vector3[4];
            targetRt.GetWorldCorners(corners);
            Vector3 topCenterWorld = (corners[1] + corners[2]) * 0.5f;
            Vector2 localPoint = sharedCanvasRect.InverseTransformPoint(topCenterWorld);
            localPoint += offset;

            Rect bounds = sharedCanvasRect.rect;
            float margin = 12f;
            float minX = bounds.xMin + width * 0.5f + margin;
            float maxX = bounds.xMax - width * 0.5f - margin;
            float minY = bounds.yMin + margin;
            float maxY = bounds.yMax - height - margin;

            localPoint.x = Mathf.Clamp(localPoint.x, minX, Mathf.Max(minX, maxX));
            localPoint.y = Mathf.Clamp(localPoint.y, minY, Mathf.Max(minY, maxY));
            sharedRoot.anchoredPosition = localPoint;
        }
    }
}

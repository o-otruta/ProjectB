using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Data.Platform;
using ProjectB.Meta;
using VContainer;
using TMPro;

namespace ProjectB.UI
{
    public class AchievementPopupUI : MonoBehaviour, ILayoutModeConsumer
    {
        [SerializeField] private GameObject popupPanel;
        [SerializeField] private Image iconImage;
        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI subtitleText;
        [SerializeField] private float displayDuration = 3f;
        [SerializeField, Min(0.5f)] private float queuedDisplayDuration = 1.85f;
        [SerializeField] private float delayBetweenPopups = 0.25f;
        [Tooltip("In Gameplay, switches to a compact right-rail toast sliding from the right in Landscape. Keep false in MainMenu.")]
        [SerializeField] private bool compactInLandscape;

        private AchievementManager achievementManager;
        private readonly Queue<AchievementData> popupQueue = new Queue<AchievementData>();
        private Coroutine displayCoroutine;
        private WaitForSecondsRealtime displayWait;
        private WaitForSecondsRealtime queuedDisplayWait;
        private WaitForSecondsRealtime betweenWait;
        private LayoutMode currentLayoutMode = LayoutMode.Portrait;
        private LayoutModeBinding layoutBinding;

        private HorizontalLayoutGroup layoutGroup;
        private ScreenTransition screenTransition;
        private Image panelBackground;
        private LayoutElement iconLayoutElement;
        private bool cachedPortraitDefaults;
        private int portraitPadLeft, portraitPadRight, portraitPadTop, portraitPadBottom;
        private float portraitSpacing;
        private Vector2 portraitIconSize;
        private Vector2 portraitSlideOffset;
        private float portraitBgAlpha = 1f;
        private bool portraitTitleAutoSize;
        private float portraitTitleFontSize, portraitTitleMin, portraitTitleMax;
        private TextWrappingModes portraitTitleWrap;
        private TextOverflowModes portraitTitleOverflow;
        private bool portraitSubAutoSize;
        private float portraitSubFontSize, portraitSubMin, portraitSubMax;
        private TextWrappingModes portraitSubWrap;
        private TextOverflowModes portraitSubOverflow;

        public bool CompactInLandscape => compactInLandscape;
        public LayoutMode CurrentLayoutMode => currentLayoutMode;

        [Inject]
        public void Construct(AchievementManager achievementManager)
        {
            if (this.achievementManager != null)
            {
                this.achievementManager.OnAchievementUnlocked -= EnqueuePopup;
            }

            this.achievementManager = achievementManager;

            if (this.achievementManager != null)
            {
                this.achievementManager.OnAchievementUnlocked += EnqueuePopup;
            }
        }

        private void Awake()
        {
            displayWait = new WaitForSecondsRealtime(Mathf.Max(0.5f, displayDuration));
            queuedDisplayWait = new WaitForSecondsRealtime(Mathf.Max(0.5f, queuedDisplayDuration));
            betweenWait = new WaitForSecondsRealtime(Mathf.Max(0.05f, delayBetweenPopups));
            CachePanelComponents();
            if (popupPanel != null)
            {
                if (popupPanel.TryGetComponent(out CanvasGroup cg))
                {
                    cg.blocksRaycasts = false;
                    cg.interactable = false;
                }
                popupPanel.SetActive(false);
            }
        }

        private void OnEnable()
        {
            layoutBinding ??= new LayoutModeBinding(ApplyLayoutMode);
            if (layoutBinding.Enable())
            {
                currentLayoutMode = layoutBinding.Service.Mode;
            }
            ApplyLayoutStyle();
        }

        private void OnDisable()
        {
            layoutBinding?.Disable();
            if (displayCoroutine != null)
            {
                StopCoroutine(displayCoroutine);
                displayCoroutine = null;
            }
            if (popupPanel != null) popupPanel.SetActive(false);
        }

        public void ApplyLayoutMode(LayoutMode mode)
        {
            currentLayoutMode = mode;
            ApplyLayoutStyle();
        }

        private void CachePanelComponents()
        {
            if (cachedPortraitDefaults) return;
            cachedPortraitDefaults = true;

            if (popupPanel != null)
            {
                layoutGroup = popupPanel.GetComponent<HorizontalLayoutGroup>();
                if (layoutGroup != null)
                {
                    RectOffset p = layoutGroup.padding;
                    portraitPadLeft = p.left;
                    portraitPadRight = p.right;
                    portraitPadTop = p.top;
                    portraitPadBottom = p.bottom;
                    portraitSpacing = layoutGroup.spacing;
                }

                screenTransition = popupPanel.GetComponent<ScreenTransition>();
                if (screenTransition != null)
                {
                    portraitSlideOffset = screenTransition.SlideOffset;
                }

                panelBackground = popupPanel.GetComponent<Image>();
                if (panelBackground != null)
                {
                    portraitBgAlpha = panelBackground.color.a;
                }
            }

            if (iconImage != null)
            {
                iconLayoutElement = iconImage.GetComponent<LayoutElement>();
                if (iconLayoutElement != null)
                {
                    portraitIconSize = new Vector2(iconLayoutElement.preferredWidth, iconLayoutElement.preferredHeight);
                }
            }

            if (titleText != null)
            {
                portraitTitleAutoSize = titleText.enableAutoSizing;
                portraitTitleFontSize = titleText.fontSize;
                portraitTitleMin = titleText.fontSizeMin;
                portraitTitleMax = titleText.fontSizeMax;
                portraitTitleWrap = titleText.textWrappingMode;
                portraitTitleOverflow = titleText.overflowMode;
            }

            if (subtitleText != null)
            {
                portraitSubAutoSize = subtitleText.enableAutoSizing;
                portraitSubFontSize = subtitleText.fontSize;
                portraitSubMin = subtitleText.fontSizeMin;
                portraitSubMax = subtitleText.fontSizeMax;
                portraitSubWrap = subtitleText.textWrappingMode;
                portraitSubOverflow = subtitleText.overflowMode;
            }
        }

        private void ApplyLayoutStyle()
        {
            CachePanelComponents();
            bool compact = compactInLandscape && currentLayoutMode == LayoutMode.Landscape;

            if (layoutGroup != null)
            {
                if (compact)
                {
                    layoutGroup.padding.left = 16;
                    layoutGroup.padding.right = 18;
                    layoutGroup.padding.top = 12;
                    layoutGroup.padding.bottom = 18;
                    layoutGroup.spacing = 14f;
                }
                else
                {
                    layoutGroup.padding.left = portraitPadLeft;
                    layoutGroup.padding.right = portraitPadRight;
                    layoutGroup.padding.top = portraitPadTop;
                    layoutGroup.padding.bottom = portraitPadBottom;
                    layoutGroup.spacing = portraitSpacing;
                }
            }

            if (iconLayoutElement != null)
            {
                iconLayoutElement.preferredWidth = compact ? 60f : portraitIconSize.x;
                iconLayoutElement.preferredHeight = compact ? 60f : portraitIconSize.y;
            }

            if (screenTransition != null)
            {
                screenTransition.SetSlideOffset(compact ? new Vector2(120f, 0f) : portraitSlideOffset);
            }

            if (panelBackground != null)
            {
                Color c = panelBackground.color;
                c.a = compact ? 0.92f : portraitBgAlpha;
                panelBackground.color = c;
            }

            ApplyTextStyle(compact);
        }

        private void ApplyTextStyle(bool compact)
        {
            // Compact landscape strip: title a step above the readability floor, subtitle on it (plan 21.12).
            UiTheme theme = UiTheme.Current;
            float floor = theme != null ? theme.minTextSize : 24f;
            float compactTitleMax = theme != null ? theme.ReadableSize(theme.captionSize * 1.25f) : 30f;
            if (titleText != null)
            {
                if (compact)
                {
                    titleText.enableAutoSizing = true;
                    titleText.fontSizeMin = floor;
                    titleText.fontSizeMax = compactTitleMax;
                    titleText.textWrappingMode = TextWrappingModes.NoWrap;
                    titleText.overflowMode = TextOverflowModes.Ellipsis;
                }
                else
                {
                    titleText.enableAutoSizing = portraitTitleAutoSize;
                    titleText.fontSizeMin = portraitTitleMin;
                    titleText.fontSizeMax = portraitTitleMax;
                    titleText.fontSize = portraitTitleFontSize;
                    titleText.textWrappingMode = portraitTitleWrap;
                    titleText.overflowMode = portraitTitleOverflow;
                }
            }

            if (subtitleText != null)
            {
                if (compact)
                {
                    subtitleText.enableAutoSizing = false;
                    subtitleText.fontSize = floor;
                    subtitleText.textWrappingMode = TextWrappingModes.NoWrap;
                    subtitleText.overflowMode = TextOverflowModes.Ellipsis;
                }
                else
                {
                    subtitleText.enableAutoSizing = portraitSubAutoSize;
                    subtitleText.fontSizeMin = portraitSubMin;
                    subtitleText.fontSizeMax = portraitSubMax;
                    subtitleText.fontSize = portraitSubFontSize;
                    subtitleText.textWrappingMode = portraitSubWrap;
                    subtitleText.overflowMode = portraitSubOverflow;
                }
            }
        }

        private void OnDestroy()
        {
            if (achievementManager != null)
            {
                achievementManager.OnAchievementUnlocked -= EnqueuePopup;
            }
        }

        private void EnqueuePopup(AchievementData data)
        {
            if (data == null || popupPanel == null) return;

            popupQueue.Enqueue(data);

            if (displayCoroutine == null && isActiveAndEnabled)
            {
                displayCoroutine = StartCoroutine(ProcessQueueRoutine());
            }
        }

        private IEnumerator ProcessQueueRoutine()
        {
            while (popupQueue.Count > 0)
            {
                AchievementData data = popupQueue.Dequeue();
                ApplyPopupData(data);
                ApplyLayoutStyle();

                popupPanel.SetActive(true);
                ApplyTextStyle(compactInLandscape && currentLayoutMode == LayoutMode.Landscape);
                yield return popupQueue.Count > 0 ? queuedDisplayWait : displayWait;
                popupPanel.SetActive(false);

                if (popupQueue.Count > 0)
                {
                    yield return betweenWait;
                }
            }

            displayCoroutine = null;
        }

        private void ApplyPopupData(AchievementData data)
        {
            if (iconImage != null)
            {
                iconImage.sprite = data.icon;
                iconImage.enabled = data.icon != null;
            }

            if (titleText != null)
            {
                titleText.text = Loc.Title(data);
            }

            if (subtitleText != null)
            {
                subtitleText.text = FormatSubtitle(data);
            }
        }

        private static string FormatSubtitle(AchievementData data)
        {
            if (data == null) return Loc.Get("ui.achievements.unlocked_title", "Achievement Unlocked!");
            if (data.rewardType == AchievementRewardType.GiveCoins)
            {
                return Loc.Format("ui.achievements.unlocked_coins", data.rewardValue);
            }

            string formatted = RewardDisplayFormatter.FormatReward(data);
            return !string.IsNullOrEmpty(formatted) ? formatted : Loc.Get("ui.achievements.unlocked_title", "Achievement Unlocked!");
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using ProjectB.Core;

namespace ProjectB.UI
{
    /// <summary>
    /// Small keyboard-shortcut pill shown only when <see cref="InputModeService.Mode"/> is <see cref="InputMode.KeyboardMouse"/>
    /// (Sprint 14.3). Zero-GC: uses a cached delegate for <see cref="InputModeService.InputModeChanged"/>.
    /// The key name is drawn at <see cref="UiTheme.minTextSize"/> and the pill grows from the host's pivot corner to fit it
    /// ("SPACE", layout-specific names), so the host keeps only the anchor (plan 21.12).
    /// </summary>
    [DisallowMultipleComponent]
    public class KeyHintBadgeUI : MonoBehaviour
    {
        [SerializeField] private GameObject visualRoot;
        [SerializeField] private Image backgroundImage;
        [SerializeField] private TMP_Text keyText;
        [SerializeField] private string keyLabel;
        [Tooltip("Optional rim over the badge (LevelUp cards and reroll, author's mockup 16.12.2026): the badge becomes a small rounded square with a rim, coloured by SetTint.")]
        [SerializeField] private Image rimImage;

        /// <summary>Horizontal / vertical padding around the key name, reference units.</summary>
        public const float PAD_X = 10f;
        public const float PAD_Y = 6f;
        /// <summary>Extra room round the key name inside a rimmed badge.</summary>
        public const float RIM_PAD = 3f;

        private InputModeService inputModeService;
        private Action<InputMode> cachedInputModeHandler;
        private bool externallyAllowed = true;
        private bool hasTint;
        private Color tintFill, tintRim, tintText;

        public string KeyLabel => keyLabel;
        public bool IsHintVisible
        {
            get
            {
                if (visualRoot != null && visualRoot != gameObject) return visualRoot.activeSelf;
                if (backgroundImage != null) return backgroundImage.gameObject != gameObject ? backgroundImage.gameObject.activeSelf : backgroundImage.enabled;
                if (keyText != null) return keyText.gameObject != gameObject ? keyText.gameObject.activeSelf : keyText.enabled;
                return false;
            }
        }

        private void Awake()
        {
            if (visualRoot == null || visualRoot == gameObject)
            {
                if (backgroundImage != null && backgroundImage.gameObject != gameObject)
                {
                    visualRoot = backgroundImage.gameObject;
                }
                else if (keyText != null && keyText.gameObject != gameObject)
                {
                    visualRoot = keyText.gameObject;
                }
            }
            ApplyTheme();
            SyncLabel();
        }

        private void OnEnable()
        {
            if (inputModeService == null && Application.isPlaying)
            {
                RootServices.TryResolve(out inputModeService);
            }
            Subscribe();
            RefreshVisibility();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        public void Bind(InputModeService service)
        {
            if (ReferenceEquals(inputModeService, service))
            {
                RefreshVisibility();
                return;
            }

            Unsubscribe();
            inputModeService = service;
            if (isActiveAndEnabled)
            {
                Subscribe();
            }
            RefreshVisibility();
        }

        public void SetKeyLabel(string label)
        {
            keyLabel = label ?? string.Empty;
            SyncLabel();
        }

        public void SetAllowed(bool allowed)
        {
            if (externallyAllowed == allowed) return;
            externallyAllowed = allowed;
            RefreshVisibility();
        }

        public void RefreshVisibility()
        {
            bool show = externallyAllowed && inputModeService != null && inputModeService.Mode == InputMode.KeyboardMouse;
            if (visualRoot != null && visualRoot != gameObject)
            {
                if (visualRoot.activeSelf != show) visualRoot.SetActive(show);
                return;
            }

            if (backgroundImage != null && backgroundImage.gameObject != gameObject)
            {
                backgroundImage.gameObject.SetActive(show);
            }
            else if (backgroundImage != null)
            {
                backgroundImage.enabled = show;
            }

            if (keyText != null && keyText.gameObject != gameObject)
            {
                keyText.gameObject.SetActive(show);
            }
            else if (keyText != null)
            {
                keyText.enabled = show;
            }
        }

        /// <summary>Colours of a badge with a rim (the card's rarity, the gold reroll button); kept over theme applies.</summary>
        public void SetTint(Color fill, Color rim, Color text)
        {
            hasTint = true;
            tintFill = fill;
            tintRim = rim;
            tintText = text;
            ApplyTint();
        }

        private void ApplyTint()
        {
            if (!hasTint) return;
            if (backgroundImage != null) backgroundImage.color = tintFill;
            if (rimImage != null) rimImage.color = tintRim;
            if (keyText != null) keyText.color = tintText;
        }

        public void ApplyTheme()
        {
            UiTheme theme = UiTheme.Current;
            if (theme == null) return;

            if (backgroundImage != null)
            {
                Sprite face = rimImage != null && theme.levelUpSmallFaceSprite != null ? theme.levelUpSmallFaceSprite : theme.pillSprite;
                if (face != null)
                {
                    backgroundImage.sprite = face;
                    backgroundImage.type = Image.Type.Sliced;
                    backgroundImage.pixelsPerUnitMultiplier = rimImage != null ? theme.levelUpSpriteScale : 1f;
                }
                backgroundImage.color = UiTheme.WithAlpha(theme.surfaceSunken, 0.92f);
                backgroundImage.raycastTarget = false;
            }
            if (rimImage != null)
            {
                rimImage.sprite = theme.levelUpSmallRimSprite;
                rimImage.type = Image.Type.Sliced;
                rimImage.pixelsPerUnitMultiplier = theme.levelUpSpriteScale;
                rimImage.color = theme.outline;
                rimImage.raycastTarget = false;
            }

            if (keyText != null)
            {
                if (theme.bodyBoldFont != null) keyText.font = theme.bodyBoldFont;
                else if (theme.bodyFont != null) keyText.font = theme.bodyFont;
                keyText.color = theme.textPrimary;
                keyText.raycastTarget = false;
                keyText.enableAutoSizing = false;
                keyText.fontSize = theme.minTextSize;
                keyText.textWrappingMode = TextWrappingModes.NoWrap;
                keyText.alignment = TextAlignmentOptions.Center;
            }
            ApplyTint();
            FitToLabel();
        }

        private void SyncLabel()
        {
            if (keyText != null && !string.IsNullOrEmpty(keyLabel))
            {
                keyText.text = keyLabel;
            }
            FitToLabel();
        }

        /// <summary>Pill = key name + padding, never narrower than tall; anchored at the host's pivot corner.</summary>
        private void FitToLabel()
        {
            if (keyText == null || backgroundImage == null) return;
            var pill = backgroundImage.rectTransform;
            var host = transform as RectTransform;
            if (host == null || pill == host || pill.parent != host) return;

            string label = string.IsNullOrEmpty(keyLabel) ? keyText.text : keyLabel;
            float height = keyText.fontSize + PAD_Y * 2f + (rimImage != null ? RIM_PAD * 2f : 0f);
            float width = Mathf.Max(height, keyText.GetPreferredValues(label ?? string.Empty).x + PAD_X * 2f);
            Vector2 corner = host.pivot;
            pill.anchorMin = corner;
            pill.anchorMax = corner;
            pill.pivot = corner;
            pill.anchoredPosition = Vector2.zero;
            pill.sizeDelta = new Vector2(Mathf.Ceil(width), height);

            if (keyText.rectTransform != pill && keyText.rectTransform.parent == pill)
            {
                var textRect = keyText.rectTransform;
                textRect.anchorMin = Vector2.zero;
                textRect.anchorMax = Vector2.one;
                textRect.offsetMin = Vector2.zero;
                textRect.offsetMax = Vector2.zero;
            }
        }

        /// <summary>Size of the pill drawn for the current key (tests, layout checks).</summary>
        public Vector2 PillSize => backgroundImage != null ? backgroundImage.rectTransform.sizeDelta : Vector2.zero;

        private void Subscribe()
        {
            if (inputModeService == null) return;
            cachedInputModeHandler ??= HandleInputModeChanged;
            inputModeService.InputModeChanged -= cachedInputModeHandler;
            inputModeService.InputModeChanged += cachedInputModeHandler;
        }

        private void Unsubscribe()
        {
            if (inputModeService != null && cachedInputModeHandler != null)
            {
                inputModeService.InputModeChanged -= cachedInputModeHandler;
            }
        }

        private void HandleInputModeChanged(InputMode _)
        {
            RefreshVisibility();
        }

#if UNITY_EDITOR
        public void EditorSetup(GameObject root, Image bg, TMP_Text text, string label, Image rim = null)
        {
            visualRoot = root;
            backgroundImage = bg;
            keyText = text;
            keyLabel = label;
            if (rim != null) rimImage = rim;
            ApplyTheme();
            SyncLabel();
            if (visualRoot != null) visualRoot.SetActive(false);
        }
#endif
    }
}

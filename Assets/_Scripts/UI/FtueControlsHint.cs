using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ProjectB.Core;

namespace ProjectB.UI
{
    /// <summary>
    /// First-run controls hint (plan 21.16): a picture instead of a sentence, like most games on CrazyGames.
    /// Touch: a hand travels along a figure-eight ("Drag to move"). Mouse and keyboard: a cursor on the same loop
    /// ("Hold to move"), "OR", the W A S D and arrow keys as kit tiles ("Keys to move"). Gamepad: the thumbstick.
    /// Letters follow the keyboard layout (AZERTY shows Z Q S D; non-Latin layouts keep W A S D, the keys players
    /// know). Built in code under the HUD canvas on the first run only, so no scene object is needed;
    /// <see cref="GameplayFtueUI"/> shows it at the start and hides it on the first move (no "Skip": the run waits for
    /// that move, see <see cref="RunStartGate"/>). Nothing on it catches the pointer: pressing on the hint moves the hero.
    /// Zero-GC per frame.
    /// </summary>
    public sealed class FtueControlsHint : MonoBehaviour
    {
        /// <summary>Texels per canvas unit of the controls art (ControlsHintArtGenerator draws at this density).</summary>
        public const float ART_PX_PER_UNIT = 2f;
        /// <summary>Half width and half height of the figure-eight, shared with the loop art.</summary>
        public const float LOOP_RADIUS_X = 150f;
        public const float LOOP_RADIUS_Y = 75f;

        private const float LOOP_SECONDS = 2.8f;
        private const float GESTURE_WIDTH = 360f;
        /// <summary>Picture area above the captions; the loop, the keys and "OR" share its middle line.</summary>
        private const float GESTURE_HEIGHT = 250f;
        private const float PICTURE_CENTER_Y = -100f;
        private const float KEY_PITCH_X = 88f;
        private const float KEY_PITCH_Y = 91f;
        private const float KEY_CLUSTER_GAP = 40f;
        private const float KEY_LETTER_SCALE = 1.35f;
        private const float CAPTION_HEIGHT = 56f;
        private const float CAPTION_SCALE = 0.62f;
        private const float BLOCK_SPACING = 36f;
        /// <summary>Gap between the hint and the bottom edge, below the hero and his HP bar.</summary>
        private const float BOTTOM_MARGIN = 72f;
        /// <summary>Portrait keeps ability slots and the ultimate button along the bottom: the hint stands above them.</summary>
        private const float BOTTOM_MARGIN_PORTRAIT = 360f;
        /// <summary>Largest share of the canvas width the hint may take (a narrow window scales it down).</summary>
        private const float MAX_WIDTH_SHARE = 0.94f;

        private static readonly Key[] WasdKeys = { Key.W, Key.A, Key.S, Key.D };
        private static readonly string[] WasdFallback = { "W", "A", "S", "D" };

        private InputModeService inputModeService;
        private LocalizationService localization;
        private Action<InputMode> cachedInputModeHandler;
        private Action cachedLanguageHandler;

        private CanvasGroup group;
        private RectTransform rootRect;
        private Vector2 fittedParentSize = new Vector2(-1f, -1f);
        private RectTransform gestureBlock;
        private RectTransform pointerRect;
        private Image pointerImage;
        private TMP_Text gestureCaption;
        private RectTransform orBlock;
        private TMP_Text orText;
        private RectTransform keysBlock;
        private TMP_Text keysCaption;
        private readonly TMP_Text[] wasdLabels = new TMP_Text[4];
        private RectTransform stickBlock;
        private TMP_Text stickCaption;
        private float loopTime;
        private bool visible;
        private InputMode appliedMode = (InputMode)(-1);

        public bool IsVisible => visible;
        public bool IsGestureShown => gestureBlock != null && gestureBlock.gameObject.activeSelf;
        public bool AreKeysShown => keysBlock != null && keysBlock.gameObject.activeSelf;
        public bool IsStickShown => stickBlock != null && stickBlock.gameObject.activeSelf;
        public Sprite PointerSprite => pointerImage != null ? pointerImage.sprite : null;
        public string GestureCaption => gestureCaption != null ? gestureCaption.text : null;
        public string KeysCaption => keysCaption != null ? keysCaption.text : null;
        /// <summary>The hint never catches the pointer, so a press on it starts the joystick or the mouse run.</summary>
        public bool BlocksPointer => group != null && group.blocksRaycasts;

        /// <summary>Letter on the W / A / S / D tile (0..3) as shown to the player.</summary>
        public string GetWasdLabel(int index) => index >= 0 && index < wasdLabels.Length && wasdLabels[index] != null ? wasdLabels[index].text : null;

        /// <summary>Builds the hint (hidden) under <paramref name="parent"/>.</summary>
        public static FtueControlsHint Create(RectTransform parent, InputModeService inputModeService, LocalizationService localization)
        {
            var go = new GameObject("FtueControlsHint", typeof(RectTransform), typeof(CanvasGroup));
            go.layer = parent != null ? parent.gameObject.layer : go.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            var hint = go.AddComponent<FtueControlsHint>();
            hint.inputModeService = inputModeService;
            hint.localization = localization;
            hint.Build(rect);
            hint.Subscribe();
            go.SetActive(false);
            return hint;
        }

        /// <summary>Subscribed for the hint's lifetime (also while hidden), so it is right the moment it shows.</summary>
        private void Subscribe()
        {
            cachedInputModeHandler ??= HandleInputModeChanged;
            cachedLanguageHandler ??= RefreshTexts;
            if (inputModeService != null) inputModeService.InputModeChanged += cachedInputModeHandler;
            if (localization != null) localization.LanguageChanged += cachedLanguageHandler;
        }

        private void OnDestroy()
        {
            if (inputModeService != null && cachedInputModeHandler != null) inputModeService.InputModeChanged -= cachedInputModeHandler;
            if (localization != null && cachedLanguageHandler != null) localization.LanguageChanged -= cachedLanguageHandler;
        }

        public void Show()
        {
            visible = true;
            loopTime = 0f;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            ApplyMode(true);
            RefreshTexts();
            UiTween.Fade(group, 0f, 1f, UiTheme.Current.durationNormal);
        }

        public void Hide()
        {
            if (!visible) return;
            visible = false;
            if (gameObject.activeSelf && group != null)
            {
                UiTween.Fade(group, group.alpha, 0f, UiTheme.Current.durationFast, 0f, disableOnComplete: true);
            }
        }

        private void Update()
        {
            if (!visible) return;
            FitWidth(false);
            if (pointerRect == null || !gestureBlock.gameObject.activeSelf) return;
            loopTime += Time.unscaledDeltaTime;
            float t = loopTime / LOOP_SECONDS * Mathf.PI * 2f;
            pointerRect.anchoredPosition = LoopPoint(t);
        }

        /// <summary>Point of the figure-eight around its centre (canvas units), the curve the loop art is drawn along.</summary>
        public static Vector2 LoopPoint(float t) => LoopPoint(t, LOOP_RADIUS_X, LOOP_RADIUS_Y);

        public static Vector2 LoopPoint(float t, float radiusX, float radiusY)
        {
            return new Vector2(radiusX * Mathf.Cos(t), -radiusY * Mathf.Sin(2f * t));
        }

        /// <summary>
        /// Lifts the hint above the bottom HUD in portrait and scales it down when the window is narrower than it
        /// (a desktop browser window in portrait with the keys shown).
        /// </summary>
        private void FitWidth(bool force)
        {
            var parent = rootRect != null ? rootRect.parent as RectTransform : null;
            if (parent == null) return;
            Vector2 parentSize = parent.rect.size;
            if (!force && (parentSize - fittedParentSize).sqrMagnitude < 0.01f) return;
            fittedParentSize = parentSize;
            float parentWidth = parentSize.x;
            bool portrait = parentSize.y > parentSize.x;
            rootRect.anchoredPosition = new Vector2(0f, portrait ? BOTTOM_MARGIN_PORTRAIT : BOTTOM_MARGIN);
            LayoutRebuilder.ForceRebuildLayoutImmediate(rootRect);
            float width = rootRect.rect.width;
            float scale = width > 1f && parentWidth > 1f ? Mathf.Min(1f, parentWidth * MAX_WIDTH_SHARE / width) : 1f;
            rootRect.localScale = new Vector3(scale, scale, 1f);
        }

        /// <summary>Hint width as a share of its canvas, after the fit (tests).</summary>
        public float WidthShare
        {
            get
            {
                var parent = rootRect != null ? rootRect.parent as RectTransform : null;
                if (parent == null || parent.rect.width <= 0f) return 0f;
                return rootRect.rect.width * rootRect.localScale.x / parent.rect.width;
            }
        }

        private void HandleInputModeChanged(InputMode _)
        {
            ApplyMode(false);
            RefreshTexts();
        }

        /// <summary>Touch: hand only. Mouse and keyboard: cursor, OR and keys. Gamepad: the stick.</summary>
        private void ApplyMode(bool force)
        {
            InputMode mode = inputModeService != null ? inputModeService.Mode : InputMode.Touch;
            if (!force && mode == appliedMode) return;
            appliedMode = mode;

            bool keyboard = mode == InputMode.KeyboardMouse;
            bool gamepad = mode == InputMode.Gamepad;
            UiTheme theme = UiTheme.Current;

            gestureBlock.gameObject.SetActive(!gamepad);
            orBlock.gameObject.SetActive(keyboard);
            keysBlock.gameObject.SetActive(keyboard);
            stickBlock.gameObject.SetActive(gamepad);

            if (pointerImage != null && theme != null)
            {
                pointerImage.sprite = keyboard ? theme.controlsCursor : theme.controlsHand;
                FitToSprite(pointerRect, pointerImage.sprite);
            }
            if (keyboard) RefreshKeyLabels();
            FitWidth(true);
        }

        public void RefreshTexts()
        {
            bool keyboard = appliedMode == InputMode.KeyboardMouse;
            if (gestureCaption != null)
            {
                gestureCaption.text = keyboard
                    ? Loc(LocalizationService.KEY_FTUE_CONTROLS_HOLD, "Hold to move")
                    : Loc(LocalizationService.KEY_FTUE_CONTROLS_DRAG, "Drag to move");
            }
            if (orText != null) orText.text = Loc(LocalizationService.KEY_FTUE_CONTROLS_OR, "OR");
            if (keysCaption != null) keysCaption.text = Loc(LocalizationService.KEY_FTUE_CONTROLS_KEYS, "Keys to move");
            if (stickCaption != null) stickCaption.text = Loc(LocalizationService.KEY_FTUE_CONTROLS_STICK, "Stick to move");
        }

        private string Loc(string key, string fallback) => localization != null ? localization.Get(key, fallback) : fallback;

        /// <summary>
        /// Letters of the physical W A S D keys in the player's layout (AZERTY: Z Q S D). Layouts whose letter is not
        /// Latin (Cyrillic) keep W A S D, as printed next to it on those keyboards.
        /// </summary>
        private void RefreshKeyLabels()
        {
            Keyboard keyboard = Keyboard.current;
            for (int i = 0; i < WasdKeys.Length; i++)
            {
                if (wasdLabels[i] == null) continue;
                string label = WasdFallback[i];
                if (keyboard != null)
                {
                    string shown = keyboard[WasdKeys[i]].displayName;
                    if (IsLatinLetter(shown)) label = shown.ToUpperInvariant();
                }
                if (wasdLabels[i].text != label) wasdLabels[i].text = label;
            }
        }

        private static bool IsLatinLetter(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != 1) return false;
            char c = s[0];
            return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
        }

        // ---------------------------------------------------------------- building

        private void Build(RectTransform root)
        {
            UiTheme theme = UiTheme.Current;
            group = GetComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
            rootRect = root;

            // Bottom centre: the hero stands in the middle of the screen in both orientations.
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 0f);
            root.pivot = new Vector2(0.5f, 0f);
            root.anchoredPosition = new Vector2(0f, BOTTOM_MARGIN);
            var rowLayout = root.gameObject.AddComponent<HorizontalLayoutGroup>();
            rowLayout.childAlignment = TextAnchor.MiddleCenter;
            rowLayout.spacing = BLOCK_SPACING;
            rowLayout.childControlWidth = rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = rowLayout.childForceExpandHeight = false;
            var fitter = root.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            BuildGesture(root, theme);
            BuildOr(root);
            BuildKeys(root, theme);
            BuildStick(root, theme);
        }

        private void BuildGesture(RectTransform row, UiTheme theme)
        {
            gestureBlock = NewBlock("Gesture", row, GESTURE_WIDTH, GESTURE_HEIGHT + CAPTION_HEIGHT);
            RectTransform area = NewRect("Loop", gestureBlock);
            area.anchorMin = area.anchorMax = new Vector2(0.5f, 1f);
            Image loop = NewImage(area, theme != null ? theme.controlsLoop : null);
            if (theme != null) loop.color = theme.textPrimary;
            FitToSprite(area, loop.sprite);
            area.anchoredPosition = new Vector2(0f, PICTURE_CENTER_Y);

            // The pointer moves around the loop centre: a zero-size anchor there, the pointer's pivot is its hotspot.
            RectTransform centre = NewRect("Centre", gestureBlock);
            centre.anchorMin = centre.anchorMax = new Vector2(0.5f, 1f);
            centre.sizeDelta = Vector2.zero;
            centre.anchoredPosition = new Vector2(0f, PICTURE_CENTER_Y);
            pointerRect = NewRect("Pointer", centre);
            pointerRect.anchorMin = pointerRect.anchorMax = new Vector2(0.5f, 0.5f);
            pointerImage = NewImage(pointerRect, theme != null ? theme.controlsHand : null);
            if (theme != null) pointerImage.color = theme.textPrimary;
            FitToSprite(pointerRect, pointerImage.sprite);
            pointerRect.anchoredPosition = LoopPoint(0f);

            gestureCaption = NewCaption("Caption", gestureBlock);
        }

        private void BuildOr(RectTransform row)
        {
            orBlock = NewBlock("Or", row, 96f, GESTURE_HEIGHT + CAPTION_HEIGHT);
            RectTransform textRect = NewRect("Text", orBlock);
            textRect.anchorMin = new Vector2(0f, 1f);
            textRect.anchorMax = new Vector2(1f, 1f);
            textRect.sizeDelta = new Vector2(0f, 80f);
            textRect.anchoredPosition = new Vector2(0f, PICTURE_CENTER_Y);
            orText = NewText(textRect, UiTextStyle.H1, 0.72f);
            orText.color = UiTheme.Current.gold;
        }

        private void BuildKeys(RectTransform row, UiTheme theme)
        {
            // Key size comes from the keycap art (face plus edge); the clusters are three pitches wide.
            Vector2 keySize = theme != null && theme.controlsKeycap != null
                ? theme.controlsKeycap.rect.size / ART_PX_PER_UNIT
                : new Vector2(KEY_PITCH_X, KEY_PITCH_Y);
            float clusterWidth = KEY_PITCH_X * 2f + keySize.x;
            float width = clusterWidth * 2f + KEY_CLUSTER_GAP;
            keysBlock = NewBlock("Keys", row, width, GESTURE_HEIGHT + CAPTION_HEIGHT);

            float upperY = PICTURE_CENTER_Y + KEY_PITCH_Y * 0.5f;
            float lowerY = PICTURE_CENTER_Y - KEY_PITCH_Y * 0.5f;
            float step = KEY_PITCH_X;
            float leftCenter = -width * 0.5f + clusterWidth * 0.5f;
            float rightCenter = width * 0.5f - clusterWidth * 0.5f;

            wasdLabels[0] = NewKey(keysBlock, theme, new Vector2(leftCenter, upperY), "W", 0f);
            wasdLabels[1] = NewKey(keysBlock, theme, new Vector2(leftCenter - step, lowerY), "A", 0f);
            wasdLabels[2] = NewKey(keysBlock, theme, new Vector2(leftCenter, lowerY), "S", 0f);
            wasdLabels[3] = NewKey(keysBlock, theme, new Vector2(leftCenter + step, lowerY), "D", 0f);
            NewKey(keysBlock, theme, new Vector2(rightCenter, upperY), null, 90f);
            NewKey(keysBlock, theme, new Vector2(rightCenter - step, lowerY), null, 180f);
            NewKey(keysBlock, theme, new Vector2(rightCenter, lowerY), null, 270f);
            NewKey(keysBlock, theme, new Vector2(rightCenter + step, lowerY), null, 0f);

            keysCaption = NewCaption("Caption", keysBlock);
        }

        private void BuildStick(RectTransform row, UiTheme theme)
        {
            stickBlock = NewBlock("Stick", row, GESTURE_WIDTH, GESTURE_HEIGHT + CAPTION_HEIGHT);
            RectTransform icon = NewRect("Icon", stickBlock);
            icon.anchorMin = icon.anchorMax = new Vector2(0.5f, 1f);
            Image stick = NewImage(icon, theme != null ? theme.controlsStick : null);
            if (theme != null) stick.color = theme.textPrimary;
            FitToSprite(icon, stick.sprite);
            icon.anchoredPosition = new Vector2(0f, PICTURE_CENTER_Y);
            stickCaption = NewCaption("Caption", stickBlock);
        }

        private TMP_Text NewKey(RectTransform parent, UiTheme theme, Vector2 position, string letter, float arrowAngle)
        {
            // The keycap's pivot is the centre of its face: the key is placed by it and the glyph sits on it.
            RectTransform key = NewRect(letter ?? "Arrow", parent);
            key.anchorMin = key.anchorMax = new Vector2(0.5f, 1f);
            Image face = NewImage(key, theme != null ? theme.controlsKeycap : null);
            if (theme != null) face.color = theme.textPrimary;
            FitToSprite(key, face.sprite);
            key.anchoredPosition = position;
            Vector2 faceCentre = key.pivot;

            if (letter == null)
            {
                RectTransform arrow = NewRect("Glyph", key);
                arrow.anchorMin = arrow.anchorMax = faceCentre;
                Image glyph = NewImage(arrow, theme != null ? theme.controlsKeyArrow : null);
                if (theme != null) glyph.color = theme.textDark;
                FitToSprite(arrow, glyph.sprite);
                arrow.anchoredPosition = Vector2.zero;
                arrow.localRotation = Quaternion.Euler(0f, 0f, arrowAngle);
                return null;
            }

            RectTransform textRect = NewRect("Letter", key);
            textRect.anchorMin = textRect.anchorMax = faceCentre;
            textRect.sizeDelta = new Vector2(KEY_PITCH_X, KEY_PITCH_X * 0.8f);
            textRect.anchoredPosition = Vector2.zero;
            TMP_Text text = NewText(textRect, UiTextStyle.Button, KEY_LETTER_SCALE);
            text.text = letter;
            if (theme != null) text.color = theme.textDark;
            return text;
        }

        private TMP_Text NewCaption(string name, RectTransform block)
        {
            RectTransform rect = NewRect(name, block);
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.offsetMin = new Vector2(-60f, 0f);
            rect.offsetMax = new Vector2(60f, CAPTION_HEIGHT);
            TMP_Text text = NewText(rect, UiTextStyle.H1, CAPTION_SCALE);
            text.fontStyle = FontStyles.UpperCase;
            text.color = UiTheme.Current.textPrimary;
            return text;
        }

        private static TMP_Text NewText(RectTransform rect, UiTextStyle style, float scale)
        {
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
            rect.gameObject.AddComponent<ThemedText>().Configure(style, scale);
            return text;
        }

        private static RectTransform NewBlock(string name, RectTransform parent, float width, float height)
        {
            RectTransform rect = NewRect(name, parent);
            var layout = rect.gameObject.AddComponent<LayoutElement>();
            layout.preferredWidth = width;
            layout.preferredHeight = height;
            return rect;
        }

        private static Image NewImage(RectTransform rect, Sprite sprite, bool preserveAspect = true)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = preserveAspect;
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform NewRect(string name, RectTransform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        /// <summary>Native size of the controls art in canvas units, pivot on the sprite's hotspot.</summary>
        private static void FitToSprite(RectTransform rect, Sprite sprite)
        {
            if (sprite == null) return;
            Vector2 size = sprite.rect.size;
            rect.sizeDelta = size / ART_PX_PER_UNIT;
            rect.pivot = new Vector2(sprite.pivot.x / size.x, sprite.pivot.y / size.y);
        }
    }
}

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Elements;

namespace ProjectB.UI
{
    /// <summary>
    /// Sprint 21.7e: "NEW REACTION · Steam" in the HUD's top stack the first time a reaction happens on the save —
    /// the formula as two element icons, the title and the reaction name in its colour. Never takes input; several
    /// discoveries queue. The timer stands still while the game is paused (LevelUp, pause menu), so a toast is not
    /// used up under a modal window.
    /// </summary>
    public sealed class ReactionToastUI : MonoBehaviour
    {
        public const float WIDTH = 700f;
        public const float HEIGHT = 124f;
        /// <summary>Canvas units; at 800×450 the HUD canvas makes them ≥ 14 px (name) and ≥ 12.5 px (title), as in 21.4.</summary>
        public const float NAME_SIZE = 42f;
        public const float TITLE_SIZE = 36f;
        private const float ICON_SIZE = 56f;
        private const float TEXT_LEFT = 198f;

        private readonly Queue<ReactionId> pending = new Queue<ReactionId>(4);
        private ElementConfig elements;
        private ReactionConfig reactions;
        private Image firstIcon;
        private Image secondIcon;
        private TMP_Text plusLabel;
        private TMP_Text titleLabel;
        private TMP_Text nameLabel;
        private float remaining;

        public ReactionId Current { get; private set; }
        public int PendingCount => pending.Count;
        public string TitleText => titleLabel != null ? titleLabel.text : string.Empty;
        public string NameText => nameLabel != null ? nameLabel.text : string.Empty;
        public Sprite FirstIcon => firstIcon != null ? firstIcon.sprite : null;
        public Sprite SecondIcon => secondIcon != null ? secondIcon.sprite : null;

        /// <summary>Builds the toast under <paramref name="parent"/>, hidden until something is queued.</summary>
        public static ReactionToastUI Create(Transform parent, ElementConfig elements = null,
            ReactionConfig reactions = null)
        {
            var rect = (RectTransform)new GameObject("Reaction Toast", typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.gameObject.layer = parent.gameObject.layer;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(WIDTH, HEIGHT);
            var toast = rect.gameObject.AddComponent<ReactionToastUI>();
            toast.elements = elements != null ? elements : ElementConfig.Default;
            toast.reactions = reactions != null ? reactions : ReactionConfig.Default;
            toast.Build();
            rect.gameObject.SetActive(false);
            return toast;
        }

        internal static ReactionToastUI Create(HudTopStack stack)
        {
            ReactionToastUI toast = Create(stack.transform);
            var rect = (RectTransform)toast.transform;
            stack.AddEntry(new HudTopStack.Entry { slot = rect, content = rect.gameObject });
            return toast;
        }

        public void Enqueue(ReactionId reaction)
        {
            if (reaction == ReactionId.None) return;
            pending.Enqueue(reaction);
            if (Current == ReactionId.None) ShowNext();
        }

        public void Clear()
        {
            pending.Clear();
            Current = ReactionId.None;
            gameObject.SetActive(false);
        }

        /// <summary>Moves the timer on; the next queued reaction shows when the current one ends.</summary>
        public void Advance(float deltaTime)
        {
            if (Current == ReactionId.None) return;
            remaining -= deltaTime;
            if (remaining > 0f) return;
            Current = ReactionId.None;
            if (pending.Count > 0) ShowNext();
            else gameObject.SetActive(false);
        }

        private void Update()
        {
            if (Time.timeScale <= 0.01f) return;
            Advance(Time.unscaledDeltaTime);
        }

        private void ShowNext()
        {
            Current = pending.Dequeue();
            remaining = Mathf.Max(0.5f, reactions.discoveryToastDuration);
            ReactionLook look = reactions.GetLook(Current);
            SetIcon(firstIcon, look.first);
            SetIcon(secondIcon, look.second);
            titleLabel.text = Loc.Get("ui.reaction.new_title", "NEW REACTION");
            nameLabel.text = ReactionHints.Name(Current);
            nameLabel.color = look.color;
            // Animates while shown; a nested canvas keeps it from re-batching the whole HUD.
            UiCanvasIsolation.Isolate(gameObject);
            gameObject.SetActive(true);
        }

        private void SetIcon(Image image, ElementGlyph glyph)
        {
            image.sprite = elements.GetGlyphIcon(glyph);
            image.color = elements.GetGlyphColor(glyph);
            image.enabled = image.sprite != null;
        }

        private void Build()
        {
            UiTheme theme = UiTheme.Current;
            RectTransform background = AddRect("Toast", transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var face = background.gameObject.AddComponent<Image>();
            face.sprite = theme.panelSprite;
            if (face.sprite != null) face.type = Image.Type.Sliced;
            face.color = theme.surface;
            face.raycastTarget = false;

            firstIcon = AddIcon("First element", background, 22f);
            plusLabel = AddText("Plus", background, new Vector2(80f, 0f), new Vector2(120f, 0f), UiTextStyle.H2, 34f,
                theme.textSecondary, TextAlignmentOptions.Center);
            plusLabel.text = "+";
            secondIcon = AddIcon("Second element", background, 122f);

            // Rows sized for the font's line height (≈ 1.19 × size): a shorter row hides an Ellipsis text entirely.
            titleLabel = AddText("Title", background, new Vector2(TEXT_LEFT, HEIGHT - 60f), new Vector2(-20f, -10f),
                UiTextStyle.Caption, TITLE_SIZE, theme.gold, TextAlignmentOptions.BottomLeft);
            nameLabel = AddText("Name", background, new Vector2(TEXT_LEFT, 6f), new Vector2(-20f, -60f), UiTextStyle.H2,
                NAME_SIZE, theme.textPrimary, TextAlignmentOptions.TopLeft);
        }

        private static Image AddIcon(string name, RectTransform parent, float left)
        {
            RectTransform rect = AddRect(name, parent, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(left, -ICON_SIZE * 0.5f), new Vector2(left + ICON_SIZE, ICON_SIZE * 0.5f));
            var image = rect.gameObject.AddComponent<Image>();
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private static TMP_Text AddText(string name, RectTransform parent, Vector2 minOffset, Vector2 maxOffset,
            UiTextStyle style, float size, Color color, TextAlignmentOptions alignment)
        {
            bool stretchX = name != "Plus";
            RectTransform rect = AddRect(name, parent, Vector2.zero, stretchX ? Vector2.one : new Vector2(0f, 1f),
                minOffset, maxOffset);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            rect.gameObject.AddComponent<ThemedText>().Configure(style, setSize: false);
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
            return text;
        }

        private static RectTransform AddRect(string name, Transform parent, Vector2 minAnchor, Vector2 maxAnchor,
            Vector2 minOffset, Vector2 maxOffset)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.gameObject.layer = parent.gameObject.layer;
            rect.anchorMin = minAnchor;
            rect.anchorMax = maxAnchor;
            rect.offsetMin = minOffset;
            rect.offsetMax = maxOffset;
            return rect;
        }
    }
}

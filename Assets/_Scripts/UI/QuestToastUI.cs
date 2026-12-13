using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Meta;

namespace ProjectB.UI
{
    /// <summary>
    /// Plan 22.7d: "QUEST COMPLETE · Kill enemies · 300 · +60 (coin)" in the HUD's top stack when a quest is done during a
    /// run — like the new-reaction toast: never takes input, several completions queue, the timer stands still while
    /// the game is paused. The fight does not stop.
    /// </summary>
    public sealed class QuestToastUI : MonoBehaviour
    {
        public const float WIDTH = 700f;
        public const float HEIGHT = 124f;
        public const float DURATION = 3.5f;
        public const float NAME_SIZE = 40f;
        public const float TITLE_SIZE = 32f;
        private const float ICON_SIZE = 64f;
        private const float TEXT_LEFT = 110f;

        private readonly Queue<QuestCompletion> pending = new Queue<QuestCompletion>(4);
        private Image icon;
        private TMP_Text titleLabel;
        private TMP_Text nameLabel;
        private TMP_Text rewardLabel;
        private float remaining;
        private bool showing;

        public bool IsShowing => showing;
        public int PendingCount => pending.Count;
        public string NameText => nameLabel != null ? nameLabel.text : string.Empty;
        public string RewardText => rewardLabel != null ? rewardLabel.text : string.Empty;

        /// <summary>Builds the toast under <paramref name="parent"/>, hidden until something is queued.</summary>
        public static QuestToastUI Create(Transform parent)
        {
            var rect = (RectTransform)new GameObject("Quest Toast", typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.gameObject.layer = parent.gameObject.layer;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(WIDTH, HEIGHT);
            var toast = rect.gameObject.AddComponent<QuestToastUI>();
            toast.Build();
            rect.gameObject.SetActive(false);
            return toast;
        }

        internal static QuestToastUI Create(HudTopStack stack)
        {
            QuestToastUI toast = Create(stack.transform);
            var rect = (RectTransform)toast.transform;
            stack.AddEntry(new HudTopStack.Entry { slot = rect, content = rect.gameObject });
            return toast;
        }

        public void Enqueue(QuestCompletion completion)
        {
            if (completion.quest == null) return;
            pending.Enqueue(completion);
            if (!showing) ShowNext();
        }

        /// <summary>Moves the timer on; the next queued quest shows when the current one ends.</summary>
        public void Advance(float deltaTime)
        {
            if (!showing) return;
            remaining -= deltaTime;
            if (remaining > 0f) return;
            showing = false;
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
            QuestCompletion done = pending.Dequeue();
            showing = true;
            remaining = DURATION;
            icon.sprite = done.quest.icon;
            icon.enabled = icon.sprite != null;
            titleLabel.text = Loc.Get("ui.quests.done_title", "QUEST COMPLETE");
            nameLabel.text = QuestText.Title(done.quest) + " · " + QuestText.Target(done.quest, done.shownTarget);
            rewardLabel.text = QuestText.Reward(done.coins, done.tickets);
            // Animates while shown; a nested canvas keeps it from re-batching the whole HUD.
            UiCanvasIsolation.Isolate(gameObject);
            gameObject.SetActive(true);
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

            RectTransform iconRect = AddRect("Icon", background, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(26f, -ICON_SIZE * 0.5f), new Vector2(26f + ICON_SIZE, ICON_SIZE * 0.5f));
            icon = iconRect.gameObject.AddComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            // Rows sized for the font's line height (≈ 1.19 × size): a shorter row hides an Ellipsis text entirely.
            titleLabel = AddText("Title", background, new Vector2(TEXT_LEFT, HEIGHT - 58f), new Vector2(-200f, -10f),
                UiTextStyle.Caption, TITLE_SIZE, theme.gold, TextAlignmentOptions.BottomLeft);
            rewardLabel = AddText("Reward", background, new Vector2(WIDTH - 200f, HEIGHT - 58f), new Vector2(-24f, -10f),
                UiTextStyle.Caption, TITLE_SIZE, theme.gold, TextAlignmentOptions.BottomRight);
            rewardLabel.overflowMode = TextOverflowModes.Overflow;
            if (theme.iconSpriteAsset != null) rewardLabel.spriteAsset = theme.iconSpriteAsset;
            nameLabel = AddText("Name", background, new Vector2(TEXT_LEFT, 8f), new Vector2(-24f, -60f), UiTextStyle.H2,
                NAME_SIZE, theme.textPrimary, TextAlignmentOptions.TopLeft);
        }

        private static TMP_Text AddText(string name, RectTransform parent, Vector2 minOffset, Vector2 maxOffset,
            UiTextStyle style, float size, Color color, TextAlignmentOptions alignment)
        {
            RectTransform rect = AddRect(name, parent, Vector2.zero, Vector2.one, minOffset, maxOffset);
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

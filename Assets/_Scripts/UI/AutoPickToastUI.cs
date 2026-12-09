using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.LevelUp;

namespace ProjectB.UI
{
    /// <summary>Queues LevelUp notifications in the HUD's top stack and reuses the visible toast.</summary>
    public sealed class AutoPickToastUI : MonoBehaviour
    {
        private const float Duration = 1.5f;

        private sealed class View
        {
            public GameObject Root;
            public Image Icon;
            public TMP_Text Label;
        }

        private readonly Queue<CardData> pending = new Queue<CardData>(4);
        private ObjectPool<View> pool;
        private View current;
        private float hideAt;

        internal static AutoPickToastUI Create(HudTopStack stack)
        {
            var rect = (RectTransform)new GameObject("Auto-Pick Toast", typeof(RectTransform)).transform;
            rect.SetParent(stack.transform, false);
            rect.gameObject.layer = stack.gameObject.layer;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(610, 86);
            var toast = rect.gameObject.AddComponent<AutoPickToastUI>();
            toast.pool = new ObjectPool<View>(toast.BuildView, actionOnGet: v => v.Root.SetActive(true),
                actionOnRelease: v => v.Root.SetActive(false), defaultCapacity: 1, maxSize: 1);
            stack.AddEntry(new HudTopStack.Entry { slot = rect, content = rect.gameObject });
            rect.gameObject.SetActive(false);
            return toast;
        }

        internal void Enqueue(CardData card)
        {
            if (card == null) return;
            pending.Enqueue(card);
            if (current == null) ShowNext();
        }

        internal void Clear()
        {
            pending.Clear();
            ReleaseCurrent();
            gameObject.SetActive(false);
        }

        private void Update()
        {
            if (current == null || Time.unscaledTime < hideAt) return;
            ReleaseCurrent();
            if (pending.Count > 0) ShowNext();
            else gameObject.SetActive(false);
        }

        private void ReleaseCurrent()
        {
            if (current == null) return;
            pool.Release(current);
            current = null;
        }

        private void ShowNext()
        {
            CardData card = pending.Dequeue();
            // Animates while shown; a nested canvas keeps it from re-batching the whole HUD.
            UiCanvasIsolation.Isolate(gameObject);
            gameObject.SetActive(true);
            current = pool.Get();
            current.Icon.sprite = card.icon != null ? card.icon : UiTheme.Current.iconStar;
            current.Label.text = Loc.Format("ui.auto_pick.toast", Loc.Name(card));
            hideAt = Time.unscaledTime + Duration;
        }

        private View BuildView()
        {
            UiTheme theme = UiTheme.Current;
            RectTransform background = AddRect("Toast", transform, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero);
            var face = background.gameObject.AddComponent<Image>();
            face.sprite = theme.panelSprite;
            if (face.sprite != null) face.type = Image.Type.Sliced;
            face.color = theme.surface;
            face.raycastTarget = false;

            RectTransform iconRect = AddRect("Card icon", background, Vector2.zero, new Vector2(0, 1),
                new Vector2(20, 22), new Vector2(66, -15));
            var icon = iconRect.gameObject.AddComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            RectTransform name = AddRect("Card name", background, Vector2.zero, Vector2.one,
                new Vector2(82, 13), new Vector2(-20, -7));
            var label = name.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = theme.GetFont(UiTextStyle.Caption);
            label.color = theme.textPrimary;
            label.fontSize = 28;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.raycastTarget = false;
            return new View { Root = background.gameObject, Icon = icon, Label = label };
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

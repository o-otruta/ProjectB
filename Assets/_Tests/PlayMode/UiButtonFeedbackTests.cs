using System.Collections;
using NUnit.Framework;
using ProjectB.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectB.Tests.PlayMode
{
    /// <summary>
    /// A tap on a disabled button shakes it. On a touch screen the touch leaves the button as soon as it lifts, and the
    /// exit used to stop every tween of the button where it was: the shake stopped a few pixels to the right, and the
    /// next shake took that spot as its rest, so the button crept right on every tap (author 14.12.2026).
    /// Play Mode only: outside it tweens snap to their end at once.
    /// </summary>
    public sealed class UiButtonFeedbackTests
    {
        private GameObject canvas;

        [TearDown]
        public void TearDown()
        {
            if (canvas != null) Object.Destroy(canvas);
        }

        [UnityTest]
        public IEnumerator DisabledButton_RepeatedTouchTaps_KeepItInPlace()
        {
            RectTransform rect = CreateButton(out ThemedButton themed, out Button button);
            button.interactable = false;
            yield return null;
            Vector2 rest = rect.anchoredPosition;
            var tap = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };

            for (int i = 0; i < 6; i++)
            {
                themed.OnPointerDown(tap);
                themed.OnPointerUp(tap);
                themed.OnPointerClick(tap);
                yield return null;
                yield return null;
                Assert.AreNotEqual(rest, rect.anchoredPosition, "the disabled tap shakes the button");
                // The lifted touch leaves the button mid-shake.
                themed.OnPointerExit(tap);
                yield return null;
            }

            yield return new WaitForSecondsRealtime(0.45f);
            Assert.That(Vector2.Distance(rest, rect.anchoredPosition), Is.LessThan(0.01f),
                $"the button must come back to {rest}, it stands at {rect.anchoredPosition}");
        }

        [UnityTest]
        public IEnumerator ShakeStoppedWithoutCompleting_ReturnsToRest()
        {
            RectTransform rect = CreateButton(out _, out _);
            yield return null;
            Vector2 rest = rect.anchoredPosition;

            UiTween.Shake(rect);
            yield return null;
            yield return null;
            Assert.AreNotEqual(rest, rect.anchoredPosition);
            UiTween.Kill(rect, complete: false);

            Assert.That(Vector2.Distance(rest, rect.anchoredPosition), Is.LessThan(0.01f));
        }

        private RectTransform CreateButton(out ThemedButton themed, out Button button)
        {
            canvas = new GameObject("FeedbackCanvas", typeof(Canvas));
            var go = new GameObject("DisabledButton", typeof(RectTransform), typeof(Image), typeof(Button),
                typeof(ThemedButton));
            go.transform.SetParent(canvas.transform, false);
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(200f, 80f);
            rect.anchoredPosition = new Vector2(40f, 10f);
            themed = go.GetComponent<ThemedButton>();
            button = go.GetComponent<Button>();
            return rect;
        }
    }
}

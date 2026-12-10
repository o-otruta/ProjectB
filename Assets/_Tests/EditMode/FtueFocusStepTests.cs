using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Plan 21.16: the onboarding caption (<see cref="FtueCaption"/>) above its focus, the spotlight step
    /// (<see cref="FtueFocusDim"/>) with a quiet "Click to skip", and the first ready ultimate hint: the ring alone.
    /// </summary>
    public class FtueFocusStepTests
    {
        private readonly List<Object> created = new List<Object>();
        private readonly List<SaveManager> saveManagers = new List<SaveManager>();
        private float savedTimeScale;

        [SetUp]
        public void SetUp()
        {
            savedTimeScale = Time.timeScale;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = savedTimeScale;
            foreach (SaveManager save in saveManagers) save.Dispose();
            saveManagers.Clear();
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }

        private RectTransform Host()
        {
            var host = (RectTransform)Track(new GameObject("Host", typeof(RectTransform))).transform;
            host.sizeDelta = new Vector2(1920f, 1080f);
            return host;
        }

        private static RectTransform Button(RectTransform parent, Vector2 position, Vector2 size)
        {
            var go = new GameObject("Target", typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = size;
            rect.localPosition = position;
            return rect;
        }

        /// <summary>The caption's rect in its parent's local space.</summary>
        private static Rect CaptionRect(RectTransform caption)
        {
            Vector2 size = caption.sizeDelta;
            Vector2 center = caption.anchoredPosition + ((RectTransform)caption.parent).rect.center;
            return new Rect(center - size * 0.5f, size);
        }

        [Test]
        public void FocusDim_CaptionSitsAboveTheHole_FlipsBelowAtTheTop_StaysOnScreen_AndSkipLabelFollowsInputMode()
        {
            RectTransform host = Host();
            RectTransform target = Button(host, new Vector2(0f, -300f), new Vector2(320f, 110f));
            var loc = new LocalizationService();
            var input = new InputModeService(InputMode.KeyboardMouse, listenToInputSystem: false);
            FtueFocusDim dim = FtueFocusDim.Create(host, loc, input);
            UiTheme theme = UiTheme.Current;

            dim.Show(target, null, "Choose an upgrade");
            Assert.IsTrue(dim.Caption.gameObject.activeSelf);
            Rect hole = dim.DimGraphic.FinalHole;
            Rect caption = CaptionRect(dim.CaptionRect);
            Assert.GreaterOrEqual(caption.yMin, hole.yMax + FtueCaption.GAP - 0.5f, "The caption sits above the clear hole");
            Assert.AreEqual(hole.center.x, caption.center.x, 0.5f, "Centred over the focus");
            Assert.AreEqual(0f, dim.TextAlpha, 1e-4f, "Texts fade in with the fill");
            Assert.IsTrue(dim.Caption.GetComponentInParent<CanvasGroup>() != null &&
                          dim.SkipLabel.GetComponentInParent<CanvasGroup>() != null,
                "A group fades the texts, TMP sub-meshes (sprites in a caption) included");
            dim.Tick(FtueFocusDim.FILL_SECONDS);
            Assert.AreEqual(1f, dim.TextAlpha, 1e-4f);

            // The skip label: top-right, quiet theme colour, readable size, wording by input mode.
            Assert.AreEqual(loc.Get(LocalizationService.KEY_FTUE_SKIP_CLICK), dim.SkipLabel.text);
            Assert.AreEqual(Vector2.one, dim.SkipLabel.rectTransform.anchorMin);
            Assert.AreEqual(Vector2.one, dim.SkipLabel.rectTransform.pivot);
            Assert.AreEqual(theme.textSecondary, dim.SkipLabel.color, "Grey, quieter than the caption");
            Assert.AreEqual(theme.textPrimary, dim.Caption.color);
            Assert.GreaterOrEqual(dim.SkipLabel.fontSize, theme.minTextSize - 0.01f);
            Assert.Less(dim.SkipLabel.fontSize, dim.Caption.fontSize);
            Assert.IsTrue(input.RegisterActivity(InputMode.Touch, 100.0));
            dim.Show(target, null, "Choose an upgrade");
            Assert.AreEqual(loc.Get(LocalizationService.KEY_FTUE_SKIP_TAP), dim.SkipLabel.text);
            Assert.AreEqual(1f, dim.FillProgress, "The same step does not restart its fill");

            // A target at the top of the screen: no room above, the caption goes below.
            target.localPosition = new Vector3(0f, 470f, 0f);
            dim.Tick(0.016f);
            hole = dim.DimGraphic.FinalHole;
            caption = CaptionRect(dim.CaptionRect);
            Assert.LessOrEqual(caption.yMax, hole.yMin - FtueCaption.GAP + 0.5f, "No room above: below the hole");

            // A target at the right edge with a long caption: the caption is pushed inside the screen.
            target.localPosition = new Vector3(880f, -300f, 0f);
            dim.Show(target, null, "A much longer onboarding caption that is wider than the button");
            dim.Tick(0.016f);
            caption = CaptionRect(dim.CaptionRect);
            Rect screen = ((RectTransform)dim.transform).rect;
            Assert.LessOrEqual(caption.xMax, screen.xMax - FtueCaption.SCREEN_MARGIN + 0.5f);
            Assert.GreaterOrEqual(caption.xMin, screen.xMin + FtueCaption.SCREEN_MARGIN - 0.5f);

            // No caption: the text object is off.
            dim.Show(target, null, null);
            Assert.IsFalse(dim.Caption.gameObject.activeSelf);
        }

        [Test]
        public void Caption_IsPlacedAroundItsFocus_StaysInsideTheScreen_AndCatchesNoPointer()
        {
            RectTransform host = Host();
            RectTransform button = Button(host, new Vector2(820f, -400f), new Vector2(160f, 160f));
            FtueCaption caption = FtueCaption.Create(host);
            Assert.IsFalse(caption.IsShown, "Created hidden");
            Assert.IsFalse(caption.Text.raycastTarget);
            Assert.IsFalse(caption.Group.blocksRaycasts);
            Assert.AreEqual(UiTheme.Current.textPrimary, caption.Text.color);
            Assert.AreEqual(TMPro.FontStyles.UpperCase, caption.Text.fontStyle & TMPro.FontStyles.UpperCase);

            Assert.IsTrue(caption.SetText("Choose an upgrade"));
            Rect focus = FtueCaption.RectIn(host, button);
            caption.PlaceAround(focus);
            Rect rect = CaptionRect(caption.Rect);
            Assert.GreaterOrEqual(rect.yMin, focus.yMax + FtueCaption.GAP - 0.5f, "Above the button");
            Assert.LessOrEqual(rect.xMax, host.rect.xMax - FtueCaption.SCREEN_MARGIN + 0.5f, "Pushed inside at the right edge");

            // A pulse scales the button but never moves its focus rect (the dim re-places the caption every frame).
            button.localScale = Vector3.one * 1.04f;
            Assert.AreEqual(focus, FtueCaption.RectIn(host, button));

            // Zero-GC per frame: the same text is not measured again.
            Assert.IsTrue(GcAllocs.CanCount());
            GcAllocs.Begin();
            for (int i = 0; i < 30; i++) caption.PlaceAround(focus);
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
            Assert.AreEqual(0, allocations, "FtueCaption.PlaceAround is zero-GC");

            caption.Hide();
            Assert.IsFalse(caption.IsShown);
        }

        [Test]
        public void UltimateHint_IsTheRingAlone_KeepsTheFightRunning_AndHidesWhileNotPlaying()
        {
            var save = new SaveManager(new InMemorySaveStorage());
            saveManagers.Add(save);
            Assert.IsTrue(save.IsFirstRun);
            var bus = new GameEventBus();
            var game = Track(new GameObject("Game")).AddComponent<GameManager>();
            Assert.AreEqual(GameState.Playing, game.CurrentState);

            var heroGo = Track(new GameObject("Hero", typeof(Rigidbody)));
            var heroHealth = heroGo.AddComponent<HeroHealth>();
            heroHealth.Construct(new HeroRuntimeStats(), bus, null);
            var heroUltimate = heroGo.AddComponent<HeroUltimate>();
            heroUltimate.Construct(heroHealth, null, null, bus, new HeroRuntimeStats(), null);

            RectTransform host = Host();
            var moveRoot = new GameObject("MoveHint", typeof(RectTransform));
            moveRoot.transform.SetParent(host, false);
            RectTransform ultButton = Button(host, new Vector2(820f, -400f), new Vector2(160f, 160f));
            var ring = new GameObject("UltRing", typeof(RectTransform));
            ring.transform.SetParent(ultButton, false);

            var ftue = host.gameObject.AddComponent<GameplayFtueUI>();
            typeof(GameplayFtueUI).GetField("moveHintRoot", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(ftue, moveRoot);
            typeof(GameplayFtueUI).GetField("ultimateHighlightRing", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .SetValue(ftue, ring);
            ftue.Construct(save, new LocalizationService(), game, heroUltimate: heroUltimate, eventBus: bus);
            ftue.InitializeFtue();

            Time.timeScale = 1f;
            bus.Publish(new WaveCompletedEvent(1, 2));
            Assert.IsTrue(ftue.IsUltimateHintVisible, "Wave 2 with a ready ultimate shows the hint");
            Assert.IsTrue(ring.activeSelf);
            Assert.AreEqual(0, host.GetComponentsInChildren<FtueCaption>(true).Length, "No caption on the ultimate step");
            Assert.AreEqual(0, host.GetComponentsInChildren<FtueFocusDim>(true).Length, "No dim on the ultimate step");
            Assert.AreEqual(1f, Time.timeScale, "The fight keeps running");

            // Pause: the hint steps aside and comes back on resume.
            Assert.IsTrue(game.PauseGame());
            ftue.TickFtue();
            Assert.IsFalse(ftue.IsUltimateHintVisible);
            Assert.IsFalse(ring.activeSelf);
            Assert.IsTrue(game.ResumeGame());
            ftue.TickFtue();
            Assert.IsTrue(ftue.IsUltimateHintVisible);
            Assert.IsTrue(ring.activeSelf);

            // Using the ultimate ends the hint for the run.
            Assert.IsTrue(heroUltimate.TryActivate());
            Assert.IsTrue(ftue.HasDismissedUltimateHint);
            Assert.IsFalse(ring.activeSelf);
        }
    }
}

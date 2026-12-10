using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Core;
using ProjectB.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Entry into the game (21.17): <see cref="BootLoadingScreen"/> covers the canvas over every scene canvas from the
    /// first Boot frame, shows the hub's logo and a kit bar in theme colours, never moves the bar backwards, blocks clicks
    /// until it fades, and <see cref="BootRouter"/> splits the bar into warmup, scene load and first frames.
    /// </summary>
    public class BootEntryTests
    {
        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in created)
            {
                if (o != null) Object.DestroyImmediate(o);
            }
            created.Clear();
        }

        [Test]
        public void LoadingScreen_DrawsTheLogoAndAKitBar_OverEveryCanvas()
        {
            UiTheme theme = UiTheme.Current;
            Assert.NotNull(theme);
            BootLoadingScreen screen = Track(BootLoadingScreen.Create(theme));

            var canvas = screen.GetComponent<Canvas>();
            Assert.AreEqual(RenderMode.ScreenSpaceOverlay, canvas.renderMode);
            Assert.AreEqual(BootLoadingScreen.SORTING_ORDER, canvas.sortingOrder);
            Assert.NotNull(screen.GetComponent<AdaptiveCanvasScaler>(), "same canvas scaling as the game's screens");

            var texts = new List<string>();
            foreach (TMP_Text t in screen.GetComponentsInChildren<TMP_Text>(true))
            {
                texts.Add(t.text);
                Assert.AreEqual(theme.GetFont(UiTextStyle.Display), t.font, "logo type is the hub's Display font");
                Assert.AreEqual(theme.GetColor(UiColor.Gold), t.color);
                Assert.GreaterOrEqual(t.fontSize, theme.minTextSize);
            }
            CollectionAssert.AreEqual(new[] { "STARLIT", "HORDE" }, texts, "the hub's logo, no text to translate");

            Image background = FindImage(screen, "Background");
            Assert.AreEqual(theme.GetColor(UiColor.Background), background.color);
            Assert.IsTrue(background.raycastTarget, "clicks do not reach the scene loading underneath");

            Image bar = FindImage(screen, "Bar");
            Assert.AreEqual(theme.GetSprite(UiSprite.BarFrame), bar.sprite);
            Image fill = FindImage(screen, "Fill");
            Assert.AreEqual(theme.GetSprite(UiSprite.BarFill), fill.sprite);
            Assert.AreEqual(Image.Type.Filled, fill.type);
            Assert.AreEqual(0f, fill.fillAmount);
        }

        [Test]
        public void LoadingScreen_ProgressNeverGoesBack_AndFadingLetsClicksThrough()
        {
            BootLoadingScreen screen = Track(BootLoadingScreen.Create(UiTheme.Current));
            screen.SetProgress(0.6f);
            screen.SetProgress(0.3f);
            screen.SetProgress(-1f);
            Assert.AreEqual(0.6f, screen.TargetProgress, 1e-5f);
            screen.SetProgress(2f);
            Assert.AreEqual(1f, screen.TargetProgress);

            Image background = FindImage(screen, "Background");
            GameObject go = screen.gameObject;
            screen.FadeOutAndDestroy(0.3f);
            Assert.IsFalse(background.raycastTarget);
            Assert.IsTrue(go == null, "outside Play Mode the fade ends at once");
        }

        [Test]
        public void Router_SplitsTheBar_WarmupThenSceneThenFirstFrames()
        {
            Assert.That(BootRouter.WARMUP_SHARE, Is.InRange(0.2f, 0.8f));
            Assert.Greater(BootRouter.SCENE_LOADED_PROGRESS, BootRouter.WARMUP_SHARE);
            Assert.Less(BootRouter.SCENE_LOADED_PROGRESS, 1f);
            Assert.GreaterOrEqual(BootRouter.START_SCENE_FRAMES, 3, "FirstDrawPrewarmer compiles on the start scene's first frames");
            Assert.That(BootRouter.FADE_OUT_SECONDS, Is.InRange(0.1f, 0.6f));
        }

        private static Image FindImage(Component root, string name)
        {
            foreach (Image image in root.GetComponentsInChildren<Image>(true))
            {
                if (image.name == name) return image;
            }
            Assert.Fail("no image " + name);
            return null;
        }

        private T Track<T>(T component) where T : Component
        {
            created.Add(component.gameObject);
            return component;
        }
    }
}

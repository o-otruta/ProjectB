using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ProjectB.Meta;
using ProjectB.UI;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Plan 21.16: the first run's Game Over keeps both buttons and no timer; the screen is dimmed lightly except the
    /// pulsing Menu button (<see cref="FtueFocusDim"/>) until the player clicks elsewhere or moves the focus.
    /// Saves are in memory only.
    /// </summary>
    public class GameOverFirstRunTests
    {
        private readonly List<Object> created = new List<Object>();
        private readonly List<SaveManager> saves = new List<SaveManager>();

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
            foreach (SaveManager save in saves) save.Dispose();
            saves.Clear();
        }

        private SaveManager CreateSave(int totalRuns)
        {
            var save = new SaveManager(new InMemorySaveStorage());
            save.ReplaceDataInMemory(new SaveData { totalRuns = totalRuns }, saveToActiveStorage: false);
            saves.Add(save);
            return save;
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static Button CreateButton(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            return go.GetComponent<Button>();
        }

        /// <summary>Canvas (order 5) → stretched panel with a layout group → Restart and Menu, like Gameplay.unity.</summary>
        private GameOverUI BuildGameOver(SaveManager save, out RectTransform panel, out Button restart, out Button menu)
        {
            var root = new GameObject("GameOverCanvas", typeof(RectTransform), typeof(Canvas));
            created.Add(root);
            root.GetComponent<Canvas>().sortingOrder = 5;
            panel = Rect("GameOverPanel", root.transform);
            panel.anchorMin = Vector2.zero;
            panel.anchorMax = Vector2.one;
            panel.gameObject.AddComponent<VerticalLayoutGroup>();
            restart = CreateButton("Restart", panel);
            menu = CreateButton("Menu", panel);

            var ui = root.AddComponent<GameOverUI>();
            Set(ui, "panel", panel.gameObject);
            Set(ui, "restartButton", restart);
            Set(ui, "menuButton", menu);
            ui.Construct(null, null, saveManager: save);
            return ui;
        }

        private static void Set(object target, string field, object value)
        {
            FieldInfo f = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(f, field);
            f.SetValue(target, value);
        }

        private static void ApplyFirstRunNavigation(GameOverUI ui)
        {
            MethodInfo apply = typeof(GameOverUI).GetMethod("ApplyFirstRunNavigation", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(apply);
            apply.Invoke(ui, null);
        }

        [Test]
        public void FirstRun_KeepsBothButtons_NoTimer_DimsAllButThePulsingMenu()
        {
            GameOverUI ui = BuildGameOver(CreateSave(0), out RectTransform panel, out Button restart, out Button menu);
            Assert.IsTrue(ui.IsFirstRunGameOver);
            ApplyFirstRunNavigation(ui);

            Assert.IsTrue(restart.gameObject.activeSelf, "Restart stays: no forced path on the first run");
            Assert.IsTrue(menu.TryGetComponent(out PulseUI pulse) && pulse.enabled, "Menu pulses");
            Assert.IsTrue(ui.IsFirstRunStepActive);
            Assert.IsNull(typeof(GameOverUI).GetMethod("TickAutoMenu"), "No timed exit to the menu");
            Assert.IsNull(typeof(GameOverUI).GetField("firstRunAutoMenuDelay", BindingFlags.Instance | BindingFlags.NonPublic));

            FtueFocusDim dim = ui.FirstRunDim;
            Assert.AreSame(panel, dim.transform.parent, "The dim lives in the Game Over panel");
            Assert.AreEqual(panel.childCount - 1, dim.transform.GetSiblingIndex(), "The dim covers every other child");
            Assert.AreSame(menu.transform, dim.Target);
            Assert.IsTrue(menu.TryGetComponent(out Canvas raised) && raised.overrideSorting && raised.sortingOrder == 6,
                "Menu is drawn above the dim");
            Assert.IsNotNull(menu.GetComponent<GraphicRaycaster>(), "Menu stays clickable above the dim");
            Assert.IsNull(restart.GetComponent<Canvas>(), "Restart stays under the dim");
        }

        [Test]
        public void FirstRun_ClickOffTheButton_SkipsTheStep_AndLeavesANormalGameOver()
        {
            GameOverUI ui = BuildGameOver(CreateSave(0), out _, out Button restart, out Button menu);
            ApplyFirstRunNavigation(ui);

            ui.FirstRunDim.OnPointerClick(new PointerEventData(null));

            Assert.IsFalse(ui.IsFirstRunStepActive);
            Assert.IsFalse(ui.FirstRunDim.gameObject.activeSelf);
            Assert.IsFalse(menu.GetComponent<PulseUI>().enabled, "The pulse stops with the step");
            Assert.IsNull(menu.GetComponent<GraphicRaycaster>());
            Assert.IsNull(menu.GetComponent<Canvas>(), "Menu goes back into the panel canvas");
            Assert.IsTrue(restart.gameObject.activeSelf && menu.gameObject.activeSelf);
        }

        [Test]
        public void FirstRun_FocusMovedToRestart_EndsTheStep_FocusOnMenuKeepsIt()
        {
            GameOverUI ui = BuildGameOver(CreateSave(0), out _, out Button restart, out Button menu);
            ApplyFirstRunNavigation(ui);

            Assert.IsFalse(ui.TickFirstRunStep(null), "No selection (touch) keeps the step");
            Assert.IsFalse(ui.TickFirstRunStep(menu.gameObject), "Focus on Menu keeps the step");
            Assert.IsTrue(ui.IsFirstRunStepActive);

            Assert.IsTrue(ui.TickFirstRunStep(restart.gameObject));
            Assert.IsFalse(ui.IsFirstRunStepActive);
            Assert.IsFalse(ui.TickFirstRunStep(restart.gameObject), "Ends once");
        }

        [Test]
        public void FirstRun_StepTick_AllocatesNothing()
        {
            GameOverUI ui = BuildGameOver(CreateSave(0), out _, out _, out Button menu);
            ApplyFirstRunNavigation(ui);
            for (int i = 0; i < 10; i++) ui.TickFirstRunStep(menu.gameObject);
            Assert.IsTrue(GcAllocs.CanCount(), "GC.Alloc recorder must see a known allocation");

            GcAllocs.Begin();
            for (int i = 0; i < 1000; i++) ui.TickFirstRunStep(menu.gameObject);
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
            Assert.That(allocations, Is.Zero);
        }

        [Test]
        public void LaterRuns_HaveNoStep_AndRestartStays()
        {
            GameOverUI ui = BuildGameOver(CreateSave(2), out _, out Button restart, out Button menu);
            Assert.IsFalse(ui.IsFirstRunGameOver);
            ApplyFirstRunNavigation(ui);

            Assert.IsTrue(restart.gameObject.activeSelf);
            Assert.IsFalse(ui.IsFirstRunStepActive);
            Assert.IsFalse(menu.TryGetComponent(out PulseUI pulse) && pulse.enabled);
            Assert.IsNull(menu.GetComponent<Canvas>());
        }

        [Test]
        public void ButtonPresses_EndTheStep()
        {
            GameOverUI ui = BuildGameOver(CreateSave(0), out _, out _, out Button menu);
            ApplyFirstRunNavigation(ui);
            ui.OnRestartClicked();
            Assert.IsFalse(ui.IsFirstRunStepActive, "Restart (no GameManager here) ends the step");

            ApplyFirstRunNavigation(ui);
            Assert.IsTrue(ui.IsFirstRunStepActive, "A new Game Over after a revive shows the step again");
            ui.Hide();
            Assert.IsFalse(ui.IsFirstRunStepActive);
            Assert.IsNull(menu.GetComponent<Canvas>());
        }

        [Test]
        public void FocusDim_UsesALightThemeOverlay_IgnoresLayout_AndCatchesClicks()
        {
            var host = Rect("Host", null);
            created.Add(host.gameObject);
            host.gameObject.AddComponent<HorizontalLayoutGroup>();
            Button target = CreateButton("Target", host);

            FtueFocusDim dim = FtueFocusDim.Create(host);
            Assert.IsFalse(dim.gameObject.activeSelf, "Created hidden");
            Assert.IsTrue(dim.GetComponent<LayoutElement>().ignoreLayout);
            Assert.IsTrue(dim.DimImage.raycastTarget);
            UiTheme theme = UiTheme.Current;
            Assert.AreEqual(theme.overlay.a * FtueFocusDim.DIM_ALPHA_SCALE, dim.DimImage.color.a, 1e-4f);
            Assert.Less(dim.DimImage.color.a, theme.overlay.a, "Lighter than a modal backdrop");
            Assert.AreEqual(Vector2.zero, ((RectTransform)dim.transform).anchorMin);
            Assert.AreEqual(Vector2.one, ((RectTransform)dim.transform).anchorMax);

            int skipped = 0;
            dim.Show((RectTransform)target.transform, () => skipped++);
            Assert.IsTrue(dim.IsVisible);
            dim.OnPointerClick(new PointerEventData(null));
            dim.OnPointerClick(new PointerEventData(null));
            Assert.AreEqual(1, skipped, "One skip per step");
            Assert.IsFalse(dim.IsVisible);
        }

        [Test]
        public void FocusDim_RestoresATargetsOwnCanvasAndRaycaster()
        {
            // Sorting overrides only work on nested canvases: the host sits in a root canvas (order 3).
            var root = new GameObject("Root", typeof(RectTransform), typeof(Canvas));
            created.Add(root);
            root.GetComponent<Canvas>().sortingOrder = 3;
            var host = Rect("Host", root.transform);
            Button target = CreateButton("Target", host);
            var own = target.gameObject.AddComponent<Canvas>();
            own.overrideSorting = true;
            own.sortingOrder = 2;
            var ownRaycaster = target.gameObject.AddComponent<GraphicRaycaster>();

            FtueFocusDim dim = FtueFocusDim.Create(host);
            dim.Show((RectTransform)target.transform, null);
            Assert.AreEqual(4, own.sortingOrder, "Parent order 3 + 1");

            dim.Hide();
            Assert.AreSame(own, target.GetComponent<Canvas>(), "Its own canvas is kept");
            Assert.AreSame(ownRaycaster, target.GetComponent<GraphicRaycaster>(), "Its own raycaster is kept");
            Assert.IsTrue(own.overrideSorting);
            Assert.AreEqual(2, own.sortingOrder, "Its own order is restored");
        }
    }
}

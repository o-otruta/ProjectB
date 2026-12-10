using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using ProjectB.Data.Platform;
using ProjectB.UI;

namespace ProjectB.Tests.PlayMode
{
    /// <summary>
    /// The ability HUD turns with the screen: in portrait the root VerticalLayoutGroup stacks two horizontal rows, in
    /// landscape the root group is off and each row becomes a vertical column. The rows switch their own axis and in
    /// Gameplay.unity they hear the layout mode before AbilityHudUI does, so the layout must be rebuilt from the rows
    /// whatever order the consumers run in.
    /// Play Mode only: in Edit Mode uGUI marks every child layout group itself (UUM-100091) and hides the bug.
    /// </summary>
    public sealed class AbilityHudLayoutTests
    {
        private const int SLOTS_PER_ROW = 3;

        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.Destroy(created[i]);
            }
            created.Clear();
        }

        [Test]
        public void PortraitToLandscape_RowsTurnIntoColumns_WhenRowsSwitchBeforeTheHud()
        {
            Hud hud = CreateHud();
            ApplyAll(hud, LayoutMode.Portrait, rowsFirst: true);
            AssertRowAxis(hud.Active, horizontal: true, "portrait active row");
            AssertRowAxis(hud.Passive, horizontal: true, "portrait passive row");

            // The order of Gameplay.unity: the rows queue a rebuild from the HUD root while its vertical group is still
            // on, then the HUD switches that group off and the queued rebuild finds no controller on the root.
            ApplyAll(hud, LayoutMode.Landscape, rowsFirst: true);
            AssertRowAxis(hud.Active, horizontal: false, "landscape active column");
            AssertRowAxis(hud.Passive, horizontal: false, "landscape passive column");
        }

        [Test]
        public void ModeChanges_KeepRowsAndColumns_InEitherOrder()
        {
            foreach (bool rowsFirst in new[] { true, false })
            {
                Hud hud = CreateHud();
                ApplyAll(hud, LayoutMode.Landscape, rowsFirst);
                AssertRowAxis(hud.Active, horizontal: false, $"landscape column (rows first: {rowsFirst})");

                ApplyAll(hud, LayoutMode.Portrait, rowsFirst);
                AssertRowAxis(hud.Active, horizontal: true, $"portrait row (rows first: {rowsFirst})");
                AssertRowAxis(hud.Passive, horizontal: true, $"portrait passive row (rows first: {rowsFirst})");

                ApplyAll(hud, LayoutMode.Landscape, rowsFirst);
                AssertRowAxis(hud.Active, horizontal: false, $"landscape column again (rows first: {rowsFirst})");
                AssertRowAxis(hud.Passive, horizontal: false, $"landscape passive column again (rows first: {rowsFirst})");
            }
        }

        private struct Hud
        {
            public AbilityHudUI Ui;
            public AdaptiveLayoutGroup Active;
            public AdaptiveLayoutGroup Passive;
        }

        private Hud CreateHud()
        {
            var canvasGo = Track(new GameObject("Canvas", typeof(RectTransform), typeof(Canvas)));
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            var hudGo = Track(new GameObject("AbilityHud", typeof(RectTransform), typeof(VerticalLayoutGroup)));
            hudGo.transform.SetParent(canvasGo.transform, false);
            ((RectTransform)hudGo.transform).sizeDelta = new Vector2(400f, 400f);
            AdaptiveLayoutGroup active = CreateRow(hudGo.transform, "ActiveSlots");
            AdaptiveLayoutGroup passive = CreateRow(hudGo.transform, "PassiveSlots");

            // Added last, as in the scene: the rows subscribe to the layout mode first.
            var ui = hudGo.AddComponent<AbilityHudUI>();
            SetField(ui, "activeSlotsContainer", active.transform);
            SetField(ui, "passiveSlotsContainer", passive.transform);
            return new Hud { Ui = ui, Active = active, Passive = passive };
        }

        private AdaptiveLayoutGroup CreateRow(Transform parent, string name)
        {
            var row = Track(new GameObject(name, typeof(RectTransform)));
            row.transform.SetParent(parent, false);
            ((RectTransform)row.transform).sizeDelta = new Vector2(200f, 200f);
            var group = row.AddComponent<AdaptiveLayoutGroup>();
            group.childControlWidth = false;
            group.childControlHeight = false;
            group.childForceExpandWidth = false;
            group.childForceExpandHeight = false;
            group.SetSettings(LayoutMode.Portrait,
                new StackModeSettings { axis = LayoutAxis.Horizontal, spacing = 4f, childAlignment = TextAnchor.UpperLeft });
            group.SetSettings(LayoutMode.Landscape,
                new StackModeSettings { axis = LayoutAxis.Vertical, spacing = 4f, childAlignment = TextAnchor.UpperLeft });
            for (int i = 0; i < SLOTS_PER_ROW; i++)
            {
                var slot = Track(new GameObject("Slot" + i, typeof(RectTransform)));
                slot.transform.SetParent(row.transform, false);
                ((RectTransform)slot.transform).sizeDelta = new Vector2(40f, 40f);
            }
            return group;
        }

        private static void ApplyAll(Hud hud, LayoutMode mode, bool rowsFirst)
        {
            if (!rowsFirst) hud.Ui.ApplyLayoutMode(mode);
            hud.Active.ApplyLayoutMode(mode);
            hud.Passive.ApplyLayoutMode(mode);
            if (rowsFirst) hud.Ui.ApplyLayoutMode(mode);
            Canvas.ForceUpdateCanvases();
        }

        private static void AssertRowAxis(AdaptiveLayoutGroup row, bool horizontal, string what)
        {
            Vector2 first = ((RectTransform)row.transform.GetChild(0)).anchoredPosition;
            Vector2 last = ((RectTransform)row.transform.GetChild(SLOTS_PER_ROW - 1)).anchoredPosition;
            if (horizontal)
            {
                Assert.AreEqual(first.y, last.y, 0.01f, what + ": slots share one line");
                Assert.Greater(last.x - first.x, 1f, what + ": slots run left to right");
            }
            else
            {
                Assert.AreEqual(first.x, last.x, 0.01f, what + ": slots share one column");
                Assert.Greater(first.y - last.y, 1f, what + ": slots run top to bottom");
            }
        }

        private static void SetField(object target, string name, object value)
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, name + " field exists");
            field.SetValue(target, value);
        }

        private GameObject Track(GameObject go)
        {
            created.Add(go);
            return go;
        }
    }
}

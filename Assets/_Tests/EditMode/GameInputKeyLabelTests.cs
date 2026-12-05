using NUnit.Framework;
using UnityEngine.InputSystem;
using ProjectB.Core;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Key hints name the physical key from the binding path, so a Ukrainian / Russian OS layout does not turn
    /// the auto-pick hint "T" into "Е".
    /// </summary>
    public class GameInputKeyLabelTests
    {
        [Test]
        public void KeyboardKeyLabel_UsesPhysicalKeyFromBindingPath_SkippingNonKeyboardBindings()
        {
            var action = new InputAction("AutoPick", InputActionType.Button);
            action.AddBinding("<Gamepad>/buttonNorth");
            action.AddBinding("<Keyboard>/t");
            try
            {
                Assert.AreEqual("T", GameInputService.GetKeyboardKeyLabel(action));
            }
            finally
            {
                action.Dispose();
            }
        }

        [Test]
        public void KeyboardKeyLabel_IsNull_WithoutKeyboardBindingOrAction()
        {
            var action = new InputAction("PadOnly", InputActionType.Button, "<Gamepad>/buttonSouth");
            try
            {
                Assert.IsNull(GameInputService.GetKeyboardKeyLabel(action));
                Assert.IsNull(GameInputService.GetKeyboardKeyLabel(null));
            }
            finally
            {
                action.Dispose();
            }
        }

        [Test]
        public void KeyboardKeyLabel_ForProjectAutoPickAction_IsT()
        {
            using var input = new GameInputService();
            Assert.AreEqual("T", GameInputService.GetKeyboardKeyLabel(input.AutoPickAction));
        }
    }
}

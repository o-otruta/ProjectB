using NUnit.Framework;
using UnityEngine;
using ProjectB.Data.Platform;
using ProjectB.UI;

namespace ProjectB.Tests.EditMode
{
    public class VirtualJoystickTests
    {
        private const float MinDeflection = 0.12f;

        [Test]
        public void ResolveDirection_FullSpeed_SmallDeflection_ReturnsUnitVector()
        {
            Vector2 dir = VirtualJoystick.ResolveDirection(new Vector2(0.2f, 0f), 0f, true, MinDeflection);
            Assert.AreEqual(1f, dir.magnitude, 1e-4f);
            Assert.AreEqual(1f, dir.x, 1e-4f);

            Vector2 diag = VirtualJoystick.ResolveDirection(new Vector2(-0.3f, 0.3f), 0f, true, MinDeflection);
            Assert.AreEqual(1f, diag.magnitude, 1e-4f);
            Assert.AreEqual(-diag.x, diag.y, 1e-4f);
        }

        [Test]
        public void ResolveDirection_FullSpeed_BeyondEdge_StaysUnit()
        {
            Vector2 dir = VirtualJoystick.ResolveDirection(new Vector2(0f, -3f), 0f, true, MinDeflection);
            Assert.AreEqual(0f, dir.x, 1e-4f);
            Assert.AreEqual(-1f, dir.y, 1e-4f);
        }

        [Test]
        public void ResolveDirection_FullSpeed_BelowThreshold_IsZero()
        {
            Assert.AreEqual(Vector2.zero, VirtualJoystick.ResolveDirection(new Vector2(0.1f, 0f), 0f, true, MinDeflection));
            Assert.AreEqual(Vector2.zero, VirtualJoystick.ResolveDirection(Vector2.zero, 0f, true, MinDeflection));
            // Inspector deadZone larger than the config threshold wins.
            Assert.AreEqual(Vector2.zero, VirtualJoystick.ResolveDirection(new Vector2(0.2f, 0f), 0.25f, true, MinDeflection));
        }

        [Test]
        public void ResolveDirection_Analog_KeepsPartialMagnitude()
        {
            Vector2 dir = VirtualJoystick.ResolveDirection(new Vector2(0.5f, 0f), 0f, false, MinDeflection);
            Assert.AreEqual(0.5f, dir.x, 1e-4f);

            Vector2 rescaled = VirtualJoystick.ResolveAnalog(new Vector2(0.6f, 0f), 0.2f);
            Assert.AreEqual(0.5f, rescaled.x, 1e-4f);
        }

        [Test]
        public void InputConfig_DefaultsToFullSpeedJoystick()
        {
            var cfg = ScriptableObject.CreateInstance<InputConfig>();
            try
            {
                Assert.IsTrue(cfg.joystickAlwaysFullSpeed);
                Assert.Greater(cfg.joystickMinDeflection, 0f);
            }
            finally
            {
                Object.DestroyImmediate(cfg);
            }

            var asset = Resources.Load<InputConfig>(InputConfig.RESOURCE_PATH);
            Assert.IsNotNull(asset);
            Assert.IsTrue(asset.joystickAlwaysFullSpeed, "Resources/InputConfig must keep the full-speed joystick enabled");
        }
    }
}

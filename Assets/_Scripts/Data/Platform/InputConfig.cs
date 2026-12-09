using UnityEngine;

namespace ProjectB.Data.Platform
{
    /// <summary>
    /// Input parameters for multi-input aggregation, joystick behavior, and button hover polish (Sprint 14.3).
    /// </summary>
    [CreateAssetMenu(fileName = "InputConfig", menuName = "ProjectB/Platform/Input Config")]
    public class InputConfig : ScriptableObject
    {
        public const string RESOURCE_PATH = "InputConfig";

        [Header("Movement Aggregation")]
        [Range(0f, 0.5f)] public float moveDeadzone = 0.15f;

        [Header("Virtual Joystick")]
        public bool floatingJoystickInLandscape = true;

        [Tooltip("Герой всегда бежит на полной скорости: направление виртуального джойстика нормализуется независимо от силы отклонения.")]
        public bool joystickAlwaysFullSpeed = true;

        [Tooltip("Минимальное отклонение ручки (доля радиуса), ниже которого герой стоит. Защищает от дрожания пальца у центра в режиме полной скорости.")]
        [Range(0f, 0.5f)] public float joystickMinDeflection = 0.12f;

        [Header("Mouse-Hold Movement (21.14)")]
        [Tooltip("While the left mouse button is held, the hero runs toward the cursor as seen on screen.")]
        public bool pointerHoldMove = true;

        [Tooltip("Radius around the hero's body centre on screen, as a share of the screen's short side, where the cursor stops the hero instead of steering it. Keep it small: a cursor swept across the hero should only flip the direction.")]
        [Range(0f, 0.25f)] public float pointerMoveDeadZone = 0.015f;

        [Header("UI Hover / Focus")]
        [Range(1f, 1.15f)] public float buttonHoverScale = 1.04f;

        [Header("LevelUp Input Guard")]
        [Tooltip("Unscaled delay in seconds after showing or rerolling LevelUp cards before selection/reroll input is accepted.")]
        [Range(0f, 2f)] public float cardSelectInputDelay = 0.4f;

        /// <summary>Hidden in-memory instance with default values, used when the Resources asset is missing.</summary>
        public static InputConfig CreateRuntimeDefault()
        {
            var config = CreateInstance<InputConfig>();
            config.hideFlags = HideFlags.HideAndDontSave;
            return config;
        }

        private void OnValidate()
        {
            moveDeadzone = Mathf.Clamp(moveDeadzone, 0f, 0.5f);
            joystickMinDeflection = Mathf.Clamp(joystickMinDeflection, 0f, 0.5f);
            pointerMoveDeadZone = Mathf.Clamp(pointerMoveDeadZone, 0f, 0.25f);
            buttonHoverScale = Mathf.Clamp(buttonHoverScale, 1f, 1.15f);
            cardSelectInputDelay = Mathf.Clamp(cardSelectInputDelay, 0f, 2f);
        }
    }
}

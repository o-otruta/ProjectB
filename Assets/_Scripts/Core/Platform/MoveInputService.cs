using UnityEngine;
using VContainer;
using ProjectB.Data.Platform;
using ProjectB.UI;

namespace ProjectB.Core
{
    /// <summary>
    /// Aggregates movement input from WASD / arrow keys / gamepad left stick (<see cref="GameInputService"/>),
    /// the on-screen <see cref="VirtualJoystick"/> and mouse-hold movement (<see cref="PointerHoldMoveInput"/>, 21.14)
    /// with radial deadzone and unit-circle clamping (Zero-GC, Sprint 14.3).
    /// </summary>
    public sealed class MoveInputService
    {
        private readonly GameInputService gameInput;
        private readonly VirtualJoystick virtualJoystick;
        private readonly PointerHoldMoveInput pointerHold;
        private readonly RunLaunchContext launchContext;
        private readonly float deadzone;
        private Vector2? moveOverride;

        public bool HasOverride => moveOverride.HasValue;

        public MoveInputService(
            GameInputService gameInput = null,
            VirtualJoystick virtualJoystick = null,
            InputConfig config = null,
            RunLaunchContext launchContext = null,
            PointerHoldMoveInput pointerHold = null)
        {
            this.gameInput = gameInput;
            this.virtualJoystick = virtualJoystick;
            this.pointerHold = pointerHold;
            this.launchContext = launchContext;
            deadzone = config != null ? Mathf.Clamp(config.moveDeadzone, 0f, 0.5f) : 0.15f;
        }

        [Inject]
        public MoveInputService(IObjectResolver resolver)
            : this(
                TryResolve<GameInputService>(resolver),
                TryResolve<VirtualJoystick>(resolver),
                TryResolve<InputConfig>(resolver),
                TryResolve<RunLaunchContext>(resolver),
                TryResolve<PointerHoldMoveInput>(resolver))
        {
        }

        private static T TryResolve<T>(IObjectResolver resolver) where T : class
        {
            return resolver != null && resolver.TryResolve(out T value) ? value : null;
        }

        public void SetOverride(Vector2? overrideDirection)
        {
            moveOverride = overrideDirection.HasValue ? ClampUnit(overrideDirection.Value) : (Vector2?)null;
        }

        public Vector2 Direction
        {
            get
            {
                if (moveOverride.HasValue)
                {
                    return moveOverride.Value;
                }

                if (launchContext != null && launchContext.IsAttract)
                {
                    return Vector2.zero;
                }

                Vector2 actionRaw = gameInput != null ? gameInput.ReadMove() : Vector2.zero;
                Vector2 joyRaw = virtualJoystick != null ? virtualJoystick.Direction : Vector2.zero;
                Vector2 pointerRaw = pointerHold != null ? pointerHold.Direction : Vector2.zero;
                return Aggregate(actionRaw, joyRaw, pointerRaw, deadzone);
            }
        }

        public static Vector2 Aggregate(Vector2 actionInput, Vector2 joystickInput, float deadzone)
        {
            return Aggregate(actionInput, joystickInput, Vector2.zero, deadzone);
        }

        /// <summary>
        /// Sums the sources (the action input after its deadzone, the joystick and the mouse hold clamped to unit
        /// length) and clamps the sum to the unit circle: one source passes through unchanged.
        /// </summary>
        public static Vector2 Aggregate(Vector2 actionInput, Vector2 joystickInput, Vector2 pointerInput, float deadzone)
        {
            Vector2 combined = ApplyDeadzoneAndClamp(actionInput, deadzone) + ClampUnit(joystickInput) + ClampUnit(pointerInput);
            return ClampUnit(combined);
        }

        private static Vector2 ApplyDeadzoneAndClamp(Vector2 raw, float deadzone)
        {
            float sqrMag = raw.sqrMagnitude;
            if (sqrMag <= deadzone * deadzone) return Vector2.zero;

            float mag = Mathf.Sqrt(sqrMag);
            if (mag <= 1e-5f) return Vector2.zero;

            float denom = Mathf.Max(0.0001f, 1f - deadzone);
            float scaled = Mathf.Clamp01((mag - deadzone) / denom);
            float factor = scaled / mag;
            return new Vector2(raw.x * factor, raw.y * factor);
        }

        private static Vector2 ClampUnit(Vector2 v)
        {
            float sqrMag = v.sqrMagnitude;
            if (sqrMag <= 1f) return v;
            float invMag = 1f / Mathf.Sqrt(sqrMag);
            return new Vector2(v.x * invMag, v.y * invMag);
        }
    }
}

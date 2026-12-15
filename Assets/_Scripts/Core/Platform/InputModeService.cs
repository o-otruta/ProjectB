using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using VContainer;

namespace ProjectB.Core
{
    /// <summary>Which kind of device the player is currently using. Drives joystick visibility and key hints (Sprint 14.3).</summary>
    public enum InputMode
    {
        Touch = 0,
        KeyboardMouse = 1,
        Gamepad = 2
    }

    /// <summary>
    /// Tracks the last actively used input device family (Singleton in <see cref="RootLifetimeScope"/>, Sprint 14.1).
    /// Listens to <c>InputSystem.onEvent</c> with a cached delegate and struct enumerators only (Zero-GC).
    /// Filters noise: keyboard needs a key press, gamepad needs ≥ 50% actuation (stick drift is ignored), and mouse
    /// events shortly after a touch are ignored (mobile browsers synthesize mouse events from touches).
    /// </summary>
    public sealed class InputModeService : IDisposable
    {
        public const float GAMEPAD_ACTUATION_THRESHOLD = 0.5f;
        public const double MOUSE_AFTER_TOUCH_SUPPRESS_SECONDS = 0.5;

        private readonly Action<InputEventPtr, InputDevice> onEventHandler;
        private bool subscribed;
        private double lastTouchTime = double.NegativeInfinity;

        public InputMode Mode { get; private set; }

        /// <summary>
        /// Realtime seconds of the last touchscreen or pen event (a touch going down, moving or lifting). A finger held
        /// perfectly still sends none.
        /// </summary>
        public double LastTouchTime => lastTouchTime;

        /// <summary>
        /// Web-style <c>:focus-visible</c>: true after a keyboard key or gamepad button press, false after mouse or touch
        /// activity. UI focus rings show only while this is true, so mouse hover and clicks never draw a focus outline.
        /// </summary>
        public bool FocusVisible { get; private set; }

        /// <summary>Raised when <see cref="Mode"/> changes. Handlers must be cached delegates (Zero-GC).</summary>
        public event Action<InputMode> InputModeChanged;

        /// <summary>Raised when <see cref="FocusVisible"/> changes. Handlers must be cached delegates (Zero-GC).</summary>
        public event Action<bool> FocusVisibleChanged;

        [Inject]
        public InputModeService()
            : this(DetectInitialMode(), Application.isPlaying)
        {
        }

        public InputModeService(InputMode initialMode, bool listenToInputSystem)
        {
            Mode = initialMode;
            FocusVisible = initialMode == InputMode.Gamepad;
            onEventHandler = HandleInputEvent;
            if (listenToInputSystem)
            {
                InputSystem.onEvent += onEventHandler;
                subscribed = true;
            }
        }

        public static InputMode DetectInitialMode() =>
            DetectInitialMode(Application.isMobilePlatform, ProjectB.Meta.WebBrowserBridge.IsTouchPrimaryDevice(),
                Touchscreen.current != null, Mouse.current != null, Keyboard.current != null);

        /// <summary>
        /// Mode before the first input. Browsers always report a keyboard and a mouse, and Chrome on tablets sends a
        /// desktop user agent, so a web page asks the browser instead: <paramref name="touchPrimaryBrowser"/> means the
        /// primary pointer is a finger and nothing can hover (no mouse or touchpad; a pen digitizer does not count).
        /// Touchscreen laptops stay on keyboard and mouse.
        /// </summary>
        public static InputMode DetectInitialMode(bool isMobilePlatform, bool touchPrimaryBrowser, bool hasTouchscreen,
            bool hasMouse, bool hasKeyboard)
        {
            if (isMobilePlatform || touchPrimaryBrowser) return InputMode.Touch;
            if (hasTouchscreen && !hasMouse && !hasKeyboard) return InputMode.Touch;
            return InputMode.KeyboardMouse;
        }

        /// <summary>
        /// Registers activity of a device family at <paramref name="time"/> (realtime seconds).
        /// Returns true if the mode changed. Public for tests and for the virtual joystick / on-screen controls.
        /// </summary>
        public bool RegisterActivity(InputMode candidate, double time)
        {
            if (candidate == InputMode.Touch)
            {
                lastTouchTime = time;
            }
            else if (candidate == InputMode.KeyboardMouse && Mode == InputMode.Touch &&
                     time - lastTouchTime < MOUSE_AFTER_TOUCH_SUPPRESS_SECONDS)
            {
                return false;
            }

            if (candidate == Mode) return false;

            Mode = candidate;
            InputModeChanged?.Invoke(candidate);
            return true;
        }

        /// <summary>Sets <see cref="FocusVisible"/>; returns true if it changed. Public for tests.</summary>
        public bool SetFocusVisible(bool visible)
        {
            if (FocusVisible == visible) return false;
            FocusVisible = visible;
            FocusVisibleChanged?.Invoke(visible);
            return true;
        }

        private void HandleInputEvent(InputEventPtr eventPtr, InputDevice device)
        {
            if (device == null) return;
            FourCC type = eventPtr.type;
            if (type != StateEvent.Type && type != DeltaStateEvent.Type) return;

            double now = Time.realtimeSinceStartupAsDouble;

            if (device is Touchscreen || device is Pen)
            {
                RegisterActivity(InputMode.Touch, now);
                SetFocusVisible(false);
                return;
            }

            if (device is Mouse)
            {
                if (Mode != InputMode.KeyboardMouse) RegisterActivity(InputMode.KeyboardMouse, now);
                if (Mode == InputMode.KeyboardMouse) SetFocusVisible(false);
                return;
            }

            if (device is Keyboard)
            {
                if ((Mode != InputMode.KeyboardMouse || !FocusVisible) && eventPtr.HasButtonPress())
                {
                    RegisterActivity(InputMode.KeyboardMouse, now);
                    SetFocusVisible(true);
                }
                return;
            }

            if (device is Gamepad || device is Joystick)
            {
                if ((Mode != InputMode.Gamepad || !FocusVisible) &&
                    eventPtr.GetFirstButtonPressOrNull(GAMEPAD_ACTUATION_THRESHOLD, buttonControlsOnly: false) != null)
                {
                    RegisterActivity(InputMode.Gamepad, now);
                    SetFocusVisible(true);
                }
            }
        }

        public void Dispose()
        {
            if (!subscribed) return;
            InputSystem.onEvent -= onEventHandler;
            subscribed = false;
        }
    }
}

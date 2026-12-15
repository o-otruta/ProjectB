using ProjectB.Core;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Frames of a touch device with no finger moving understate its speed in play (backlog task 57). While no touch
    /// events arrive, Android keeps Chrome's main and GPU threads on the little cores: the Lenovo tablet then runs about
    /// 28 fps on every ladder level, and within a quarter of a second of a moving finger the same scene runs 45. A held
    /// finger that does not move counts as idle too: it sends no events and gets no big cores. A player on the joystick
    /// keeps moving the finger, so the ladder decides on those frames; idle frames (the menu between taps, a hero
    /// standing without a finger) only step down when they miss a lower target, as a weak GPU does on any core.
    /// Keyboard, mouse and gamepad players are never idle here.
    /// </summary>
    public static class TouchIdleFrames
    {
        public static bool IsIdle(InputMode mode, double now, double lastTouchTime, float graceSeconds) =>
            mode == InputMode.Touch && graceSeconds > 0f && now - lastTouchTime > graceSeconds;
    }
}

using System;
using UnityEngine;

namespace ProjectB.Meta
{
    public enum MenuBackgroundMode
    {
        Live = 0,
        Static = 1
    }

    /// <summary>
    /// Root-scope, session-only state of the main-menu background on this device. The menu shows the live attract fight;
    /// a slow device steps down first to a calm live fight (<see cref="IsLiveCalm"/>: slow motion, fewer enemies), then to
    /// the static backdrop (<see cref="IsAutoStatic"/>). Nothing is saved and there is no player setting: every session
    /// measures the device again.
    /// </summary>
    public sealed class MenuBackgroundState
    {
        private static MenuBackgroundState current;

        public static MenuBackgroundState Current => current ??= new MenuBackgroundState();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => current = null;

        public static void SetCurrent(MenuBackgroundState state) => current = state;

        /// <summary>Fires with <see cref="EffectiveMode"/> when the background to show changes (the fall back to the backdrop).</summary>
        public event Action<MenuBackgroundMode> Changed;

        /// <summary>This session the live fight ran too slowly on this device and plays calm: slow motion, fewer enemies.</summary>
        public bool IsLiveCalm { get; private set; }

        /// <summary>This session even the calm fight ran too slowly and the menu fell back to the backdrop.</summary>
        public bool IsAutoStatic { get; private set; }

        /// <summary>The background the menu shows: the live fight unless even the calm fight was too slow this session.</summary>
        public MenuBackgroundMode EffectiveMode => IsAutoStatic ? MenuBackgroundMode.Static : MenuBackgroundMode.Live;

        /// <summary>A frame check may still step the menu down: the live fight (full or calm) is shown.</summary>
        public bool CanStepDown => !IsAutoStatic;

        public MenuBackgroundState()
        {
            current = this;
        }

        /// <summary>
        /// A frame check found the live fight too slow: the first report makes it calm, a report on the calm fight
        /// shows the backdrop. Both last for the rest of the session.
        /// </summary>
        public void ReportLiveTooSlow()
        {
            if (!CanStepDown) return;
            if (!IsLiveCalm)
            {
                // Still live: the attract fight polls IsLiveCalm and slows itself, the background does not change.
                IsLiveCalm = true;
                return;
            }
            IsAutoStatic = true;
            Changed?.Invoke(EffectiveMode);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>DEV: the calm step on or off while the live fight is shown (the attract fight follows behind its fade).</summary>
        public void DevSetLiveCalm(bool calm)
        {
            if (!IsAutoStatic) IsLiveCalm = calm;
        }
#endif
    }
}

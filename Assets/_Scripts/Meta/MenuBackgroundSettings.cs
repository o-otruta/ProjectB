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
    /// Root-scope holder of the main-menu background: the player's setting (Live attract fight vs Static backdrop,
    /// persisted to <see cref="SaveData.menuBackgroundMode"/>) and, for this session only, how far a slow device has
    /// stepped down: first a calm live fight (<see cref="IsLiveCalm"/>: slow motion, fewer enemies), then the static
    /// backdrop (<see cref="IsAutoStatic"/>). Listeners get the background to show (<see cref="EffectiveMode"/>).
    /// </summary>
    public sealed class MenuBackgroundSettings
    {
        private static MenuBackgroundSettings current;

        public static MenuBackgroundSettings Current => current ??= new MenuBackgroundSettings();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => current = null;

        public static void SetCurrent(MenuBackgroundSettings settings) => current = settings;

        private readonly SaveManager saveManager;
        private MenuBackgroundMode mode;
        private bool liveChosenThisSession;

        /// <summary>Fires with <see cref="EffectiveMode"/> whenever the background to show changes.</summary>
        public event Action<MenuBackgroundMode> Changed;

        /// <summary>The player's saved setting.</summary>
        public MenuBackgroundMode Mode => mode;

        /// <summary>This session the live fight ran too slowly on this device and plays calm: slow motion, fewer enemies.</summary>
        public bool IsLiveCalm { get; private set; }

        /// <summary>This session even the calm fight ran too slowly and the menu fell back to the backdrop.</summary>
        public bool IsAutoStatic { get; private set; }

        /// <summary>The background the menu shows: the setting, unless even the calm fight was too slow this session.</summary>
        public MenuBackgroundMode EffectiveMode =>
            mode == MenuBackgroundMode.Static || IsAutoStatic ? MenuBackgroundMode.Static : MenuBackgroundMode.Live;

        /// <summary>
        /// A frame check may still step the menu down: the live fight is shown and either it is not calm yet, or it is
        /// calm and may still fall back to the backdrop (not after the player picked Live in the settings this session).
        /// </summary>
        public bool CanStepDown =>
            EffectiveMode == MenuBackgroundMode.Live && (!IsLiveCalm || !liveChosenThisSession);

        public MenuBackgroundSettings(SaveManager saveManager = null)
        {
            this.saveManager = saveManager;
            mode = Sanitize(saveManager?.GetMenuBackgroundMode() ?? 0);
            current = this;
        }

        public static MenuBackgroundMode Sanitize(int raw) =>
            raw == (int)MenuBackgroundMode.Static ? MenuBackgroundMode.Static : MenuBackgroundMode.Live;

        /// <summary>
        /// The player's choice in the settings. Picking Live brings the live fight back after a fallback and keeps it
        /// for the rest of the session, however slow it runs (calm, if the device already proved slow).
        /// </summary>
        public void SetMode(MenuBackgroundMode newMode, bool persist = true)
        {
            newMode = Sanitize((int)newMode);
            MenuBackgroundMode shownBefore = EffectiveMode;

            if (newMode == MenuBackgroundMode.Live)
            {
                liveChosenThisSession = true;
                IsAutoStatic = false;
            }

            if (newMode != mode)
            {
                mode = newMode;
                if (persist) saveManager?.SetMenuBackgroundMode((int)newMode, saveImmediately: true);
            }

            if (EffectiveMode != shownBefore) Changed?.Invoke(EffectiveMode);
        }

        /// <summary>
        /// A frame check found the live fight too slow: the first report makes it calm, a report on the calm fight
        /// shows the backdrop. Both last for the rest of the session and are not saved.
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
    }
}

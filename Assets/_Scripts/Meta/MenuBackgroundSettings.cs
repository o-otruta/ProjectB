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
    /// Root-scope holder of the main-menu background setting (Live attract fight vs Static backdrop).
    /// Persists to <see cref="SaveData.menuBackgroundMode"/> and notifies listeners immediately.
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

        public event Action<MenuBackgroundMode> Changed;

        public MenuBackgroundMode Mode => mode;

        public MenuBackgroundSettings(SaveManager saveManager = null)
        {
            this.saveManager = saveManager;
            mode = Sanitize(saveManager?.GetMenuBackgroundMode() ?? 0);
            current = this;
        }

        public static MenuBackgroundMode Sanitize(int raw) =>
            raw == (int)MenuBackgroundMode.Static ? MenuBackgroundMode.Static : MenuBackgroundMode.Live;

        public void SetMode(MenuBackgroundMode newMode, bool persist = true)
        {
            newMode = Sanitize((int)newMode);
            if (newMode == mode) return;
            mode = newMode;
            if (persist) saveManager?.SetMenuBackgroundMode((int)newMode, saveImmediately: true);
            Changed?.Invoke(mode);
        }
    }
}

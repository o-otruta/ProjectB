using System;
using ProjectB.Meta;

namespace ProjectB.Visuals
{
    /// <summary>Sprint 19.3 (D5): how many floating damage numbers are shown.</summary>
    public enum DamageNumberMode
    {
        /// <summary>Every aggregated number.</summary>
        Full = 0,
        /// <summary>Crits, killing blows, hero damage and the boss summary.</summary>
        Compact = 1,
        /// <summary>No numbers over enemies (hero damage and boss summary hidden too).</summary>
        Off = 2
    }

    /// <summary>
    /// Root-scope holder of the player's damage-number mode. Persists to <see cref="SaveData.damageNumberMode"/>
    /// and notifies listeners so the mode switches mid-run without a restart.
    /// </summary>
    public sealed class DamageNumberSettings
    {
        private static DamageNumberSettings current;

        /// <summary>Last DI-constructed instance; a fallback without persistence when DI has not run (tests).</summary>
        public static DamageNumberSettings Current => current ??= new DamageNumberSettings();

        public static void SetCurrent(DamageNumberSettings settings) => current = settings;

        private readonly SaveManager saveManager;
        private DamageNumberMode mode;

        public event Action<DamageNumberMode> ModeChanged;

        public DamageNumberMode Mode => mode;

        public DamageNumberSettings(SaveManager saveManager = null)
        {
            this.saveManager = saveManager;
            mode = saveManager?.Data != null ? Sanitize(saveManager.Data.damageNumberMode) : DamageNumberMode.Compact;
            current = this;
        }

        public static DamageNumberMode Sanitize(int raw) =>
            raw >= (int)DamageNumberMode.Full && raw <= (int)DamageNumberMode.Off
                ? (DamageNumberMode)raw
                : DamageNumberMode.Compact;

        public void SetMode(DamageNumberMode newMode, bool persist = true)
        {
            newMode = Sanitize((int)newMode);
            if (newMode == mode) return;
            mode = newMode;
            if (persist) saveManager?.SetDamageNumberMode((int)newMode, saveImmediately: true);
            ModeChanged?.Invoke(mode);
        }

        /// <summary>Full → Compact → Off → Full (DEV menu).</summary>
        public DamageNumberMode Cycle(bool persist = true)
        {
            SetMode((DamageNumberMode)(((int)mode + 1) % 3), persist);
            return mode;
        }
    }
}

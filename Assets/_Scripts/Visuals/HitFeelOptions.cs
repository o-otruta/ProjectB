using ProjectB.Meta;
using UnityEngine;

namespace ProjectB.Visuals
{
    public enum ScreenShakeMode { Full = 0, Reduced = 1, Off = 2 }

    public sealed class HitFeelOptions
    {
        private static HitFeelOptions current;
        public static HitFeelOptions Current => current ??= new HitFeelOptions();
        private readonly SaveManager saveManager;

        public ScreenShakeMode ShakeMode { get; private set; }
        public bool EffectsEnabled { get; set; } = true;

        public HitFeelOptions(SaveManager saveManager = null)
        {
            this.saveManager = saveManager;
            ShakeMode = Sanitize(saveManager?.Data?.screenShakeMode ?? 0);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => current = null;

        internal static void SetCurrent(HitFeelOptions options) => current = options;

        public static ScreenShakeMode Sanitize(int raw) =>
            raw >= (int)ScreenShakeMode.Full && raw <= (int)ScreenShakeMode.Off
                ? (ScreenShakeMode)raw : ScreenShakeMode.Full;

        public void SetShakeMode(ScreenShakeMode mode, bool persist = true)
        {
            ShakeMode = Sanitize((int)mode);
            if (persist) saveManager?.SetScreenShakeMode((int)ShakeMode);
        }
    }
}

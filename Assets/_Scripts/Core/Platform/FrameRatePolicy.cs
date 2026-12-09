using UnityEngine;

namespace ProjectB.Core
{
    /// <summary>
    /// Frame pacing per platform. WebGL player: -1, so the browser paces frames with requestAnimationFrame; CrazyGames
    /// asks to keep the default on WebGL, a fixed target "may decrease the game performance in browsers". Elsewhere
    /// (Editor, Android): 60. vSync stays off: on phones it fights targetFrameRate, and browsers ignore it.
    /// </summary>
    public static class FrameRatePolicy
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        public const int DefaultTargetFrameRate = -1;
#else
        public const int DefaultTargetFrameRate = 60;
#endif

        public static void Apply()
        {
            Application.targetFrameRate = DefaultTargetFrameRate;
            QualitySettings.vSyncCount = 0;
        }
    }
}

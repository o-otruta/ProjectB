using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Pre-warms gameplay shader variants (including FOG_LINEAR combinations) before frame 1
    /// so new materials never trigger async cyan placeholder flashes or mid-run hitches.
    /// Skipped on WebGL: the browser compiles and links every variant synchronously (ANGLE → D3D on Windows),
    /// so warming the whole collection freezes the page for tens of seconds. There variants compile on first draw;
    /// Gameplay keeps distant FOG_LINEAR always on, so the Fog mutator does not introduce new variants mid-run.
    /// Not registered in GraphicsSettings Preloaded Shaders: Unity would warm it synchronously at player startup.
    /// </summary>
    public static class GameplayShaderWarmup
    {
        public const string RESOURCE_PATH = "Shaders/ProjectB_GameplayWarmup";

        private static bool warmedUp;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            warmedUp = false;
        }

        /// <summary>False on WebGL player, where an up-front warmup costs far more than it saves.</summary>
        public static bool IsWarmupEnabled => Application.platform != RuntimePlatform.WebGLPlayer;

        public static void WarmUpIfNeeded()
        {
            if (warmedUp || !IsWarmupEnabled) return;
            warmedUp = true;

            ShaderVariantCollection collection = Resources.Load<ShaderVariantCollection>(RESOURCE_PATH);
            if (collection == null) return;

#if UNITY_EDITOR
            bool prevAsync = UnityEditor.ShaderUtil.allowAsyncCompilation;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
            try
            {
                collection.WarmUp();
            }
            finally
            {
                UnityEditor.ShaderUtil.allowAsyncCompilation = prevAsync;
            }
#else
            collection.WarmUp();
#endif
        }
    }
}

using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Development players: turns on Unity's shader compile log before the first frame when
    /// <see cref="ShaderWarmupConfig.logCompilesInDevelopmentBuilds"/> is set. Each upload prints the shader, pass,
    /// keywords and time, which is how the Web variant list is recorded on a device.
    /// </summary>
    public static class ShaderCompileLog
    {
#if DEVELOPMENT_BUILD && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        private static void EnableIfConfigured()
        {
            ShaderWarmupConfig config = Resources.Load<ShaderWarmupConfig>(ShaderWarmupConfig.RESOURCE_PATH);
            if (config != null && config.logCompilesInDevelopmentBuilds)
            {
                UnityEngine.Rendering.GraphicsSettings.logWhenShaderIsCompiled = true;
            }
        }
#endif
    }
}

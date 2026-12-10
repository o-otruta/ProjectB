#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif
using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>
    /// C# side of <c>ProjectBShaderPrecompile.jslib</c> (21.17): on a desktop browser with
    /// <c>KHR_parallel_shader_compile</c> the jslib compiles the recorded GPU programs
    /// (<c>StreamingAssets/ShaderPrecompile/programs.json.gz</c>) in a hidden WebGL2 context while the build downloads, so
    /// Unity's links in the Boot warmup and the start scene hit the browser's program cache. The work starts in the
    /// framework itself, before any C# runs; here the status is only read once, after the first scene loaded. That call
    /// is also what keeps the jslib in the build: Emscripten links a library function only when the wasm imports it.
    /// </summary>
    public static class WebShaderPrecompile
    {
        /// <summary>The program list, relative to StreamingAssets (the jslib reads the same path).</summary>
        public const string STREAMING_ASSETS_FILE = "ShaderPrecompile/programs.json.gz";

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern string ProjectB_ShaderPrecompileStatus();
#endif

        /// <summary>The jslib's state as JSON when the first scene loaded ("{}" outside the WebGL player).</summary>
        public static string StatusAtBoot { get; private set; } = "{}";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ReadStatus()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            StatusAtBoot = ProjectB_ShaderPrecompileStatus() ?? "{}";
#endif
            ProjectB.Core.DevLog.Log("[WebShaderPrecompile] " + StatusAtBoot);
        }
    }
}

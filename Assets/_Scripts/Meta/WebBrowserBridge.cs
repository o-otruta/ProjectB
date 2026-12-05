using System.Runtime.InteropServices;

namespace ProjectB.Meta
{
    /// <summary>
    /// JS bridge for WebGL builds: prevents page scrolling on gameplay keys, receives tab visibility/blur events,
    /// detects the first user gesture for audio unlock, and flushes IndexedDB storage after saves.
    /// </summary>
    public static class WebBrowserBridge
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void ProjectB_RegisterBrowserHooks(string gameObjectName);

        [DllImport("__Internal")]
        private static extern void ProjectB_FlushStorage();

        [DllImport("__Internal")]
        private static extern void ProjectB_HideLoader();

        [DllImport("__Internal")]
        private static extern void ProjectB_SetDevicePixelRatio(float ratio);

        [DllImport("__Internal")]
        private static extern float ProjectB_GetDevicePixelRatio();

        [DllImport("__Internal")]
        private static extern float ProjectB_GetWindowDevicePixelRatio();
#endif

        /// <summary>True when the canvas pixel ratio can be changed at runtime (WebGL player only).</summary>
        public static bool SupportsDevicePixelRatio
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>Sets the canvas backbuffer pixel ratio; ratio &lt;= 0 restores the template default.</summary>
        public static void SetDevicePixelRatio(float ratio)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            ProjectB_SetDevicePixelRatio(ratio);
#endif
        }

        /// <summary>Pixel ratio the canvas renders at now (1 outside WebGL).</summary>
        public static float GetDevicePixelRatio()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return ProjectB_GetDevicePixelRatio();
#else
            return 1f;
#endif
        }

        /// <summary>The browser's own window.devicePixelRatio (1 outside WebGL).</summary>
        public static float GetWindowDevicePixelRatio()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return ProjectB_GetWindowDevicePixelRatio();
#else
            return 1f;
#endif
        }

        /// <summary>Hides the HTML loading overlay once the first real scene is on screen.</summary>
        public static void HideLoader()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            ProjectB_HideLoader();
#endif
        }

        public static void RegisterBrowserHooks(string gameObjectName)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (!string.IsNullOrEmpty(gameObjectName))
            {
                ProjectB_RegisterBrowserHooks(gameObjectName);
            }
#endif
        }

        public static void FlushStorage()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            ProjectB_FlushStorage();
#endif
        }
    }
}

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
        private static extern void ProjectB_HandOffLoader();

        [DllImport("__Internal")]
        private static extern void ProjectB_SetDevicePixelRatio(float ratio);

        [DllImport("__Internal")]
        private static extern float ProjectB_GetDevicePixelRatio();

        [DllImport("__Internal")]
        private static extern float ProjectB_GetWindowDevicePixelRatio();

        [DllImport("__Internal")]
        private static extern float ProjectB_GetLoaderDevicePixelRatio();

        [DllImport("__Internal")]
        private static extern int ProjectB_IsTouchPrimary();

        [DllImport("__Internal")]
        private static extern int ProjectB_IsPageHidden();

        [DllImport("__Internal")]
        private static extern int ProjectB_StartVsyncClock();

        [DllImport("__Internal")]
        private static extern int ProjectB_ReadVsyncIntervals(float[] buffer, int max);
#endif
#if UNITY_WEBGL && !UNITY_EDITOR && DEVELOPMENT_BUILD
        [DllImport("__Internal")]
        private static extern void ProjectB_RegisterProbe(string gameObjectName);

        [DllImport("__Internal")]
        private static extern void ProjectB_ProbeReply(string reply);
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

        /// <summary>Sets the canvas backbuffer pixel ratio; ratio &lt;= 0 restores the loader's own value.</summary>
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

        /// <summary>
        /// Pixel ratio the page's loader set before any change from the game: our template, or the CrazyGames loader
        /// (1 on iOS and low-memory Android, else the native ratio). 1 outside WebGL.
        /// </summary>
        public static float GetLoaderDevicePixelRatio()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return ProjectB_GetLoaderDevicePixelRatio();
#else
            return 1f;
#endif
        }

        /// <summary>
        /// True in a browser whose primary pointer is a finger and where nothing can hover: no mouse, touchpad or
        /// trackball (a phone, or a tablet without a mouse; a stylus does not count, it cannot hover). Touchscreen
        /// laptops have a hovering touchpad and stay false. False outside WebGL.
        /// </summary>
        public static bool IsTouchPrimaryDevice()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return ProjectB_IsTouchPrimary() != 0;
#else
            return false;
#endif
        }

        /// <summary>
        /// True while the page is not visible (document.hidden). A tab opened in the background never sends blur or
        /// visibilitychange, yet the browser keeps running it at about one frame a second. False outside WebGL.
        /// </summary>
        public static bool IsPageHidden()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return ProjectB_IsPageHidden() != 0;
#else
            return false;
#endif
        }

        /// <summary>
        /// Starts the page's display refresh clock: the intervals between requestAnimationFrame timestamps, which start
        /// on a vsync and so stay whole multiples of the refresh even when the main thread is busy (the wall clock
        /// inside a frame does not). True when it runs (WebGL player only).
        /// </summary>
        public static bool StartVsyncClock()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return ProjectB_StartVsyncClock() != 0;
#else
            return false;
#endif
        }

        /// <summary>
        /// Copies the vsync clock's intervals (ms) since the last call into <paramref name="buffer"/>, oldest first, and
        /// returns how many. No allocation; 0 outside WebGL.
        /// </summary>
        public static int ReadVsyncIntervals(float[] buffer)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return buffer == null || buffer.Length == 0 ? 0 : ProjectB_ReadVsyncIntervals(buffer, buffer.Length);
#else
            return 0;
#endif
        }

        /// <summary>DEV device probe: exposes window.projectBProbe(command) that calls ProbeCommand on this object.</summary>
        public static void RegisterProbe(string gameObjectName)
        {
#if UNITY_WEBGL && !UNITY_EDITOR && DEVELOPMENT_BUILD
            ProjectB_RegisterProbe(gameObjectName);
#endif
        }

        /// <summary>DEV device probe: the value window.projectBProbe returns for the current command.</summary>
        public static void ProbeReply(string reply)
        {
#if UNITY_WEBGL && !UNITY_EDITOR && DEVELOPMENT_BUILD
            ProjectB_ProbeReply(reply);
#endif
        }

        /// <summary>
        /// The game is ready: the start scene has run its first frames. Removes the HTML loading overlay for good and is
        /// the "game ready" mark of the measuring tools (tools/webcheck). No-op on CrazyGames, which ignores our page.
        /// </summary>
        public static void HideLoader()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            ProjectB_HideLoader();
#endif
        }

        /// <summary>
        /// The game's own loading screen (<c>BootLoadingScreen</c>) is on the canvas: the HTML loader of our own page steps
        /// aside without counting as "game ready" (21.17).
        /// </summary>
        public static void HandOffLoader()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            ProjectB_HandOffLoader();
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

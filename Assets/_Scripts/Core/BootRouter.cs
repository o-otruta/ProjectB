using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectB.Meta;
using ProjectB.UI;

namespace ProjectB.Core
{
    /// <summary>
    /// Lives in the tiny <c>Boot</c> scene (build index 0). Until the first run is finished
    /// (<see cref="SaveManager.IsFirstRun"/>) the player lands straight in <c>Gameplay</c>, skipping the main menu;
    /// afterwards the game opens on <c>MainMenu</c>. The heavy menu scene is not loaded on the very first launch.
    /// <para>Entry (21.17): from the first frame <see cref="BootLoadingScreen"/> covers the canvas, and on our own page the
    /// HTML loader hands over to it (<see cref="WebBrowserBridge.HandOffLoader"/>). Boot waits (up to
    /// <see cref="ProjectB.Visuals.ShaderWarmupConfig.maxLoaderWaitSeconds"/>) for the boot part of
    /// <see cref="ProjectB.Visuals.WebShaderWarmup"/>, loads the start scene asynchronously so the screen keeps moving, and
    /// lets the screen go after the start scene's first frames (arena generation, first-draw shader compiles):
    /// <see cref="WebBrowserBridge.HideLoader"/> marks that moment for the measuring tools. The bar: the warmup, then the
    /// scene load, then the first frames.</para>
    /// </summary>
    public sealed class BootRouter : MonoBehaviour
    {
        public const string MAIN_MENU_SCENE = "MainMenu";
        public const string GAMEPLAY_SCENE = "Gameplay";

        /// <summary>Share of the loading bar for the boot shader warmup; the scene load takes it to <see cref="SCENE_LOADED_PROGRESS"/>.</summary>
        public const float WARMUP_SHARE = 0.5f;
        public const float SCENE_LOADED_PROGRESS = 0.9f;
        /// <summary>Start-scene frames under the loading screen: frames 1-2 carry FirstDrawPrewarmer's shader compiles.</summary>
        public const int START_SCENE_FRAMES = 3;
        public const float FADE_OUT_SECONDS = 0.3f;

        /// <summary>
        /// True from Boot's first frame until the start scene is loaded and shown. Tools that load scenes themselves
        /// (BalanceBot, Visual Benchmark) wait for it: the start scene is requested a frame or more after Play Mode
        /// begins, so it would land after their Gameplay and replace it.
        /// </summary>
        public static bool IsRouting { get; private set; }

        private void Awake()
        {
            IsRouting = true;
        }

        private void OnDestroy()
        {
            IsRouting = false;
        }

        private IEnumerator Start()
        {
            RootServices.TryResolve(out SaveManager saveManager);
            if (RootServices.TryResolve(out RunLaunchContext launchContext))
            {
                launchContext.SetNormal();
            }
            DontDestroyOnLoad(gameObject);

            BootLoadingScreen screen = BootLoadingScreen.Create(UiTheme.Current);
            // The screen is on the canvas after this frame: the HTML loader (our own page only) can step aside.
            yield return null;
            WebBrowserBridge.HandOffLoader();

            // Web: WebShaderWarmup compiles the boot shader variants here, behind the screen, before the start scene runs.
            if (RootServices.TryResolve(out ProjectB.Visuals.WebShaderWarmup shaderWarmup))
            {
                float waitUntil = Time.realtimeSinceStartup + shaderWarmup.MaxLoaderWaitSeconds;
                while (!shaderWarmup.BootDone && Time.realtimeSinceStartup < waitUntil)
                {
                    screen.SetProgress(WARMUP_SHARE * shaderWarmup.BootProgress);
                    yield return null;
                }
            }
            screen.SetProgress(WARMUP_SHARE);

            string startScene = ResolveStartScene(saveManager);
            AsyncOperation load = SceneManager.LoadSceneAsync(startScene);
            if (load == null)
            {
                SceneManager.LoadScene(startScene);
            }
            else
            {
                // Bigger time slices while nothing else runs: the screen still gets a frame every slice.
                ThreadPriority priority = Application.backgroundLoadingPriority;
                Application.backgroundLoadingPriority = ThreadPriority.High;
                while (!load.isDone)
                {
                    screen.SetProgress(Mathf.Lerp(WARMUP_SHARE, SCENE_LOADED_PROGRESS, Mathf.Clamp01(load.progress / 0.9f)));
                    yield return null;
                }
                Application.backgroundLoadingPriority = priority;
            }
            screen.SetProgress(SCENE_LOADED_PROGRESS);

            for (int frame = 1; frame <= START_SCENE_FRAMES; frame++)
            {
                yield return null;
                screen.SetProgress(Mathf.Lerp(SCENE_LOADED_PROGRESS, 1f, (float)frame / START_SCENE_FRAMES));
            }
            WebBrowserBridge.HideLoader();
            screen.FadeOutAndDestroy(FADE_OUT_SECONDS);
            IsRouting = false;
            Destroy(gameObject);
        }

        public static string ResolveStartScene(SaveManager saveManager)
        {
            return saveManager != null && saveManager.IsFirstRun ? GAMEPLAY_SCENE : MAIN_MENU_SCENE;
        }
    }
}

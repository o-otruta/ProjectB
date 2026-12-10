using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectB.Meta;

namespace ProjectB.Core
{
    /// <summary>
    /// Lives in the tiny <c>Boot</c> scene (build index 0). Until the first run is finished
    /// (<see cref="SaveManager.IsFirstRun"/>) the player lands straight in <c>Gameplay</c>, skipping the main menu;
    /// afterwards the game opens on <c>MainMenu</c>. The heavy menu scene is not loaded on the very first launch.
    /// On WebGL the HTML loading overlay is hidden only after the start scene has run its first frame
    /// (arena generation, first-draw shader compilation), so the player never sees an empty canvas. Before the start
    /// scene loads, Boot waits (up to <see cref="ProjectB.Visuals.ShaderWarmupConfig.maxLoaderWaitSeconds"/>) for
    /// <see cref="ProjectB.Visuals.WebShaderWarmup"/> to compile the recorded Web shader passes.
    /// </summary>
    public sealed class BootRouter : MonoBehaviour
    {
        public const string MAIN_MENU_SCENE = "MainMenu";
        public const string GAMEPLAY_SCENE = "Gameplay";

        private IEnumerator Start()
        {
            RootServices.TryResolve(out SaveManager saveManager);
            if (RootServices.TryResolve(out RunLaunchContext launchContext))
            {
                launchContext.SetNormal();
            }
            DontDestroyOnLoad(gameObject);

            // Web: WebShaderWarmup compiles the recorded shader passes here, behind the loader, before the start scene runs.
            if (RootServices.TryResolve(out ProjectB.Visuals.WebShaderWarmup shaderWarmup))
            {
                float waitUntil = Time.realtimeSinceStartup + shaderWarmup.MaxLoaderWaitSeconds;
                while (!shaderWarmup.IsDone && Time.realtimeSinceStartup < waitUntil) yield return null;
            }
            SceneManager.LoadScene(ResolveStartScene(saveManager));

            // Frames 1-2 of the start scene also carry FirstDrawPrewarmer's shader compiles.
            yield return null;
            yield return null;
            yield return null;
            WebBrowserBridge.HideLoader();
            Destroy(gameObject);
        }

        public static string ResolveStartScene(SaveManager saveManager)
        {
            return saveManager != null && saveManager.IsFirstRun ? GAMEPLAY_SCENE : MAIN_MENU_SCENE;
        }
    }
}

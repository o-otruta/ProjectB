using System;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using ProjectB.Meta;

namespace ProjectB.Core
{
    /// <summary>
    /// Pauses the run while the page is hidden (21.9). A tab that loads in the background, or a run that starts after
    /// the player switched tabs during loading, never gets blur or visibilitychange: the browser keeps it ticking at
    /// about one frame a second, and the hero would fight alone. The guard polls <c>document.hidden</c> while the run is
    /// <see cref="GameState.Playing"/>: on the first frame and then every <see cref="CheckIntervalSeconds"/> of real
    /// time. A hidden page pauses the game and writes the run checkpoint through
    /// <see cref="GameManager.HandleApplicationBackgrounded"/>, the same path as a lost focus. Normal runs only; the
    /// attract fight behind the menu has its own check in <c>MenuAttractHost</c>.
    /// </summary>
    public sealed class HiddenPageRunGuard : ITickable
    {
        public const float CheckIntervalSeconds = 0.5f;

        private readonly Func<bool> isPageHidden;
        private readonly Func<float> realtime;
        private readonly IObjectResolver sceneResolver;
        private GameManager gameManager;
        private float nextCheckAt = float.NegativeInfinity;

        /// <summary>How many times the guard paused the run (tests and the DEV probe).</summary>
        public int PauseCount { get; private set; }

        public HiddenPageRunGuard(GameManager gameManager, Func<bool> isPageHidden, Func<float> realtime)
        {
            this.gameManager = gameManager;
            this.isPageHidden = isPageHidden ?? WebBrowserBridge.IsPageHidden;
            this.realtime = realtime ?? (() => Time.unscaledTime);
        }

        /// <summary>
        /// GameManager is resolved on the first tick: it depends on EnemySpawner, which reaches scoped services through
        /// the scene, so taking it at construction could close a cycle while the container is built.
        /// </summary>
        [Inject]
        public HiddenPageRunGuard(IObjectResolver resolver)
            : this(null, null, null)
        {
            sceneResolver = resolver;
        }

        public void Tick()
        {
            if (gameManager == null && sceneResolver != null)
            {
                sceneResolver.TryResolve(out gameManager);
            }

            if (gameManager == null || gameManager.CurrentState != GameState.Playing) return;

            float now = realtime();
            if (now < nextCheckAt) return;
            nextCheckAt = now + CheckIntervalSeconds;

            if (!isPageHidden()) return;

            PauseCount++;
            DevLog.Log("[HiddenPageRunGuard] The page is hidden during the run: pausing.");
            gameManager.HandleApplicationBackgrounded();
        }
    }
}

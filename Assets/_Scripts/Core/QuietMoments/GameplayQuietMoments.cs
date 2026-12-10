using System;
using VContainer;
using VContainer.Unity;

namespace ProjectB.Core
{
    /// <summary>
    /// The run's quiet moments for <see cref="QuietMomentService"/>: game time stops on the LevelUp cards, on pause and
    /// on the Game Over panel, so a long frame there costs nothing the player can see. Not the hero's death beat (slow
    /// motion and the camera move are still playing; the panel comes after it) and not the first-run wait for the first
    /// step: game time flows there, and the quality ladder calibrates on those frames. Normal runs only; the menu's live
    /// background has its own rule.
    /// </summary>
    public sealed class GameplayQuietMoments : IQuietMomentSource, IStartable, IDisposable
    {
        private readonly QuietMomentService service;
        private readonly GameManager gameManager;

        [Inject]
        public GameplayQuietMoments(QuietMomentService service, GameManager gameManager)
        {
            this.service = service;
            this.gameManager = gameManager;
        }

        public bool IsQuiet => gameManager != null && IsQuietState(gameManager.CurrentState, gameManager.IsGameOverPresented);

        /// <summary>LevelUp and pause stop game time; Game Over only once its panel is up.</summary>
        public static bool IsQuietState(GameState state, bool gameOverPresented)
        {
            switch (state)
            {
                case GameState.LevelUp:
                case GameState.Paused:
                    return true;
                case GameState.GameOver:
                    return gameOverPresented;
                default:
                    return false;
            }
        }

        public void Start() => service?.Add(this);

        public void Dispose() => service?.Remove(this);
    }
}

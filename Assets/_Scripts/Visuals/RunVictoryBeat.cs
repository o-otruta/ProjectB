using System;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Player;
using UnityEngine;
using VContainer.Unity;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Plan 22.1e: the victory beat. Save, <c>GameOverEvent</c>, achievements and telemetry fire at the victory moment in
    /// <see cref="GameManager.EndRun"/>; this only delays the victory screen. A fanfare, the world in slow motion while
    /// the boss crumbles, the arena empties and the pickups fly to the hero, then the screen. The hero stays
    /// invulnerable all along. Times are in <see cref="RunVictoryConfig"/>. Zero-GC per tick.
    /// </summary>
    public sealed class RunVictoryBeat : ITickable, IDisposable
    {
        private const float MaxStep = 0.1f;

        private readonly RunVictoryConfig config;
        private readonly GameManager game;
        private readonly HeroHealth hero;
        private readonly HitStopService time;
        private readonly AudioManager audio;
        private Action onPresented;
        private float elapsed;

        /// <summary>The beat is running and the victory screen is not shown yet.</summary>
        public bool IsPlaying { get; private set; }

        public RunVictoryBeat(RunVictoryConfig config, GameManager game, HeroHealth hero = null,
            HitStopService time = null, AudioManager audio = null)
        {
            this.config = config != null ? config : RunVictoryConfig.CreateRuntimeDefault();
            this.game = game;
            this.hero = hero;
            this.time = time;
            this.audio = audio;
            game?.BindVictoryBeat(this);
        }

        /// <summary>Starts the beat. Returns false when it cannot run (the caller then shows the screen at once).</summary>
        internal bool Play(Action presented)
        {
            onPresented = presented;
            elapsed = 0f;
            IsPlaying = true;
            hero?.SetInvulnerable(true);
            audio?.PlaySfx(SfxType.Fanfare, config.fanfareVolume, randomizePitch: false);
            time?.SetPresentationScale(config.slowMotionScale);
            return true;
        }

        public void Tick() => Tick(Time.unscaledDeltaTime);

        public void Tick(float deltaTime)
        {
            if (!IsPlaying) return;
            if (game != null && game.CurrentState != GameState.GameOver)
            {
                Stop();
                return;
            }

            // Clamp: a hitch, a background tab or an editor pause must not skip the beat.
            elapsed += Mathf.Clamp(deltaTime, 0f, MaxStep);
            // Aegis ends with SetInvulnerable(false): the hero stays untouchable until the screen.
            if (hero != null && !hero.IsInvulnerable) hero.SetInvulnerable(true);
            if (elapsed >= config.panelDelaySeconds) Present();
        }

        private void Present()
        {
            IsPlaying = false;
            time?.ClearPresentation();
            Action presented = onPresented;
            onPresented = null;
            presented?.Invoke();
        }

        private void Stop()
        {
            IsPlaying = false;
            onPresented = null;
            time?.ClearPresentation();
        }

        public void Dispose()
        {
            Stop();
            game?.BindVictoryBeat(null);
        }
    }
}

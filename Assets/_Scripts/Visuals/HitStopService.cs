using System;
using ProjectB.Core;
using ProjectB.Data;
using UnityEngine;
using VContainer.Unity;

namespace ProjectB.Visuals
{
    public sealed class HitStopService : ITickable, IDisposable
    {
        private readonly HitFeelConfig config;
        private readonly GameManager game;
        private double startedAt;
        private double endsAt;
        private double nextAllowedAt;
        private double budgetUpdatedAt;
        private double budget;
        private float gameplayScale = 1f;
        private float scaleBeforeEffects = 1f;
        private float slowMotionScale = 1f;
        // Sprint 20.10e: the hero death beat drives time while the game is already in GameOver (-1 = off).
        private float presentationScale = -1f;

        public bool IsActive { get; private set; }
        public bool HasPresentation => presentationScale >= 0f;
        public double TotalStoppedSeconds { get; private set; }

        public HitStopService(HitFeelConfig config, GameManager game)
        {
            this.config = config;
            this.game = game;
            budget = config.stopBurstBudget;
            budgetUpdatedAt = Time.unscaledTimeAsDouble;
            game?.BindGameplayTime(this);
        }

        private bool IsPlaying => game == null || game.CurrentState == GameState.Playing;

        public bool TryTrigger(float seconds, Vector3 position, Camera camera)
        {
            double now = Time.unscaledTimeAsDouble;
            if (!IsPlaying || IsActive || Time.timeScale <= 0f ||
                seconds <= 0f || now < nextAllowedAt ||
                !HitFeelVisibility.Contains(camera, position, 0f)) return false;

            budget = Math.Min(config.stopBurstBudget, budget + (now - budgetUpdatedAt) * config.stopTimeFraction);
            budgetUpdatedAt = now;
            if (budget < seconds) return false;
            CaptureScaleBeforeEffects();
            startedAt = now;
            endsAt = now + seconds;
            nextAllowedAt = now + config.stopInterval;
            IsActive = true;
            ApplyScale();
            return true;
        }

        public void Tick()
        {
            if (IsActive && Time.unscaledTimeAsDouble >= endsAt) Cancel();
        }

        public void SetGameplayScale(float scale)
        {
            gameplayScale = Mathf.Max(0.01f, scale);
            scaleBeforeEffects = gameplayScale;
            ApplyScale();
        }

        public void SetSlowMotion(float multiplier)
        {
            float next = Mathf.Clamp(multiplier, 0.01f, 1f);
            if (next == slowMotionScale) return;
            CaptureScaleBeforeEffects();
            slowMotionScale = next;
            ApplyScale();
        }

        internal void GameStateChanged()
        {
            if (!IsPlaying) FinishStop();
            scaleBeforeEffects = gameplayScale;
            ApplyScale();
        }

        /// <summary>Overrides time while a presentation (the hero death beat) runs; game-state rules resume on clear.</summary>
        internal void SetPresentationScale(float scale)
        {
            float next = Mathf.Clamp01(scale);
            if (next == presentationScale) return;
            presentationScale = next;
            ApplyScale();
        }

        internal void ClearPresentation()
        {
            if (presentationScale < 0f) return;
            presentationScale = -1f;
            ApplyScale();
        }

        internal void ResetForSceneExit()
        {
            presentationScale = -1f;
            FinishStop();
            slowMotionScale = gameplayScale = scaleBeforeEffects = 1f;
            Time.timeScale = 1f;
        }

        public void Cancel()
        {
            if (!IsActive) return;
            FinishStop();
            ApplyScale();
        }

        public void Dispose()
        {
            if (!IsActive && slowMotionScale == 1f && presentationScale < 0f) return;
            presentationScale = -1f;
            FinishStop();
            slowMotionScale = 1f;
            ApplyScale();
        }

        private void CaptureScaleBeforeEffects()
        {
            if (!IsActive && slowMotionScale == 1f && IsPlaying)
                scaleBeforeEffects = Time.timeScale;
        }

        private void ApplyScale()
        {
            if (presentationScale >= 0f) Time.timeScale = presentationScale;
            else Time.timeScale = IsPlaying && !IsActive ? scaleBeforeEffects * slowMotionScale : 0f;
        }

        private void FinishStop()
        {
            if (!IsActive) return;
            IsActive = false;
            double elapsed = Math.Max(0d, Time.unscaledTimeAsDouble - startedAt);
            TotalStoppedSeconds += elapsed;
            budget -= elapsed;
        }
    }
}

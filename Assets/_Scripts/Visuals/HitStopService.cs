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
        private float previousScale;

        public bool IsActive { get; private set; }
        public double TotalStoppedSeconds { get; private set; }

        public HitStopService(HitFeelConfig config, GameManager game)
        {
            this.config = config;
            this.game = game;
            budget = config.stopBurstBudget;
            budgetUpdatedAt = Time.unscaledTimeAsDouble;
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
            previousScale = Time.timeScale;
            Time.timeScale = 0f;
            startedAt = now;
            endsAt = now + seconds;
            nextAllowedAt = now + config.stopInterval;
            IsActive = true;
            return true;
        }

        public void Tick()
        {
            if (IsActive && (!IsPlaying || Time.unscaledTimeAsDouble >= endsAt || Time.timeScale != 0f))
                Finish(IsPlaying);
        }

        public void Cancel() => Finish(IsPlaying);

        public void Dispose() => Finish(IsPlaying);

        private void Finish(bool restore)
        {
            if (!IsActive) return;
            IsActive = false;
            double elapsed = Math.Max(0d, Time.unscaledTimeAsDouble - startedAt);
            TotalStoppedSeconds += elapsed;
            budget -= elapsed;
            // A modal or another owner may already have taken control of timeScale.
            if (restore && Time.timeScale == 0f) Time.timeScale = previousScale;
        }
    }
}

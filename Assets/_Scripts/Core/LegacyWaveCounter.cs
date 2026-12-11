using UnityEngine;
using VContainer;
using VContainer.Unity;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;

namespace ProjectB.Core
{
    /// <summary>
    /// The wave number as a function of run time (plan 22.1d2). Waves no longer run on their own clock: the number is
    /// the last wave whose start on the old wave clock (<see cref="DensityCurveConfig.EvaluateWaveStartSeconds"/>) the
    /// run seconds of <see cref="RunClock"/> have reached. It keeps counting through the boss fight.
    /// The wave HUD, the wave track, wave achievements and the telemetry's <c>wave</c> column read it until the meta
    /// moves to run time (22.6).
    /// Played seconds publish one <see cref="WaveCompletedEvent"/> per wave, in order, at any step size; a clock jump
    /// (<see cref="RunClock.JumpCount"/>) publishes a single event from the old wave to the new one.
    /// The attract fight pins its staged wave (<see cref="Pin"/>). Zero-GC per tick.
    /// </summary>
    public sealed class LegacyWaveCounter : ITickable
    {
        /// <summary>Phase length used when no density config is bound (bare tests).</summary>
        public const float FallbackWaveSeconds = 18f;

        private readonly RunClock clock;
        private readonly GameEventBus eventBus;
        private DensityCurveConfig density;

        private int wave = 1;
        private float waveStartSeconds;
        private float nextWaveStartSeconds;
        private int seenJumpCount;
        private bool isPinned;
        private bool isPrimed;

        [Inject]
        public LegacyWaveCounter(RunClock clock, DensityCurveConfig density = null, GameEventBus eventBus = null)
        {
            this.clock = clock ?? new RunClock();
            this.density = density;
            this.eventBus = eventBus;
        }

        public RunClock Clock => clock;

        /// <summary>The wave the run's seconds are in (1-based).</summary>
        public int CurrentWave => wave;

        /// <summary>Run second the current wave started at.</summary>
        public float CurrentWaveStartSeconds => waveStartSeconds;

        /// <summary>Run second the next wave starts at.</summary>
        public float NextWaveStartSeconds => nextWaveStartSeconds;

        public bool IsPinned => isPinned;

        /// <summary>Binds the density config when it arrives after construction (standalone managers and tests).</summary>
        public void SetDensityConfig(DensityCurveConfig config)
        {
            if (config == density) return;
            density = config;
            isPrimed = false;
        }

        /// <summary>Holds the number at <paramref name="pinnedWave"/> (the attract fight's staged wave); no events.</summary>
        public void Pin(int pinnedWave)
        {
            isPinned = true;
            wave = Mathf.Max(1, pinnedWave);
            waveStartSeconds = WaveStartSeconds(wave);
            nextWaveStartSeconds = waveStartSeconds + PhaseSeconds(wave);
        }

        public void Unpin()
        {
            isPinned = false;
            isPrimed = false;
        }

        public void Tick()
        {
            Advance();
        }

        /// <summary>Follows the run clock; publishes the waves the played seconds crossed. Zero-GC.</summary>
        public void Advance()
        {
            if (isPinned) return;

            float now = clock.Seconds;
            if (!isPrimed)
            {
                isPrimed = true;
                seenJumpCount = clock.JumpCount;
                SetWave(WaveAt(now));
                return;
            }

            if (clock.JumpCount != seenJumpCount || now < waveStartSeconds)
            {
                // A jump (DEV, staged scenes, a new run): the right number at once, one event, no burst.
                seenJumpCount = clock.JumpCount;
                int previous = wave;
                SetWave(WaveAt(now));
                if (wave != previous) eventBus?.Publish(new WaveCompletedEvent(previous, wave));
                return;
            }

            while (now >= nextWaveStartSeconds)
            {
                int completed = wave;
                wave++;
                waveStartSeconds = nextWaveStartSeconds;
                nextWaveStartSeconds = waveStartSeconds + PhaseSeconds(wave);
                eventBus?.Publish(new WaveCompletedEvent(completed, wave));
            }
        }

        /// <summary>The wave whose start on the old wave clock is the last one at or before <paramref name="seconds"/>.</summary>
        public int WaveAt(float seconds)
        {
            int w = 1;
            float next = WaveStartSeconds(1) + PhaseSeconds(1);
            while (seconds >= next && w < 100000)
            {
                w++;
                next += PhaseSeconds(w);
            }
            return w;
        }

        /// <summary>Run second wave <paramref name="targetWave"/> starts at (wave 1 at the start delay).</summary>
        public float WaveStartSeconds(int targetWave)
        {
            if (density != null) return density.EvaluateWaveStartSeconds(Mathf.Max(1, targetWave));
            return Mathf.Max(0, targetWave - 1) * FallbackWaveSeconds;
        }

        private float PhaseSeconds(int targetWave)
        {
            return density != null ? density.EvaluateWavePhaseDuration(targetWave) : FallbackWaveSeconds;
        }

        private void SetWave(int value)
        {
            wave = Mathf.Max(1, value);
            waveStartSeconds = wave <= 1 ? 0f : WaveStartSeconds(wave);
            nextWaveStartSeconds = WaveStartSeconds(wave + 1);
        }
    }
}

using UnityEngine;
using VContainer;

namespace ProjectB.Core
{
    /// <summary>
    /// The one source of a run's combat seconds (plan 22.1a). The clock runs only in <see cref="GameState.Playing"/>
    /// after the player's first step (<see cref="RunStartGate"/>) and stands on LevelUp, in pause, before the first step
    /// and after the run has ended. <see cref="RunStatistics.PlayTime"/>, the spawn director's density, the camera's run
    /// zoom, the HUD timer, achievements and telemetry all read it.
    /// <see cref="GameManager"/> ticks it from its Update so the frame order of the old play time stays the same.
    /// Zero-GC per tick.
    /// </summary>
    public sealed class RunClock
    {
        private readonly RunStartGate startGate;

        /// <summary>Combat seconds of this run.</summary>
        public float Seconds { get; private set; }

        public float Minutes => Seconds / 60f;

        /// <summary>
        /// Counts <see cref="JumpTo"/> and <see cref="Reset"/> calls. A reader that sees it change knows the seconds
        /// moved without being played (a DEV jump, a staged scene, a new run): <see cref="RunTimeline"/> treats the
        /// moments it skipped as passed instead of firing them.
        /// </summary>
        public int JumpCount { get; private set; }

        [Inject]
        public RunClock(RunStartGate startGate)
        {
            this.startGate = startGate;
        }

        /// <summary>A clock without the first-run hold (tests, standalone systems without a game scope).</summary>
        public RunClock() : this(null)
        {
        }

        /// <summary>True when the run's seconds count in this game state.</summary>
        public bool IsRunningIn(GameState state)
        {
            return state == GameState.Playing && (startGate == null || !startGate.IsHolding);
        }

        /// <summary>Adds <paramref name="deltaTime"/> when the clock runs in <paramref name="state"/>.</summary>
        /// <returns>True when the clock ran this frame (the run's per-frame systems tick with it).</returns>
        public bool Tick(float deltaTime, GameState state)
        {
            if (!IsRunningIn(state)) return false;
            if (deltaTime > 0f) Seconds += deltaTime;
            return true;
        }

        /// <summary>Sets the clock (DEV menu wave jumps, benchmarks and tests only).</summary>
        public void JumpTo(float seconds)
        {
            Seconds = Mathf.Max(0f, seconds);
            JumpCount++;
        }

        /// <summary>Back to 0:00 (a new run on the same objects, tests).</summary>
        public void Reset()
        {
            Seconds = 0f;
            JumpCount++;
        }
    }
}

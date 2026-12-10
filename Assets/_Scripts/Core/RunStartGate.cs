using System;
using VContainer;
using VContainer.Unity;
using ProjectB.Meta;

namespace ProjectB.Core
{
    /// <summary>
    /// Holds the first run until the player moves (plan 21.16, author's call 10.12.2026). While the controls picture is
    /// on screen no enemy spawns, the wave clock stands and the run time does not count: a new player tries the
    /// controls on a calm arena and the fight starts with the first step. <see cref="SpawnDirector"/> and
    /// <see cref="GameManager"/> read <see cref="IsHolding"/>; nothing else needs to know.
    /// Later runs, the attract fight and the balance bot (whose saves always have runs) start at once.
    /// Zero-GC per tick.
    /// </summary>
    public sealed class RunStartGate : ITickable
    {
        /// <summary>Same threshold as the FTUE move check: any real stick, key, joystick or mouse-hold direction.</summary>
        public const float MOVE_THRESHOLD_SQR = 0.01f;

        private readonly MoveInputService moveInput;

        /// <summary>True until the first movement of the first run.</summary>
        public bool IsHolding { get; private set; }

        /// <summary>Raised once when the run starts.</summary>
        public event Action Released;

        public RunStartGate(bool hold, MoveInputService moveInput)
        {
            this.moveInput = moveInput;
            IsHolding = hold && moveInput != null;
        }

        [Inject]
        public RunStartGate(IObjectResolver resolver)
            : this(ShouldHold(resolver), TryResolve<MoveInputService>(resolver))
        {
        }

        public void Tick()
        {
            if (!IsHolding) return;
            if (moveInput.Direction.sqrMagnitude > MOVE_THRESHOLD_SQR) Release();
        }

        /// <summary>Starts the run now (first movement, or a caller that must not wait).</summary>
        public void Release()
        {
            if (!IsHolding) return;
            IsHolding = false;
            Released?.Invoke();
        }

        private static bool ShouldHold(IObjectResolver resolver)
        {
            SaveManager save = TryResolve<SaveManager>(resolver);
            RunLaunchContext launch = TryResolve<RunLaunchContext>(resolver);
            return save != null && save.IsFirstRun && (launch == null || !launch.IsAttract);
        }

        private static T TryResolve<T>(IObjectResolver resolver) where T : class
        {
            return resolver != null && resolver.TryResolve(out T value) ? value : null;
        }
    }
}

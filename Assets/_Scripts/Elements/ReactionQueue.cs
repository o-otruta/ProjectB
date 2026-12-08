namespace ProjectB.Elements
{
    /// <summary>A delayed step of a surface chain (Sprint 21.7c).</summary>
    public enum ReactionStepKind : byte
    {
        /// <summary>A poison surface explodes (rate-limited by <see cref="ReactionConfig.explosionsPerSecond"/>).</summary>
        Explode = 0,
        /// <summary>A tar surface catches fire (Wildfire).</summary>
        Ignite = 1,
        /// <summary>The current reaches a water surface (Electrify).</summary>
        Electrify = 2
    }

    /// <summary>
    /// One step of a chain. The target is a surface slot plus its generation: a step whose surface is gone or has
    /// changed (another reaction took it first) is dropped.
    /// </summary>
    public struct ReactionStep
    {
        public ReactionStepKind Kind;
        public int Slot;
        public int Generation;
        public float Due;
        public int Depth;
        /// <summary>Owner of whatever set the step off; the result belongs to the hero if either side is the hero's.</summary>
        public ElementOwner Owner;
        public float Potency;
        /// <summary>Damage of the hit that set the chain off (explosions add a share of it).</summary>
        public float Trigger;
    }

    /// <summary>
    /// Sprint 21.7c: pending chain steps (Explosion → Explosion, Wildfire → Wildfire, current through puddles). Chains
    /// run through this queue with a delay per step instead of recursing within one frame. Fixed capacity, no
    /// allocations; order between steps that are due in the same frame does not matter.
    /// </summary>
    public sealed class ReactionQueue
    {
        private readonly ReactionStep[] steps;
        private int count;

        public ReactionQueue(int capacity = 64)
        {
            steps = new ReactionStep[capacity < 1 ? 1 : capacity];
        }

        public int Count => count;
        public int Capacity => steps.Length;

        /// <summary>False when the queue is full: the chain stops there.</summary>
        public bool TryEnqueue(in ReactionStep step)
        {
            if (count >= steps.Length) return false;
            steps[count++] = step;
            return true;
        }

        public ReactionStep Get(int index) => steps[index];

        /// <summary>Removes a step by moving the last one into its place.</summary>
        public void RemoveAt(int index)
        {
            count--;
            if (index < count) steps[index] = steps[count];
            steps[count] = default;
        }

        public bool Contains(ReactionStepKind kind, int slot, int generation)
        {
            for (int i = 0; i < count; i++)
            {
                ref ReactionStep step = ref steps[i];
                if (step.Kind == kind && step.Slot == slot && step.Generation == generation) return true;
            }
            return false;
        }

        public void Clear()
        {
            for (int i = 0; i < count; i++) steps[i] = default;
            count = 0;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using VContainer.Unity;

namespace ProjectB.Core
{
    /// <summary>A part of the game that knows when one long frame would go unnoticed.</summary>
    public interface IQuietMomentSource
    {
        /// <summary>True while a stalled frame would not be seen as a hitch (game time stopped, a menu…).</summary>
        bool IsQuiet { get; }
    }

    /// <summary>
    /// Root service that answers "would one long frame go unnoticed now?" for one-off main-thread work that cannot be
    /// split, such as a browser compiling a shader program (20–370 ms on a weak tablet). Scene parts register as sources:
    /// <see cref="GameplayQuietMoments"/> (LevelUp, pause, the Game Over panel) and <c>MenuQuietMoments</c> (the main menu
    /// once its live background has been timed). Quiet means game time has stopped, or a timed check that a stall would
    /// skew is not running.
    /// Ticks once a frame to know how long the current quiet moment has lasted, so that callers can let an opening
    /// animation play first. Allocates nothing per frame.
    /// </summary>
    public sealed class QuietMomentService : ITickable
    {
        private readonly List<IQuietMomentSource> sources = new List<IQuietMomentSource>(4);
        private float quietSince;
        private bool wasQuiet;

        /// <summary>Any source is quiet right now.</summary>
        public bool IsQuiet
        {
            get
            {
                for (int i = 0; i < sources.Count; i++)
                {
                    if (sources[i].IsQuiet) return true;
                }
                return false;
            }
        }

        /// <summary>Unscaled seconds the current quiet moment has lasted (as of this frame's tick); 0 when not quiet.</summary>
        public float QuietSeconds => wasQuiet && IsQuiet ? Time.unscaledTime - quietSince : 0f;

        public int SourceCount => sources.Count;

        public void Add(IQuietMomentSource source)
        {
            if (source != null && !sources.Contains(source)) sources.Add(source);
        }

        public void Remove(IQuietMomentSource source)
        {
            sources.Remove(source);
        }

        public void Tick()
        {
            bool quiet = IsQuiet;
            if (quiet && !wasQuiet) quietSince = Time.unscaledTime;
            wasQuiet = quiet;
        }
    }
}

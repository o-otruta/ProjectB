using System;
using ProjectB.Core.Events;
using ProjectB.Meta;
using VContainer;
using VContainer.Unity;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.7e: remembers the reactions the player has seen (<see cref="SaveData.discoveredReactions"/>) and
    /// publishes <see cref="ReactionDiscoveredEvent"/> the first time each one happens on the save — the "new reaction"
    /// toast and the codex read it. Registered only for real runs, never for the menu background. The check per
    /// reaction is a bool lookup: no strings and no allocations in combat.
    /// </summary>
    public sealed class ReactionDiscovery : IStartable, IDisposable
    {
        private readonly GameEventBus eventBus;
        private readonly SaveManager saveManager;
        private readonly bool[] known = new bool[ReactionIds.Count];
        private bool started;

        /// <summary>Reactions seen for the first time in this run (Game Over line).</summary>
        public int NewThisRun { get; private set; }

        /// <summary>Reactions known on the save.</summary>
        public int DiscoveredCount { get; private set; }

        [Inject]
        public ReactionDiscovery(GameEventBus eventBus, SaveManager saveManager = null)
        {
            this.eventBus = eventBus;
            this.saveManager = saveManager;
        }

        public void Start()
        {
            if (started || eventBus == null) return;
            started = true;
            Reload();
            eventBus.Subscribe<ReactionTriggeredEvent>(OnReactionTriggered);
        }

        public void Dispose()
        {
            if (!started) return;
            started = false;
            eventBus.Unsubscribe<ReactionTriggeredEvent>(OnReactionTriggered);
        }

        public bool IsKnown(ReactionId reaction)
        {
            int index = (int)reaction;
            return index > 0 && index < known.Length && known[index];
        }

        /// <summary>Reads the known reactions from the save again.</summary>
        public void Reload()
        {
            Array.Clear(known, 0, known.Length);
            DiscoveredCount = 0;
            var list = saveManager?.Data?.discoveredReactions;
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (!ReactionIds.TryParse(list[i], out ReactionId reaction)) continue;
                int index = (int)reaction;
                if (known[index]) continue;
                known[index] = true;
                DiscoveredCount++;
            }
        }

        private void OnReactionTriggered(ReactionTriggeredEvent evt)
        {
            int index = (int)evt.Reaction;
            if (index <= 0 || index >= known.Length || known[index]) return;
            known[index] = true;
            DiscoveredCount++;
            NewThisRun++;
            // Saved with the run result; a closed tab only means the toast shows once more.
            saveManager?.AddDiscoveredReaction(ReactionIds.Id(evt.Reaction), saveImmediately: false);
            eventBus.Publish(new ReactionDiscoveredEvent(evt.Reaction, DiscoveredCount));
        }
    }
}

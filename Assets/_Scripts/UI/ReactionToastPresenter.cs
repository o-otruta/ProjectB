using System;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using VContainer;
using VContainer.Unity;

namespace ProjectB.UI
{
    /// <summary>
    /// Sprint 21.7e: shows <see cref="ReactionToastUI"/> with a soft chime for every
    /// <see cref="ReactionDiscoveredEvent"/>. The toast is built on the first discovery, so runs where the player
    /// already knows every reaction create nothing. Registered only for real runs.
    /// </summary>
    public sealed class ReactionToastPresenter : IStartable, IDisposable
    {
        private readonly GameEventBus eventBus;
        private readonly IObjectResolver resolver;
        private readonly AudioManager audioManager;
        private ReactionToastUI toast;
        private bool started;

        public ReactionToastUI Toast => toast;

        [Inject]
        public ReactionToastPresenter(GameEventBus eventBus, IObjectResolver resolver = null,
            AudioManager audioManager = null)
        {
            this.eventBus = eventBus;
            this.resolver = resolver;
            this.audioManager = audioManager;
        }

        /// <summary>For tests and tools: use this toast instead of building one in the HUD.</summary>
        public void UseToast(ReactionToastUI existing) => toast = existing;

        public void Start()
        {
            if (started || eventBus == null) return;
            started = true;
            eventBus.Subscribe<ReactionDiscoveredEvent>(OnDiscovered);
        }

        public void Dispose()
        {
            if (!started) return;
            started = false;
            eventBus.Unsubscribe<ReactionDiscoveredEvent>(OnDiscovered);
        }

        private void OnDiscovered(ReactionDiscoveredEvent evt)
        {
            if (toast == null)
            {
                HudTopStack stack = null;
                if (resolver == null || !resolver.TryResolve(out stack) || stack == null) return;
                toast = ReactionToastUI.Create(stack);
            }
            toast.Enqueue(evt.Reaction);
            audioManager?.PlaySfx(SfxType.ReactionDiscovered, randomizePitch: false);
        }
    }
}

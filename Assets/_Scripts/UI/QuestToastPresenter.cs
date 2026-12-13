using System;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Meta;
using VContainer;
using VContainer.Unity;

namespace ProjectB.UI
{
    /// <summary>
    /// Plan 22.7d: shows <see cref="QuestToastUI"/> with a soft chime when a quest is completed during a run. The toast
    /// is built on the first completion, so runs without one create nothing. Registered only for real runs.
    /// </summary>
    public sealed class QuestToastPresenter : IStartable, IDisposable
    {
        private readonly QuestService quests;
        private readonly IObjectResolver resolver;
        private readonly AudioManager audioManager;
        private QuestToastUI toast;
        private bool started;

        public QuestToastUI Toast => toast;

        [Inject]
        public QuestToastPresenter(QuestService quests, IObjectResolver resolver, AudioManager audioManager)
        {
            this.quests = quests;
            this.resolver = resolver;
            this.audioManager = audioManager;
        }

        /// <summary>For tests and tools: use this toast instead of building one in the HUD.</summary>
        public void UseToast(QuestToastUI existing) => toast = existing;

        public void Start()
        {
            if (started || quests == null) return;
            started = true;
            quests.Completed += OnCompleted;
        }

        public void Dispose()
        {
            if (!started) return;
            started = false;
            quests.Completed -= OnCompleted;
        }

        private void OnCompleted(QuestCompletion completion)
        {
            if (toast == null)
            {
                HudTopStack stack = null;
                if (resolver == null || !resolver.TryResolve(out stack) || stack == null) return;
                toast = QuestToastUI.Create(stack);
            }
            toast.Enqueue(completion);
            audioManager?.PlaySfx(SfxType.ReactionDiscovered, randomizePitch: false);
        }
    }
}

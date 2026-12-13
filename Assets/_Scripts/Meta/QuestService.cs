using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using ProjectB.Data;

namespace ProjectB.Meta
{
    /// <summary>One completed quest: what it was, the target reached and what it paid (already credited).</summary>
    public readonly struct QuestCompletion
    {
        public readonly QuestDefinition quest;
        public readonly int shownTarget;
        public readonly int coins;
        public readonly int tickets;

        public QuestCompletion(QuestDefinition quest, int shownTarget, int coins, int tickets)
        {
            this.quest = quest;
            this.shownTarget = shownTarget;
            this.coins = coins;
            this.tickets = tickets;
        }
    }

    /// <summary>
    /// Plan 22.7d: the endless quests. Three quests are on the board (<see cref="RetentionConfig.activeQuests"/>); progress
    /// carries over between runs, except for one-run quests, which start over with every run. A completed quest pays at
    /// once — coins from the best run with a floor, and a wheel ticket for every third quest while the wheel is shown
    /// (<see cref="RetentionConfig.QuestsGiveTickets"/>) — and is replaced by a quest
    /// of another kind, whose target is bigger the more often that kind was done. The run tracker
    /// (<c>QuestRunTracker</c>) feeds the progress; the attract fight has no tracker, so it never moves a quest.
    /// Progress calls allocate nothing: the board lives in <see cref="SaveData.quests"/> and reaches the disk with the
    /// game's own saves (run end, checkpoint); a completion saves at once.
    /// </summary>
    public sealed class QuestService : IInitializable
    {
        private readonly SaveManager saveManager;
        private readonly RetentionConfig config;
        private readonly QuestCatalog catalog;
        private readonly System.Random random;
        private readonly List<QuestDefinition> candidates = new List<QuestDefinition>(16);

        /// <summary>The board changed: a quest was completed and replaced, or the badge was seen.</summary>
        public event Action Changed;

        /// <summary>A quest was completed; its reward is already credited.</summary>
        public event Action<QuestCompletion> Completed;

        [Inject]
        public QuestService(SaveManager saveManager, RetentionConfig config, QuestCatalog catalog)
            : this(saveManager, config, catalog, new System.Random()) { }

        /// <summary>Tests pass a seeded generator.</summary>
        public QuestService(SaveManager saveManager, RetentionConfig config, QuestCatalog catalog, System.Random random)
        {
            this.saveManager = saveManager;
            this.config = config != null ? config : RetentionConfig.CreateRuntimeDefault();
            this.catalog = catalog != null ? catalog : QuestCatalog.CreateRuntimeDefault();
            this.random = random ?? new System.Random();
        }

        private SaveData Data => saveManager?.Data;

        public QuestCatalog Catalog => catalog;

        public void Initialize()
        {
            catalog.BuildLookup();
            EnsureBoard();
        }

        /// <summary>Quests on the board.</summary>
        public int ActiveCount
        {
            get
            {
                EnsureBoard();
                return Data?.quests != null ? Data.quests.Count : 0;
            }
        }

        public QuestSlotData GetSlot(int index) => Data.quests[index];

        public QuestDefinition GetQuest(int index) => catalog.Find(Data.quests[index].id);

        public int CompletedTotal => Data != null ? Data.questsCompleted : 0;

        /// <summary>Whether quests give wheel tickets: not while the wheel is hidden.</summary>
        public bool GivesTickets => config.QuestsGiveTickets;

        /// <summary>Quests still to complete until the next ticket (1 = the next quest gives one).</summary>
        public int QuestsToTicket
        {
            get
            {
                int every = Mathf.Max(1, config.questsPerTicket);
                return every - CompletedTotal % every;
            }
        }

        /// <summary>Quests completed since the quests window was last opened (the hub badge).</summary>
        public int UnseenCompleted => Data != null ? Mathf.Max(0, Data.questsCompleted - Data.questsSeen) : 0;

        /// <summary>Coins one completed quest pays now.</summary>
        public int CoinsPerQuest => config.QuestCoins(Data != null ? Data.bestRunCoins : 0);

        /// <summary>The window was opened: the badge starts counting from here.</summary>
        public void MarkSeen()
        {
            SaveData data = Data;
            if (data == null || data.questsSeen == data.questsCompleted) return;
            data.questsSeen = data.questsCompleted;
            Changed?.Invoke();
        }

        /// <summary>Adds to every quest of <paramref name="kind"/> that counts across runs.</summary>
        public void AddProgress(QuestKind kind, int amount)
        {
            if (amount <= 0) return;
            List<QuestSlotData> board = Data?.quests;
            if (board == null) return;
            for (int i = 0; i < board.Count; i++)
            {
                QuestSlotData slot = board[i];
                QuestDefinition quest = catalog.Find(slot.id);
                if (quest == null || quest.kind != kind || quest.oneRun) continue;
                slot.progress = slot.progress > int.MaxValue - amount ? int.MaxValue : slot.progress + amount;
                if (slot.progress >= slot.target) Complete(i, quest);
            }
        }

        /// <summary>A one-run value (the hero's level, the best combo): one-run quests of <paramref name="kind"/> keep the highest.</summary>
        public void ReportRunValue(QuestKind kind, int value)
        {
            List<QuestSlotData> board = Data?.quests;
            if (board == null) return;
            for (int i = 0; i < board.Count; i++)
            {
                QuestSlotData slot = board[i];
                if (value <= slot.progress) continue;
                QuestDefinition quest = catalog.Find(slot.id);
                if (quest == null || quest.kind != kind || !quest.oneRun) continue;
                slot.progress = value;
                if (slot.progress >= slot.target) Complete(i, quest);
            }
        }

        /// <summary>A run starts: one-run quests start over.</summary>
        public void BeginRun()
        {
            EnsureBoard();
            List<QuestSlotData> board = Data?.quests;
            if (board == null) return;
            for (int i = 0; i < board.Count; i++)
            {
                QuestDefinition quest = catalog.Find(board[i].id);
                if (quest != null && quest.oneRun) board[i].progress = 0;
            }
        }

        /// <summary>The shown progress ("4" of "4 / 10 min") of the quest at <paramref name="index"/>.</summary>
        public int ShownProgress(int index)
        {
            QuestDefinition quest = GetQuest(index);
            QuestSlotData slot = GetSlot(index);
            int per = quest != null ? quest.UnitsPerShown : 1;
            return Mathf.Min(slot.progress, slot.target) / per;
        }

        public int ShownTarget(int index)
        {
            QuestDefinition quest = GetQuest(index);
            return GetSlot(index).target / (quest != null ? quest.UnitsPerShown : 1);
        }

        /// <summary>DEV menu: completes the first quest on the board.</summary>
        public void DevCompleteFirst()
        {
            if (ActiveCount == 0) return;
            QuestDefinition quest = GetQuest(0);
            if (quest == null) return;
            GetSlot(0).progress = GetSlot(0).target;
            Complete(0, quest);
        }

        private void Complete(int index, QuestDefinition quest)
        {
            SaveData data = Data;
            QuestSlotData slot = data.quests[index];
            int shownTarget = slot.target / quest.UnitsPerShown;
            int coins = config.QuestCoins(data.bestRunCoins);
            data.questsCompleted++;
            int tickets = config.QuestsGiveTickets && data.questsCompleted % Mathf.Max(1, config.questsPerTicket) == 0 ? 1 : 0;
            data.questCompletions[quest.id] = CompletionsOf(quest) + 1;

            Assign(slot, PickNext(quest));
            saveManager.AddCoins(coins, saveImmediately: false);
            saveManager.AddWheelTickets(tickets, saveImmediately: false);
            saveManager.Save();

            Completed?.Invoke(new QuestCompletion(quest, shownTarget, coins, tickets));
            Changed?.Invoke();
        }

        private int CompletionsOf(QuestDefinition quest) =>
            Data != null && Data.questCompletions.TryGetValue(quest.id, out int done) ? done : 0;

        private void Assign(QuestSlotData slot, QuestDefinition quest)
        {
            slot.id = quest.id;
            slot.target = Mathf.Max(1, quest.TargetFor(CompletionsOf(quest)));
            slot.progress = 0;
        }

        /// <summary>A quest of a kind not on the board and not the one just done; the same kind only when nothing else is left.</summary>
        private QuestDefinition PickNext(QuestDefinition done)
        {
            Collect(done, allowSameKind: false);
            if (candidates.Count == 0) Collect(done, allowSameKind: true);
            if (candidates.Count == 0) return done;
            return candidates[random.Next(candidates.Count)];
        }

        private void Collect(QuestDefinition done, bool allowSameKind)
        {
            candidates.Clear();
            for (int i = 0; i < catalog.Count; i++)
            {
                QuestDefinition quest = catalog.Get(i);
                if (quest == null || string.IsNullOrEmpty(quest.id)) continue;
                if (!allowSameKind && quest.kind == done.kind) continue;
                if (IsOnBoard(quest, except: done)) continue;
                candidates.Add(quest);
            }
        }

        private bool IsOnBoard(QuestDefinition quest, QuestDefinition except)
        {
            List<QuestSlotData> board = Data.quests;
            for (int i = 0; i < board.Count; i++)
            {
                if (except != null && board[i].id == except.id) continue;
                QuestDefinition active = catalog.Find(board[i].id);
                if (active != null && active.kind == quest.kind) return true;
            }
            return false;
        }

        /// <summary>
        /// Keeps <see cref="RetentionConfig.activeQuests"/> known quests on the board: drops unknown ids, and fills free
        /// places with the starter quests first (a new player gets enemies, minutes and barrels), then with random ones.
        /// </summary>
        private void EnsureBoard()
        {
            SaveData data = Data;
            if (data == null) return;
            data.quests ??= new List<QuestSlotData>();
            data.questCompletions ??= new SerializableDictionary<string, int>();
            List<QuestSlotData> board = data.quests;
            int wanted = Mathf.Min(Mathf.Max(1, config.activeQuests), catalog.Count);
            if (board.Count == wanted && AllKnown(board)) return;

            for (int i = board.Count - 1; i >= 0; i--)
            {
                if (board[i] == null || catalog.Find(board[i].id) == null) board.RemoveAt(i);
            }
            while (board.Count > wanted) board.RemoveAt(board.Count - 1);

            for (int pass = 0; pass < 2 && board.Count < wanted; pass++)
            {
                for (int i = 0; i < catalog.Count && board.Count < wanted; i++)
                {
                    QuestDefinition quest = catalog.Get(i);
                    if (quest == null || (pass == 0 && !quest.starter) || IsOnBoard(quest, null)) continue;
                    if (pass == 1)
                    {
                        // Random fill: pick among the kinds still missing.
                        candidates.Clear();
                        for (int j = 0; j < catalog.Count; j++)
                        {
                            QuestDefinition other = catalog.Get(j);
                            if (other != null && !IsOnBoard(other, null)) candidates.Add(other);
                        }
                        if (candidates.Count == 0) break;
                        quest = candidates[random.Next(candidates.Count)];
                    }
                    var slot = new QuestSlotData();
                    Assign(slot, quest);
                    board.Add(slot);
                }
            }
        }

        private bool AllKnown(List<QuestSlotData> board)
        {
            for (int i = 0; i < board.Count; i++)
            {
                if (board[i] == null || catalog.Find(board[i].id) == null) return false;
            }
            return true;
        }
    }
}

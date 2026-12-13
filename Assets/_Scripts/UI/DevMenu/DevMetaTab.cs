#if UNITY_EDITOR || DEVELOPMENT_BUILD
using ProjectB.Meta;

namespace ProjectB.UI.DevMenu
{
    /// <summary>Meta for testing the Constellation, offline income, playtime gifts and quests: written to the save, seen from the next menu visit.</summary>
    public sealed class DevMetaTab : IDevMenuTab
    {
        private readonly DevMenuContext c;

        public DevMetaTab(DevMenuContext context) => c = context;

        public string Title => "Meta";

        public void OnShown() { }

        public void Build(DevMenuBuilder b)
        {
            b.Section("Save");
            b.Button("+5000 coins", () => c.Save?.AddCoins(5000, saveImmediately: true), DevMenuStyle.Gold);
            b.Button("+25 shards", () => c.Save?.AddBossShards(25, saveImmediately: true), DevMenuStyle.Frost);
            b.Button("Reset Constellation", () => c.Save?.ClearTalentLevels(saveImmediately: true), DevMenuStyle.Danger);
            b.Text(() => c.Save == null || c.Save.Data == null ? "No save"
                : $"Saved coins {c.Save.Data.coins}  |  shards {c.Save.Data.bossShards}", DevMenuStyle.Status);
            b.Note("Written to the save at once; the menu shows it on the next visit.");

            b.Section("Offline income (22.7a)");
            b.Button("Away 1 h", () => c.OfflineIncome?.DevSimulateAbsence(1f), DevMenuStyle.Gold);
            b.Button("Away 12 h (cap)", () => c.OfflineIncome?.DevSimulateAbsence(12f), DevMenuStyle.Gold);
            b.Text(() => c.OfflineIncome == null ? "No offline income service"
                : $"Pending {c.OfflineIncome.PendingCoins}  |  {c.OfflineIncome.CoinsPerHour}/h up to {c.OfflineIncome.CapHours:0.#} h", DevMenuStyle.Status);
            b.Note("The hub opens the window with the pending coins.");

            b.Section("Playtime gifts (22.7b)");
            b.Button("+10 min playtime", () => c.Gifts?.DevAddMinutes(10f), DevMenuStyle.Gold);
            b.Button("Next day", () => c.Gifts?.DevStartNextDay(), DevMenuStyle.Frost);
            b.Button("+1 wheel ticket", () => c.Save?.AddWheelTickets(1), DevMenuStyle.Gold);
            b.Text(() => c.Gifts == null || c.Save?.Data == null ? "No gift service"
                : $"Today {c.Gifts.SecondsToday / 60f:0.0} min  |  ready {c.Gifts.ReadyCount}  |  tickets {c.Save.Data.wheelTickets}", DevMenuStyle.Status);
            b.Note("Next day credits the opened gifts and starts the count over.");

            b.Section("Quests (22.7d)");
            b.Button("Complete quest", () => c.Quests?.DevCompleteFirst(), DevMenuStyle.Gold);
            b.Text(() => c.Quests == null ? "No quest service"
                : $"Done {c.Quests.CompletedTotal}  |  to ticket {c.Quests.QuestsToTicket}  |  first {QuestLine(0)}", DevMenuStyle.Status);
            b.Note("Completes the first quest on the board: pays it, shows the toast in a run and puts a new quest in its place.");
        }

        private string QuestLine(int index)
        {
            if (c.Quests == null || index >= c.Quests.ActiveCount) return "-";
            var quest = c.Quests.GetQuest(index);
            return $"{(quest != null ? quest.id : "?")} {c.Quests.ShownProgress(index)}/{c.Quests.ShownTarget(index)}";
        }
    }
}
#endif

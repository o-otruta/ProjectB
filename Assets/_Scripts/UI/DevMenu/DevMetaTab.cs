#if UNITY_EDITOR || DEVELOPMENT_BUILD
namespace ProjectB.UI.DevMenu
{
    /// <summary>Meta for testing the Constellation: written to the save, seen from the next menu visit.</summary>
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
        }
    }
}
#endif

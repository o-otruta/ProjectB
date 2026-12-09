#if UNITY_EDITOR || DEVELOPMENT_BUILD
using ProjectB.Visuals;

namespace ProjectB.UI.DevMenu
{
    /// <summary>Hero and combat: god mode, healing, ultimate, levels, run coins, slots, hit-feel.</summary>
    public sealed class DevHeroTab : IDevMenuTab
    {
        private readonly DevMenuContext c;

        public DevHeroTab(DevMenuContext context) => c = context;

        public string Title => "Hero";

        public void OnShown() { }

        public void Build(DevMenuBuilder b)
        {
            b.Section("Survival");
            b.Toggle("God mode", () => c.Health != null && c.Health.IsGodMode, on => c.Health?.SetGodMode(on));
            b.Button("Heal full", () => c.Health?.Heal(c.Health.MaxHp), DevMenuStyle.On);
            b.Button("Reset ult CD", () => c.Ultimate?.ResetCooldown(), DevMenuStyle.Action);

            b.Section("Progress in this run");
            b.Button("+1 Level up", () =>
            {
                c.CloseMenu();
                c.Experience?.ForceLevelUp();
            }, DevMenuStyle.On);
            b.Button("+1000 coins", () => c.Economy?.AddCoin(1000), DevMenuStyle.Gold);
            b.Button("+1 active / passive slot", () =>
            {
                c.Save?.AddBonusActiveSlots(1, false);
                c.Save?.AddBonusPassiveSlots(1, false);
            }, DevMenuStyle.Action);

            b.Section("Feel");
            HitFeelOptions feel = HitFeelOptions.Current;
            b.Toggle("Hit-feel", () => feel.EffectsEnabled, on => feel.EffectsEnabled = on);
        }
    }
}
#endif

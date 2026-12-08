#if UNITY_EDITOR || DEVELOPMENT_BUILD
namespace ProjectB.Core.BalanceBot
{
    public enum BalanceBotStrategyKind
    {
        Random = 0,
        GreedyDamage = 1,
        FixedBuild = 2,
        AutoPick = 3,
        /// <summary>Sprint 21.7f: builds around reactions (<see cref="ElementalCardPickStrategy"/>).</summary>
        Elemental = 4
    }
}
#endif

namespace ProjectB.Core
{
    /// <summary>
    /// How a run ended (plan 22.1e). <see cref="Death"/> and <see cref="Victory"/> are the game's own ends: the hero
    /// died, or the map's boss was killed. <see cref="TimeLimit"/> is the bot's run limit; <see cref="Stopped"/> is
    /// everything else that cut a run short (watchdog, benchmark pass, leaving the scene). The game itself only ends
    /// runs as Death or Victory; telemetry and the bot use the other two.
    /// </summary>
    public enum RunOutcome : byte
    {
        Death = 0,
        Victory = 1,
        TimeLimit = 2,
        Stopped = 3
    }
}

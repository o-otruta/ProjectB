namespace ProjectB.Data.Enemies
{
    // Values are serialized in assets and in the achievement progress: never renumber. 1 (Swarm Rush) and 5 (Corridor
    // Horde) became formations of the horde in 22.3b, 4 (Elite Ambush) was removed in 22.13; they are not reused.
    public enum RunEventType
    {
        None = 0,
        GoldGoblin = 2,
        BloodMoon = 3,
        Hail = 6,
        Fog = 7,
        EliteSurge = 8
    }
}

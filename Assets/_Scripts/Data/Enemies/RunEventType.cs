namespace ProjectB.Data.Enemies
{
    // Values are serialized in assets: never renumber. 1 (Swarm Rush) and 5 (Corridor Horde) became formations
    // of the horde in 22.3b and are not reused.
    public enum RunEventType
    {
        None = 0,
        GoldGoblin = 2,
        BloodMoon = 3,
        EliteAmbush = 4,
        Hail = 6
    }
}

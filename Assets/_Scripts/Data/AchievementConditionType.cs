namespace ProjectB.Data
{
    /// <summary>
    /// What an achievement measures. Values are serialized in assets — never renumber existing entries.
    /// "Lifetime" counters accumulate across runs; "best" conditions keep the best single-run value;
    /// "set" conditions count distinct members (heroes, reactions, events) stored in <c>SaveData.achievementSetEntries</c>.
    /// </summary>
    public enum AchievementConditionType
    {
        /// <summary>Best run duration survived in whole seconds (respects <see cref="AchievementData.runConstraint"/>).</summary>
        SurviveSeconds = 0,
        /// <summary>Lifetime kills.</summary>
        TotalKills = 1,
        /// <summary>Lifetime big-boss kills; <c>targetId</c> = boss id, empty = any boss.</summary>
        DefeatBoss = 2,
        /// <summary>Best level of a single ability; <c>targetId</c> = ability id, empty = any.</summary>
        MaxAbilityLevel = 3,
        /// <summary>Best number of abilities owned in one run.</summary>
        CollectAbilitiesInRun = 4,
        /// <summary>Best continuous stretch without taking damage in whole seconds.</summary>
        NoDamageSeconds = 5,
        /// <summary>Lifetime secret items found; <c>targetId</c> = item id.</summary>
        FindSecretItem = 6,
        /// <summary>Lifetime Challenge Shrines cleared.</summary>
        ClearShrines = 7,
        /// <summary>Best kill combo.</summary>
        ReachCombo = 8,

        /// <summary>Lifetime mini-boss kills.</summary>
        DefeatMiniBosses = 9,
        /// <summary>Best kills in a single run.</summary>
        KillsInRun = 10,
        /// <summary>Lifetime elite kills.</summary>
        EliteKills = 11,
        /// <summary>Best number of enemies hit by a single barrel explosion.</summary>
        BarrelMultiKill = 12,
        /// <summary>Lifetime Siege Golemite shells broken.</summary>
        SiegeShellsBroken = 13,
        /// <summary>Best XP pulled in by one Vacuum Magnet.</summary>
        VacuumMagnetXp = 14,
        /// <summary>Distinct elemental reactions ever triggered (set).</summary>
        UniqueReactions = 15,
        /// <summary>Best number of distinct elemental reactions triggered in one run.</summary>
        ReactionsInRun = 16,
        /// <summary>Lifetime ultimates used.</summary>
        UltimatesUsed = 17,
        /// <summary>Lifetime big bosses killed before their anti-kite enrage kicked in.</summary>
        BossBeforeEnrage = 18,
        /// <summary>Lifetime big bosses killed while hero HP is at or below <c>conditionParam</c> percent.</summary>
        BossAtLowHp = 19,
        // 20 (RunDurationMinutes) retired in 22.6a with marathon_30; do not reuse.
        /// <summary>Lifetime completed run events; <c>targetId</c> = <see cref="ProjectB.Data.Enemies.RunEventType"/> name, empty = any.</summary>
        RunEventsCompleted = 21,
        /// <summary>Distinct run event types completed (set).</summary>
        UniqueRunEvents = 22,
        // 23 (UniqueMutators) retired in 22.13: mutators are run events (UniqueRunEvents); do not reuse.
        /// <summary>Lifetime Second Wind triggers.</summary>
        SecondWindTriggers = 24,
        /// <summary>Distinct heroes that survived <c>conditionParam</c> seconds in a single run (set).</summary>
        HeroesSurvivedSeconds = 25,

        // --- Meta (synced from SaveData by MetaAchievementSync) ---
        TotalRuns = 26,
        TalentsUnlocked = 27,
        KeyNodesUnlocked = 28,
        MetaUpgradeLevels = 29,
        /// <summary>Days in which at least one playtime gift was opened (22.7b; was daily bonus claims).</summary>
        GiftDays = 30,
        AbilitiesUnlocked = 31
    }
}

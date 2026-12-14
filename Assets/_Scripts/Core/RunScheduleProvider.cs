using UnityEngine;
using ProjectB.Data;
using ProjectB.Data.Enemies;

namespace ProjectB.Core
{
    /// <summary>
    /// The map, schedule and roster captured for one run.
    /// </summary>
    public sealed class RunScheduleProvider
    {
        private EnemyRoster roster;

        public RunScheduleConfig Schedule { get; }
        public MapData Map { get; }

        /// <summary>The roster of <see cref="Schedule"/>, built once.</summary>
        public EnemyRoster Roster => roster ??= new EnemyRoster(Schedule);

        public RunScheduleProvider() : this(LoadDefault())
        {
        }

        public RunScheduleProvider(RunScheduleConfig schedule)
        {
            Schedule = schedule != null ? schedule : ScriptableObject.CreateInstance<RunScheduleConfig>();
        }

        public RunScheduleProvider(RunLaunchContext launch, MapSelectionService maps)
        {
            Map = ResolveMap(launch, maps);
            Schedule = Map?.runSchedule ?? LoadDefault() ?? ScriptableObject.CreateInstance<RunScheduleConfig>();
        }

        private static MapData ResolveMap(RunLaunchContext launch, MapSelectionService maps)
        {
            MapData requested = launch?.MapOverride;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (launch != null && launch.IsDevelopmentMapOverride && requested != null && requested.runSchedule != null)
                return requested;
#endif
            if (requested != null && maps != null)
            {
                if (maps.GetAvailability(requested) == MapAvailability.Playable)
                    return requested;
                if (launch != null && launch.IsAttract && maps.HasMenuBackground(requested))
                    return requested;
            }
            return maps?.DefaultMap;
        }

        public static RunScheduleConfig LoadDefault()
        {
            RunScheduleConfig asset = Resources.Load<RunScheduleConfig>(RunScheduleConfig.DEFAULT_RESOURCE_PATH);
            if (asset == null)
            {
                Debug.LogWarning($"[RunScheduleProvider] '{RunScheduleConfig.DEFAULT_RESOURCE_PATH}' not found in Resources; the run has no roster.");
            }
            return asset;
        }
    }
}

using UnityEngine;
using VContainer;
using ProjectB.Data.Enemies;

namespace ProjectB.Core
{
    /// <summary>
    /// The run's active schedule (plan 22.1c) and its roster. Until maps exist (22.2) it is the forest schedule from
    /// Resources; a map will hand its own schedule here.
    /// </summary>
    public sealed class RunScheduleProvider
    {
        private EnemyRoster roster;

        public RunScheduleConfig Schedule { get; private set; }

        /// <summary>The roster of <see cref="Schedule"/>, built once.</summary>
        public EnemyRoster Roster => roster ??= new EnemyRoster(Schedule);

        [Inject]
        public RunScheduleProvider() : this(LoadDefault())
        {
        }

        public RunScheduleProvider(RunScheduleConfig schedule)
        {
            Schedule = schedule != null ? schedule : ScriptableObject.CreateInstance<RunScheduleConfig>();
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

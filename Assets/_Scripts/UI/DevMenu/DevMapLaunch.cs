#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Text;
using ProjectB.Core;
using ProjectB.Core.BalanceBot;
using ProjectB.Data;

namespace ProjectB.UI.DevMenu
{
    /// <summary>
    /// DEV start of a run on any map with a schedule, a locked one too: the next <c>Gameplay</c> load runs on it.
    /// Shared by the DEV menu's Run tab and the device probes (<c>run &lt;map id&gt;</c>).
    /// </summary>
    public static class DevMapLaunch
    {
        public static bool TryPrepare(MapData map)
        {
            if (map == null || BalanceBotRunner.IsBatchRunning) return false;
            return RootServices.TryResolve(out RunLaunchContext launch) && launch.TrySetDevelopmentMap(map);
        }

        /// <summary>The map with this id (case ignored), or null.</summary>
        public static MapData Find(string id)
        {
            if (string.IsNullOrEmpty(id) || !RootServices.TryResolve(out MapSelectionService maps)) return null;
            foreach (MapData map in maps.Maps)
            {
                if (map != null && string.Equals(map.id, id, StringComparison.OrdinalIgnoreCase)) return map;
            }
            return null;
        }

        /// <summary>Ids of the maps a run can start on, for the probe's reply.</summary>
        public static string PlayableIds()
        {
            var sb = new StringBuilder(64);
            if (!RootServices.TryResolve(out MapSelectionService maps)) return string.Empty;
            foreach (MapData map in maps.Maps)
            {
                if (map == null || map.runSchedule == null) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(map.id);
            }
            return sb.ToString();
        }
    }
}
#endif

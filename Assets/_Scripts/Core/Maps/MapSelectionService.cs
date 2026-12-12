using System;
using System.Collections.Generic;
using ProjectB.Data;
using ProjectB.Meta;

namespace ProjectB.Core
{
    public enum MapAvailability
    {
        Locked,
        ComingSoon,
        Playable
    }

    public sealed class MapSelectionService
    {
        private readonly SaveManager save;
        private SaveData selectionSave;
        private MapData selection;

        public MapSelectionService(SaveManager save, MapCatalog catalog)
        {
            this.save = save;
            Maps = catalog != null && catalog.maps != null ? catalog.maps : Array.Empty<MapData>();
        }

        public event Action<MapData> SelectionChanged;
        public IReadOnlyList<MapData> Maps { get; }

        public MapData SelectedMap
        {
            get
            {
                if (ReferenceEquals(selectionSave, save.Data)) return selection;
                selectionSave = save.Data;
                selection = null;
                foreach (MapData map in Maps)
                {
                    if (GetAvailability(map) != MapAvailability.Playable) continue;
                    selection ??= map;
                    if (map.id == save.Data?.selectedMapId)
                    {
                        selection = map;
                        break;
                    }
                }
                return selection;
            }
        }

        // A launch without an explicit selection uses the campaign's first map.
        public MapData DefaultMap => Maps.Count > 0 ? Maps[0] : null;

        public MapAvailability GetAvailability(MapData map)
        {
            if (map == null || (map.prerequisite != null && GetWins(map.prerequisite) == 0))
                return MapAvailability.Locked;
            return map.inGame && map.runSchedule != null ? MapAvailability.Playable : MapAvailability.ComingSoon;
        }

        public bool Select(MapData map)
        {
            if (map == null || map == SelectedMap) return false;
            foreach (MapData candidate in Maps)
            {
                if (candidate != map) continue;
                selection = map;
                save.SetSelectedMapId(map.id);
                SelectionChanged?.Invoke(map);
                return true;
            }
            return false;
        }

        public int GetWins(MapData map) =>
            map != null && save.Data?.mapVictories != null &&
            save.Data.mapVictories.TryGetValue(map.id, out int wins) ? wins : 0;

        public float GetBestTime(MapData map) =>
            map != null && save.Data?.mapBestRunSeconds != null &&
            save.Data.mapBestRunSeconds.TryGetValue(map.id, out float seconds) ? seconds : 0f;

        public void RecordRun(MapData map, float seconds, RunOutcome outcome)
        {
            if (map == null || (outcome != RunOutcome.Death && outcome != RunOutcome.Victory)) return;
            save.RecordMapRun(map.id, seconds, outcome == RunOutcome.Victory);
        }
    }
}

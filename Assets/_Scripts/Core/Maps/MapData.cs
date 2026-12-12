using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Visuals;
using UnityEngine;

namespace ProjectB.Data
{
    [CreateAssetMenu(fileName = "Map", menuName = "ProjectB/Data/Map")]
    public sealed class MapData : ScriptableObject
    {
        public string id;
        public string nameKey;
        public string unlockRequirementKey;
        public BossData boss;
        public Element element;
        public RunScheduleConfig runSchedule;
        public ArenaConfig arena;
        [Tooltip("The light arena of the menu's live background on this map (22.10). Empty: " +
                 "AttractModeConfig.attractArenaConfig, the night forest's.")]
        public ArenaConfig attractArena;
        public LightingPreset lighting;
        public MapData prerequisite;
        public bool inGame;
    }
}

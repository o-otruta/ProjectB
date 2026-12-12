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
        public LightingPreset lighting;
        public MapData prerequisite;
        public bool inGame;
    }
}

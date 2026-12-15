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
        [Tooltip("The run's music on this map (22.5a7). Empty: AudioCatalog.gameplayMusicClip, the night forest's. " +
                 "The boss and menu tracks stay shared.")]
        public AudioClip gameplayMusic;
        [Tooltip("Gain of gameplayMusic, in place of AudioCatalog.gameplayMusicVolume.")]
        [Range(0f, 1.5f)] public float gameplayMusicVolume = 1f;
        public MapData prerequisite;
        public bool inGame;
    }
}

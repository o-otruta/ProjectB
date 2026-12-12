using UnityEngine;

namespace ProjectB.Data.Enemies
{
    [CreateAssetMenu(fileName = "FrostWispEnemyData", menuName = "ProjectB/Data/Enemies/FrostWispEnemyData")]
    public class FrostWispEnemyData : EnemyData
    {
        [Header("Frost Wisp Flight & Death Zone")]
        [Min(0f)]
        [Tooltip("Visual hover elevation above the ground")]
        public float hoverHeight = 1.15f;

        [Min(0.5f)]
        [Tooltip("Radius of the enemy ice left behind when the wisp dies (Sprint 21.7c: a surface; fire melts it)")]
        public float frostZoneRadius = 2.6f;

        [Min(0.25f)]
        [Tooltip("Duration in seconds of the death frost zone")]
        public float frostZoneDuration = 3.5f;

    }
}

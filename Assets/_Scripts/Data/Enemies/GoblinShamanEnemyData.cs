using UnityEngine;

namespace ProjectB.Data.Enemies
{
    /// <summary>
    /// Goblin Shaman (22.3a4): walks to the nearest puddle, stands in it and casts bolts of that puddle's element
    /// (fire, water, frost, lightning on electrified water, poison, tar). Away from puddles it throws the same bolt with no
    /// element from range — plain physical damage.
    /// Cast range and cooldown are the weapon's (<see cref="ShootingEnemyData.weaponData"/>: range, attackCooldown).
    /// </summary>
    [CreateAssetMenu(fileName = "GoblinShamanEnemyData", menuName = "ProjectB/Data/Enemies/GoblinShamanEnemyData")]
    public class GoblinShamanEnemyData : ShootingEnemyData
    {
        [Header("Puddle search")]
        [Min(1f)]
        [Tooltip("How far the shaman looks for a puddle, metres")]
        public float searchRadius = 15f;

        [Min(0.1f)]
        [Tooltip("Seconds between puddle searches while it has no puddle (throwing plain bolts from range)")]
        public float searchInterval = 0.75f;

        [Min(0.5f)]
        [Tooltip("Seconds it walks to a puddle before giving up and throwing plain bolts from range again")]
        public float maxSeekSeconds = 6f;

        [Min(0.05f)]
        [Tooltip("Seconds between checks that the shaman still stands in a puddle (while casting)")]
        public float footCheckInterval = 0.25f;

        [Min(0.5f)]
        [Tooltip("Seconds the hero may stay out of cast range before the shaman looks for a puddle near the hero")]
        public float heroLostSeconds = 3f;

        [Tooltip("Walk to enemy puddles first (oil, enemy fire) and to the hero's only when there is none in reach. " +
                 "Off: the nearest puddle of anyone")]
        public bool preferEnemyPuddles;

        [Header("Look")]
        [Min(0f)]
        [Tooltip("Brightness of the orb in the element's colour while casting (x the element colour of ElementConfig)")]
        public float orbGlowIntensity = 1.8f;

        [Header("Pools")]
        [Min(0)]
        [Tooltip("Bolts made per element before the first spawn (6 elements and plain), so the first cast of a kind does not " +
                 "build a projectile mid-fight")]
        public int prewarmShotsPerElement = 3;
    }
}

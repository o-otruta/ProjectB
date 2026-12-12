using UnityEngine;
using ProjectB.Data.Combat;

namespace ProjectB.Data.Enemies
{
    [CreateAssetMenu(fileName = "ShootingEnemyData", menuName = "ProjectB/Data/Enemies/ShootingEnemyData")]
    public class ShootingEnemyData : EnemyData
    {
        [Header("Shooting")]
        [Tooltip("Weapon data for ranged attack")]
        public WeaponData weaponData;

        [Tooltip("Distance at which enemy stops moving and starts shooting")]
        public float stopDistance = 5f;

        [Tooltip("Seconds the enemy stands winding up before each shot or throw (0 = fires at once). " +
                 "Stun, freeze or death during the windup lose the shot")]
        [Min(0f)] public float windupSeconds;
    }
}


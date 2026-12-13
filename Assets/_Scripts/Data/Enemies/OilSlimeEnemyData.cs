using ProjectB.Elements;
using UnityEngine;

namespace ProjectB.Data.Enemies
{
    /// <summary>
    /// A slime that bites and leaves an enemy puddle where it dies. Oil Slime leaves tar; Toxic Slime leaves poison.
    /// </summary>
    [CreateAssetMenu(fileName = "OilSlimeEnemyData", menuName = "ProjectB/Data/Enemies/OilSlimeEnemyData")]
    public class OilSlimeEnemyData : EnemyData
    {
        [Header("Puddle on death")]
        public SurfaceType puddleType = SurfaceType.Tar;

        [Min(0.25f)]
        [Tooltip("Radius of the enemy puddle left where the slime dies, metres")]
        public float puddleRadius = 1f;

        [Min(0.25f)]
        [Tooltip("Seconds the puddle lasts")]
        public float puddleDuration = 6f;

        [Tooltip("The puddle grows with the body: a mini-boss (x1.85) or a Juggernaut elite leaves a bigger one")]
        public bool puddleScalesWithBody = true;
    }
}

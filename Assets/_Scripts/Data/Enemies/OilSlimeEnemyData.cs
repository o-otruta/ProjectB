using UnityEngine;

namespace ProjectB.Data.Enemies
{
    /// <summary>
    /// Oil Slime (22.3a2): a slime that bites like a Slime and leaves a small enemy oil puddle where it dies. In code the
    /// oil is the tar surface: it slows the hero, and fire turns it into Wildfire.
    /// </summary>
    [CreateAssetMenu(fileName = "OilSlimeEnemyData", menuName = "ProjectB/Data/Enemies/OilSlimeEnemyData")]
    public class OilSlimeEnemyData : EnemyData
    {
        [Header("Oil puddle on death")]
        [Min(0.25f)]
        [Tooltip("Radius of the enemy oil (tar) blob left where the slime dies, metres")]
        public float puddleRadius = 1f;

        [Min(0.25f)]
        [Tooltip("Seconds the oil puddle lasts")]
        public float puddleDuration = 6f;

        [Tooltip("The puddle grows with the body: a mini-boss (x1.85) or a Juggernaut elite leaves a bigger one")]
        public bool puddleScalesWithBody = true;
    }
}

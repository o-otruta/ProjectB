using ProjectB.Elements;
using UnityEngine;

namespace ProjectB.Data.Enemies
{
    [CreateAssetMenu(fileName = "PoisonSpitterEnemyData", menuName = "ProjectB/Data/Enemies/PoisonSpitterEnemyData")]
    public sealed class PoisonSpitterEnemyData : EnemyData
    {
        [Header("Poison spit")]
        [Min(0.1f)] public float spitRange = 4.5f;
        [Min(0.01f)] public float windupSeconds = 0.6f;
        [Min(0.1f)] public float spitCooldown = 9f;
        [Tooltip("Ground distance from the enemy's centre to the start of the spit.")]
        [Min(0f)] public float mouthOffset = 0.45f;

        [Header("Poison puddle")]
        [Min(0.25f)] public float puddleLength = 5f;
        [Min(0.1f)] public float puddleDuration = 6f;
        [Min(0f)] public float puddleGrowthSeconds = 0.3f;
        public SurfaceShape puddleShape = new SurfaceShape
        {
            kind = SurfaceShapeKind.Cone,
            pieces = new Vector2Int(8, 10),
            pieceScale = new Vector2(0.28f, 0.37f),
            coneAngle = 60f
        };
    }
}

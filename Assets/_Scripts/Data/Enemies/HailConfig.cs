using UnityEngine;

namespace ProjectB.Data.Enemies
{
    [CreateAssetMenu(menuName = "ProjectB/Data/Enemies/Hail", fileName = "HailConfig")]
    public sealed class HailConfig : ScriptableObject
    {
        public const string ResourcePath = "HailConfig";
        [Min(0.1f)] public float duration = 20f;
        [Min(0.05f)] public float interval = 0.35f;
        [Min(0.05f)] public float warning = 0.8f;
        [Min(0.1f)] public float radius = 1.2f;
        public Vector2 distanceFromHero = new(3f, 12f);
        [Range(0f, 1f)] public float leadChance = 0.3f;
        [Range(0f, 1f)] public float lightScale = 0.72f;
        [Min(1f)] public float snowMultiplier = 2f;
        public Material particleMaterial;
        public Mesh stoneMesh;
        public Color iceTint = new(0.65f, 0.9f, 1f, 0.95f);
        [Min(0.01f)] public float stoneSize = 0.52f;
        [Min(0.1f)] public float fallHeight = 8f;
        [Min(0)] public int impactChips = 5;
        [Min(0.01f)] public float chipSize = 0.16f;
        [Min(0.01f)] public float chipLifetime = 0.24f;
        [Min(0f)] public float chipSpreadSpeed = 2.5f;
        public Vector2 chipRiseSpeed = new(1f, 3f);
    }
}

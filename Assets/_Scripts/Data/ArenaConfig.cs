using UnityEngine;

namespace ProjectB.Data
{
    [CreateAssetMenu(fileName = "ArenaConfig", menuName = "ProjectB/Arena Config")]
    public class ArenaConfig : ScriptableObject
    {
        [Header("Arena Settings")]
        [Tooltip("Size of the square arena (width and length)")]
        public float ArenaSize = 500f;

        [Tooltip("Seed for procedural generation. 0 means random seed.")]
        public int Seed = 0;

        [Header("Obstacles")]
        [Tooltip("List of prefabs to spawn as obstacles")]
        public GameObject[] ObstaclePrefabs;

        [Tooltip("Minimum number of obstacles to spawn")]
        public int MinObstacles = 10;

        [Tooltip("Maximum number of obstacles to spawn")]
        public int MaxObstacles = 30;

        [Tooltip("Radius around the center (0,0) where no obstacles will spawn")]
        public float SafeZoneRadius = 5f;

        [Header("Enemy Obstacle Grid")]
        [Min(0.1f)] public float EnemyObstacleCellSize = 1f;
        [Min(0f)] public float EnemyObstacleClearance = 0.35f;

        [Header("Enemy Blob Shadows")]
        public Material EnemyBlobShadowMaterial;
        [Min(0f)] public float EnemyBlobRadiusMultiplier = 1.45f;
        [Min(0f)] public float EnemyBlobGroundOffset = 0.025f;

        [Header("Ground Occlusion (19.7.2)")]
        [Tooltip("Texels across the whole arena for the prop-base darkening map.")]
        [Min(16)] public int GroundOcclusionResolution = 512;
        [Range(0f, 1f)] public float GroundOcclusionDarkest = 0.55f;
        [Tooltip("Fraction of the obstacle clearance radius that is fully darkened.")]
        [Range(0f, 2f)] public float GroundOcclusionInner = 0.45f;
        [Tooltip("Multiple of the clearance radius where the darkening has faded out.")]
        [Range(0.5f, 4f)] public float GroundOcclusionOuter = 1.35f;

        [Header("Obstacle Placement")]
        [Min(0f)]
        [Tooltip("Extra radial clearance around each obstacle collider to prevent overlaps")]
        public float ObstacleClearancePadding = 1.0f;

        [Header("Decorations")]
        [Tooltip("List of prefabs to spawn as decorations (e.g. grass)")]
        public GameObject[] DecorationPrefabs;

        [Tooltip("Minimum number of decorations to spawn")]
        public int MinDecorations = 50;

        [Tooltip("Maximum number of decorations to spawn")]
        public int MaxDecorations = 100;

        [Header("Decorative Props (Instanced)")]
        [Tooltip("Additional decorative voxel props rendered via GPU Instancing alongside grass")]
        public GameObject[] PropDecorationPrefabs;

        [Tooltip("Relative spawn weights matching PropDecorationPrefabs")]
        public float[] PropDecorationWeights;

        [Min(0)]
        public int MinPropDecorations = 1400;

        [Min(0)]
        public int MaxPropDecorations = 1800;

        [Header("Dynamic Arena Respawn")]
        [Min(0)]
        [Tooltip("Respawn fresh barrels and a Challenge Shrine near the hero every N completed waves (0 = disabled)")]
        public int DynamicRespawnWaveInterval = 12;

        [Min(0)]
        public int DynamicRespawnMinBarrels = 2;

        [Min(0)]
        public int DynamicRespawnMaxBarrels = 3;

        [Min(1f)]
        public float DynamicRespawnMinRadius = 22f;

        [Min(2f)]
        public float DynamicRespawnMaxRadius = 45f;

        [Header("Interactive Arena Objects")]
        [Tooltip("Explosive voxel barrel prefab spawned around the arena")]
        public GameObject ExplosiveBarrelPrefab;

        [Min(0)]
        [Tooltip("Minimum number of explosive barrels per arena")]
        public int MinExplosiveBarrels = 8;

        [Min(0)]
        [Tooltip("Maximum number of explosive barrels per arena")]
        public int MaxExplosiveBarrels = 12;

        [Min(0f)]
        [Tooltip("Minimum distance from arena center for explosive barrels")]
        public float BarrelMinDistanceFromCenter = 12f;

        [Min(0f)]
        [Tooltip("Maximum distance from arena center for explosive barrels")]
        public float BarrelMaxDistanceFromCenter = 65f;

        [Tooltip("Challenge shrine prefab spawned once per arena")]
        public GameObject ChallengeShrinePrefab;

        [Min(0f)]
        [Tooltip("Minimum distance from arena center for the Challenge Shrine")]
        public float ShrineMinDistanceFromCenter = 18f;

        [Min(0f)]
        [Tooltip("Maximum distance from arena center for the Challenge Shrine")]
        public float ShrineMaxDistanceFromCenter = 48f;

        [Header("Platform Quality Overrides")]
        [Range(0.1f, 1f)]
        [Tooltip("Grass density multiplier on Web / WebGL quality level (30-50% recommended)")]
        public float WebGrassDensityMultiplier = 0.4f;

        /// <summary>
        /// Returns the grass decoration density multiplier for the active platform/quality level.
        /// Reduces grass count on WebGL or under the "Web" quality level without altering mobile/PC scenes.
        /// </summary>
        public float ResolveGrassDensityMultiplier(string qualityLevelName = null, bool? isWebGlOverride = null)
        {
            bool isWeb = isWebGlOverride ?? (Application.platform == RuntimePlatform.WebGLPlayer);
            string qName = qualityLevelName;
            if (qName == null)
            {
                string[] names = QualitySettings.names;
                int idx = QualitySettings.GetQualityLevel();
                qName = (names != null && idx >= 0 && idx < names.Length) ? names[idx] : string.Empty;
            }
            if (isWeb || string.Equals(qName, "Web", System.StringComparison.OrdinalIgnoreCase))
            {
                return Mathf.Clamp(WebGrassDensityMultiplier, 0.1f, 1f);
            }
            return 1f;
        }

        [Header("Arena Border (Perimeter Scenery)")]
        [Min(0f)]
        [Tooltip("Extra terrain skirt width beyond the playable arena edge on each side (m).")]
        public float BorderSkirtWidth = 48f;

        [Tooltip("Cliff and boulder prefabs placed along the immediate arena boundary and foothills.")]
        public GameObject[] BorderRockPrefabs;

        [Tooltip("Tall border tree prefabs forming the perimeter forest rings.")]
        public GameObject[] BorderTreePrefabs;

        [Tooltip("Mountain and ridge prefabs forming the outer alpine backdrop.")]
        public GameObject[] BorderMountainPrefabs;

        [Min(1f)]
        public float BorderInnerSpacing = 4.2f;

        [Min(1f)]
        public float BorderTreeSpacing = 5.0f;

        [Min(2f)]
        public float BorderMountainSpacing = 11.5f;

        public bool HasBorderPrefabs()
        {
            return HasAnyPrefab(BorderRockPrefabs) || HasAnyPrefab(BorderTreePrefabs) || HasAnyPrefab(BorderMountainPrefabs);
        }

        private static bool HasAnyPrefab(GameObject[] prefabs)
        {
            if (prefabs == null) return false;
            for (int i = 0; i < prefabs.Length; i++)
            {
                if (prefabs[i] != null) return true;
            }
            return false;
        }
    }
}

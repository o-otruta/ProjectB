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

        [Tooltip("ProjectB/ArenaGround material of this map's floor (tile size, relief, lawns). Empty = the scene's floor.")]
        public Material FloorMaterial;

        [Tooltip("Optional flat ground details painted at the bases of generated obstacles.")]
        public GroundDetailConfig GroundDetails;

        [Tooltip("Spacing of walkable frozen lakes. Zero disables them. Needs the _GROUND_ICE floor keyword.")]
        [Min(0f)] public float FrozenLakeSpacing;
        [Tooltip("Min and max radius of the long axis of a lake, in metres.")]
        public Vector2 FrozenLakeRadii = new(4f, 7f);

        [Header("Obstacles")]
        [Tooltip("When false (default, 22.12a), spawned arena props and lights use the Props layer and do not block " +
                 "the hero, enemies or shots; only arena walls and bridge rails stay solid on Obstacles. " +
                 "Set true to restore solid props.")]
        public bool PropsBlockMovement = false;

        [Tooltip("List of prefabs to spawn as obstacles")]
        public GameObject[] ObstaclePrefabs;

        [Tooltip("Minimum number of obstacles to spawn")]
        public int MinObstacles = 10;

        [Tooltip("Maximum number of obstacles to spawn")]
        public int MaxObstacles = 30;

        [Tooltip("Relative chance of each obstacle prefab (same order); empty: all equally likely.")]
        public float[] ObstaclePrefabWeights;

        [Tooltip("Share of obstacle spots outside the lawns that are turned down (0: obstacles anywhere, 1: lawns only). " +
                 "Ruins and trees grow in the lawns and the stone paths stay open (22.5a4).")]
        [Range(0f, 1f)] public float ObstacleLawnBias;

        [Tooltip("Theme of each obstacle prefab (same order): 0 anywhere, 1 and 2 two themes that take turns over the " +
                 "arena in patches of ObstacleThemeScale metres, like the forest's groves and ruins (22.3g2). Empty: no themes.")]
        public int[] ObstaclePrefabThemes;

        [Tooltip("Size of the theme patches, metres.")]
        [Min(1f)] public float ObstacleThemeScale = 32f;

        [Tooltip("Share of a theme's weight kept in the other theme's patches: a lone column in a grove.")]
        [Range(0f, 1f)] public float ObstacleThemeLeak = 0.12f;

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

        [Header("Poison Canals (22.5a4)")]
        [Tooltip("Sunken canals with bridges (map 2): the floor needs the _GROUND_CANALS keyword to draw them.")]
        public CanalSettings Canals = new();

        [Header("Cold Geysers")]
        public GeyserSettings Geysers = new();

        [Header("Obstacle Placement")]
        [Min(0f)]
        [Tooltip("Extra radial clearance around each obstacle collider to prevent overlaps")]
        public float ObstacleClearancePadding = 1.0f;

        [Header("Arena Lights (20.6)")]
        [Tooltip("Light props (stone lantern, brazier) with an ArenaLightSource; placed as obstacles by seed.")]
        public GameObject[] LightPrefabs;
        [Tooltip("Relative spawn weights matching LightPrefabs (empty = equal).")]
        public float[] LightPrefabWeights;
        [Min(0)] public int MinLights;
        [Min(0)] public int MaxLights;
        [Tooltip("Lights sit within this distance of the arena centre, where most of the run is played.")]
        [Min(0f)] public float LightMaxDistanceFromCenter = 150f;
        [Tooltip("Minimum distance between two lights: keeps at most a handful in and around the frame (8 shader slots).")]
        [Min(1f)] public float LightMinSpacing = 26f;
        [Tooltip("22.3g3: chance that a light off the lawn border is moved elsewhere, so the lights stand around the " +
                 "clearings, as on the forest mockup (0 = anywhere). Needs ObstacleLawnBias, which fixes the lawns first.")]
        [Range(0f, 1f)] public float LightLawnEdgeBias;
        [Tooltip("The lawn border for LightLawnEdgeBias: lawn coverage (the grass pattern's acceptance) from x to y. The " +
                 "forest floor turns to grass at about 0.42 (FloorMat _LawnEdgeStart, _LawnEdgeEnd and _MosaicStart).")]
        public Vector2 LightLawnBand = new(0.3f, 0.7f);
        [Tooltip("22.3g3: share of the lights that burn without a light slot: their fire lights only the ground around " +
                 "them, painted by GroundDetails as a halo of the light prefab (the floor's _HaloLight). Needs GroundDetails.")]
        [Range(0f, 1f)] public float LightHaloShare;

        [Header("Decorations")]
        [Tooltip("List of prefabs to spawn as decorations (e.g. grass)")]
        public GameObject[] DecorationPrefabs;

        [Tooltip("Minimum number of decorations to spawn")]
        public int MinDecorations = 50;

        [Tooltip("Maximum number of decorations to spawn")]
        public int MaxDecorations = 100;

        [Header("Grass Patches (20.4)")]
        [Tooltip("Relative variant weights matching DecorationPrefabs. Empty entries have weight 1.")]
        public float[] GrassVariantWeights;

        [Tooltip("Size of grass patches, metres (low-frequency noise). 0 = old uniform scatter.")]
        [Min(0f)] public float GrassPatchScale;

        [Tooltip("Grass grows where the patch noise (0..1, mean ~0.5) is above this; higher = fewer, smaller patches.")]
        [Range(0f, 1f)] public float GrassPatchThreshold = 0.52f;

        [Tooltip("Soft edge of a patch in noise units: tufts thin out over this band instead of a hard border.")]
        [Range(0.01f, 0.3f)] public float GrassPatchEdge = 0.08f;

        [Tooltip("Tufts per clump (min..max): grass reads as tussocks, not a uniform speckle.")]
        [Min(1)] public int GrassClumpMin = 1;
        [Min(1)] public int GrassClumpMax = 1;

        [Tooltip("Clump radius, metres.")]
        [Min(0f)] public float GrassClumpRadius = 0.6f;

        [Tooltip("Tuft scale multiplier near the centre of a grass patch.")]
        [Min(1f)] public float GrassPatchCenterScale = 1f;

        [Header("Lawns & Stone Seams (20.9e)")]
        [Tooltip("Coverage threshold matching FloorMat _LawnEdgeStart: tufts only spawn where coverage >= this.")]
        [Range(0f, 1f)] public float LawnEdgeStart = 0.15f;
        [Tooltip("Coverage threshold matching FloorMat _LawnEdgeEnd: interior edge of lawn border transition.")]
        [Range(0f, 1f)] public float LawnEdgeEnd = 0.68f;
        [Tooltip("Share of deep lawn stones completely covered by raised moss cushions (matching FloorMat _MossCushionChance).")]
        [Range(0f, 0.35f)] public float MossCushionChance = 0.16f;
        [Tooltip("Narrow grass wisp prefab placed strictly in cobblestone grooves outside lawns.")]
        public GameObject SeamGrassPrefab;
        [Min(0)] public int MinSeamGrass = 1800;
        [Min(0)] public int MaxSeamGrass = 1800;
        [Min(0.1f)] public float SeamGrassMinScale = 0.85f;
        [Min(0.1f)] public float SeamGrassMaxScale = 1.15f;

        [Header("Lawn Edge Tufts (20.9f)")]
        [Tooltip("Low-poly grass tuft prefab placed along lawn border transitions [LawnEdgeStart, LawnEdgeEnd].")]
        public GameObject EdgeGrassPrefab;
        [Min(0)] public int MinEdgeGrass = 1600;
        [Min(0)] public int MaxEdgeGrass = 1600;
        [Min(0.1f)] public float EdgeGrassMinScale = 0.78f;
        [Min(0.1f)] public float EdgeGrassMaxScale = 1.08f;

        public GrassScatterPattern ResolveGrassPattern() => new GrassScatterPattern
        {
            PatchScale = GrassPatchScale,
            Threshold = GrassPatchThreshold,
            Edge = GrassPatchEdge,
            ClumpMin = GrassClumpMin,
            ClumpMax = Mathf.Max(GrassClumpMin, GrassClumpMax),
            ClumpRadius = GrassClumpRadius,
            CenterScale = GrassPatchCenterScale,
            LawnEdgeStart = LawnEdgeStart,
        };

        [Header("Decorative Props (Instanced)")]
        [Tooltip("Additional decorative voxel props rendered via GPU Instancing alongside grass")]
        public GameObject[] PropDecorationPrefabs;

        [Tooltip("Relative spawn weights matching PropDecorationPrefabs")]
        public float[] PropDecorationWeights;

        [Min(0)]
        public int MinPropDecorations = 1400;

        [Min(0)]
        public int MaxPropDecorations = 1800;

        [Tooltip("Bias placing flowers, mushrooms and small ruins inside/near lawns (0 = uniform, 1 = strong lawn preference).")]
        [Range(0f, 1f)] public float PropLawnBias = 0.82f;

        [Header("Dynamic Arena Respawn (moments: RunScheduleConfig.livingArenaSeconds)")]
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

    /// <summary>Sprint 20.4: how grass tufts are scattered - noise patches of clumps instead of a uniform speckle.</summary>
    [System.Serializable]
    public struct GrassScatterPattern
    {
        public float PatchScale;
        public float Threshold;
        public float Edge;
        public int ClumpMin;
        public int ClumpMax;
        public float ClumpRadius;
        public float CenterScale;
        public float LawnEdgeStart;

        public bool Enabled => PatchScale > 0f;

        /// <summary>Domain-warped, rotated two-octave patch noise at a world position (0..1, mean ~0.48).</summary>
        public float Noise(float x, float z, float offsetX, float offsetZ)
        {
            float f = 1f / Mathf.Max(0.01f, PatchScale);
            float wf = f * 1.6f;
            float warpX = (Mathf.PerlinNoise(x * wf + offsetX + 17.3f, z * wf + offsetZ + 9.1f) - 0.5f) * (PatchScale * 0.42f);
            float warpZ = (Mathf.PerlinNoise(x * wf + offsetZ + 31.7f, z * wf + offsetX + 5.9f) - 0.5f) * (PatchScale * 0.42f);
            float qx = x + warpX;
            float qz = z + warpZ;
            float a = Mathf.PerlinNoise(qx * f + offsetX, qz * f + offsetZ);
            float rx = 0.8f * qx - 0.6f * qz;
            float rz = 0.6f * qx + 0.8f * qz;
            float b = Mathf.PerlinNoise(rx * f * 2.15f + offsetZ, rz * f * 2.15f + offsetX);
            return a * 0.72f + b * 0.28f;
        }

        /// <summary>Chance to keep a clump at this noise value (soft patch edge).</summary>
        public float Acceptance(float noise) => Mathf.InverseLerp(Threshold - Edge, Threshold + Edge, noise);
    }
}

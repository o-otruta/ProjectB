using System.Collections.Generic;
using UnityEngine;
using VContainer;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Player;
using ProjectB.Visuals;

namespace ProjectB.Arena
{
    public class ArenaGenerator : MonoBehaviour
    {
        [SerializeField] private ArenaConfig _config;

        [Header("Materials (Optional)")]
        [SerializeField] private Material _floorMaterial;
        [SerializeField] private Material _wallMaterial;

        [Header("Settings")]
        [SerializeField] private bool _generateOnStart = true;
        [SerializeField] private bool _visibleWalls = false;

        private System.Random _rng;
        private ArenaDecorationRenderer _decorationRenderer;
        private ArenaBorderRenderer _borderRenderer;
        private Material _fallbackFloorMaterial;
        private GroundDetailMap _groundDetails;
        private FrozenLakeMap _frozenLakes;
        private GraphicsQualityService _graphicsQuality;
        private GroundCellMap _groundCells;
        private Material _fallbackWallMaterial;

        private IObjectResolver _resolver;
        private GameEventBus _eventBus;
        private HeroHealth _heroHealth;
        private HeroEconomy _heroEconomy;
        private HeroExperience _heroExperience;
        private RunStatistics _runStatistics;
        private HeroRuntimeStats _runtimeStats;
        private BarrelConfig _barrelConfig;
        private EnemySpawner _enemySpawner;
        private GameManager _gameManager;

        private readonly List<ExplosiveBarrel> _spawnedBarrels = new List<ExplosiveBarrel>();
        private readonly List<GameObject> _spawnedObstacles = new List<GameObject>();
        private readonly List<GameObject> _canalBridges = new List<GameObject>();
        // Lawn noise offset chosen before the obstacles when they keep to the lawns (ObstacleLawnBias); the grass, the
        // lawn-biased props and the floor then share it. Null: the decoration pass picks it, as before.
        private Vector2? _lawnOffset;
        private readonly List<Vector3> _obstacleFootprints = new List<Vector3>();
        private readonly List<float> _obstacleFootprintRadii = new List<float>();
        private readonly List<ArenaLightSource> _arenaLights = new List<ArenaLightSource>();
        private ArenaLightSource _shrineLight;
        private GroundFxSystem _groundFx;
        private ProjectB.Elements.ElementalSystem _elemental;
        private Texture2D _groundOcclusion;
        private Texture2D _canalTexture;
        private Transform _interactablesContainer;
        private bool _isSubscribed;

        private static int? s_nextRunSeedOverride;

        public static void SetNextRunSeedOverride(int? seed)
        {
            s_nextRunSeedOverride = seed;
        }

        internal event System.Action Generated;
        public IReadOnlyList<Vector3> GeyserPositions { get; private set; } = System.Array.Empty<Vector3>();
        public int CurrentSeed { get; private set; }
        public ArenaConfig Config => _config;
        public ObstacleGrid ObstacleGrid { get; private set; }
        /// <summary>Poison canals of this arena (22.5a4); empty on maps without them.</summary>
        public CanalLayout Canals { get; private set; } = CanalLayout.Empty(1f);
        /// <summary>
        /// Lawn noise offset shared by the obstacles, grass and floor when the obstacles keep to the lawns
        /// (<see cref="ArenaConfig.ObstacleLawnBias"/>); null when the decoration pass picks it.
        /// </summary>
        public Vector2? LawnOffset => _lawnOffset;
        public float ArenaSize => _config != null ? _config.ArenaSize : 100f;
        public IReadOnlyList<ExplosiveBarrel> SpawnedBarrels => _spawnedBarrels;
        public IReadOnlyList<GameObject> SpawnedObstacles => _spawnedObstacles;
        /// <summary>Sprint 20.6: lantern / brazier light pools of the current arena.</summary>
        public IReadOnlyList<ArenaLightSource> ArenaLights => _arenaLights;
        public ChallengeShrine ActiveShrine { get; private set; }
        public ArenaDecorationRenderer DecorationRenderer => _decorationRenderer;
        public ArenaBorderRenderer BorderRenderer => _borderRenderer;

        /// <summary>The floor material of this arena: the map's own (22.5a4) or the scene's default.</summary>
        private Material FloorSource => _config != null && _config.FloorMaterial != null ? _config.FloorMaterial : _floorMaterial;

        [Inject]
        public void Construct(
            IObjectResolver resolver = null,
            GameEventBus eventBus = null,
            HeroHealth heroHealth = null,
            HeroEconomy heroEconomy = null,
            HeroExperience heroExperience = null,
            RunStatistics runStatistics = null,
            HeroRuntimeStats runtimeStats = null,
            BarrelConfig barrelConfig = null,
            RunLaunchContext launchContext = null,
            AttractModeConfig attractConfig = null,
            GraphicsQualityService graphicsQuality = null)
        {
            _graphicsQuality = graphicsQuality;
            _runtimeStats = runtimeStats;
            _barrelConfig = barrelConfig;
            _resolver = resolver;
            _eventBus = eventBus;
            _heroHealth = heroHealth;
            _heroEconomy = heroEconomy;
            _heroExperience = heroExperience;
            _runStatistics = runStatistics;
            _launchContext = launchContext;
            _attractConfig = attractConfig;
            _map = resolver != null && resolver.TryResolve(out RunScheduleProvider schedule) ? schedule.Map : null;
            if (launchContext?.IsAttract != true && _map?.arena != null)
            {
                _config = _map.arena;
            }

            SubscribeToEvents();
        }

        private RunLaunchContext _launchContext;
        private AttractModeConfig _attractConfig;
        private MapData _map;

        private void ResolveDeferredDependencies()
        {
            if (_resolver == null) return;

            if (_enemySpawner == null)
            {
                _resolver.TryResolve(out _enemySpawner);
            }

            if (_gameManager == null)
            {
                _resolver.TryResolve(out _gameManager);
            }
        }

        /// <summary>Sprint 21.7d: the run's element system for barrel blasts (null in scopes without one).</summary>
        private ProjectB.Elements.ElementalSystem ResolveElemental()
        {
            if (_elemental == null) _resolver?.TryResolve(out _elemental);
            return _elemental;
        }

        private void Start()
        {
            if (_launchContext != null && _launchContext.IsAttract)
            {
                // The menu's live background: the map's own light arena, else the night forest's (22.10).
                ArenaConfig attractArena = _map != null && _map.attractArena != null
                    ? _map.attractArena
                    : _attractConfig != null ? _attractConfig.attractArenaConfig : null;
                if (attractArena != null) _config = attractArena;
            }
            SubscribeToEvents();
            if (_generateOnStart)
            {
                GenerateArena();
            }
        }

        private void SubscribeToEvents()
        {
            if (_isSubscribed || _eventBus == null) return;
            _eventBus.Subscribe<RunBeatEvent>(OnRunBeat);
            _isSubscribed = true;
        }

        private void UnsubscribeFromEvents()
        {
            if (!_isSubscribed || _eventBus == null) return;
            _eventBus.Unsubscribe<RunBeatEvent>(OnRunBeat);
            _isSubscribed = false;
        }

        /// <summary>Living arena (22.1d1): new barrels and a Challenge Shrine at the run schedule's moments, no banner.</summary>
        private void OnRunBeat(RunBeatEvent evt)
        {
            if (evt.Kind != RunBeatKind.LivingArena || _config == null) return;
            if (_heroHealth != null && _heroHealth.IsDead) return;
            RespawnInteractablesNearHero(null, out _);
        }

        public void GenerateArena(int? overrideSeed = null)
        {
            if (_config == null)
            {
                Debug.LogError("ArenaConfig is missing on ArenaGenerator!");
                return;
            }

            if (!overrideSeed.HasValue && s_nextRunSeedOverride.HasValue)
            {
                overrideSeed = s_nextRunSeedOverride.Value;
                s_nextRunSeedOverride = null;
            }

            int seedToUse = 0;
            if (overrideSeed.HasValue && overrideSeed.Value != 0)
            {
                seedToUse = overrideSeed.Value;
            }
            else if (_config.Seed != 0)
            {
                seedToUse = _config.Seed;
            }
            else
            {
                seedToUse = new System.Random().Next(1, int.MaxValue);
            }

            CurrentSeed = seedToUse;
            _rng = new System.Random(CurrentSeed);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var timings = new System.Text.StringBuilder(256);
            void Lap(string step)
            {
                timings.Append(step).Append(' ').Append(timer.Elapsed.TotalMilliseconds.ToString("0.0",
                    System.Globalization.CultureInfo.InvariantCulture)).Append(" ms; ");
                timer.Restart();
            }
#else
            void Lap(string step) { }
#endif

            ClearArena();
            if (_config.GroundDetails != null)
                _groundDetails = new GroundDetailMap(_config.GroundDetails, _config.ArenaSize, CurrentSeed);
            // Own RNG from the seed: maps without canals keep their layout.
            Canals = CanalLayout.Generate(_config.Canals, _config.ArenaSize, CurrentSeed);
            _lawnOffset = null;
            if ((_config.ObstacleLawnBias > 0f || _config.FrozenLakeSpacing > 0f) && _config.ResolveGrassPattern().Enabled)
            {
                // Own RNG from the seed: maps whose obstacles ignore the lawns keep their layout.
                var lawnRng = new System.Random(unchecked(CurrentSeed * 43 + 2097));
                _lawnOffset = new Vector2((float)lawnRng.NextDouble() * 1000f, (float)lawnRng.NextDouble() * 1000f);
            }
            if (_config.FrozenLakeSpacing > 0f && FloorSource != null && FloorSource.IsKeywordEnabled("_GROUND_ICE"))
                _frozenLakes = new FrozenLakeMap(_config, CurrentSeed, _lawnOffset.GetValueOrDefault());

            Lap("setup");
            GenerateFloor();
            GenerateBoundaries();
            Lap("floor");
            GenerateObstacles();
            Lap("obstacles");
            GenerateArenaLights();
            Lap("lights");
            CanalBridgePlacer.Place(Canals, _config.Canals.BridgePrefab, transform, ArenaLayers.SolidLayer,
                _canalBridges);
            ObstacleGrid = ObstacleGrid.Bake(_config.ArenaSize, _config.EnemyObstacleCellSize,
                _config.EnemyObstacleClearance, ObstacleGridSources(), ArenaLayers.Solid);
            // Enemies never walk into a canal; the hero can, and dies (HeroCanalFall).
            ObstacleGrid.BlockCanals(Canals);
            Lap("grid");
            bool hasGeysers = _config.Geysers?.Enabled == true;
            if (hasGeysers)
            {
                GenerateInteractables();
                GeyserPositions = IceGeyserLayout.Generate(_config, CurrentSeed, _lawnOffset.GetValueOrDefault(),
                    _frozenLakes, _obstacleFootprints, _obstacleFootprintRadii, _spawnedBarrels, ActiveShrine,
                    _heroHealth != null ? _heroHealth.transform.position : Vector3.zero);
            }
            GenerateDecorations();
            Lap("decorations");
            BakeGroundOcclusion();
            Lap("occlusion");
            if (!hasGeysers) GenerateInteractables();
            GenerateBorderScenery();
            Generated?.Invoke();
            Lap("rest");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            LastGenerationTimings = timings.ToString();
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>Milliseconds of each step of the last <see cref="GenerateArena"/> (DEV probe "arenatime").</summary>
        public static string LastGenerationTimings { get; private set; } = string.Empty;
#endif

        // Bridge rails (and props only when PropsBlockMovement is enabled): enemies keep to the middle of a bridge deck.
        private IReadOnlyList<GameObject> ObstacleGridSources()
        {
            if (_config != null && !_config.PropsBlockMovement && ArenaLayers.PropsLayer >= 0)
            {
                return _canalBridges;
            }
            if (_canalBridges.Count == 0) return _spawnedObstacles;
            var sources = new List<GameObject>(_spawnedObstacles.Count + _canalBridges.Count);
            sources.AddRange(_spawnedObstacles);
            sources.AddRange(_canalBridges);
            return sources;
        }

        private void BakeGroundOcclusion()
        {
            ReleaseGroundOcclusion();
            _groundOcclusion = GroundOcclusionMap.Bake(_config.ArenaSize, _obstacleFootprints, _obstacleFootprintRadii,
                _config.GroundOcclusionResolution, _config.GroundOcclusionDarkest,
                _config.GroundOcclusionInner, _config.GroundOcclusionOuter,
                _config.ResolveGrassPattern(), _decorationRenderer != null ? _decorationRenderer.GrassPatchOffset : null);
            GroundOcclusionMap.Bind(_groundOcclusion, _config.ArenaSize);
            _groundDetails?.Bind();
            _canalTexture = GroundCanalMap.Bind(Canals);
            // Per-tile floor data reads the occlusion / grass mask and the canals, so it bakes right after them.
            _groundCells = GroundCellMap.Bake(FloorSource, FloorSize());
        }

        private void ReleaseGroundOcclusion()
        {
            _groundCells?.Release();
            _groundCells = null;
            GroundCanalMap.Release(ref _canalTexture);
            if (_groundOcclusion == null) return;
            GroundOcclusionMap.Unbind();
            if (Application.isPlaying) Destroy(_groundOcclusion);
            else DestroyImmediate(_groundOcclusion);
            _groundOcclusion = null;
        }

        public void ClearArena()
        {
            _groundDetails?.Release();
            _groundDetails = null;
            _frozenLakes?.Dispose();
            _frozenLakes = null;
            GeyserPositions = System.Array.Empty<Vector3>();
            ObstacleGrid = null;
            _spawnedBarrels.Clear();
            _spawnedObstacles.Clear();
            _canalBridges.Clear();
            _obstacleFootprints.Clear();
            _obstacleFootprintRadii.Clear();
            _arenaLights.Clear();
            _shrineLight = null;
            ActiveShrine = null;
            _interactablesContainer = null;

            if (_decorationRenderer != null)
            {
                _decorationRenderer.Clear();
            }

            if (_borderRenderer != null)
            {
                _borderRenderer.Clear();
            }

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i);
                if (Application.isPlaying)
                {
                    // Remove colliders before a same-frame arena regeneration.
                    child.gameObject.SetActive(false);
                    Destroy(child.gameObject);
                }
                else
                {
                    DestroyImmediate(child.gameObject);
                }
            }
        }

        private void OnDestroy()
        {
            UnsubscribeFromEvents();
            _groundDetails?.Release();
            _frozenLakes?.Dispose();
            ReleaseGroundOcclusion();
            if (_fallbackFloorMaterial != null)
            {
                Destroy(_fallbackFloorMaterial);
                _fallbackFloorMaterial = null;
            }
            if (_fallbackWallMaterial != null)
            {
                Destroy(_fallbackWallMaterial);
                _fallbackWallMaterial = null;
            }
        }

        private int Range(int minInclusive, int maxExclusive)
        {
            return _rng.Next(minInclusive, maxExclusive);
        }

        private float Range(float minInclusive, float maxInclusive)
        {
            return minInclusive + (float)_rng.NextDouble() * (maxInclusive - minInclusive);
        }

        private float FloorSize()
        {
            float skirt = _config.HasBorderPrefabs() ? Mathf.Max(0f, _config.BorderSkirtWidth) : 0f;
            return _config.ArenaSize + skirt * 2f;
        }

        private void GenerateFloor()
        {
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Arena_Floor";
            floor.transform.SetParent(transform);
            floor.transform.position = Vector3.zero;

            // A standard Unity Plane is 10x10 units. We scale it accordingly (plus border skirt when border props are configured).
            float scale = FloorSize() / 10f;
            floor.transform.localScale = new Vector3(scale, 1f, scale);

            var renderer = floor.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                Material floorSource = FloorSource;
                if (floorSource != null)
                {
                    // Weak GPUs draw the floor through a cheaper relief path: the quality service owns a copy that
                    // switches keywords with the graphics level.
                    renderer.sharedMaterial = _graphicsQuality != null
                        ? _graphicsQuality.GetFloorMaterial(floorSource)
                        : floorSource;
                    // The lowest levels draw the floor from a bake around the camera (edit-mode arenas never bake).
                    if (_graphicsQuality != null && Application.isPlaying)
                        floor.AddComponent<GroundSurfaceBakeDriver>().Init(floorSource, renderer, _graphicsQuality);
                }
                else
                {
                    if (_fallbackFloorMaterial == null)
                    {
                        _fallbackFloorMaterial = CreateFallbackMaterial(renderer.sharedMaterial, new Color(0.2f, 0.5f, 0.2f));
                    }
                    if (_fallbackFloorMaterial != null)
                    {
                        renderer.sharedMaterial = _fallbackFloorMaterial;
                    }
                }
            }
        }

        private void GenerateBoundaries()
        {
            float halfSize = _config.ArenaSize / 2f;
            float wallThickness = 2f;
            float wallHeight = 10f;

            // Top, Bottom, Left, Right
            CreateWall("Wall_Top", new Vector3(0, wallHeight / 2, halfSize + wallThickness / 2), new Vector3(_config.ArenaSize + wallThickness * 2, wallHeight, wallThickness));
            CreateWall("Wall_Bottom", new Vector3(0, wallHeight / 2, -halfSize - wallThickness / 2), new Vector3(_config.ArenaSize + wallThickness * 2, wallHeight, wallThickness));
            CreateWall("Wall_Left", new Vector3(-halfSize - wallThickness / 2, wallHeight / 2, 0), new Vector3(wallThickness, wallHeight, _config.ArenaSize));
            CreateWall("Wall_Right", new Vector3(halfSize + wallThickness / 2, wallHeight / 2, 0), new Vector3(wallThickness, wallHeight, _config.ArenaSize));
        }

        private void CreateWall(string name, Vector3 position, Vector3 scale)
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = name;
            wall.transform.SetParent(transform);
            wall.transform.position = position;
            wall.transform.localScale = scale;

            int obstacleLayer = ArenaLayers.SolidLayer;
            if (obstacleLayer != -1) wall.layer = obstacleLayer;

            if (!_visibleWalls)
            {
                var renderer = wall.GetComponent<MeshRenderer>();
                if (renderer != null)
                {
                    renderer.enabled = false;
                }
            }
            else
            {
                var renderer = wall.GetComponent<MeshRenderer>();
                if (renderer != null)
                {
                    if (_wallMaterial != null)
                    {
                        renderer.sharedMaterial = _wallMaterial;
                    }
                    else
                    {
                        if (_fallbackWallMaterial == null)
                        {
                            _fallbackWallMaterial = CreateFallbackMaterial(renderer.sharedMaterial, Color.gray);
                        }
                        if (_fallbackWallMaterial != null)
                        {
                            renderer.sharedMaterial = _fallbackWallMaterial;
                        }
                    }
                }
            }
        }

        private static Material CreateFallbackMaterial(Material existingDefault, Color color)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            Material mat = urpLit != null
                ? new Material(urpLit)
                : (existingDefault != null ? new Material(existingDefault) : null);

            if (mat != null)
            {
                mat.color = color;
                mat.enableInstancing = true;
            }

            return mat;
        }

        private void GenerateObstacles()
        {
            if (_config.ObstaclePrefabs == null || _config.ObstaclePrefabs.Length == 0)
            {
                return;
            }

            int count = Range(_config.MinObstacles, _config.MaxObstacles + 1);
            float spawnHalfSize = Mathf.Max(0f, _config.ArenaSize / 2f - 2f);
            float safeRadiusSq = _config.SafeZoneRadius * _config.SafeZoneRadius;
            float padding = Mathf.Max(0f, _config.ObstacleClearancePadding);

            int maxAttempts = count * 15;
            int attempts = 0;
            int spawned = 0;
            int propLayer = ArenaLayers.ResolvePropLayer(_config.PropsBlockMovement);
            int placementMask = ArenaLayers.Placement;

            float[] prefabClearanceRadii = new float[_config.ObstaclePrefabs.Length];
            bool[] prefabNeedsLayer = new bool[_config.ObstaclePrefabs.Length];
            float maxClearance = 0f;
            for (int i = 0; i < _config.ObstaclePrefabs.Length; i++)
            {
                prefabClearanceRadii[i] = ComputeObstacleClearanceRadius(_config.ObstaclePrefabs[i]) + padding;
                maxClearance = Mathf.Max(maxClearance, prefabClearanceRadii[i]);
                prefabNeedsLayer[i] = propLayer != -1 && NeedsLayer(_config.ObstaclePrefabs[i], propLayer);
            }

            var placedPositions = new List<Vector3>(count);
            var placedRadii = new List<float>(count);
            // 22.3g4: the placed obstacles in a grid of buckets, so a candidate is checked against its neighbours only
            // (1 500 obstacles cost ~20 ms against the whole list in Web on the weak tablet).
            var placedGrid = new PlacementGrid(_config.ArenaSize, Mathf.Max(1f, maxClearance * 2f), count);
            float[] weights = _config.ObstaclePrefabWeights;
            bool weighted = weights != null && weights.Length == _config.ObstaclePrefabs.Length;
            float totalWeight = 0f;
            if (weighted)
            {
                for (int i = 0; i < weights.Length; i++) totalWeight += Mathf.Max(0f, weights[i]);
                weighted = totalWeight > 0f;
            }
            ObstacleThemeField themes = ObstacleThemeField.Create(_config.ObstaclePrefabThemes,
                _config.ObstaclePrefabs.Length, _config.ObstacleThemeScale, _config.ObstacleThemeLeak, CurrentSeed);
            float[] themedWeights = themes.Enabled ? new float[_config.ObstaclePrefabs.Length] : null;
            GrassScatterPattern lawns = _config.ResolveGrassPattern();
            float lawnBias = _lawnOffset.HasValue ? _config.ObstacleLawnBias : 0f;
            float bridgeApproach = _config.Canals != null ? _config.Canals.BridgeApproach : 0f;

            GameObject obstaclesContainer = new GameObject("Obstacles");
            obstaclesContainer.transform.SetParent(transform);

            Physics.SyncTransforms();

            while (spawned < count && attempts < maxAttempts)
            {
                attempts++;

                float x = Range(-spawnHalfSize, spawnHalfSize);
                float z = Range(-spawnHalfSize, spawnHalfSize);

                // Avoid safe zone
                if (x * x + z * z < safeRadiusSq)
                    continue;
                if (_frozenLakes?.Contains(x, z) == true) continue;

                Vector3 position = new Vector3(x, 0f, z);
                int prefabIdx = themes.Enabled
                    ? PickThemed(themes, themes.Theme(x, z), weighted ? weights : null, themedWeights)
                    : weighted ? PickWeighted(weights, totalWeight) : Range(0, _config.ObstaclePrefabs.Length);
                GameObject prefab = _config.ObstaclePrefabs[prefabIdx];
                if (prefab == null) continue;

                if (lawnBias > 0f)
                {
                    float cover = lawns.Acceptance(lawns.Noise(x, z, _lawnOffset.Value.x, _lawnOffset.Value.y));
                    if (_rng.NextDouble() > Mathf.Lerp(1f - lawnBias, 1f, cover)) continue;
                }

                float clearanceRadius = prefabClearanceRadii[prefabIdx];
                if (Canals.NearCanal(x, z, clearanceRadius)) continue;
                if (!Canals.IsEmpty && Canals.NearBridgeApproach(x, z, clearanceRadius, bridgeApproach)) continue;

                // Check against already-placed obstacles in this pass
                if (placedGrid.Overlaps(position, clearanceRadius, maxClearance, placedPositions, placedRadii)) continue;

                // Also verify against existing physics colliders on solid and prop layers
                if (placementMask != 0 && Physics.CheckSphere(position + Vector3.up * 0.75f, clearanceRadius, placementMask, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                GameObject obstacle = Instantiate(prefab, position, Quaternion.Euler(0, Range(0f, 360f), 0), obstaclesContainer.transform);

                if (prefabNeedsLayer[prefabIdx])
                {
                    obstacle.layer = propLayer;
                    foreach (Transform child in obstacle.GetComponentsInChildren<Transform>(true))
                    {
                        child.gameObject.layer = propLayer;
                    }
                }

                _spawnedObstacles.Add(obstacle);
                _groundDetails?.Add(prefab, obstacle.transform);
                _obstacleFootprints.Add(position);
                _obstacleFootprintRadii.Add(Mathf.Max(0.45f, clearanceRadius - padding));
                placedGrid.Add(position, placedPositions.Count);
                placedPositions.Add(position);
                placedRadii.Add(clearanceRadius);
                spawned++;
            }

            Physics.SyncTransforms();
        }

        /// <summary>The prefab has a transform off <paramref name="layer"/> (its instances need the layer set).</summary>
        private static bool NeedsLayer(GameObject prefab, int layer)
        {
            if (prefab == null) return false;
            foreach (Transform child in prefab.GetComponentsInChildren<Transform>(true))
                if (child.gameObject.layer != layer) return true;
            return false;
        }

        /// <summary>
        /// Placed obstacles bucketed by position: a candidate is tested only against the buckets its clearance can
        /// reach. The same answer as testing every placed obstacle.
        /// </summary>
        private sealed class PlacementGrid
        {
            private readonly float half;
            private readonly float cell;
            private readonly int dim;
            private readonly int[] heads;
            private readonly List<int> next;

            public PlacementGrid(float arenaSize, float cellSize, int capacity)
            {
                half = arenaSize * 0.5f;
                cell = cellSize;
                dim = Mathf.Max(1, Mathf.CeilToInt(arenaSize / cellSize));
                heads = new int[dim * dim];
                for (int i = 0; i < heads.Length; i++) heads[i] = -1;
                next = new List<int>(capacity);
            }

            private int Cell(float metres) => Mathf.Clamp(Mathf.FloorToInt((metres + half) / cell), 0, dim - 1);

            public void Add(Vector3 position, int index)
            {
                int bucket = Cell(position.z) * dim + Cell(position.x);
                while (next.Count <= index) next.Add(-1);
                next[index] = heads[bucket];
                heads[bucket] = index;
            }

            /// <summary>Some placed obstacle is closer than radius + its radius + <paramref name="extra"/>.</summary>
            public bool Overlaps(Vector3 position, float radius, float maxPlacedRadius, List<Vector3> positions,
                List<float> radii, float extra = 0f)
            {
                float reach = radius + maxPlacedRadius + extra;
                int minX = Cell(position.x - reach), maxX = Cell(position.x + reach);
                int minZ = Cell(position.z - reach), maxZ = Cell(position.z + reach);
                for (int z = minZ; z <= maxZ; z++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        for (int i = heads[z * dim + x]; i >= 0; i = next[i])
                        {
                            float minSep = radius + radii[i] + extra;
                            float dx = positions[i].x - position.x;
                            float dz = positions[i].z - position.z;
                            if (dx * dx + dz * dz < minSep * minSep) return true;
                        }
                    }
                }
                return false;
            }
        }

        /// <summary>22.3g2: a prefab picked by its weight scaled by how much its theme rules the spot.</summary>
        private int PickThemed(ObstacleThemeField themes, float themeValue, float[] weights, float[] buffer)
        {
            int[] prefabThemes = _config.ObstaclePrefabThemes;
            float total = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                float weight = weights != null ? Mathf.Max(0f, weights[i]) : 1f;
                buffer[i] = weight * themes.WeightFactor(prefabThemes[i], themeValue);
                total += buffer[i];
            }
            return total > 0f ? PickWeighted(buffer, total) : Range(0, buffer.Length);
        }

        private int PickWeighted(float[] weights, float total)
        {
            float pick = (float)_rng.NextDouble() * total;
            for (int i = 0; i < weights.Length; i++)
            {
                pick -= Mathf.Max(0f, weights[i]);
                if (pick <= 0f) return i;
            }
            return weights.Length - 1;
        }

        /// <summary>
        /// Sprint 20.6: lanterns and braziers as obstacles near the centre, spaced so only a few light the frame.
        /// Own RNG from the seed: the rest of the arena keeps its layout.
        /// </summary>
        private void GenerateArenaLights()
        {
            GameObject[] prefabs = _config.LightPrefabs;
            if (prefabs == null || prefabs.Length == 0 || _config.MaxLights <= 0) return;

            var rng = new System.Random(unchecked(CurrentSeed * 31 + 2006));
            int count = rng.Next(_config.MinLights, Mathf.Max(_config.MinLights, _config.MaxLights) + 1);
            float maxDist = Mathf.Min(_config.LightMaxDistanceFromCenter, _config.ArenaSize * 0.5f - 4f);
            float minDist = _config.SafeZoneRadius;
            float spacingSq = _config.LightMinSpacing * _config.LightMinSpacing;
            float padding = Mathf.Max(0f, _config.ObstacleClearancePadding);
            int propLayer = ArenaLayers.ResolvePropLayer(_config.PropsBlockMovement);
            // 22.3g3: lights keep to the lawn borders, framing the clearings (the forest); the lawns were fixed before
            // the obstacles, so this reads the same noise as the floor and the grass.
            GrassScatterPattern lawns = _config.ResolveGrassPattern();
            float edgeBias = _lawnOffset.HasValue && lawns.Enabled ? _config.LightLawnEdgeBias : 0f;
            Vector2 band = _config.LightLawnBand;
            int maxAttempts = count * (edgeBias > 0f ? 80 : 30);
            // 22.3g3: a share of the lights burn without a light slot: their fire lights only the ground, painted by
            // the ground details as a halo of the light prefab, so the frame holds more fires than the 8 shader slots.
            float haloShare = _groundDetails != null ? _config.LightHaloShare : 0f;
            var placed = new List<Vector3>(count);

            float totalWeight = 0f;
            for (int i = 0; i < prefabs.Length; i++) totalWeight += LightWeight(i);

            var container = new GameObject("ArenaLights");
            container.transform.SetParent(transform);
            int obstacleCount = _obstacleFootprints.Count;
            var clearances = new float[prefabs.Length];
            var needsLayer = new bool[prefabs.Length];
            for (int i = 0; i < prefabs.Length; i++)
            {
                clearances[i] = ComputeObstacleClearanceRadius(prefabs[i]) + padding;
                needsLayer[i] = propLayer != -1 && NeedsLayer(prefabs[i], propLayer);
            }
            // 22.3g4: the obstacles in buckets; a candidate light looks at its neighbours, not all 1 500 of them.
            float maxFootprint = 0f;
            for (int i = 0; i < obstacleCount; i++) maxFootprint = Mathf.Max(maxFootprint, _obstacleFootprintRadii[i]);
            var obstacleGrid = new PlacementGrid(_config.ArenaSize, Mathf.Max(1f, maxFootprint * 2f + padding), obstacleCount);
            for (int i = 0; i < obstacleCount; i++) obstacleGrid.Add(_obstacleFootprints[i], i);
            for (int attempt = 0; attempt < maxAttempts && placed.Count < count; attempt++)
            {
                float angle = (float)rng.NextDouble() * Mathf.PI * 2f;
                // sqrt: uniform over the disc area.
                float dist = Mathf.Lerp(minDist, maxDist, Mathf.Sqrt((float)rng.NextDouble()));
                var position = new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
                if (_frozenLakes?.Contains(position.x, position.z) == true) continue;
                if (edgeBias > 0f)
                {
                    float cover = lawns.Acceptance(lawns.Noise(position.x, position.z, _lawnOffset.Value.x,
                        _lawnOffset.Value.y));
                    if ((cover < band.x || cover > band.y) && rng.NextDouble() < edgeBias) continue;
                }

                int prefabIdx = PickLight(rng, totalWeight);
                GameObject prefab = prefabs[prefabIdx];
                if (prefab == null) continue;
                float clearance = clearances[prefabIdx];
                if (Canals.NearCanal(position.x, position.z, clearance)) continue;
                if (!Canals.IsEmpty && Canals.NearBridgeApproach(position.x, position.z, clearance, _config.Canals.BridgeApproach))
                    continue;

                bool blocked = false;
                for (int i = 0; i < placed.Count && !blocked; i++)
                {
                    Vector3 d = placed[i] - position;
                    blocked = d.x * d.x + d.z * d.z < spacingSq;
                }
                // Separation clearance + footprint + padding, as the obstacles keep from each other.
                if (!blocked)
                    blocked = obstacleGrid.Overlaps(position, clearance, maxFootprint, _obstacleFootprints,
                        _obstacleFootprintRadii, padding);
                if (blocked) continue;

                GameObject go = Instantiate(prefab, position, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), container.transform);
                if (needsLayer[prefabIdx])
                {
                    foreach (Transform child in go.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = propLayer;
                }
                bool haloOnly = haloShare > 0f && rng.NextDouble() < haloShare;
                if (go.TryGetComponent(out ArenaLightSource light))
                {
                    if (haloOnly) DestroyLightSource(light);
                    else _arenaLights.Add(light);
                }
                if (haloOnly) _groundDetails.Add(prefab, go.transform);
                placed.Add(position);
                _spawnedObstacles.Add(go);
                _obstacleFootprints.Add(position);
                _obstacleFootprintRadii.Add(Mathf.Max(0.45f, clearance - padding));
            }
            Physics.SyncTransforms();

            float LightWeight(int i)
            {
                float[] w = _config.LightPrefabWeights;
                return w != null && i < w.Length ? Mathf.Max(0f, w[i]) : 1f;
            }

            int PickLight(System.Random r, float total)
            {
                if (total <= 0f) return r.Next(0, prefabs.Length);
                float pick = (float)r.NextDouble() * total;
                for (int i = 0; i < prefabs.Length; i++)
                {
                    pick -= LightWeight(i);
                    if (pick <= 0f) return i;
                }
                return prefabs.Length - 1;
            }
        }

        public static float ComputeObstacleClearanceRadius(GameObject prefab)
        {
            if (prefab == null) return 1.2f;

            Vector3 lossy = prefab.transform.localScale;
            float maxScaleXZ = Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.z), 0.1f);

            var cap = prefab.GetComponentInChildren<CapsuleCollider>(true);
            if (cap != null)
            {
                return Mathf.Max(0.45f, cap.radius * maxScaleXZ);
            }

            var sph = prefab.GetComponentInChildren<SphereCollider>(true);
            if (sph != null)
            {
                return Mathf.Max(0.45f, sph.radius * Mathf.Max(maxScaleXZ, Mathf.Abs(lossy.y)));
            }

            var box = prefab.GetComponentInChildren<BoxCollider>(true);
            if (box != null)
            {
                float halfW = Mathf.Max(Mathf.Abs(box.size.x * lossy.x), Mathf.Abs(box.size.z * lossy.z)) * 0.5f;
                return Mathf.Max(0.45f, halfW);
            }

            return 1.2f;
        }

        private static void DestroyLightSource(ArenaLightSource light)
        {
            if (Application.isPlaying) Destroy(light);
            else DestroyImmediate(light);
        }

        private void GenerateDecorations()
        {
            float grassMultiplier = _config.ResolveGrassDensityMultiplier();
            int rawPrimaryCount = (_config.DecorationPrefabs != null && _config.DecorationPrefabs.Length > 0)
                ? Range(_config.MinDecorations, _config.MaxDecorations + 1)
                : 0;
            int primaryCount = rawPrimaryCount > 0
                ? Mathf.Max(0, Mathf.RoundToInt(rawPrimaryCount * grassMultiplier))
                : 0;
            int rawSeamCount = _config.SeamGrassPrefab != null && _config.MaxSeamGrass > 0
                ? Range(Mathf.Max(0, _config.MinSeamGrass), Mathf.Max(_config.MinSeamGrass, _config.MaxSeamGrass) + 1)
                : 0;
            int seamCount = rawSeamCount > 0
                ? Mathf.Max(0, Mathf.RoundToInt(rawSeamCount * grassMultiplier))
                : 0;
            int rawEdgeCount = _config.EdgeGrassPrefab != null && _config.MaxEdgeGrass > 0
                ? Range(Mathf.Max(0, _config.MinEdgeGrass), Mathf.Max(_config.MinEdgeGrass, _config.MaxEdgeGrass) + 1)
                : 0;
            int edgeCount = rawEdgeCount > 0
                ? Mathf.Max(0, Mathf.RoundToInt(rawEdgeCount * grassMultiplier))
                : 0;
            int propCount = (_config.PropDecorationPrefabs != null && _config.PropDecorationPrefabs.Length > 0)
                ? Range(Mathf.Max(0, _config.MinPropDecorations), Mathf.Max(_config.MinPropDecorations, _config.MaxPropDecorations) + 1)
                : 0;

            if (primaryCount <= 0 && propCount <= 0 && seamCount <= 0 && edgeCount <= 0)
            {
                return;
            }

            if (_decorationRenderer == null)
            {
                _decorationRenderer = GetComponent<ArenaDecorationRenderer>();
                if (_decorationRenderer == null)
                {
                    _decorationRenderer = gameObject.AddComponent<ArenaDecorationRenderer>();
                }
            }

            Material floor = FloorSource;
            float tileSize = (floor != null && floor.HasProperty("_TileSize"))
                ? floor.GetFloat("_TileSize")
                : 1f;
            float lawnEdgeEnd = (floor != null && floor.HasProperty("_LawnEdgeEnd"))
                ? floor.GetFloat("_LawnEdgeEnd")
                : _config.LawnEdgeEnd;
            float mossCushionChance = (floor != null && floor.HasProperty("_MossCushionChance"))
                ? floor.GetFloat("_MossCushionChance")
                : _config.MossCushionChance;
            // Soil lawns (22.5a4): the lawn has no stones, so grass does not snap to stone junctions and seams.
            bool grassOnSoil = floor != null && floor.IsKeywordEnabled("_GROUND_SOIL");

            _decorationRenderer.BuildWithProps(
                _config.DecorationPrefabs,
                _config.ArenaSize,
                primaryCount,
                _config.PropDecorationPrefabs,
                _config.PropDecorationWeights,
                propCount,
                _rng,
                primaryPattern: _config.ResolveGrassPattern(),
                primaryWeights: _config.GrassVariantWeights,
                seamPrefab: _config.SeamGrassPrefab,
                seamCount: seamCount,
                seamMinScale: _config.SeamGrassMinScale,
                seamMaxScale: _config.SeamGrassMaxScale,
                floorTileSize: tileSize,
                propLawnBias: _config.PropLawnBias,
                seamRngSeed: unchecked(CurrentSeed * 37 + 2095),
                edgePrefab: _config.EdgeGrassPrefab,
                edgeCount: edgeCount,
                edgeMinScale: _config.EdgeGrassMinScale,
                edgeMaxScale: _config.EdgeGrassMaxScale,
                lawnEdgeEnd: lawnEdgeEnd,
                edgeRngSeed: unchecked(CurrentSeed * 41 + 2096),
                mossCushionChance: mossCushionChance,
                grassOnSoil: grassOnSoil,
                canals: Canals,
                lawnOffset: _lawnOffset,
                onPropPlaced: _groundDetails != null ? _groundDetails.AddDecoration : null,
                excludeGround: _frozenLakes != null || GeyserPositions.Count > 0 ? ExcludeDecorationGround : null);
        }

        private bool ExcludeDecorationGround(float x, float z) =>
            (_frozenLakes?.Contains(x, z) ?? false) ||
            (GeyserPositions.Count > 0 && IceGeyserLayout.Near(GeyserPositions, new Vector3(x, 0f, z),
                _config.Geysers.VentClearance + 0.5f));

        private void GenerateBorderScenery()
        {
            if (_config == null || !_config.HasBorderPrefabs())
            {
                return;
            }

            if (_borderRenderer == null)
            {
                _borderRenderer = GetComponent<ArenaBorderRenderer>();
                if (_borderRenderer == null)
                {
                    _borderRenderer = gameObject.AddComponent<ArenaBorderRenderer>();
                }
            }

            _borderRenderer.Build(_config, new System.Random(CurrentSeed ^ 0x51A7B0D));
        }

        private void GenerateInteractables()
        {
            float halfArena = _config.ArenaSize * 0.5f;
            float maxBound = Mathf.Max(8f, halfArena - 4f);
            int obstacleMask = ArenaLayers.Placement;

            var interactablesGo = new GameObject("Interactables");
            interactablesGo.transform.SetParent(transform, false);
            _interactablesContainer = interactablesGo.transform;

            if (_config.ExplosiveBarrelPrefab != null && _config.MaxExplosiveBarrels > 0)
            {
                int minBarrels = Mathf.Max(0, _config.MinExplosiveBarrels);
                int maxBarrels = Mathf.Max(minBarrels, _config.MaxExplosiveBarrels);
                int targetCount = Range(minBarrels, maxBarrels + 1);

                float minR = Mathf.Min(_config.BarrelMinDistanceFromCenter, maxBound * 0.5f);
                float maxR = Mathf.Clamp(_config.BarrelMaxDistanceFromCenter, minR + 1f, maxBound);

                int maxAttempts = targetCount * 20;
                int attempts = 0;
                while (_spawnedBarrels.Count < targetCount && attempts < maxAttempts)
                {
                    attempts++;
                    float angle = Range(0f, Mathf.PI * 2f);
                    float dist = Range(minR, maxR);
                    Vector3 candidate = new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
                    candidate.x = Mathf.Clamp(candidate.x, -maxBound, maxBound);
                    candidate.z = Mathf.Clamp(candidate.z, -maxBound, maxBound);

                    if (Canals.NearCanal(candidate.x, candidate.z, 2.3f)) continue;
                    if (obstacleMask != 0 && Physics.CheckSphere(candidate + Vector3.up * 0.7f, 1.3f, obstacleMask))
                    {
                        continue;
                    }

                    bool tooCloseToBarrel = false;
                    for (int i = 0; i < _spawnedBarrels.Count; i++)
                    {
                        if (_spawnedBarrels[i] == null) continue;
                        Vector3 diff = _spawnedBarrels[i].transform.position - candidate;
                        diff.y = 0f;
                        if (diff.sqrMagnitude < 36f)
                        {
                            tooCloseToBarrel = true;
                            break;
                        }
                    }
                    if (tooCloseToBarrel) continue;

                    SpawnBarrelAt(candidate);
                }
            }

            if (_config.ChallengeShrinePrefab != null)
            {
                float minR = Mathf.Min(_config.ShrineMinDistanceFromCenter, maxBound * 0.6f);
                float maxR = Mathf.Clamp(_config.ShrineMaxDistanceFromCenter, minR + 1f, maxBound);

                Vector3 shrinePos = new Vector3(minR, 0f, 0f);
                for (int attempt = 0; attempt < 25; attempt++)
                {
                    float angle = Range(0f, Mathf.PI * 2f);
                    float dist = Range(minR, maxR);
                    Vector3 candidate = new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);
                    candidate.x = Mathf.Clamp(candidate.x, -maxBound, maxBound);
                    candidate.z = Mathf.Clamp(candidate.z, -maxBound, maxBound);

                    if (Canals.NearCanal(candidate.x, candidate.z, 2.8f)) continue;
                    if (obstacleMask != 0 && Physics.CheckSphere(candidate + Vector3.up * 0.8f, 1.8f, obstacleMask))
                    {
                        continue;
                    }

                    bool overlapsBarrel = false;
                    for (int i = 0; i < _spawnedBarrels.Count; i++)
                    {
                        if (_spawnedBarrels[i] == null) continue;
                        Vector3 diff = _spawnedBarrels[i].transform.position - candidate;
                        diff.y = 0f;
                        if (diff.sqrMagnitude < 25f)
                        {
                            overlapsBarrel = true;
                            break;
                        }
                    }
                    if (!overlapsBarrel)
                    {
                        shrinePos = candidate;
                        break;
                    }
                }

                SpawnShrineAt(shrinePos);
            }
        }

        private ExplosiveBarrel SpawnBarrelAt(Vector3 position)
        {
            if (_config == null || _config.ExplosiveBarrelPrefab == null) return null;
            Transform parent = _interactablesContainer != null ? _interactablesContainer : transform;
            float yaw = _rng != null ? Range(0f, 360f) : 0f;
            GameObject go = Instantiate(_config.ExplosiveBarrelPrefab, position, Quaternion.Euler(0f, yaw, 0f), parent);
            var barrel = go.GetComponent<ExplosiveBarrel>();
            if (barrel == null) barrel = go.AddComponent<ExplosiveBarrel>();
            barrel.Initialize(_heroHealth, _eventBus, _runStatistics, _barrelConfig, ResolveElemental());
            _spawnedBarrels.Add(barrel);
            return barrel;
        }

        private ChallengeShrine SpawnShrineAt(Vector3 position)
        {
            if (_config == null || _config.ChallengeShrinePrefab == null) return null;
            ResolveDeferredDependencies();
            Transform parent = _interactablesContainer != null ? _interactablesContainer : transform;
            GameObject go = Instantiate(_config.ChallengeShrinePrefab, position, Quaternion.identity, parent);
            var shrine = go.GetComponent<ChallengeShrine>();
            if (shrine == null) shrine = go.AddComponent<ChallengeShrine>();
            shrine.Initialize(_heroHealth, _heroEconomy, _heroExperience, _enemySpawner, _gameManager, _eventBus);
            shrine.SetRewardMultiplier(_runtimeStats != null ? _runtimeStats.SecretRewardMultiplier : 1f);
            if (_groundFx == null) _resolver?.TryResolve(out _groundFx);
            shrine.SetGroundFx(_groundFx);

            // The shrine glow joins the lantern light pools; only the newest shrine keeps a slot in the list.
            if (_shrineLight != null) _arenaLights.Remove(_shrineLight);
            _shrineLight = go.GetComponentInChildren<ArenaLightSource>();
            if (_shrineLight != null) _arenaLights.Add(_shrineLight);

            ActiveShrine = shrine;
            return shrine;
        }

        public ExplosiveBarrel SpawnBarrelNearHero(float distance = 4.5f)
        {
            if (_heroHealth == null || _config == null || _config.ExplosiveBarrelPrefab == null) return null;
            Vector3 pos = _heroHealth.transform.position + new Vector3(distance, 0f, 0f);
            pos.y = 0f;
            float maxBound = Mathf.Max(5f, ArenaSize * 0.5f - 3f);
            pos.x = Mathf.Clamp(pos.x, -maxBound, maxBound);
            pos.z = Mathf.Clamp(pos.z, -maxBound, maxBound);
            return SpawnBarrelAt(pos);
        }

        /// <summary>
        /// Spawns (or recycles) a barrel at an explicit world position, clamped to the arena.
        /// Used by the first-run FTUE to place a barrel on the path of the first enemy pack.
        /// </summary>
        public ExplosiveBarrel SpawnBarrelAtPosition(Vector3 position)
        {
            if (_config == null || _config.ExplosiveBarrelPrefab == null) return null;
            position.y = 0f;
            float maxBound = Mathf.Max(5f, ArenaSize * 0.5f - 3f);
            position.x = Mathf.Clamp(position.x, -maxBound, maxBound);
            position.z = Mathf.Clamp(position.z, -maxBound, maxBound);

            ExplosiveBarrel recycled = FindDetonatedBarrel();
            if (recycled != null)
            {
                float yaw = _rng != null ? Range(0f, 360f) : 0f;
                recycled.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
                recycled.Initialize(_heroHealth, _eventBus, _runStatistics, _barrelConfig, ResolveElemental());
                return recycled;
            }
            return SpawnBarrelAt(position);
        }

        public ChallengeShrine SpawnShrineNearHero(float distance = 5.5f)
        {
            if (_heroHealth == null || _config == null || _config.ChallengeShrinePrefab == null) return null;
            Vector3 pos = _heroHealth.transform.position + new Vector3(-distance, 0f, 0f);
            pos.y = 0f;
            float maxBound = Mathf.Max(5f, ArenaSize * 0.5f - 3f);
            pos.x = Mathf.Clamp(pos.x, -maxBound, maxBound);
            pos.z = Mathf.Clamp(pos.z, -maxBound, maxBound);
            return SpawnShrineAt(pos);
        }

        public int RespawnInteractablesNearHero(Vector3? centerOverride, out ChallengeShrine respawnedShrine)
        {
            respawnedShrine = null;
            if (_config == null) return 0;

            if (_rng == null)
            {
                int seed = CurrentSeed != 0 ? CurrentSeed : (_config.Seed != 0 ? _config.Seed : 1337);
                _rng = new System.Random(seed);
            }

            if (_interactablesContainer == null)
            {
                var interactablesGo = new GameObject("Interactables");
                interactablesGo.transform.SetParent(transform, false);
                _interactablesContainer = interactablesGo.transform;
            }

            Vector3 center = centerOverride ?? (_heroHealth != null ? _heroHealth.transform.position : Vector3.zero);
            center.y = 0f;

            float maxBound = Mathf.Max(8f, ArenaSize * 0.5f - 4f);
            float minR = Mathf.Min(Mathf.Max(5f, _config.DynamicRespawnMinRadius), Mathf.Max(5f, maxBound - 2f));
            float maxR = Mathf.Clamp(Mathf.Max(minR + 2f, _config.DynamicRespawnMaxRadius), minR + 1f, maxBound);
            int obstacleMask = ArenaLayers.Placement;

            int barrelsSpawned = 0;
            if (_config.ExplosiveBarrelPrefab != null && _config.DynamicRespawnMaxBarrels > 0)
            {
                int minB = Mathf.Max(0, _config.DynamicRespawnMinBarrels);
                int maxB = Mathf.Max(minB, _config.DynamicRespawnMaxBarrels);
                int targetBarrels = Range(minB, maxB + 1) + (_runtimeStats != null ? _runtimeStats.BarrelRespawnBonus : 0);

                for (int b = 0; b < targetBarrels; b++)
                {
                    if (!TryFindClearPointInRing(center, minR, maxR, maxBound, obstacleMask, 1.3f, 6f, out Vector3 candidate))
                    {
                        break;
                    }

                    ExplosiveBarrel recycled = FindDetonatedBarrel();
                    if (recycled != null)
                    {
                        recycled.transform.SetPositionAndRotation(candidate, Quaternion.Euler(0f, Range(0f, 360f), 0f));
                        recycled.Initialize(_heroHealth, _eventBus, _runStatistics, _barrelConfig, ResolveElemental());
                        barrelsSpawned++;
                    }
                    else if (SpawnBarrelAt(candidate) != null)
                    {
                        barrelsSpawned++;
                    }
                }
            }

            if (_config.ChallengeShrinePrefab != null && (ActiveShrine == null || ActiveShrine.State != ShrineState.Active))
            {
                if (TryFindClearPointInRing(center, minR, maxR, maxBound, obstacleMask, 1.8f, 5f, out Vector3 shrinePos))
                {
                    if (ActiveShrine != null && ActiveShrine.State == ShrineState.Idle)
                    {
                        GameObject oldGo = ActiveShrine.gameObject;
                        ActiveShrine = null;
                        if (Application.isPlaying) Destroy(oldGo);
                        else DestroyImmediate(oldGo);
                    }

                    respawnedShrine = SpawnShrineAt(shrinePos);
                }
            }

            return barrelsSpawned;
        }

        private ExplosiveBarrel FindDetonatedBarrel()
        {
            for (int i = 0; i < _spawnedBarrels.Count; i++)
            {
                ExplosiveBarrel b = _spawnedBarrels[i];
                if (b != null && (b.IsDead || !b.gameObject.activeSelf))
                {
                    return b;
                }
            }
            return null;
        }

        private bool TryFindClearPointInRing(
            Vector3 center,
            float minR,
            float maxR,
            float maxBound,
            int obstacleMask,
            float obstacleClearance,
            float barrelMinSpacing,
            out Vector3 result)
        {
            float barrelSpacingSq = barrelMinSpacing * barrelMinSpacing;
            for (int attempt = 0; attempt < 25; attempt++)
            {
                float angle = Range(0f, Mathf.PI * 2f);
                float dist = Range(minR, maxR);
                Vector3 candidate = new Vector3(
                    Mathf.Clamp(center.x + Mathf.Cos(angle) * dist, -maxBound, maxBound),
                    0f,
                    Mathf.Clamp(center.z + Mathf.Sin(angle) * dist, -maxBound, maxBound));

                if (Canals.NearCanal(candidate.x, candidate.z, obstacleClearance + 1f)) continue;
                if (GeyserPositions.Count > 0 &&
                    IceGeyserLayout.Near(GeyserPositions, candidate, _config.Geysers.VentClearance + obstacleClearance)) continue;
                if (obstacleMask != 0 && Physics.CheckSphere(candidate + Vector3.up * 0.75f, obstacleClearance, obstacleMask, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                bool tooClose = false;
                for (int i = 0; i < _spawnedBarrels.Count; i++)
                {
                    ExplosiveBarrel b = _spawnedBarrels[i];
                    if (b == null || b.IsDead || !b.gameObject.activeSelf) continue;
                    float dx = b.transform.position.x - candidate.x;
                    float dz = b.transform.position.z - candidate.z;
                    if (dx * dx + dz * dz < barrelSpacingSq)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (tooClose) continue;

                result = candidate;
                return true;
            }

            result = new Vector3(
                Mathf.Clamp(center.x + minR, -maxBound, maxBound),
                0f,
                Mathf.Clamp(center.z, -maxBound, maxBound));
            return true;
        }
    }
}

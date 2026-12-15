using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Arena
{
    /// <summary>
    /// Renders large counts of static arena decorations (e.g., voxel grass) via chunk-culled GPU Instancing
    /// without instantiating thousands of GameObjects. Zero GC allocations in Update. Chunks are culled one by one,
    /// then the instances of each mesh part from all visible chunks go out in one instanced call: a chunk holds only a
    /// few props of each kind, and on weak Web devices every call costs far more than the matrices it carries.
    /// </summary>
    public class ArenaDecorationRenderer : MonoBehaviour
    {
        private const int MAX_INSTANCES_PER_DRAW = 1023;

        [Header("Rendering Settings")]
        [SerializeField] private float _chunkSize = 25f;
        [SerializeField] private bool _castShadows = false;
        [SerializeField] private bool _receiveShadows = true;

        public const byte KindPrimary = 0;
        public const byte KindProp = 1;
        public const byte KindSeam = 2;
        public const byte KindEdge = 3;
        internal const byte KindFixed = 4;

        private struct FixedPart
        {
            public Matrix4x4[] Batch;
            public int Index;
            public float RestX;
        }

        private struct MeshPart
        {
            public Mesh Mesh;
            public Material Material;
            public Matrix4x4 LocalToPrefab;
            public int SubMeshIndex;
            public Bounds LocalBounds;
            public byte Kind;
            public bool IsRootPart;
        }

        private class PrefabRenderData
        {
            public MeshPart[] Parts;
            public Vector3 RootScale;
            public GameObject Source;
        }

        private class ChunkBatch
        {
            // Index of the mesh part in the slot arrays below: its mesh, material and merge buffer.
            public int Slot;
            public Matrix4x4[] Matrices;
            public byte Kind;
            public bool IsRootPart;
        }

        private class Chunk
        {
            public Bounds Bounds;
            public ChunkBatch[] Batches;
        }

        private readonly List<Chunk> _chunks = new List<Chunk>();
        // Per mesh part (slot): the template draw settings and a buffer the visible chunks' matrices are merged into.
        private RenderParams[] _slotParams = System.Array.Empty<RenderParams>();
        private Mesh[] _slotMeshes = System.Array.Empty<Mesh>();
        private int[] _slotSubMeshes = System.Array.Empty<int>();
        private Matrix4x4[][] _slotBuffers = System.Array.Empty<Matrix4x4[]>();
        private int[] _slotCounts = System.Array.Empty<int>();
        private Bounds[] _slotBounds = System.Array.Empty<Bounds>();
        private readonly List<Material> _ownedMaterials = new List<Material>();
        private readonly Plane[] _frustumPlanes = new Plane[6];
        private Camera _cachedCamera;
        private FixedPart[] _fixedParts = System.Array.Empty<FixedPart>();
        private int _partsPerFixedInstance;

        public int TotalInstanceCount { get; private set; }
        /// <summary>Last frame: chunks in view, instanced draw calls and instances submitted (device probe stats).</summary>
        public int LastVisibleChunks { get; private set; }
        public int LastDrawCalls { get; private set; }
        public int LastDrawnInstances { get; private set; }
        public int PrimaryInstanceCount { get; private set; }
        public int PropInstanceCount { get; private set; }
        public int SeamInstanceCount { get; private set; }
        public int EdgeInstanceCount { get; private set; }
        public int ChunkCount => _chunks.Count;
        public Vector2? GrassPatchOffset { get; private set; }

        private static float grassShare = 1f;

        /// <summary>
        /// Share of the grass drawn: tufts, seam wisps and lawn-edge blades (graphics ladder, task 51). Small props stay
        /// whole: ground glows and roots are painted under them. Each chunk keeps the first instances of its list, and
        /// the list is in random placement order, so whole clumps go and the rest stay as they were.
        /// </summary>
        public static float GrassShare
        {
            get => grassShare;
            set => grassShare = Mathf.Clamp01(value);
        }

        /// <summary>Instances drawn from a chunk's list of <paramref name="length"/> of this kind at this grass share.</summary>
        public static int DrawnCount(byte kind, int length, float share)
        {
            if (kind == KindProp || kind == KindFixed || share >= 1f) return length;
            return (int)(length * Mathf.Clamp01(share) + 0.5f);
        }

        public void CollectInstancePositions(byte kind, List<Vector3> results)
        {
            results.Clear();
            for (int c = 0; c < _chunks.Count; c++)
            {
                ChunkBatch[] batches = _chunks[c].Batches;
                for (int b = 0; b < batches.Length; b++)
                {
                    ChunkBatch batch = batches[b];
                    if (batch.Kind != kind || !batch.IsRootPart) continue;
                    Matrix4x4[] mats = batch.Matrices;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        Vector4 col = mats[i].GetColumn(3);
                        results.Add(new Vector3(col.x, col.y, col.z));
                    }
                }
            }
        }

        public void Build(
            GameObject[] decorationPrefabs,
            float arenaSize,
            int count,
            System.Random rng,
            float minScale = 0.8f,
            float maxScale = 1.2f)
        {
            BuildWithProps(
                decorationPrefabs,
                arenaSize,
                count,
                null,
                null,
                0,
                rng,
                minScale,
                maxScale,
                minScale,
                maxScale);
        }

        public void BuildWithProps(
            GameObject[] primaryPrefabs,
            float arenaSize,
            int primaryCount,
            GameObject[] propPrefabs,
            float[] propWeights,
            int propCount,
            System.Random rng,
            float primaryMinScale = 0.8f,
            float primaryMaxScale = 1.2f,
            float propMinScale = 0.85f,
            float propMaxScale = 1.25f,
            ProjectB.Data.GrassScatterPattern primaryPattern = default,
            float[] primaryWeights = null,
            GameObject seamPrefab = null,
            int seamCount = 0,
            float seamMinScale = 0.85f,
            float seamMaxScale = 1.15f,
            float floorTileSize = 1f,
            float propLawnBias = 0f,
            int? seamRngSeed = null,
            GameObject edgePrefab = null,
            int edgeCount = 0,
            float edgeMinScale = 0.78f,
            float edgeMaxScale = 1.08f,
            float lawnEdgeEnd = 0.68f,
            int? edgeRngSeed = null,
            float mossCushionChance = 0.16f,
            bool grassOnSoil = false,
            ProjectB.Data.CanalLayout canals = null,
            Vector2? lawnOffset = null,
            System.Action<GameObject, Matrix4x4> onPropPlaced = null,
            System.Func<float, float, bool> excludeGround = null,
            GameObject fixedPrefab = null,
            IReadOnlyList<Vector3> fixedPositions = null,
            int fixedSeed = 0)
        {
            Clear();

            if (arenaSize <= 0f || rng == null)
            {
                return;
            }

            // 1. Extract meshes & instancing-enabled materials for primary, prop, seam, and edge prefabs
            var materialCache = new Dictionary<Material, Material>();
            var allPrefabs = new List<PrefabRenderData>();
            var primaryIndices = new List<int>();
            var primaryWeightList = new List<float>();
            var propIndices = new List<int>();
            var propWeightList = new List<float>();
            int seamPrefabIndex = -1;
            int edgePrefabIndex = -1;
            float totalPrimaryWeight = 0f;

            if (primaryPrefabs != null && primaryCount > 0)
            {
                for (int i = 0; i < primaryPrefabs.Length; i++)
                {
                    GameObject prefab = primaryPrefabs[i];
                    if (prefab == null) continue;

                    PrefabRenderData data = ExtractPrefabData(prefab, materialCache, KindPrimary);
                    if (data != null && data.Parts.Length > 0)
                    {
                        primaryIndices.Add(allPrefabs.Count);
                        float weight = primaryWeights != null && i < primaryWeights.Length && primaryWeights[i] > 0f
                            ? primaryWeights[i] : 1f;
                        primaryWeightList.Add(weight);
                        totalPrimaryWeight += weight;
                        allPrefabs.Add(data);
                    }
                }
            }

            float totalPropWeight = 0f;
            if (propPrefabs != null && propCount > 0)
            {
                for (int i = 0; i < propPrefabs.Length; i++)
                {
                    GameObject prefab = propPrefabs[i];
                    if (prefab == null) continue;

                    PrefabRenderData data = ExtractPrefabData(prefab, materialCache, KindProp);
                    if (data != null && data.Parts.Length > 0)
                    {
                        float w = (propWeights != null && i < propWeights.Length && propWeights[i] > 0f)
                            ? propWeights[i]
                            : 1f;
                        propIndices.Add(allPrefabs.Count);
                        propWeightList.Add(w);
                        totalPropWeight += w;
                        allPrefabs.Add(data);
                    }
                }
            }

            if (seamPrefab != null && seamCount > 0)
            {
                PrefabRenderData data = ExtractPrefabData(seamPrefab, materialCache, KindSeam);
                if (data != null && data.Parts.Length > 0)
                {
                    seamPrefabIndex = allPrefabs.Count;
                    allPrefabs.Add(data);
                }
            }

            if (edgePrefab != null && edgeCount > 0)
            {
                PrefabRenderData data = ExtractPrefabData(edgePrefab, materialCache, KindEdge);
                if (data != null && data.Parts.Length > 0)
                {
                    edgePrefabIndex = allPrefabs.Count;
                    allPrefabs.Add(data);
                }
            }

            int fixedPrefabIndex = -1;
            if (fixedPrefab != null && fixedPositions?.Count > 0)
            {
                PrefabRenderData data = ExtractPrefabData(fixedPrefab, materialCache, KindFixed);
                if (data != null)
                {
                    fixedPrefabIndex = allPrefabs.Count;
                    allPrefabs.Add(data);
                    _partsPerFixedInstance = data.Parts.Length;
                    _fixedParts = new FixedPart[fixedPositions.Count * _partsPerFixedInstance];
                }
            }

            if (allPrefabs.Count == 0)
            {
                return;
            }

            // 2. Partition arena into 2D grid of chunks
            float chunkSize = Mathf.Max(5f, _chunkSize);
            float halfSize = arenaSize * 0.5f;
            int gridDim = Mathf.Max(1, Mathf.CeilToInt(arenaSize / chunkSize));
            int totalCells = gridDim * gridDim;
            int prefabCount = allPrefabs.Count;

            int totalPartSlots = 0;
            int[] prefabPartOffsets = new int[prefabCount];
            var allParts = new List<MeshPart>();
            for (int p = 0; p < prefabCount; p++)
            {
                prefabPartOffsets[p] = totalPartSlots;
                totalPartSlots += allPrefabs[p].Parts.Length;
                allParts.AddRange(allPrefabs[p].Parts);
            }

            var cellBoundsMin = new Vector3[totalCells];
            var cellBoundsMax = new Vector3[totalCells];
            var cellHasData = new bool[totalCells];

            int actualPrimary = primaryIndices.Count > 0 ? Mathf.Max(0, primaryCount) : 0;
            int actualProps = propIndices.Count > 0 ? Mathf.Max(0, propCount) : 0;

            // Placed parts go into one flat buffer keyed by (cell, part slot); exact per-chunk arrays are cut from it at
            // the end. Web collects garbage only between frames, and per-cell growing lists here added ~10 MB of garbage
            // to the scene-load frame, all of which the heap had to hold at once.
            int placedCapacity = actualPrimary * MaxParts(allPrefabs, primaryIndices)
                + actualProps * MaxParts(allPrefabs, propIndices)
                + (seamPrefabIndex >= 0 ? Mathf.Max(0, seamCount) * allPrefabs[seamPrefabIndex].Parts.Length : 0)
                + (edgePrefabIndex >= 0 ? Mathf.Max(0, edgeCount) * allPrefabs[edgePrefabIndex].Parts.Length : 0)
                + _fixedParts.Length;
            var placedKeys = new int[Mathf.Max(16, placedCapacity)];
            var placedMatrices = new Matrix4x4[placedKeys.Length];
            int placedParts = 0;

            int PickPrimary()
            {
                if (primaryWeights == null || primaryWeights.Length == 0)
                    return primaryIndices[rng.Next(0, primaryIndices.Count)];

                double roll = rng.NextDouble() * totalPrimaryWeight;
                double weight = 0.0;
                for (int i = 0; i < primaryWeightList.Count; i++)
                {
                    weight += primaryWeightList[i];
                    if (roll < weight) return primaryIndices[i];
                }
                return primaryIndices[primaryIndices.Count - 1];
            }

            void PlaceInstance(int allPrefabIdx, float minScale, float maxScale)
            {
                float x = -halfSize + (float)rng.NextDouble() * arenaSize;
                float z = -halfSize + (float)rng.NextDouble() * arenaSize;
                PlaceInstanceAt(allPrefabIdx, x, z, minScale, maxScale);
            }

            void PlaceInstanceAt(int allPrefabIdx, float x, float z, float minScale, float maxScale, float? explicitYRot = null, System.Random customRng = null)
            {
                System.Random r = customRng ?? rng;
                float yRot = explicitYRot ?? (float)r.NextDouble() * 360f;
                float randomScale = minScale + (float)r.NextDouble() * (maxScale - minScale);
                if (allPrefabIdx != fixedPrefabIndex)
                {
                    // Fixed placements were already validated by their layout.
                    if (canals != null && !canals.IsEmpty && canals.NearCanal(x, z, 0.5f)) return;
                    if (excludeGround != null && excludeGround(x, z)) return;
                }

                int cx = Mathf.Clamp(Mathf.FloorToInt((x + halfSize) / chunkSize), 0, gridDim - 1);
                int cz = Mathf.Clamp(Mathf.FloorToInt((z + halfSize) / chunkSize), 0, gridDim - 1);
                int cellIdx = cz * gridDim + cx;

                PrefabRenderData pData = allPrefabs[allPrefabIdx];
                Vector3 pos = new Vector3(x, 0f, z);
                Quaternion rot = Quaternion.Euler(0f, yRot, 0f);
                Vector3 scale = pData.RootScale * randomScale;
                Matrix4x4 instanceMatrix = Matrix4x4.TRS(pos, rot, scale);
                if (onPropPlaced != null && pData.Parts[0].Kind == KindProp)
                    onPropPlaced(pData.Source, instanceMatrix);

                int partOffset = prefabPartOffsets[allPrefabIdx];
                for (int partIdx = 0; partIdx < pData.Parts.Length; partIdx++)
                {
                    if (placedParts == placedKeys.Length)
                    {
                        // The capacity is an upper bound of what the counts above can place; grow only as a safety net.
                        System.Array.Resize(ref placedKeys, placedKeys.Length * 2);
                        System.Array.Resize(ref placedMatrices, placedKeys.Length);
                    }
                    placedKeys[placedParts] = cellIdx * totalPartSlots + partOffset + partIdx;
                    placedMatrices[placedParts] = instanceMatrix * pData.Parts[partIdx].LocalToPrefab;
                    placedParts++;
                }

                const float padXZ = 1.5f;
                const float padY = 2.5f;
                Vector3 minPt = new Vector3(x - padXZ, -0.5f, z - padXZ);
                Vector3 maxPt = new Vector3(x + padXZ, padY, z + padXZ);

                if (!cellHasData[cellIdx])
                {
                    cellHasData[cellIdx] = true;
                    cellBoundsMin[cellIdx] = minPt;
                    cellBoundsMax[cellIdx] = maxPt;
                }
                else
                {
                    cellBoundsMin[cellIdx] = Vector3.Min(cellBoundsMin[cellIdx], minPt);
                    cellBoundsMax[cellIdx] = Vector3.Max(cellBoundsMax[cellIdx], maxPt);
                }
            }

            int placedPrimary = 0;
            float lawnOffsetX = 0f;
            float lawnOffsetZ = 0f;
            float edgeMin = Mathf.Clamp01(primaryPattern.LawnEdgeStart);

            if (!primaryPattern.Enabled)
            {
                placedPrimary = actualPrimary;
                for (int i = 0; i < actualPrimary; i++)
                {
                    PlaceInstance(PickPrimary(), primaryMinScale, primaryMaxScale);
                }
            }
            else
            {
                // Sprint 20.4 / 20.9e: compute patch offset whenever patch noise is enabled so lawns,
                // seam wisps and lawn-biased props share one deterministic coordinate frame.
                lawnOffsetX = (float)rng.NextDouble() * 1000f;
                lawnOffsetZ = (float)rng.NextDouble() * 1000f;
                // A map whose obstacles keep to the lawns chose the offset before them (the draws above still happen,
                // so the rest of the scatter stays on the same random stream).
                if (lawnOffset.HasValue)
                {
                    lawnOffsetX = lawnOffset.Value.x;
                    lawnOffsetZ = lawnOffset.Value.y;
                }
                GrassPatchOffset = new Vector2(lawnOffsetX, lawnOffsetZ);

                if (actualPrimary > 0)
                {
                    int clumpMin = Mathf.Max(1, primaryPattern.ClumpMin);
                    int clumpMax = Mathf.Max(clumpMin, primaryPattern.ClumpMax);
                    float clumpRadius = Mathf.Max(0f, primaryPattern.ClumpRadius);
                    int placed = 0;
                    int attempts = 0;
                    int maxAttempts = actualPrimary * 80;
                    while (placed < actualPrimary && attempts < maxAttempts)
                    {
                        attempts++;
                        float x = -halfSize + (float)rng.NextDouble() * arenaSize;
                        float z = -halfSize + (float)rng.NextDouble() * arenaSize;
                        float cov = primaryPattern.Acceptance(primaryPattern.Noise(x, z, lawnOffsetX, lawnOffsetZ));
                        if (cov < edgeMin || cov <= 0f) continue;

                        float centerKeep = edgeMin > 0f
                            ? Mathf.Pow(Mathf.InverseLerp(edgeMin, 1f, cov), 1.25f)
                            : cov;
                        if (centerKeep <= 0f || rng.NextDouble() > centerKeep) continue;

                        int clump = rng.Next(clumpMin, clumpMax + 1);
                        float patchScale = Mathf.Lerp(1f, Mathf.Max(1f, primaryPattern.CenterScale), cov);
                        Vector2Int cell = ProjectB.Data.CobblestoneGrid.WorldToCell(x, z, floorTileSize);
                        Vector2 cellCenter = ProjectB.Data.CobblestoneGrid.CellCenter(cell.x, cell.y, floorTileSize);
                        float cellCov = primaryPattern.Acceptance(primaryPattern.Noise(cellCenter.x, cellCenter.y, lawnOffsetX, lawnOffsetZ));
                        float resolvedEnd = Mathf.Max(edgeMin, lawnEdgeEnd);
                        bool onCushion = ProjectB.Data.CobblestoneGrid.IsMossCushion(cell.x, cell.y, cellCov, edgeMin, resolvedEnd, mossCushionChance);

                        if (grassOnSoil)
                        {
                            // Soil lawns (ArenaGround _GROUND_SOIL): no stones to anchor to, the clump spreads freely.
                            float spread = Mathf.Max(0.15f, clumpRadius);
                            for (int k = 0; k < clump && placed < actualPrimary; k++)
                            {
                                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                                float r = spread * Mathf.Sqrt((float)rng.NextDouble());
                                float px = Mathf.Clamp(x + Mathf.Cos(a) * r, -halfSize, halfSize);
                                float pz = Mathf.Clamp(z + Mathf.Sin(a) * r, -halfSize, halfSize);
                                if (edgeMin > 0f)
                                {
                                    float tuftCov = primaryPattern.Acceptance(primaryPattern.Noise(px, pz, lawnOffsetX, lawnOffsetZ));
                                    if (tuftCov < edgeMin) continue;
                                }
                                PlaceInstanceAt(PickPrimary(), px, pz, primaryMinScale * patchScale, primaryMaxScale * patchScale);
                                placed++;
                            }
                        }
                        else if (onCushion)
                        {
                            float cushionRadius = 0.24f * Mathf.Max(0.05f, floorTileSize);
                            for (int k = 0; k < clump && placed < actualPrimary; k++)
                            {
                                float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                                float r = cushionRadius * Mathf.Sqrt((float)rng.NextDouble());
                                float px = Mathf.Clamp(cellCenter.x + Mathf.Cos(a) * r, -halfSize, halfSize);
                                float pz = Mathf.Clamp(cellCenter.y + Mathf.Sin(a) * r, -halfSize, halfSize);
                                if (edgeMin > 0f)
                                {
                                    float tuftCov = primaryPattern.Acceptance(primaryPattern.Noise(px, pz, lawnOffsetX, lawnOffsetZ));
                                    if (tuftCov < edgeMin) continue;
                                }
                                PlaceInstanceAt(PickPrimary(), px, pz, primaryMinScale * patchScale, primaryMaxScale * patchScale);
                                placed++;
                            }
                        }
                        else
                        {
                            float tile = Mathf.Max(0.05f, floorTileSize);
                            bool useJunction = rng.NextDouble() < 0.55;
                            float anchorX, anchorZ;
                            bool horiz = false;
                            if (useJunction)
                            {
                                ProjectB.Data.CobblestoneGrid.SnapToJunction(x, z, tile, out anchorX, out anchorZ);
                            }
                            else
                            {
                                horiz = rng.Next(2) == 0;
                                ProjectB.Data.CobblestoneGrid.SnapToSeam(x, z, tile, horiz, out anchorX, out anchorZ);
                            }
                            float rowMinZ = (Mathf.Floor(anchorZ / tile) + 0.12f) * tile;
                            float rowMaxZ = (Mathf.Floor(anchorZ / tile) + 0.88f) * tile;

                            for (int k = 0; k < clump && placed < actualPrimary; k++)
                            {
                                float px, pz;
                                if (useJunction)
                                {
                                    float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                                    float r = 0.055f * tile * Mathf.Sqrt((float)rng.NextDouble());
                                    px = Mathf.Clamp(anchorX + Mathf.Cos(a) * r, -halfSize, halfSize);
                                    pz = Mathf.Clamp(anchorZ + Mathf.Sin(a) * r, -halfSize, halfSize);
                                }
                                else if (horiz)
                                {
                                    float along = ((float)rng.NextDouble() * 2f - 1f) * 0.28f * tile;
                                    float perp = ((float)rng.NextDouble() * 2f - 1f) * 0.03f * tile;
                                    px = Mathf.Clamp(anchorX + along, -halfSize, halfSize);
                                    pz = Mathf.Clamp(anchorZ + perp, -halfSize, halfSize);
                                }
                                else
                                {
                                    float along = ((float)rng.NextDouble() * 2f - 1f) * 0.24f * tile;
                                    float perp = ((float)rng.NextDouble() * 2f - 1f) * 0.03f * tile;
                                    px = Mathf.Clamp(anchorX + perp, -halfSize, halfSize);
                                    pz = Mathf.Clamp(Mathf.Clamp(anchorZ + along, rowMinZ, rowMaxZ), -halfSize, halfSize);
                                }

                                if (edgeMin > 0f)
                                {
                                    float tuftCov = primaryPattern.Acceptance(primaryPattern.Noise(px, pz, lawnOffsetX, lawnOffsetZ));
                                    if (tuftCov < edgeMin) continue;
                                }
                                PlaceInstanceAt(PickPrimary(), px, pz, primaryMinScale * patchScale, primaryMaxScale * patchScale);
                                placed++;
                            }
                        }
                    }
                    placedPrimary = placed;
                }
            }

            for (int i = 0; i < actualProps; i++)
            {
                int chosenPropSlot = 0;
                if (propIndices.Count > 1 && totalPropWeight > 0f)
                {
                    double roll = rng.NextDouble() * totalPropWeight;
                    double acc = 0.0;
                    for (int k = 0; k < propIndices.Count; k++)
                    {
                        acc += propWeightList[k];
                        if (acc >= roll)
                        {
                            chosenPropSlot = k;
                            break;
                        }
                    }
                }
                if (propLawnBias > 0f && primaryPattern.Enabled)
                {
                    float px = 0f;
                    float pz = 0f;
                    float edgeLow = Mathf.Max(0.02f, edgeMin * 0.5f);
                    float edgeHigh = Mathf.Max(edgeMin + 0.25f, 0.35f);
                    for (int attempt = 0; attempt < 24; attempt++)
                    {
                        px = -halfSize + (float)rng.NextDouble() * arenaSize;
                        pz = -halfSize + (float)rng.NextDouble() * arenaSize;
                        float cov = primaryPattern.Acceptance(primaryPattern.Noise(px, pz, lawnOffsetX, lawnOffsetZ));
                        float keep = Mathf.Lerp(1f - propLawnBias, 1f, Mathf.InverseLerp(edgeLow, edgeHigh, cov));
                        if (rng.NextDouble() <= keep) break;
                    }
                    PlaceInstanceAt(propIndices[chosenPropSlot], px, pz, propMinScale, propMaxScale);
                }
                else
                {
                    PlaceInstance(propIndices[chosenPropSlot], propMinScale, propMaxScale);
                }
            }

            int placedSeam = 0;
            if (seamPrefabIndex >= 0 && seamCount > 0)
            {
                var seamRng = new System.Random(seamRngSeed ?? unchecked(rng.Next() ^ 0x5E4A1));
                float stoneMaxCov = edgeMin > 0f ? edgeMin : 0.05f;
                int maxSeamAttempts = seamCount * 20;
                for (int attempt = 0; attempt < maxSeamAttempts && placedSeam < seamCount; attempt++)
                {
                    float rx = -halfSize + (float)seamRng.NextDouble() * arenaSize;
                    float rz = -halfSize + (float)seamRng.NextDouble() * arenaSize;
                    if (primaryPattern.Enabled)
                    {
                        float cov = primaryPattern.Acceptance(primaryPattern.Noise(rx, rz, lawnOffsetX, lawnOffsetZ));
                        if (cov >= stoneMaxCov) continue;
                    }

                    bool horizontal = seamRng.Next(2) == 0;
                    ProjectB.Data.CobblestoneGrid.SnapToSeam(rx, rz, floorTileSize, horizontal, out float sx, out float sz);
                    if (sx < -halfSize || sx > halfSize || sz < -halfSize || sz > halfSize) continue;

                    if (primaryPattern.Enabled)
                    {
                        float snappedCov = primaryPattern.Acceptance(primaryPattern.Noise(sx, sz, lawnOffsetX, lawnOffsetZ));
                        if (snappedCov >= stoneMaxCov) continue;
                    }

                    float yRot = (horizontal ? 0f : 90f) + seamRng.Next(2) * 180f;
                    PlaceInstanceAt(seamPrefabIndex, sx, sz, seamMinScale, seamMaxScale, yRot, seamRng);
                    placedSeam++;
                }
            }

            int placedEdge = 0;
            if (edgePrefabIndex >= 0 && edgeCount > 0 && primaryPattern.Enabled)
            {
                float edgeEnd = Mathf.Clamp(lawnEdgeEnd, edgeMin, 1f);
                if (edgeEnd > edgeMin)
                {
                    var edgeRng = new System.Random(edgeRngSeed ?? unchecked(rng.Next() ^ 0x4ED6E));
                    int maxEdgeAttempts = edgeCount * 40;
                    for (int attempt = 0; attempt < maxEdgeAttempts && placedEdge < edgeCount; attempt++)
                    {
                        float rx = -halfSize + (float)edgeRng.NextDouble() * arenaSize;
                        float rz = -halfSize + (float)edgeRng.NextDouble() * arenaSize;
                        float ex = rx, ez = rz;
                        if (grassOnSoil)
                        {
                            // Soil lawns: the lawn edge is soil too, nothing to snap to.
                        }
                        else if (edgeRng.Next(2) == 0)
                            ProjectB.Data.CobblestoneGrid.SnapToJunction(rx, rz, floorTileSize, out ex, out ez);
                        else
                            ProjectB.Data.CobblestoneGrid.SnapToSeam(rx, rz, floorTileSize, edgeRng.Next(2) == 0, out ex, out ez);

                        float tile = Mathf.Max(0.05f, floorTileSize);
                        ex = Mathf.Clamp(ex + ((float)edgeRng.NextDouble() * 2f - 1f) * 0.04f * tile, -halfSize, halfSize);
                        ez = Mathf.Clamp(ez + ((float)edgeRng.NextDouble() * 2f - 1f) * 0.04f * tile, -halfSize, halfSize);
                        float cov = primaryPattern.Acceptance(primaryPattern.Noise(ex, ez, lawnOffsetX, lawnOffsetZ));
                        if (cov < edgeMin || cov > edgeEnd) continue;

                        PlaceInstanceAt(edgePrefabIndex, ex, ez, edgeMinScale, edgeMaxScale, customRng: edgeRng);
                        placedEdge++;
                    }
                }
            }

            int firstFixedPart = placedParts;
            if (_partsPerFixedInstance > 0)
            {
                var fixedRng = new System.Random(fixedSeed);
                for (int i = 0; i < fixedPositions.Count; i++)
                {
                    Vector3 position = fixedPositions[i];
                    PlaceInstanceAt(fixedPrefabIndex, position.x, position.z, 1f, 1f, customRng: fixedRng);
                }
            }

            // 3. Finalize compact chunk arrays for zero-GC rendering: exact arrays per (cell, slot), placement order kept.

            var keyArrays = new Matrix4x4[totalCells * totalPartSlots][];
            var keyFill = new int[keyArrays.Length];
            for (int i = 0; i < placedParts; i++) keyFill[placedKeys[i]]++;
            for (int key = 0; key < keyArrays.Length; key++)
            {
                if (keyFill[key] > 0) keyArrays[key] = new Matrix4x4[keyFill[key]];
                keyFill[key] = 0;
            }
            for (int i = 0; i < placedParts; i++)
            {
                int key = placedKeys[i];
                Matrix4x4[] batch = keyArrays[key];
                int index = keyFill[key]++;
                batch[index] = placedMatrices[i];
                if (i >= firstFixedPart)
                    _fixedParts[i - firstFixedPart] = new FixedPart { Batch = batch, Index = index, RestX = batch[index].m03 };
            }

            var chunkBatches = new List<ChunkBatch>(totalPartSlots);
            for (int cellIdx = 0; cellIdx < totalCells; cellIdx++)
            {
                if (!cellHasData[cellIdx]) continue;

                chunkBatches.Clear();
                Bounds bounds = new Bounds();
                bounds.SetMinMax(cellBoundsMin[cellIdx], cellBoundsMax[cellIdx]);

                for (int slot = 0; slot < totalPartSlots; slot++)
                {
                    Matrix4x4[] matrices = keyArrays[cellIdx * totalPartSlots + slot];
                    if (matrices == null) continue;

                    MeshPart part = allParts[slot];
                    chunkBatches.Add(new ChunkBatch
                    {
                        Slot = slot,
                        Matrices = matrices,
                        Kind = part.Kind,
                        IsRootPart = part.IsRootPart
                    });
                }

                if (chunkBatches.Count > 0)
                {
                    _chunks.Add(new Chunk
                    {
                        Bounds = bounds,
                        Batches = chunkBatches.ToArray()
                    });
                }
            }

            BuildSlotBuffers(totalPartSlots, allParts);

            PrimaryInstanceCount = placedPrimary;
            PropInstanceCount = actualProps;
            SeamInstanceCount = placedSeam;
            EdgeInstanceCount = placedEdge;
            TotalInstanceCount = placedPrimary + actualProps + placedSeam + placedEdge
                + (_partsPerFixedInstance > 0 ? fixedPositions.Count : 0);
        }

        internal void SetFixedOffset(int instance, float offset)
        {
            int first = instance * _partsPerFixedInstance;
            for (int i = first; i < first + _partsPerFixedInstance; i++)
            {
                ref FixedPart part = ref _fixedParts[i];
                part.Batch[part.Index].m03 = part.RestX + offset;
            }
        }

        private static int MaxParts(List<PrefabRenderData> prefabs, List<int> indices)
        {
            int max = 0;
            for (int i = 0; i < indices.Count; i++) max = Mathf.Max(max, prefabs[indices[i]].Parts.Length);
            return max;
        }

        private PrefabRenderData ExtractPrefabData(GameObject prefab, Dictionary<Material, Material> materialCache, byte kind)
        {
            var renderers = prefab.GetComponentsInChildren<MeshRenderer>(false);
            if (renderers == null || renderers.Length == 0) return null;

            Matrix4x4 rootInv = prefab.transform.worldToLocalMatrix;
            var parts = new List<MeshPart>(renderers.Length);

            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer mr = renderers[i];
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;

                Mesh mesh = mf.sharedMesh;
                Material[] sharedMats = mr.sharedMaterials;
                int subMeshCount = Mathf.Min(mesh.subMeshCount, sharedMats.Length);
                Matrix4x4 localToPrefab = rootInv * mr.transform.localToWorldMatrix;

                for (int sub = 0; sub < subMeshCount; sub++)
                {
                    Material srcMat = sharedMats[sub];
                    if (srcMat == null) continue;

                    Material instancedMat = GetOrCreateInstancedMaterial(srcMat, materialCache);
                    parts.Add(new MeshPart
                    {
                        Mesh = mesh,
                        Material = instancedMat,
                        LocalToPrefab = localToPrefab,
                        SubMeshIndex = sub,
                        LocalBounds = mesh.bounds,
                        Kind = kind,
                        IsRootPart = parts.Count == 0
                    });
                }
            }

            return new PrefabRenderData
            {
                Source = prefab,
                Parts = parts.ToArray(),
                RootScale = prefab.transform.localScale
            };
        }

        private Material GetOrCreateInstancedMaterial(Material source, Dictionary<Material, Material> cache)
        {
            if (source.enableInstancing)
            {
                return source;
            }

            if (cache.TryGetValue(source, out Material cached))
            {
                return cached;
            }

            Material clone = new Material(source)
            {
                name = $"{source.name}_Instanced",
                enableInstancing = true
            };
            cache[source] = clone;
            _ownedMaterials.Add(clone);
            return clone;
        }

        private void Update()
        {
            if (_chunks.Count == 0) return;

            if (_cachedCamera == null || !_cachedCamera.isActiveAndEnabled)
            {
                _cachedCamera = Camera.main;
                if (_cachedCamera == null) return;
            }

            GeometryUtility.CalculateFrustumPlanes(_cachedCamera, _frustumPlanes);
            int visibleChunks = 0, drawCalls = 0, drawnInstances = 0;
            float share = grassShare;
            int slots = _slotCounts.Length;
            for (int s = 0; s < slots; s++) _slotCounts[s] = 0;

            for (int c = 0; c < _chunks.Count; c++)
            {
                Chunk chunk = _chunks[c];
                if (!GeometryUtility.TestPlanesAABB(_frustumPlanes, chunk.Bounds))
                {
                    continue;
                }
                visibleChunks++;

                ChunkBatch[] batches = chunk.Batches;
                for (int b = 0; b < batches.Length; b++)
                {
                    ChunkBatch batch = batches[b];
                    int slot = batch.Slot;
                    Matrix4x4[] matrices = batch.Matrices;
                    int length = DrawnCount(batch.Kind, matrices.Length, share);
                    if (length == 0) continue;
                    int start = _slotCounts[slot];
                    System.Array.Copy(matrices, 0, _slotBuffers[slot], start, length);
                    _slotCounts[slot] = start + length;
                    if (start == 0) _slotBounds[slot] = chunk.Bounds;
                    else _slotBounds[slot].Encapsulate(chunk.Bounds);
                }
            }

            for (int s = 0; s < slots; s++)
            {
                int total = _slotCounts[s];
                if (total == 0) continue;
                RenderParams renderParams = _slotParams[s];
                renderParams.worldBounds = _slotBounds[s];
                Matrix4x4[] matrices = _slotBuffers[s];
                int offset = 0;
                while (offset < total)
                {
                    int drawCount = Mathf.Min(MAX_INSTANCES_PER_DRAW, total - offset);
                    Graphics.RenderMeshInstanced(renderParams, _slotMeshes[s], _slotSubMeshes[s], matrices, drawCount, offset);
                    offset += drawCount;
                    drawCalls++;
                    drawnInstances += drawCount;
                }
            }

            LastVisibleChunks = visibleChunks;
            LastDrawCalls = drawCalls;
            LastDrawnInstances = drawnInstances;
        }

        /// <summary>One merge buffer per mesh part, as large as all its instances in the arena (no growth later).</summary>
        private void BuildSlotBuffers(int slotCount, List<MeshPart> parts)
        {
            int layer = gameObject.layer;
            ShadowCastingMode shadowMode = _castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            var totals = new int[slotCount];
            for (int c = 0; c < _chunks.Count; c++)
            {
                ChunkBatch[] batches = _chunks[c].Batches;
                for (int b = 0; b < batches.Length; b++) totals[batches[b].Slot] += batches[b].Matrices.Length;
            }

            _slotParams = new RenderParams[slotCount];
            _slotMeshes = new Mesh[slotCount];
            _slotSubMeshes = new int[slotCount];
            _slotBuffers = new Matrix4x4[slotCount][];
            _slotCounts = new int[slotCount];
            _slotBounds = new Bounds[slotCount];
            for (int slot = 0; slot < slotCount; slot++)
            {
                MeshPart part = parts[slot];
                _slotParams[slot] = new RenderParams(part.Material)
                {
                    layer = layer,
                    shadowCastingMode = shadowMode,
                    receiveShadows = _receiveShadows
                };
                _slotMeshes[slot] = part.Mesh;
                _slotSubMeshes[slot] = part.SubMeshIndex;
                _slotBuffers[slot] = totals[slot] > 0 ? new Matrix4x4[totals[slot]] : System.Array.Empty<Matrix4x4>();
            }
        }

        public void Clear()
        {
            GrassPatchOffset = null;
            _chunks.Clear();
            _slotParams = System.Array.Empty<RenderParams>();
            _slotMeshes = System.Array.Empty<Mesh>();
            _slotSubMeshes = System.Array.Empty<int>();
            _slotBuffers = System.Array.Empty<Matrix4x4[]>();
            _slotCounts = System.Array.Empty<int>();
            _slotBounds = System.Array.Empty<Bounds>();
            _fixedParts = System.Array.Empty<FixedPart>();
            _partsPerFixedInstance = 0;
            TotalInstanceCount = 0;
            PrimaryInstanceCount = 0;
            PropInstanceCount = 0;
            SeamInstanceCount = 0;
            EdgeInstanceCount = 0;

            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(_ownedMaterials[i]);
                    }
                    else
                    {
                        DestroyImmediate(_ownedMaterials[i]);
                    }
                }
            }
            _ownedMaterials.Clear();
        }

        private void OnDestroy()
        {
            Clear();
        }
    }
}

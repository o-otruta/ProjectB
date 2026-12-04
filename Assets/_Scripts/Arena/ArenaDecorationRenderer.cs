using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Arena
{
    /// <summary>
    /// Renders large counts of static arena decorations (e.g., voxel grass) via chunk-culled GPU Instancing
    /// without instantiating thousands of GameObjects. Zero GC allocations in Update.
    /// </summary>
    public class ArenaDecorationRenderer : MonoBehaviour
    {
        private const int MAX_INSTANCES_PER_DRAW = 1023;

        [Header("Rendering Settings")]
        [SerializeField] private float _chunkSize = 25f;
        [SerializeField] private bool _castShadows = false;
        [SerializeField] private bool _receiveShadows = true;

        private struct MeshPart
        {
            public Mesh Mesh;
            public Material Material;
            public Matrix4x4 LocalToPrefab;
            public int SubMeshIndex;
            public Bounds LocalBounds;
        }

        private class PrefabRenderData
        {
            public MeshPart[] Parts;
            public Vector3 RootScale;
        }

        private class ChunkBatch
        {
            public Mesh Mesh;
            public int SubMeshIndex;
            public RenderParams RenderParams;
            public Matrix4x4[] Matrices;
        }

        private class Chunk
        {
            public Bounds Bounds;
            public ChunkBatch[] Batches;
        }

        private readonly List<Chunk> _chunks = new List<Chunk>();
        private readonly List<Material> _ownedMaterials = new List<Material>();
        private readonly Plane[] _frustumPlanes = new Plane[6];
        private Camera _cachedCamera;

        public int TotalInstanceCount { get; private set; }
        public int PrimaryInstanceCount { get; private set; }
        public int PropInstanceCount { get; private set; }
        public int ChunkCount => _chunks.Count;
        internal Vector2? GrassPatchOffset { get; private set; }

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
            float[] primaryWeights = null)
        {
            Clear();

            if (arenaSize <= 0f || rng == null)
            {
                return;
            }

            // 1. Extract meshes & instancing-enabled materials for primary and prop prefabs
            var materialCache = new Dictionary<Material, Material>();
            var allPrefabs = new List<PrefabRenderData>();
            var primaryIndices = new List<int>();
            var primaryWeightList = new List<float>();
            var propIndices = new List<int>();
            var propWeightList = new List<float>();
            float totalPrimaryWeight = 0f;

            if (primaryPrefabs != null && primaryCount > 0)
            {
                for (int i = 0; i < primaryPrefabs.Length; i++)
                {
                    GameObject prefab = primaryPrefabs[i];
                    if (prefab == null) continue;

                    PrefabRenderData data = ExtractPrefabData(prefab, materialCache);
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

                    PrefabRenderData data = ExtractPrefabData(prefab, materialCache);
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

            var cellPartMatrices = new List<Matrix4x4>[totalCells][];
            var cellBoundsMin = new Vector3[totalCells];
            var cellBoundsMax = new Vector3[totalCells];
            var cellHasData = new bool[totalCells];

            int actualPrimary = primaryIndices.Count > 0 ? Mathf.Max(0, primaryCount) : 0;
            int actualProps = propIndices.Count > 0 ? Mathf.Max(0, propCount) : 0;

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

            void PlaceInstanceAt(int allPrefabIdx, float x, float z, float minScale, float maxScale)
            {
                float yRot = (float)rng.NextDouble() * 360f;
                float randomScale = minScale + (float)rng.NextDouble() * (maxScale - minScale);

                int cx = Mathf.Clamp(Mathf.FloorToInt((x + halfSize) / chunkSize), 0, gridDim - 1);
                int cz = Mathf.Clamp(Mathf.FloorToInt((z + halfSize) / chunkSize), 0, gridDim - 1);
                int cellIdx = cz * gridDim + cx;

                PrefabRenderData pData = allPrefabs[allPrefabIdx];
                Vector3 pos = new Vector3(x, 0f, z);
                Quaternion rot = Quaternion.Euler(0f, yRot, 0f);
                Vector3 scale = pData.RootScale * randomScale;
                Matrix4x4 instanceMatrix = Matrix4x4.TRS(pos, rot, scale);

                var slotArrays = cellPartMatrices[cellIdx];
                if (slotArrays == null)
                {
                    slotArrays = new List<Matrix4x4>[totalPartSlots];
                    cellPartMatrices[cellIdx] = slotArrays;
                }

                int partOffset = prefabPartOffsets[allPrefabIdx];
                for (int partIdx = 0; partIdx < pData.Parts.Length; partIdx++)
                {
                    int globalSlot = partOffset + partIdx;
                    var list = slotArrays[globalSlot];
                    if (list == null)
                    {
                        list = new List<Matrix4x4>(32);
                        slotArrays[globalSlot] = list;
                    }

                    list.Add(instanceMatrix * pData.Parts[partIdx].LocalToPrefab);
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
            if (!primaryPattern.Enabled)
            {
                placedPrimary = actualPrimary;
                for (int i = 0; i < actualPrimary; i++)
                {
                    PlaceInstance(PickPrimary(), primaryMinScale, primaryMaxScale);
                }
            }
            else if (actualPrimary > 0)
            {
                // Sprint 20.4: grass grows in noise patches of clumps, leaving clean floor between them.
                float offsetX = (float)rng.NextDouble() * 1000f;
                float offsetZ = (float)rng.NextDouble() * 1000f;
                GrassPatchOffset = new Vector2(offsetX, offsetZ);
                int clumpMin = Mathf.Max(1, primaryPattern.ClumpMin);
                int clumpMax = Mathf.Max(clumpMin, primaryPattern.ClumpMax);
                float clumpRadius = Mathf.Max(0f, primaryPattern.ClumpRadius);
                int placed = 0;
                int attempts = 0;
                int maxAttempts = actualPrimary * 40;
                while (placed < actualPrimary && attempts < maxAttempts)
                {
                    attempts++;
                    float x = -halfSize + (float)rng.NextDouble() * arenaSize;
                    float z = -halfSize + (float)rng.NextDouble() * arenaSize;
                    float keep = primaryPattern.Acceptance(primaryPattern.Noise(x, z, offsetX, offsetZ));
                    if (keep <= 0f || rng.NextDouble() > keep) continue;

                    int clump = rng.Next(clumpMin, clumpMax + 1);
                    float patchScale = Mathf.Lerp(1f, Mathf.Max(1f, primaryPattern.CenterScale), keep);
                    for (int k = 0; k < clump && placed < actualPrimary; k++)
                    {
                        float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                        float r = clumpRadius * Mathf.Sqrt((float)rng.NextDouble());
                        float px = Mathf.Clamp(x + Mathf.Cos(a) * r, -halfSize, halfSize);
                        float pz = Mathf.Clamp(z + Mathf.Sin(a) * r, -halfSize, halfSize);
                        PlaceInstanceAt(PickPrimary(), px, pz, primaryMinScale * patchScale, primaryMaxScale * patchScale);
                        placed++;
                    }
                }
                placedPrimary = placed;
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
                PlaceInstance(propIndices[chosenPropSlot], propMinScale, propMaxScale);
            }

            // 3. Finalize compact chunk arrays for zero-GC rendering
            int layer = gameObject.layer;
            ShadowCastingMode shadowMode = _castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;

            for (int cellIdx = 0; cellIdx < totalCells; cellIdx++)
            {
                if (!cellHasData[cellIdx]) continue;

                var slotArrays = cellPartMatrices[cellIdx];
                var chunkBatches = new List<ChunkBatch>(totalPartSlots);

                Bounds bounds = new Bounds();
                bounds.SetMinMax(cellBoundsMin[cellIdx], cellBoundsMax[cellIdx]);

                for (int slot = 0; slot < totalPartSlots; slot++)
                {
                    var list = slotArrays[slot];
                    if (list == null || list.Count == 0) continue;

                    MeshPart part = allParts[slot];
                    var renderParams = new RenderParams(part.Material)
                    {
                        layer = layer,
                        shadowCastingMode = shadowMode,
                        receiveShadows = _receiveShadows,
                        worldBounds = bounds
                    };

                    chunkBatches.Add(new ChunkBatch
                    {
                        Mesh = part.Mesh,
                        SubMeshIndex = part.SubMeshIndex,
                        RenderParams = renderParams,
                        Matrices = list.ToArray()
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

            PrimaryInstanceCount = placedPrimary;
            PropInstanceCount = actualProps;
            TotalInstanceCount = placedPrimary + actualProps;
        }

        private PrefabRenderData ExtractPrefabData(GameObject prefab, Dictionary<Material, Material> materialCache)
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
                        LocalBounds = mesh.bounds
                    });
                }
            }

            return new PrefabRenderData
            {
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

            for (int c = 0; c < _chunks.Count; c++)
            {
                Chunk chunk = _chunks[c];
                if (!GeometryUtility.TestPlanesAABB(_frustumPlanes, chunk.Bounds))
                {
                    continue;
                }

                ChunkBatch[] batches = chunk.Batches;
                for (int b = 0; b < batches.Length; b++)
                {
                    ChunkBatch batch = batches[b];
                    Matrix4x4[] matrices = batch.Matrices;
                    int total = matrices.Length;
                    int offset = 0;

                    while (offset < total)
                    {
                        int drawCount = Mathf.Min(MAX_INSTANCES_PER_DRAW, total - offset);
                        Graphics.RenderMeshInstanced(
                            batch.RenderParams,
                            batch.Mesh,
                            batch.SubMeshIndex,
                            matrices,
                            drawCount,
                            offset);
                        offset += drawCount;
                    }
                }
            }
        }

        public void Clear()
        {
            GrassPatchOffset = null;
            _chunks.Clear();
            TotalInstanceCount = 0;
            PrimaryInstanceCount = 0;
            PropInstanceCount = 0;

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

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using ProjectB.Data;

namespace ProjectB.Arena
{
    /// <summary>
    /// Renders layered perimeter scenery (cliffs, rocks, ancient trees, and mountains) around the arena edges
    /// via chunk-culled GPU Instancing. Zero GC allocations in Update.
    /// </summary>
    public class ArenaBorderRenderer : MonoBehaviour
    {
        private const int MAX_INSTANCES_PER_DRAW = 1023;
        private const float MIN_EDGE_OFFSET = 1.8f;

        [Header("Rendering Settings")]
        [SerializeField] private float _chunkSize = 40f;
        [SerializeField] private bool _castShadows = true;
        [SerializeField] private bool _receiveShadows = true;

        private enum BorderCategory
        {
            Rock,
            Tree,
            Mountain
        }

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

        private class ChunkBuilder
        {
            public bool HasBounds;
            public Bounds Bounds;
            public List<Matrix4x4>[] SlotMatrices;
        }

        private readonly List<Chunk> _chunks = new List<Chunk>();
        private readonly List<Material> _ownedMaterials = new List<Material>();
        private readonly Plane[] _frustumPlanes = new Plane[6];
        private Camera _cachedCamera;

        public int TotalInstanceCount { get; private set; }
        public int RockInstanceCount { get; private set; }
        public int TreeInstanceCount { get; private set; }
        public int MountainInstanceCount { get; private set; }
        public int ChunkCount => _chunks.Count;

        public void Build(ArenaConfig config, System.Random rng)
        {
            Clear();

            if (config == null || config.ArenaSize <= 0f || rng == null || !config.HasBorderPrefabs())
            {
                return;
            }

            var materialCache = new Dictionary<Material, Material>();
            var allPrefabs = new List<PrefabRenderData>();
            var rockIndices = new List<int>();
            var treeIndices = new List<int>();
            var mountainIndices = new List<int>();

            ExtractCategory(config.BorderRockPrefabs, materialCache, allPrefabs, rockIndices);
            ExtractCategory(config.BorderTreePrefabs, materialCache, allPrefabs, treeIndices);
            ExtractCategory(config.BorderMountainPrefabs, materialCache, allPrefabs, mountainIndices);

            if (allPrefabs.Count == 0)
            {
                return;
            }

            int totalPartSlots = 0;
            int[] prefabPartOffsets = new int[allPrefabs.Count];
            var allParts = new List<MeshPart>();
            for (int p = 0; p < allPrefabs.Count; p++)
            {
                prefabPartOffsets[p] = totalPartSlots;
                totalPartSlots += allPrefabs[p].Parts.Length;
                allParts.AddRange(allPrefabs[p].Parts);
            }

            float chunkSize = Mathf.Max(10f, _chunkSize);
            float halfSize = config.ArenaSize * 0.5f;
            var chunkBuilders = new Dictionary<long, ChunkBuilder>();

            int rockCount = 0;
            int treeCount = 0;
            int mountainCount = 0;

            float RandRange(float min, float max) => min + (float)rng.NextDouble() * (max - min);

            bool TryResolveCategory(BorderCategory preferred, out BorderCategory resolved, out List<int> list)
            {
                switch (preferred)
                {
                    case BorderCategory.Rock when rockIndices.Count > 0:
                        resolved = BorderCategory.Rock;
                        list = rockIndices;
                        return true;
                    case BorderCategory.Tree when treeIndices.Count > 0:
                        resolved = BorderCategory.Tree;
                        list = treeIndices;
                        return true;
                    case BorderCategory.Mountain when mountainIndices.Count > 0:
                        resolved = BorderCategory.Mountain;
                        list = mountainIndices;
                        return true;
                }

                if (rockIndices.Count > 0)
                {
                    resolved = BorderCategory.Rock;
                    list = rockIndices;
                    return true;
                }
                if (treeIndices.Count > 0)
                {
                    resolved = BorderCategory.Tree;
                    list = treeIndices;
                    return true;
                }
                if (mountainIndices.Count > 0)
                {
                    resolved = BorderCategory.Mountain;
                    list = mountainIndices;
                    return true;
                }

                resolved = preferred;
                list = null;
                return false;
            }

            void AddInstance(BorderCategory preferredCategory, int preferredSlotHint, float x, float z, float yawDeg, Vector3 scale)
            {
                // Clamp center strictly outside the playable arena.
                if (Mathf.Abs(x) < halfSize + MIN_EDGE_OFFSET && Mathf.Abs(z) < halfSize + MIN_EDGE_OFFSET)
                {
                    if (Mathf.Abs(x) >= Mathf.Abs(z))
                        x = (x >= 0f ? 1f : -1f) * (halfSize + MIN_EDGE_OFFSET);
                    else
                        z = (z >= 0f ? 1f : -1f) * (halfSize + MIN_EDGE_OFFSET);
                }

                if (!TryResolveCategory(preferredCategory, out BorderCategory actualCategory, out List<int> pool))
                {
                    return;
                }

                int chosenIdx = preferredSlotHint >= 0 && preferredSlotHint < pool.Count
                    ? pool[preferredSlotHint]
                    : pool[rng.Next(0, pool.Count)];

                PrefabRenderData pData = allPrefabs[chosenIdx];
                Vector3 pos = new Vector3(x, 0f, z);
                Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
                Vector3 finalScale = Vector3.Scale(pData.RootScale, scale);
                Matrix4x4 instanceMatrix = Matrix4x4.TRS(pos, rot, finalScale);

                int cx = Mathf.FloorToInt(x / chunkSize);
                int cz = Mathf.FloorToInt(z / chunkSize);
                long key = ((long)cx << 32) | (uint)cz;

                if (!chunkBuilders.TryGetValue(key, out ChunkBuilder builder))
                {
                    builder = new ChunkBuilder
                    {
                        SlotMatrices = new List<Matrix4x4>[totalPartSlots]
                    };
                    chunkBuilders[key] = builder;
                }

                int partOffset = prefabPartOffsets[chosenIdx];
                for (int partIdx = 0; partIdx < pData.Parts.Length; partIdx++)
                {
                    int globalSlot = partOffset + partIdx;
                    var list = builder.SlotMatrices[globalSlot];
                    if (list == null)
                    {
                        list = new List<Matrix4x4>(16);
                        builder.SlotMatrices[globalSlot] = list;
                    }

                    Matrix4x4 worldMatrix = instanceMatrix * pData.Parts[partIdx].LocalToPrefab;
                    list.Add(worldMatrix);

                    Bounds partWorldBounds = TransformBounds(worldMatrix, pData.Parts[partIdx].LocalBounds);
                    if (!builder.HasBounds)
                    {
                        builder.HasBounds = true;
                        builder.Bounds = partWorldBounds;
                    }
                    else
                    {
                        builder.Bounds.Encapsulate(partWorldBounds);
                    }
                }

                switch (actualCategory)
                {
                    case BorderCategory.Rock:
                        rockCount++;
                        break;
                    case BorderCategory.Tree:
                        treeCount++;
                        break;
                    case BorderCategory.Mountain:
                        mountainCount++;
                        break;
                }
            }

            void WalkPerimeterRing(float nominalDepth, float spacing, System.Action<float, float, float> onSample)
            {
                float r = halfSize + nominalDepth;
                float step = Mathf.Max(1f, spacing);
                int count = Mathf.Max(2, Mathf.RoundToInt((r * 2f) / step));
                float actualStep = (r * 2f) / count;

                // North (+Z) and South (-Z) including corners
                for (int i = 0; i <= count; i++)
                {
                    float x = -r + i * actualStep;
                    onSample(x, r, 0f);
                    onSample(x, -r, 180f);
                }

                // West (-X) and East (+X) between corners
                for (int i = 1; i < count; i++)
                {
                    float z = -r + i * actualStep;
                    onSample(-r, z, 90f);
                    onSample(r, z, 270f);
                }
            }

            bool IsSouthFacingBand(float x, float z, float xLimitOffset)
            {
                return z < -halfSize && Mathf.Abs(x) <= halfSize + xLimitOffset;
            }

            // Ring 1: Inner Edge Barrier (rocks + occasional trees hugging the playable boundary)
            WalkPerimeterRing(2.5f, config.BorderInnerSpacing, (bx, bz, edgeYaw) =>
            {
                Vector2 outward = ComputeOutwardNormal(bx, bz);
                float radialJitter = RandRange(-0.5f, 0.5f);
                float tangentJitter = RandRange(-0.85f, 0.85f);
                float x = bx + outward.x * radialJitter - outward.y * tangentJitter;
                float z = bz + outward.y * radialJitter + outward.x * tangentJitter;

                bool south = IsSouthFacingBand(x, z, 6f);
                double roll = rng.NextDouble();
                if (south)
                {
                    if (roll < 0.90)
                    {
                        // Prefer lower rock cluster (slot 1 when 2 rock prefabs exist) on south edge.
                        int hint = rockIndices.Count > 1 && rng.NextDouble() < 0.72 ? 1 : -1;
                        float s = RandRange(0.85f, 1.05f);
                        float flip = rng.NextDouble() < 0.5 ? 180f : 0f;
                        AddInstance(BorderCategory.Rock, hint, x, z, edgeYaw + flip + RandRange(-25f, 25f), new Vector3(s, s * 0.85f, s));
                    }
                    else
                    {
                        float s = RandRange(0.72f, 0.85f);
                        AddInstance(BorderCategory.Tree, -1, x, z, RandRange(0f, 360f), new Vector3(s, s, s));
                    }
                }
                else
                {
                    if (roll < 0.75)
                    {
                        float s = RandRange(0.90f, 1.15f);
                        float flip = rng.NextDouble() < 0.5 ? 180f : 0f;
                        AddInstance(BorderCategory.Rock, -1, x, z, edgeYaw + flip + RandRange(-25f, 25f), new Vector3(s, s, s));
                    }
                    else
                    {
                        float s = RandRange(0.85f, 1.10f);
                        AddInstance(BorderCategory.Tree, -1, x, z, RandRange(0f, 360f), new Vector3(s, s, s));
                    }
                }
            });

            // Ring 2: Dense Inner Treeline
            WalkPerimeterRing(6.2f, config.BorderTreeSpacing, (bx, bz, edgeYaw) =>
            {
                Vector2 outward = ComputeOutwardNormal(bx, bz);
                float radialJitter = RandRange(-1.4f, 1.4f);
                float tangentJitter = RandRange(-1.6f, 1.6f);
                float x = bx + outward.x * radialJitter - outward.y * tangentJitter;
                float z = bz + outward.y * radialJitter + outward.x * tangentJitter;

                bool south = IsSouthFacingBand(x, z, 10f);
                if (rng.NextDouble() < 0.85)
                {
                    float s = south ? RandRange(0.72f, 0.90f) : RandRange(0.90f, 1.25f);
                    AddInstance(BorderCategory.Tree, -1, x, z, RandRange(0f, 360f), new Vector3(s, s, s));
                }
                else
                {
                    float s = south ? RandRange(0.80f, 1.00f) : RandRange(0.95f, 1.25f);
                    float flip = rng.NextDouble() < 0.5 ? 180f : 0f;
                    AddInstance(BorderCategory.Rock, -1, x, z, edgeYaw + flip + RandRange(-30f, 30f), new Vector3(s, s, s));
                }
            });

            // Ring 3: Foothill Forest & Crag Transition
            WalkPerimeterRing(10.5f, config.BorderTreeSpacing * 1.15f, (bx, bz, edgeYaw) =>
            {
                Vector2 outward = ComputeOutwardNormal(bx, bz);
                float radialJitter = RandRange(-1.8f, 1.8f);
                float tangentJitter = RandRange(-2.0f, 2.0f);
                float x = bx + outward.x * radialJitter - outward.y * tangentJitter;
                float z = bz + outward.y * radialJitter + outward.x * tangentJitter;

                bool south = IsSouthFacingBand(x, z, 15f);
                float yScaleMult = south ? 0.65f : 1.0f;
                double roll = rng.NextDouble();
                if (roll < 0.70)
                {
                    float s = RandRange(0.92f, 1.25f);
                    AddInstance(BorderCategory.Tree, -1, x, z, RandRange(0f, 360f), new Vector3(s, s * yScaleMult, s));
                }
                else if (roll < 0.90)
                {
                    float s = RandRange(0.95f, 1.30f);
                    float flip = rng.NextDouble() < 0.5 ? 180f : 0f;
                    AddInstance(BorderCategory.Rock, 0, x, z, edgeYaw + flip + RandRange(-30f, 30f), new Vector3(s, s * yScaleMult, s));
                }
                else
                {
                    float s = RandRange(0.72f, 0.92f);
                    float flip = rng.NextDouble() < 0.5 ? 180f : 0f;
                    AddInstance(BorderCategory.Mountain, -1, x, z, edgeYaw + flip + RandRange(-35f, 35f), new Vector3(s, s * yScaleMult, s));
                }
            });

            // Foothill Filler Trees (nestled among mountain bases)
            WalkPerimeterRing(13.0f, 8.5f, (bx, bz, _) =>
            {
                if (rng.NextDouble() > 0.40) return;

                Vector2 outward = ComputeOutwardNormal(bx, bz);
                float radialJitter = RandRange(-1.8f, 1.8f);
                float tangentJitter = RandRange(-2.2f, 2.2f);
                float x = bx + outward.x * radialJitter - outward.y * tangentJitter;
                float z = bz + outward.y * radialJitter + outward.x * tangentJitter;

                bool south = IsSouthFacingBand(x, z, 18f);
                float s = south ? RandRange(0.70f, 0.85f) : RandRange(0.85f, 1.15f);
                AddInstance(BorderCategory.Tree, -1, x, z, RandRange(0f, 360f), new Vector3(s, s, s));
            });

            // Ring 4: Main Mountain Range (visible in 16:9 landscape and 9:16 portrait)
            WalkPerimeterRing(15.5f, config.BorderMountainSpacing, (bx, bz, edgeYaw) =>
            {
                Vector2 outward = ComputeOutwardNormal(bx, bz);
                float radialJitter = RandRange(-2.2f, 2.2f);
                float tangentJitter = RandRange(-3.0f, 3.0f);
                float x = bx + outward.x * radialJitter - outward.y * tangentJitter;
                float z = bz + outward.y * radialJitter + outward.x * tangentJitter;

                bool southFoothill = z < -halfSize - 8f && Mathf.Abs(x) <= halfSize + 20f;
                float sxz = RandRange(0.90f, 1.28f);
                float sy = RandRange(0.88f, 1.28f) * (southFoothill ? 0.45f : 1.0f);
                float flip = rng.NextDouble() < 0.5 ? 180f : 0f;
                AddInstance(BorderCategory.Mountain, -1, x, z, edgeYaw + flip + RandRange(-35f, 35f), new Vector3(sxz, sy, sxz));
            });

            // Ring 5: Outer Alpine Backdrop (North, East, West, and corners; skip deep South)
            WalkPerimeterRing(26.5f, config.BorderMountainSpacing * 1.15f, (bx, bz, edgeYaw) =>
            {
                if (bz < -halfSize - 16f) return;

                Vector2 outward = ComputeOutwardNormal(bx, bz);
                float radialJitter = RandRange(-3.2f, 3.2f);
                float tangentJitter = RandRange(-3.8f, 3.8f);
                float x = bx + outward.x * radialJitter - outward.y * tangentJitter;
                float z = bz + outward.y * radialJitter + outward.x * tangentJitter;

                if (z < -halfSize - 16f) return;

                float sxz = RandRange(1.10f, 1.48f);
                float sy = RandRange(1.05f, 1.45f);
                float flip = rng.NextDouble() < 0.5 ? 180f : 0f;
                AddInstance(BorderCategory.Mountain, -1, x, z, edgeYaw + flip + RandRange(-35f, 35f), new Vector3(sxz, sy, sxz));
            });

            // Ring 6: Far Ultrawide Backdrop (prevents void in 21:9 ultrawide and 9:21 tall portrait)
            WalkPerimeterRing(37.5f, config.BorderMountainSpacing * 1.3f, (bx, bz, edgeYaw) =>
            {
                if (bz < -halfSize - 16f) return;

                Vector2 outward = ComputeOutwardNormal(bx, bz);
                float radialJitter = RandRange(-3.5f, 3.5f);
                float tangentJitter = RandRange(-4.2f, 4.2f);
                float x = bx + outward.x * radialJitter - outward.y * tangentJitter;
                float z = bz + outward.y * radialJitter + outward.x * tangentJitter;

                if (z < -halfSize - 16f) return;

                float sxz = RandRange(1.20f, 1.60f);
                float sy = RandRange(1.15f, 1.55f);
                float flip = rng.NextDouble() < 0.5 ? 180f : 0f;
                AddInstance(BorderCategory.Mountain, -1, x, z, edgeYaw + flip + RandRange(-35f, 35f), new Vector3(sxz, sy, sxz));
            });

            int layer = gameObject.layer;
            ShadowCastingMode shadowMode = _castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;

            foreach (ChunkBuilder builder in chunkBuilders.Values)
            {
                if (!builder.HasBounds) continue;

                var chunkBatches = new List<ChunkBatch>(totalPartSlots);
                for (int slot = 0; slot < totalPartSlots; slot++)
                {
                    var list = builder.SlotMatrices[slot];
                    if (list == null || list.Count == 0) continue;

                    MeshPart part = allParts[slot];
                    var renderParams = new RenderParams(part.Material)
                    {
                        layer = layer,
                        shadowCastingMode = shadowMode,
                        receiveShadows = _receiveShadows,
                        worldBounds = builder.Bounds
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
                        Bounds = builder.Bounds,
                        Batches = chunkBatches.ToArray()
                    });
                }
            }

            RockInstanceCount = rockCount;
            TreeInstanceCount = treeCount;
            MountainInstanceCount = mountainCount;
            TotalInstanceCount = rockCount + treeCount + mountainCount;
        }

        private void Update()
        {
            if (_chunks.Count == 0) return;

            if (_cachedCamera == null || !_cachedCamera.isActiveAndEnabled)
            {
                _cachedCamera = Camera.main;
                if (_cachedCamera == null) return;
            }

            Render(_cachedCamera);
        }

        public void Render(Camera cam)
        {
            if (cam == null || _chunks.Count == 0) return;

            GeometryUtility.CalculateFrustumPlanes(cam, _frustumPlanes);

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
            _chunks.Clear();
            TotalInstanceCount = 0;
            RockInstanceCount = 0;
            TreeInstanceCount = 0;
            MountainInstanceCount = 0;

            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null)
                {
                    if (Application.isPlaying)
                        Destroy(_ownedMaterials[i]);
                    else
                        DestroyImmediate(_ownedMaterials[i]);
                }
            }
            _ownedMaterials.Clear();
        }

        private void OnDestroy()
        {
            Clear();
        }

        private void ExtractCategory(
            GameObject[] prefabs,
            Dictionary<Material, Material> materialCache,
            List<PrefabRenderData> allPrefabs,
            List<int> categoryIndices)
        {
            if (prefabs == null) return;

            for (int i = 0; i < prefabs.Length; i++)
            {
                GameObject prefab = prefabs[i];
                if (prefab == null) continue;

                PrefabRenderData data = ExtractPrefabData(prefab, materialCache);
                if (data != null && data.Parts.Length > 0)
                {
                    categoryIndices.Add(allPrefabs.Count);
                    allPrefabs.Add(data);
                }
            }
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

        private static Vector2 ComputeOutwardNormal(float x, float z)
        {
            float ax = Mathf.Abs(x);
            float az = Mathf.Abs(z);
            if (ax > az)
                return new Vector2(x >= 0f ? 1f : -1f, 0f);
            if (az > ax)
                return new Vector2(0f, z >= 0f ? 1f : -1f);
            return new Vector2(x >= 0f ? 1f : -1f, z >= 0f ? 1f : -1f).normalized;
        }

        private static Bounds TransformBounds(Matrix4x4 m, Bounds localBounds)
        {
            Vector3 center = m.MultiplyPoint3x4(localBounds.center);
            Vector3 e = localBounds.extents;
            Vector3 ext = new Vector3(
                Mathf.Abs(m.m00) * e.x + Mathf.Abs(m.m01) * e.y + Mathf.Abs(m.m02) * e.z,
                Mathf.Abs(m.m10) * e.x + Mathf.Abs(m.m11) * e.y + Mathf.Abs(m.m12) * e.z,
                Mathf.Abs(m.m20) * e.x + Mathf.Abs(m.m21) * e.y + Mathf.Abs(m.m22) * e.z);
            return new Bounds(center, ext * 2f);
        }
    }
}

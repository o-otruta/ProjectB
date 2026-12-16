using System.Collections.Generic;
using UnityEngine;
using Unity.Profiling;
using UnityEngine.Pool;
using VContainer;
using ProjectB.Data;

namespace ProjectB.LevelUp
{
    public class XpManager : MonoBehaviour
    {
        private static readonly ProfilerMarker DropMarker = new("EnemyDeath.XpDrop");
        [SerializeField] private GameObject xpCrystalPrefab;
        private PickupConfig pickupConfig;
        private Transform heroTarget;
        private HeroExperience heroExperience;

        private IObjectPool<XpCrystal> xpPool;
        private Transform poolContainer;
        private Material fallbackMaterial;
        private int pickupsLayer;
        private PickupInstancer instancer;
        private readonly Plane[] frustumPlanes = new Plane[6];
        private Camera cachedCamera;

        private readonly List<XpCrystal> activeCrystals = new List<XpCrystal>(320);
        private readonly List<XpCrystal> magnetizeBuffer = new List<XpCrystal>(256);

        public int ActiveCount => activeCrystals.Count;
        public int MaxActiveCrystals => pickupConfig != null && pickupConfig.maxActiveXpCrystals > 0
            ? pickupConfig.maxActiveXpCrystals
            : PickupConfig.DEFAULT_MAX_ACTIVE_XP_CRYSTALS;
        public IReadOnlyCollection<XpCrystal> ActiveCrystals => activeCrystals;

        public void SetConfig(PickupConfig config)
        {
            pickupConfig = config;
        }

        [Inject]
        public void Construct(ProjectB.Player.HeroHealth heroHealth, HeroExperience heroExperience, PickupConfig pickupConfig = null)
        {
            if (heroHealth != null)
            {
                heroTarget = heroHealth.transform;
            }
            this.heroExperience = heroExperience;
            if (pickupConfig != null) this.pickupConfig = pickupConfig;
        }

        private void Start()
        {
            EnsureInitialized();
        }

        public void EnsureInitialized()
        {
            if (xpPool != null) return;

            pickupsLayer = LayerMask.NameToLayer("Pickups");
            poolContainer = new GameObject("XpCrystalContainer").transform;
            
            // Safely get the default material by creating a temporary primitive, to avoid Shader.Find crashing in URP/mobile
            GameObject tempPrimitive = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fallbackMaterial = new Material(tempPrimitive.GetComponent<Renderer>().sharedMaterial);
            fallbackMaterial.color = Color.green;
            fallbackMaterial.enableInstancing = true;
            if (Application.isPlaying) Destroy(tempPrimitive);
            else DestroyImmediate(tempPrimitive);
            // Play mode only: edit-mode tests and tools keep ordinary renderers on the crystals.
            if (Application.isPlaying) instancer = PickupInstancer.FromPrefab(xpCrystalPrefab);

            xpPool = new ObjectPool<XpCrystal>(
                createFunc: () => {
                    GameObject go;
                    if (xpCrystalPrefab != null) {
                        go = Instantiate(xpCrystalPrefab, poolContainer);
                        if (instancer != null) PickupInstancer.TakeOver(go);
                    } else {
                        // Fallback: green diamond (cube rotated)
                        go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        go.transform.SetParent(poolContainer);
                        go.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
                        
                        // Поворот чтобы выглядело как ромб
                        go.transform.rotation = Quaternion.Euler(45f, 45f, 0f);
                        
                        go.GetComponent<Renderer>().sharedMaterial = fallbackMaterial;
                        var col = go.GetComponent<Collider>();
                        col.isTrigger = true;
                    }
                    
                    XpCrystal crystal = go.GetComponent<XpCrystal>();
                    if (crystal == null) crystal = go.AddComponent<XpCrystal>();
                    
                    // Назначаем правильный слой для оптимизации матрицы коллизий
                    if (pickupsLayer != -1) go.layer = pickupsLayer;
                    
                    return crystal;
                },
                actionOnGet: c =>
                {
                    if (c != null)
                    {
                        c.gameObject.SetActive(true);
                        TrackActive(c);
                    }
                },
                actionOnRelease: c =>
                {
                    if (c != null)
                    {
                        UntrackActive(c);
                        c.gameObject.SetActive(false);
                    }
                },
                actionOnDestroy: c =>
                {
                    if (c != null)
                    {
                        UntrackActive(c);
                        if (Application.isPlaying) Destroy(c.gameObject);
                        else DestroyImmediate(c.gameObject);
                    }
                },
                collectionCheck: false,
                defaultCapacity: 100,
                maxSize: 1000
            );
        }

        public void PrewarmPool(int count = 64)
        {
            EnsureInitialized();
            if (xpPool == null || count <= 0) return;

            magnetizeBuffer.Clear();
            for (int i = 0; i < count; i++)
            {
                var c = xpPool.Get();
                if (c != null) magnetizeBuffer.Add(c);
            }
            for (int i = 0; i < magnetizeBuffer.Count; i++)
            {
                xpPool.Release(magnetizeBuffer[i]);
            }
            magnetizeBuffer.Clear();
        }

        public void SpawnXp(Vector3 position, int amount)
        {
            using var sample = DropMarker.Auto();
            if (heroTarget == null || xpPool == null) return;

            position.y = 0.25f;

            // At the cap the drop still lands where the enemy died: the crystal left farthest from the hero folds into
            // its neighbour to free a slot. Merging the drop itself into the crystal nearest the death spot sent the XP
            // of a fight across the arena once the hero had swept the area clean (author 16.12.2026: "XP stops dropping").
            if (activeCrystals.Count >= MaxActiveCrystals && !TryFoldFarthestCrystal()
                && TryMergeIntoNearestCrystal(position, amount))
            {
                return;
            }
            
            XpCrystal crystal = xpPool.Get();
            if (crystal == null) return;
            TrackActive(crystal);
            
            // Немного приподнимаем кристалл над землей
            crystal.transform.position = position;
            crystal.CachedPosition = position;
            
            crystal.Initialize(heroTarget, amount, xpPool, heroExperience);
        }

        private void TrackActive(XpCrystal c)
        {
            if (c.ActiveListIndex >= 0) return;
            c.ActiveListIndex = activeCrystals.Count;
            activeCrystals.Add(c);
        }

        private void UntrackActive(XpCrystal c)
        {
            int idx = c.ActiveListIndex;
            if (idx < 0 || idx >= activeCrystals.Count) return;
            int lastIdx = activeCrystals.Count - 1;
            if (idx != lastIdx)
            {
                XpCrystal last = activeCrystals[lastIdx];
                activeCrystals[idx] = last;
                if (last != null) last.ActiveListIndex = idx;
            }
            activeCrystals.RemoveAt(lastIdx);
            c.ActiveListIndex = -1;
        }

        /// <summary>
        /// Frees one slot under the cap: the grounded crystal farthest from the hero hands its XP to the nearest other
        /// grounded crystal and goes back to the pool, so no XP is lost and it stays where the hero left it. False when
        /// fewer than two crystals lie on the ground (the rest are already flying to the hero).
        /// </summary>
        private bool TryFoldFarthestCrystal()
        {
            if (heroTarget == null || xpPool == null) return false;

            Vector3 hero = heroTarget.position;
            XpCrystal farthest = null;
            float farthestDistSq = -1f;
            int count = activeCrystals.Count;
            for (int i = 0; i < count; i++)
            {
                XpCrystal crystal = activeCrystals[i];
                if (crystal == null || crystal.IsMagnetized) continue;
                Vector3 pos = crystal.CachedPosition;
                float dx = pos.x - hero.x;
                float dz = pos.z - hero.z;
                float distSq = dx * dx + dz * dz;
                if (distSq > farthestDistSq)
                {
                    farthestDistSq = distSq;
                    farthest = crystal;
                }
            }
            if (farthest == null) return false;

            XpCrystal neighbour = null;
            float neighbourDistSq = float.MaxValue;
            Vector3 from = farthest.CachedPosition;
            for (int i = 0; i < count; i++)
            {
                XpCrystal crystal = activeCrystals[i];
                if (crystal == null || crystal == farthest || crystal.IsMagnetized) continue;
                Vector3 pos = crystal.CachedPosition;
                float dx = pos.x - from.x;
                float dz = pos.z - from.z;
                float distSq = dx * dx + dz * dz;
                if (distSq < neighbourDistSq)
                {
                    neighbourDistSq = distSq;
                    neighbour = crystal;
                }
            }
            if (neighbour == null) return false;

            if (farthest.XpAmount > 0)
            {
                int merges = neighbour.MergeCount + farthest.MergeCount + 1;
                float scaleMult = pickupConfig != null
                    ? pickupConfig.EvaluateMergedScaleMultiplier(merges)
                    : PickupConfig.EvaluateDefaultMergedScaleMultiplier(merges);
                neighbour.AddMergedAmount(farthest.XpAmount, scaleMult, farthest.MergeCount + 1);
            }
            xpPool.Release(farthest);
            return true;
        }

        private bool TryMergeIntoNearestCrystal(Vector3 position, int amount)
        {
            XpCrystal nearestGrounded = null;
            float nearestGroundedDistSq = float.MaxValue;
            XpCrystal nearestAny = null;
            float nearestAnyDistSq = float.MaxValue;

            int count = activeCrystals.Count;
            for (int i = 0; i < count; i++)
            {
                XpCrystal crystal = activeCrystals[i];
                if (crystal == null) continue;

                Vector3 pos = crystal.CachedPosition;
                float dx = pos.x - position.x;
                float dz = pos.z - position.z;
                float distSq = dx * dx + dz * dz;

                if (!crystal.IsMagnetized && distSq < nearestGroundedDistSq)
                {
                    nearestGroundedDistSq = distSq;
                    nearestGrounded = crystal;
                }

                if (distSq < nearestAnyDistSq)
                {
                    nearestAnyDistSq = distSq;
                    nearestAny = crystal;
                }
            }

            XpCrystal target = nearestGrounded != null ? nearestGrounded : nearestAny;
            if (target == null) return false;

            if (amount > 0)
            {
                float scaleMult = pickupConfig != null
                    ? pickupConfig.EvaluateMergedScaleMultiplier(target.MergeCount + 1)
                    : PickupConfig.EvaluateDefaultMergedScaleMultiplier(target.MergeCount + 1);
                target.AddMergedAmount(amount, scaleMult);
            }
            return true;
        }

        public int MagnetizeAll(float speed = 28f)
        {
            if (activeCrystals.Count == 0) return 0;

            magnetizeBuffer.Clear();
            foreach (var crystal in activeCrystals)
            {
                magnetizeBuffer.Add(crystal);
            }

            int magnetized = 0;
            for (int i = 0; i < magnetizeBuffer.Count; i++)
            {
                var crystal = magnetizeBuffer[i];
                if (crystal == null || !crystal.gameObject.activeInHierarchy)
                {
                    if (crystal != null) UntrackActive(crystal);
                    continue;
                }

                crystal.Magnetize(speed);
                magnetized++;
            }

            magnetizeBuffer.Clear();
            return magnetized;
        }

        /// <summary>22.1e victory: every crystal on the arena flies to the hero without giving XP (the run is over).</summary>
        public int MagnetizeAllWithoutReward(float speed)
        {
            if (activeCrystals.Count == 0) return 0;

            magnetizeBuffer.Clear();
            for (int i = 0; i < activeCrystals.Count; i++)
            {
                if (activeCrystals[i] != null) magnetizeBuffer.Add(activeCrystals[i]);
            }

            int pulled = 0;
            for (int i = 0; i < magnetizeBuffer.Count; i++)
            {
                XpCrystal crystal = magnetizeBuffer[i];
                if (!crystal.gameObject.activeInHierarchy)
                {
                    UntrackActive(crystal);
                    continue;
                }
                crystal.MagnetizeWithoutReward(speed);
                pulled++;
            }
            magnetizeBuffer.Clear();
            return pulled;
        }

        /// <summary>Returns all active XP crystals to the pool without awarding XP (used on Attract soft reset).</summary>
        public void ClearAllActive()
        {
            if (activeCrystals.Count == 0) return;

            magnetizeBuffer.Clear();
            for (int i = 0; i < activeCrystals.Count; i++)
            {
                if (activeCrystals[i] != null) magnetizeBuffer.Add(activeCrystals[i]);
            }

            for (int i = 0; i < magnetizeBuffer.Count; i++)
            {
                var crystal = magnetizeBuffer[i];
                UntrackActive(crystal);
                if (crystal != null && xpPool != null && crystal.gameObject.activeInHierarchy)
                {
                    xpPool.Release(crystal);
                }
            }
            magnetizeBuffer.Clear();
        }

        /// <summary>
        /// Draws the active crystals instanced from their cached positions and merge sizes (PickupInstancer): their
        /// renderers are off, a dense fight would otherwise cull and draw a few hundred of them one by one.
        /// </summary>
        private void LateUpdate()
        {
            if (instancer == null || activeCrystals.Count == 0) return;
            if (cachedCamera == null || !cachedCamera.isActiveAndEnabled)
            {
                cachedCamera = Camera.main;
                if (cachedCamera == null) return;
            }
            GeometryUtility.CalculateFrustumPlanes(cachedCamera, frustumPlanes);
            instancer.Begin(frustumPlanes);
            for (int i = 0; i < activeCrystals.Count; i++)
            {
                XpCrystal pickup = activeCrystals[i];
                if (pickup != null) instancer.Add(pickup.CachedPosition, pickup.SizeMultiplier);
            }
            instancer.Submit();
        }

        private void OnDestroy()
        {
            instancer?.Dispose();
            instancer = null;
            if (poolContainer != null)
            {
                if (Application.isPlaying) Destroy(poolContainer.gameObject);
                else DestroyImmediate(poolContainer.gameObject);
                poolContainer = null;
            }
            if (fallbackMaterial != null)
            {
                if (Application.isPlaying) Destroy(fallbackMaterial);
                else DestroyImmediate(fallbackMaterial);
                fallbackMaterial = null;
            }
        }
    }
}

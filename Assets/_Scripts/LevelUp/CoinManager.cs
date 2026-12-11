using System.Collections.Generic;
using UnityEngine;
using Unity.Profiling;
using UnityEngine.Pool;
using VContainer;
using ProjectB.Data;

namespace ProjectB.LevelUp
{
    public class CoinManager : MonoBehaviour
    {
        private static readonly ProfilerMarker DropMarker = new("EnemyDeath.CoinDrop");
        [SerializeField] private GameObject coinPrefab;
        private PickupConfig pickupConfig;
        private Transform heroTarget;
        private ProjectB.Player.HeroEconomy heroEconomy;

        private IObjectPool<CoinPickup> coinPool;
        private Transform poolContainer;
        private Material fallbackMaterial;
        private int pickupsLayer;
        private PickupInstancer instancer;
        private readonly Plane[] frustumPlanes = new Plane[6];
        private Camera cachedCamera;

        private readonly List<CoinPickup> activeCoins = new List<CoinPickup>(320);
        private readonly List<CoinPickup> magnetizeBuffer = new List<CoinPickup>(256);

        public int ActiveCount => activeCoins.Count;
        public int MaxActiveCoins => pickupConfig != null && pickupConfig.maxActiveCoins > 0
            ? pickupConfig.maxActiveCoins
            : PickupConfig.DEFAULT_MAX_ACTIVE_COINS;
        public IReadOnlyCollection<CoinPickup> ActiveCoins => activeCoins;

        public void SetConfig(PickupConfig config)
        {
            pickupConfig = config;
        }

        [Inject]
        public void Construct(ProjectB.Player.HeroHealth heroHealth, ProjectB.Player.HeroEconomy heroEconomy, PickupConfig pickupConfig = null)
        {
            if (heroHealth != null)
            {
                heroTarget = heroHealth.transform;
            }
            this.heroEconomy = heroEconomy;
            if (pickupConfig != null) this.pickupConfig = pickupConfig;
        }

        private void Start()
        {
            EnsureInitialized();
        }

        public void EnsureInitialized()
        {
            if (coinPool != null) return;

            pickupsLayer = LayerMask.NameToLayer("Pickups");
            poolContainer = new GameObject("CoinContainer").transform;
            
            GameObject tempPrimitive = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            fallbackMaterial = new Material(tempPrimitive.GetComponent<Renderer>().sharedMaterial);
            fallbackMaterial.color = Color.yellow;
            fallbackMaterial.enableInstancing = true;
            if (Application.isPlaying) Destroy(tempPrimitive);
            else DestroyImmediate(tempPrimitive);
            // Play mode only: edit-mode tests and tools keep ordinary renderers on the coins.
            if (Application.isPlaying) instancer = PickupInstancer.FromPrefab(coinPrefab);

            coinPool = new ObjectPool<CoinPickup>(
                createFunc: () => {
                    GameObject go;
                    if (coinPrefab != null) {
                        go = Instantiate(coinPrefab, poolContainer);
                        if (instancer != null) PickupInstancer.TakeOver(go);
                    } else {
                        // Fallback: yellow sphere
                        go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        go.transform.SetParent(poolContainer);
                        go.transform.localScale = new Vector3(0.3f, 0.3f, 0.3f);
                        
                        go.GetComponent<Renderer>().sharedMaterial = fallbackMaterial;
                        var col = go.GetComponent<Collider>();
                        col.isTrigger = true;
                    }
                    
                    CoinPickup pickup = go.GetComponent<CoinPickup>();
                    if (pickup == null) pickup = go.AddComponent<CoinPickup>();
                    
                    if (pickupsLayer != -1) go.layer = pickupsLayer;
                    
                    return pickup;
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
            if (coinPool == null || count <= 0) return;

            magnetizeBuffer.Clear();
            for (int i = 0; i < count; i++)
            {
                var c = coinPool.Get();
                if (c != null) magnetizeBuffer.Add(c);
            }
            for (int i = 0; i < magnetizeBuffer.Count; i++)
            {
                coinPool.Release(magnetizeBuffer[i]);
            }
            magnetizeBuffer.Clear();
        }

        public void SpawnCoin(Vector3 position, int amount)
        {
            using var sample = DropMarker.Auto();
            if (heroTarget == null || coinPool == null) return;

            position.y = 0.25f;

            if (activeCoins.Count >= MaxActiveCoins && TryMergeIntoNearestCoin(position, amount))
            {
                return;
            }
            
            CoinPickup pickup = coinPool.Get();
            if (pickup == null) return;
            TrackActive(pickup);
            
            pickup.transform.position = position;
            pickup.CachedPosition = position;
            
            pickup.Initialize(heroTarget, amount, coinPool, heroEconomy);
        }

        private void TrackActive(CoinPickup c)
        {
            if (c.ActiveListIndex >= 0) return;
            c.ActiveListIndex = activeCoins.Count;
            activeCoins.Add(c);
        }

        private void UntrackActive(CoinPickup c)
        {
            int idx = c.ActiveListIndex;
            if (idx < 0 || idx >= activeCoins.Count) return;
            int lastIdx = activeCoins.Count - 1;
            if (idx != lastIdx)
            {
                CoinPickup last = activeCoins[lastIdx];
                activeCoins[idx] = last;
                if (last != null) last.ActiveListIndex = idx;
            }
            activeCoins.RemoveAt(lastIdx);
            c.ActiveListIndex = -1;
        }

        private bool TryMergeIntoNearestCoin(Vector3 position, int amount)
        {
            CoinPickup nearestGrounded = null;
            float nearestGroundedDistSq = float.MaxValue;
            CoinPickup nearestAny = null;
            float nearestAnyDistSq = float.MaxValue;

            int count = activeCoins.Count;
            for (int i = 0; i < count; i++)
            {
                CoinPickup coin = activeCoins[i];
                if (coin == null) continue;

                Vector3 pos = coin.CachedPosition;
                float dx = pos.x - position.x;
                float dz = pos.z - position.z;
                float distSq = dx * dx + dz * dz;

                if (!coin.IsMagnetized && distSq < nearestGroundedDistSq)
                {
                    nearestGroundedDistSq = distSq;
                    nearestGrounded = coin;
                }

                if (distSq < nearestAnyDistSq)
                {
                    nearestAnyDistSq = distSq;
                    nearestAny = coin;
                }
            }

            CoinPickup target = nearestGrounded != null ? nearestGrounded : nearestAny;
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
            if (activeCoins.Count == 0) return 0;

            magnetizeBuffer.Clear();
            foreach (var coin in activeCoins)
            {
                magnetizeBuffer.Add(coin);
            }

            int magnetized = 0;
            for (int i = 0; i < magnetizeBuffer.Count; i++)
            {
                var coin = magnetizeBuffer[i];
                if (coin == null || !coin.gameObject.activeInHierarchy)
                {
                    if (coin != null) UntrackActive(coin);
                    continue;
                }

                coin.Magnetize(speed);
                magnetized++;
            }

            magnetizeBuffer.Clear();
            return magnetized;
        }

        /// <summary>
        /// 22.1e victory: every coin on the arena is credited at once (before the run is saved) and flies to the hero.
        /// Returns the coins credited.
        /// </summary>
        public int AwardAllAndMagnetize(float speed)
        {
            if (activeCoins.Count == 0) return 0;

            magnetizeBuffer.Clear();
            for (int i = 0; i < activeCoins.Count; i++)
            {
                if (activeCoins[i] != null) magnetizeBuffer.Add(activeCoins[i]);
            }

            int credited = 0;
            for (int i = 0; i < magnetizeBuffer.Count; i++)
            {
                CoinPickup coin = magnetizeBuffer[i];
                if (!coin.gameObject.activeInHierarchy)
                {
                    UntrackActive(coin);
                    continue;
                }
                credited += coin.CoinAmount;
                coin.AwardNowAndMagnetize(speed);
            }
            magnetizeBuffer.Clear();
            return credited;
        }

        /// <summary>Returns all active coin pickups to the pool without awarding coins (used on Attract soft reset).</summary>
        public void ClearAllActive()
        {
            if (activeCoins.Count == 0) return;

            magnetizeBuffer.Clear();
            for (int i = 0; i < activeCoins.Count; i++)
            {
                if (activeCoins[i] != null) magnetizeBuffer.Add(activeCoins[i]);
            }

            for (int i = 0; i < magnetizeBuffer.Count; i++)
            {
                var coin = magnetizeBuffer[i];
                UntrackActive(coin);
                if (coin != null && coinPool != null && coin.gameObject.activeInHierarchy)
                {
                    coinPool.Release(coin);
                }
            }
            magnetizeBuffer.Clear();
        }

        /// <summary>
        /// Draws the active coins instanced from their cached positions and merge sizes (PickupInstancer): their
        /// renderers are off, a dense fight would otherwise cull and draw a few hundred of them one by one.
        /// </summary>
        private void LateUpdate()
        {
            if (instancer == null || activeCoins.Count == 0) return;
            if (cachedCamera == null || !cachedCamera.isActiveAndEnabled)
            {
                cachedCamera = Camera.main;
                if (cachedCamera == null) return;
            }
            GeometryUtility.CalculateFrustumPlanes(cachedCamera, frustumPlanes);
            instancer.Begin(frustumPlanes);
            for (int i = 0; i < activeCoins.Count; i++)
            {
                CoinPickup pickup = activeCoins[i];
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

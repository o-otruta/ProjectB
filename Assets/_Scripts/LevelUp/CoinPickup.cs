using UnityEngine;
using UnityEngine.Pool;
using ProjectB.Player;

namespace ProjectB.LevelUp
{
    public class CoinPickup : MonoBehaviour
    {
        private IObjectPool<CoinPickup> pool;
        private Transform heroTarget;
        private HeroEconomy heroEconomy;
        private int coinAmount;
        private float magnetSpeed = 10f;
        private Vector3 baseScale = Vector3.one;
        private bool hasBaseScale;
        private int mergeCount;
        private float sizeMultiplier = 1f;
        
        private bool isMagnetized;
        internal Vector3 CachedPosition;
        internal int ActiveListIndex = -1;

        public int CoinAmount => coinAmount;
        public int MergeCount => mergeCount;
        public bool IsMagnetized => isMagnetized;
        /// <summary>Size relative to the prefab (merged pickups grow); the instanced drawing scales by it.</summary>
        public float SizeMultiplier => sizeMultiplier;
        public float CurrentMagnetSpeed => magnetSpeed;

        public void Initialize(Transform hero, int amount, IObjectPool<CoinPickup> coinPool, HeroEconomy economy = null)
        {
            if (!hasBaseScale)
            {
                baseScale = transform.localScale;
                hasBaseScale = true;
            }
            transform.localScale = baseScale;
            mergeCount = 0;
            sizeMultiplier = 1f;

            heroTarget = hero;
            heroEconomy = economy != null ? economy : (hero != null ? hero.GetComponent<HeroEconomy>() : null);
            coinAmount = amount;
            pool = coinPool;
            isMagnetized = false;
            enabled = false; // Отключаем Update пока монета лежит на земле
        }

        public void AddMergedAmount(int additionalAmount, float scaleMultiplier)
        {
            if (additionalAmount <= 0) return;

            if (!hasBaseScale)
            {
                baseScale = transform.localScale;
                hasBaseScale = true;
            }

            coinAmount += additionalAmount;
            mergeCount++;
            sizeMultiplier = Mathf.Max(1f, scaleMultiplier);
            transform.localScale = baseScale * sizeMultiplier;
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        public void Tick(float deltaTime)
        {
            if (!isMagnetized || deltaTime <= 0f || heroTarget == null) return;

            Vector3 targetPos = heroTarget.position + Vector3.up;
            // Fly towards hero
            Vector3 nextPos = Vector3.MoveTowards(transform.position, targetPos, magnetSpeed * deltaTime);
            transform.position = nextPos;
            CachedPosition = nextPos;
            
            // If reached hero
            if ((transform.position - targetPos).sqrMagnitude < 0.25f)
            {
                Collect();
            }
        }

        public void Magnetize(float speed)
        {
            if (isMagnetized)
            {
                if (speed > magnetSpeed) magnetSpeed = speed;
                return;
            }
            isMagnetized = true;
            magnetSpeed = speed;
            enabled = true;
        }
        
        /// <summary>
        /// 22.1e victory: credits the coins now (they go into the run's save) and only flies to the hero for the look.
        /// </summary>
        public void AwardNowAndMagnetize(float speed)
        {
            if (heroEconomy != null && coinAmount > 0) heroEconomy.AddCoin(coinAmount);
            coinAmount = 0;
            Magnetize(speed);
        }

        private void Collect()
        {
            if (heroEconomy != null && coinAmount > 0)
            {
                heroEconomy.AddCoin(coinAmount);
            }
            
            ReturnToPool();
        }

        private void ReturnToPool()
        {
            if (pool != null)
            {
                pool.Release(this);
            }
            else
            {
                Destroy(gameObject);
            }
        }
    }
}

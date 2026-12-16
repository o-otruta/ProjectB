using UnityEngine;
using UnityEngine.Pool;

namespace ProjectB.LevelUp
{
    public class XpCrystal : MonoBehaviour
    {
        private IObjectPool<XpCrystal> pool;
        private Transform heroTarget;
        private HeroExperience heroExperience;
        private int xpAmount;
        private float magnetSpeed = 10f;
        private Vector3 baseScale = Vector3.one;
        private bool hasBaseScale;
        private int mergeCount;
        private float sizeMultiplier = 1f;
        
        private bool isMagnetized;
        internal Vector3 CachedPosition;
        internal int ActiveListIndex = -1;

        public int XpAmount => xpAmount;
        public int MergeCount => mergeCount;
        public bool IsMagnetized => isMagnetized;
        /// <summary>Size relative to the prefab (merged pickups grow); the instanced drawing scales by it.</summary>
        public float SizeMultiplier => sizeMultiplier;
        public float CurrentMagnetSpeed => magnetSpeed;

        public void Initialize(Transform hero, int amount, IObjectPool<XpCrystal> crystalPool, HeroExperience heroExp = null)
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
            heroExperience = heroExp != null ? heroExp : (hero != null ? hero.GetComponent<HeroExperience>() : null);
            xpAmount = amount;
            pool = crystalPool;
            isMagnetized = false;
            enabled = false; // Отключаем Update пока кристалл лежит на земле
        }

        /// <param name="merges">How many drops the added XP stands for (a folded crystal brings its own merges).</param>
        public void AddMergedAmount(int additionalAmount, float scaleMultiplier, int merges = 1)
        {
            if (additionalAmount <= 0) return;

            if (!hasBaseScale)
            {
                baseScale = transform.localScale;
                hasBaseScale = true;
            }

            xpAmount += additionalAmount;
            mergeCount += Mathf.Max(1, merges);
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
        
        /// <summary>22.1e victory: the crystal flies to the hero for the look; the run is over, so it gives no XP.</summary>
        public void MagnetizeWithoutReward(float speed)
        {
            xpAmount = 0;
            Magnetize(speed);
        }

        private void Collect()
        {
            if (heroExperience != null && xpAmount > 0)
            {
                heroExperience.AddExperience(xpAmount);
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

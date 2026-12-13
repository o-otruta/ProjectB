using System;
using System.Collections.Generic;
using ProjectB.Player;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Pool;

namespace ProjectB.Abilities
{
    internal static class AbilityPool
    {
        internal const string CreateMarkerName = "AbilityPool.CreateInstance";
        internal static readonly ProfilerMarker CreateMarker = new(CreateMarkerName);

        internal static int OverlappingCasts(float lifetime, float cooldown, float minCooldown)
        {
            float shortestInterval = Mathf.Max(minCooldown, cooldown * (1f - HeroRuntimeStats.MAX_COOLDOWN_REDUCTION));
            // A new cast can run in the same frame before the previous cast expires.
            return Mathf.Max(1, Mathf.FloorToInt(lifetime / shortestInterval) + 1);
        }

        internal static void ReserveTargets<T>(List<T> targets, int count, int querySize)
        {
            int needed = Mathf.Min(count, querySize);
            if (targets.Capacity < needed) targets.Capacity = needed;
        }
    }

    /// <summary>Reserves space for every instance, including those still active during a level-up.</summary>
    internal sealed class AbilityPool<T> : IObjectPool<T> where T : Component
    {
        private readonly List<T> available = new();
        private readonly Func<T> factory;
        private int totalCount;

        public AbilityPool(Func<T> factory) => this.factory = factory;

        public int CountInactive => available.Count;

        public void EnsureCapacity(int count)
        {
            if (available.Capacity < count) available.Capacity = count;
            while (totalCount < count)
            {
                T item = Create();
                item.gameObject.SetActive(false);
                available.Add(item);
            }
        }

        private T Create()
        {
            using var sample = AbilityPool.CreateMarker.Auto();
            T item = factory();
            // Ensure Awake runs even when the authored prefab starts inactive.
            item.gameObject.SetActive(true);
            _ = item.transform;
            totalCount++;
            return item;
        }

        public T Get()
        {
            if (available.Count == 0) return Create();

            int last = available.Count - 1;
            T item = available[last];
            available.RemoveAt(last);
            item.gameObject.SetActive(true);
            return item;
        }

        public PooledObject<T> Get(out T value)
        {
            value = Get();
            return new PooledObject<T>(value, this);
        }

        public void Release(T item)
        {
            item.gameObject.SetActive(false);
            available.Add(item);
        }

        public void Clear()
        {
            for (int i = 0; i < available.Count; i++)
            {
                T item = available[i];
                if (item == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(item.gameObject);
                else UnityEngine.Object.DestroyImmediate(item.gameObject);
            }
            totalCount -= available.Count;
            available.Clear();
        }
    }
}

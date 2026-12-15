using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using VContainer;
using VContainer.Unity;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Player;

namespace ProjectB.LevelUp
{
    /// <summary>
    /// Healing hearts: an enemy drops one with <see cref="DropChance"/> (config base + star "Heart Chance"); the hero's
    /// magnet pulls it in and it heals <see cref="PickupConfig.heartHealPercent"/> of max HP (times the Healing star).
    /// While HP is full the magnet leaves hearts on the ground. Summoned minions and the map's boss drop none.
    /// Pooled, capped by <see cref="PickupConfig.maxActiveHearts"/>; real runs only (not the menu background).
    /// </summary>
    public sealed class HeartDropService : IStartable, ITickable, IDisposable
    {
        public const int PREWARM_COUNT = 6;
        private const float DROP_OFFSET = 0.5f;
        private const float SPAWN_HEIGHT = 0.25f;
        private const float COLLECT_DISTANCE_SQ = 0.25f;
        private const float BOB_SPEED = 3.2f;
        private const float BOB_AMPLITUDE = 0.12f;

        private readonly PickupConfig config;
        private readonly GameEventBus eventBus;
        private readonly HeroHealth heroHealth;
        private readonly HeroExperience heroExperience;
        private readonly HeroRuntimeStats runtimeStats;
        private readonly AudioManager audioManager;

        private readonly List<HeartPickup> active = new List<HeartPickup>(32);
        private ObjectPool<HeartPickup> pool;
        private Transform container;

        public int ActiveCount => active.Count;
        public IReadOnlyList<HeartPickup> ActiveHearts => active;

        public float DropChance => Mathf.Clamp01(
            (config != null ? config.heartDropChance : PickupConfig.DEFAULT_HEART_DROP_CHANCE)
            + (runtimeStats != null ? runtimeStats.HeartDropChanceBonus : 0f));

        private float HealPercent => config != null ? config.heartHealPercent : PickupConfig.DEFAULT_HEART_HEAL_PERCENT;
        private int MaxActive => config != null ? Mathf.Max(1, config.maxActiveHearts) : PickupConfig.DEFAULT_MAX_ACTIVE_HEARTS;
        private float MagnetSpeed => config != null ? config.heartMagnetSpeed : 15f;
        private bool WaitAtFullHealth => config == null || config.heartsWaitAtFullHealth;

        [Inject]
        public HeartDropService(
            GameEventBus eventBus,
            HeroHealth heroHealth,
            PickupConfig config = null,
            HeroExperience heroExperience = null,
            HeroRuntimeStats runtimeStats = null,
            AudioManager audioManager = null)
        {
            this.eventBus = eventBus;
            this.heroHealth = heroHealth;
            this.config = config;
            this.heroExperience = heroExperience;
            this.runtimeStats = runtimeStats;
            this.audioManager = audioManager;
        }

        public void Start()
        {
            eventBus?.Subscribe<EnemyDiedEvent>(OnEnemyDied);
            Prewarm(PREWARM_COUNT);
        }

        public void Dispose()
        {
            eventBus?.Unsubscribe<EnemyDiedEvent>(OnEnemyDied);
            active.Clear();
            pool?.Clear();
            pool = null;
            if (container != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(container.gameObject);
                else UnityEngine.Object.DestroyImmediate(container.gameObject);
                container = null;
            }
        }

        private void OnEnemyDied(EnemyDiedEvent evt)
        {
            TryDrop(evt.Position, evt.WasSummoned && !evt.WasMiniBoss, evt.WasBoss, UnityEngine.Random.value);
        }

        /// <summary>Rolls one heart for a death at <paramref name="position"/>; <paramref name="roll"/> is in [0, 1).</summary>
        public HeartPickup TryDrop(Vector3 position, bool summoned, bool boss, float roll)
        {
            if (summoned || boss) return null;
            if (roll >= DropChance) return null;
            if (active.Count >= MaxActive) return null;

            Vector2 offset = UnityEngine.Random.insideUnitCircle * DROP_OFFSET;
            return Spawn(new Vector3(position.x + offset.x, SPAWN_HEIGHT, position.z + offset.y));
        }

        public HeartPickup Spawn(Vector3 position)
        {
            EnsurePool();
            HeartPickup heart = pool.Get();
            heart.Place(position);
            heart.ActiveIndex = active.Count;
            active.Add(heart);
            return heart;
        }

        public void Tick() => Step(Time.deltaTime);

        /// <summary>Pulls hearts inside the magnet radius and heals for the ones that reach the hero.</summary>
        public void Step(float deltaTime)
        {
            if (deltaTime <= 0f || active.Count == 0 || heroHealth == null || heroHealth.IsDead) return;

            Vector3 heroPos = heroHealth.transform.position;
            Vector3 target = heroPos + Vector3.up;
            float radius = heroExperience != null ? heroExperience.MagnetRadius : 3f;
            float radiusSq = radius * radius;
            bool canPull = !WaitAtFullHealth || heroHealth.CurrentHp < heroHealth.MaxHp;

            float time = Time.time;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                HeartPickup heart = active[i];
                Transform t = heart.transform;
                if (!heart.IsMagnetized)
                {
                    heart.Bob(time, BOB_SPEED, BOB_AMPLITUDE);
                    if (!canPull) continue;
                    Vector3 p = t.position;
                    float dx = p.x - heroPos.x;
                    float dz = p.z - heroPos.z;
                    if (dx * dx + dz * dz > radiusSq) continue;
                    heart.Magnetize(MagnetSpeed);
                }

                Vector3 next = Vector3.MoveTowards(t.position, target, heart.MagnetSpeed * deltaTime);
                t.position = next;
                if ((next - target).sqrMagnitude < COLLECT_DISTANCE_SQ) Collect(heart);
            }
        }

        private void Collect(HeartPickup heart)
        {
            int amount = Mathf.Max(1, Mathf.RoundToInt(heroHealth.MaxHp * HealPercent));
            heroHealth.HealAndShow(amount);
            audioManager?.PlaySfx(SfxType.SecretPickup, volumeScale: 0.6f, randomizePitch: true);
            Release(heart);
        }

        /// <summary>Returns every heart to the pool without healing.</summary>
        public void ClearAll()
        {
            for (int i = active.Count - 1; i >= 0; i--) Release(active[i]);
        }

        private void Release(HeartPickup heart)
        {
            int idx = heart.ActiveIndex;
            int last = active.Count - 1;
            if (idx >= 0 && idx <= last)
            {
                if (idx != last)
                {
                    HeartPickup moved = active[last];
                    active[idx] = moved;
                    moved.ActiveIndex = idx;
                }
                active.RemoveAt(last);
            }
            heart.ActiveIndex = -1;
            pool.Release(heart);
        }

        private void Prewarm(int count)
        {
            EnsurePool();
            var temp = new HeartPickup[count];
            for (int i = 0; i < count; i++) temp[i] = pool.Get();
            for (int i = 0; i < count; i++) pool.Release(temp[i]);
        }

        private void EnsurePool()
        {
            if (pool != null) return;
            container = new GameObject("HeartContainer").transform;
            pool = new ObjectPool<HeartPickup>(
                createFunc: CreateHeart,
                actionOnGet: h => h.gameObject.SetActive(true),
                actionOnRelease: h => h.gameObject.SetActive(false),
                actionOnDestroy: h =>
                {
                    if (h == null) return;
                    if (Application.isPlaying) UnityEngine.Object.Destroy(h.gameObject);
                    else UnityEngine.Object.DestroyImmediate(h.gameObject);
                },
                collectionCheck: false,
                defaultCapacity: PREWARM_COUNT,
                maxSize: MaxActive);
        }

        private HeartPickup CreateHeart()
        {
            GameObject prefab = config != null ? config.heartPrefab : null;
            GameObject go;
            if (prefab != null)
            {
                go = UnityEngine.Object.Instantiate(prefab, container);
            }
            else
            {
                go = new GameObject("HeartPickup");
                go.transform.SetParent(container, false);
            }
            HeartPickup heart = go.GetComponent<HeartPickup>();
            if (heart == null) heart = go.AddComponent<HeartPickup>();
            go.SetActive(false);
            return heart;
        }
    }
}

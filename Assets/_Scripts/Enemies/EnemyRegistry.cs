using System.Collections.Generic;
using UnityEngine;

namespace ProjectB.Enemies
{
    /// <summary>
    /// The run's living enemies (22.1h3b): who is on the map, how many, how many of them were summoned, and the zero-GC
    /// samples that read the crowd (surround sectors, control). <see cref="EnemySpawner"/> owns it and adds and
    /// removes enemies; everything else only reads it.
    /// </summary>
    public sealed class EnemyRegistry
    {
        private readonly HashSet<EnemyBase> alive = new HashSet<EnemyBase>(300);
        private readonly List<EnemyBase> purgeBuffer = new List<EnemyBase>(64);

        /// <summary>Enemies on the map now.</summary>
        public int Count => alive.Count;

        /// <summary>Summoned enemies on the map now (the summon cap counts them).</summary>
        public int SummonedCount { get; private set; }

        /// <summary>Every enemy added this session.</summary>
        public int TotalSpawned { get; private set; }

        public IReadOnlyCollection<EnemyBase> Enemies => alive;

        /// <summary>Walks the enemies without allocating (<c>foreach</c> over the registry uses it too).</summary>
        public HashSet<EnemyBase>.Enumerator GetEnumerator() => alive.GetEnumerator();

        /// <summary>The set itself, for the separation solver that reads it in place.</summary>
        internal HashSet<EnemyBase> Set => alive;

        public void Add(EnemyBase enemy)
        {
            if (enemy == null || !alive.Add(enemy)) return;
            TotalSpawned++;
            if (enemy.IsSummoned) SummonedCount++;
        }

        public bool Remove(EnemyBase enemy)
        {
            if (!alive.Remove(enemy)) return false;
            if (enemy != null && enemy.IsSummoned) SummonedCount = Mathf.Max(0, SummonedCount - 1);
            return true;
        }

        /// <summary>Drops destroyed, inactive and dead entries.</summary>
        public void RemoveInactive()
        {
            purgeBuffer.Clear();
            foreach (EnemyBase enemy in alive)
            {
                if (enemy == null || !enemy.gameObject.activeInHierarchy || enemy.IsDead) purgeBuffer.Add(enemy);
            }
            for (int i = 0; i < purgeBuffer.Count; i++) Remove(purgeBuffer[i]);
            purgeBuffer.Clear();
        }

        public void Clear()
        {
            alive.Clear();
            SummonedCount = 0;
        }

        /// <summary>The run ended: summons no longer count against the cap.</summary>
        public void ForgetSummoned() => SummonedCount = 0;

        /// <summary>Copies the enemies into <paramref name="buffer"/> (cleared first) to change the set while walking it.</summary>
        public void CopyTo(List<EnemyBase> buffer)
        {
            buffer.Clear();
            foreach (EnemyBase enemy in alive) buffer.Add(enemy);
        }

        /// <summary>
        /// Zero-GC surround sample (Sprint 19.0): how many of the 4 screen sectors around <paramref name="center"/>
        /// hold at least <paramref name="minPerSector"/> living enemies within <paramref name="radius"/>.
        /// </summary>
        public int CountOccupiedSurroundSectors(Vector3 center, float radius, int minPerSector, out int enemiesInRadius)
        {
            int c0 = 0, c1 = 0, c2 = 0, c3 = 0;
            float radiusSqr = radius * radius;
            enemiesInRadius = 0;
            foreach (EnemyBase enemy in alive)
            {
                if (enemy == null || enemy.IsDead) continue;
                Vector3 p = enemy.transform.position;
                float dx = p.x - center.x;
                float dz = p.z - center.z;
                if (dx * dx + dz * dz > radiusSqr) continue;
                enemiesInRadius++;
                switch (HordeSurroundMath.GetSector(dx, dz))
                {
                    case 0: c0++; break;
                    case 1: c1++; break;
                    case 2: c2++; break;
                    default: c3++; break;
                }
            }
            return HordeSurroundMath.CountOccupied(c0, c1, c2, c3, minPerSector);
        }

        /// <summary>
        /// Zero-GC control sample (Sprint 21.7f telemetry): living enemies that can be frozen or stunned — bosses and
        /// mini-bosses Stagger instead — and how many of them are Frozen or Stunned now.
        /// </summary>
        public int CountActionLocked(out int controllable)
        {
            int locked = 0;
            controllable = 0;
            foreach (EnemyBase enemy in alive)
            {
                if (enemy == null || enemy.IsDead || enemy.ElementClass == ProjectB.Elements.EnemyClass.Boss) continue;
                controllable++;
                if (enemy.IsActionLocked) locked++;
            }
            return locked;
        }
    }
}

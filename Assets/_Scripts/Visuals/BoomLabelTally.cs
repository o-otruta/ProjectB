using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>
    /// 21.11: groups barrel explosions into one "BOOM! xN" label per burst. An explosion within
    /// <see cref="ProjectB.Data.BarrelConfig.boomLabelMergeRadius"/> metres of a burst's first barrel and within
    /// <see cref="ProjectB.Data.BarrelConfig.boomLabelMergeWindow"/> seconds of its last explosion adds its enemies to
    /// that burst, so a chain of ten barrels shows one label with the total instead of ten labels over the hero.
    /// Pure C#, a fixed number of bursts, no allocations.
    /// </summary>
    public sealed class BoomLabelTally
    {
        public const int BURSTS = 4;
        /// <summary>Bursts past this many enemies stop growing the label.</summary>
        public const int GROWTH_CAP_ENEMIES = 10;

        /// <summary>
        /// Scale of a "BOOM! xN" text popup whose base font is <paramref name="popupFontSize"/>: the size of a reaction
        /// label (<paramref name="reactionFontSize"/>), a little larger for a bigger burst. Before, the label was 1.5-1.9
        /// times a reaction label and covered the fight.
        /// </summary>
        public static float LabelScale(int total, float reactionFontSize, float popupFontSize, float growthPerEnemy) =>
            reactionFontSize / Mathf.Max(1f, popupFontSize) *
            (1f + Mathf.Max(0f, growthPerEnemy) * Mathf.Clamp(total, 0, GROWTH_CAP_ENEMIES));

        private struct Burst
        {
            public bool Used;
            public Vector3 Anchor;
            public float LastTime;
            public int Total;
            public DamageNumberItem Item;
            public int ItemShowId;
        }

        private readonly Burst[] bursts = new Burst[BURSTS];

        /// <summary>
        /// Adds an explosion and returns the index of its burst. <paramref name="total"/> is the burst's enemy count
        /// so far, <paramref name="anchor"/> the position of its first explosion (where its label stands).
        /// </summary>
        public int Add(Vector3 position, int enemiesHit, float time, float window, float radius,
            out int total, out Vector3 anchor)
        {
            int index = FindOpen(position, time, window, radius);
            if (index < 0)
            {
                index = FindReusable(time, window);
                bursts[index] = new Burst { Used = true, Anchor = position };
            }

            ref Burst burst = ref bursts[index];
            burst.Total += Mathf.Max(0, enemiesHit);
            burst.LastTime = time;
            total = burst.Total;
            anchor = burst.Anchor;
            return index;
        }

        /// <summary>The label still showing this burst, or null (none yet, or the pool gave it to another popup).</summary>
        public DamageNumberItem GetLabel(int index)
        {
            ref Burst burst = ref bursts[index];
            DamageNumberItem item = burst.Item;
            if (item == null || !item.IsShowing || item.ShowId != burst.ItemShowId) return null;
            return item;
        }

        public void SetLabel(int index, DamageNumberItem item)
        {
            bursts[index].Item = item;
            bursts[index].ItemShowId = item != null ? item.ShowId : 0;
        }

        public void Clear()
        {
            for (int i = 0; i < bursts.Length; i++) bursts[i] = default;
        }

        private int FindOpen(Vector3 position, float time, float window, float radius)
        {
            if (window <= 0f) return -1;
            float radiusSq = radius * radius;
            int best = -1;
            float bestSq = float.MaxValue;
            for (int i = 0; i < bursts.Length; i++)
            {
                ref readonly Burst burst = ref bursts[i];
                if (!burst.Used || time - burst.LastTime > window) continue;
                float dx = burst.Anchor.x - position.x;
                float dz = burst.Anchor.z - position.z;
                float sq = dx * dx + dz * dz;
                if (sq <= radiusSq && sq < bestSq)
                {
                    best = i;
                    bestSq = sq;
                }
            }
            return best;
        }

        private int FindReusable(float time, float window)
        {
            int oldest = 0;
            for (int i = 0; i < bursts.Length; i++)
            {
                ref readonly Burst burst = ref bursts[i];
                if (!burst.Used || time - burst.LastTime > window) return i;
                if (burst.LastTime < bursts[oldest].LastTime) oldest = i;
            }
            return oldest;
        }
    }
}

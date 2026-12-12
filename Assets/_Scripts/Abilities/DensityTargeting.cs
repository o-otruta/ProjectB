using UnityEngine;
using ProjectB.Combat;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Sprint 21.7d: aiming at the densest enemy groups (Rain Cloud, Tar Flask), the same greedy search Skyfall Spire
    /// uses. The caller owns the buffers, so a search allocates nothing.
    /// </summary>
    public static class DensityTargeting
    {
        /// <summary>
        /// Writes up to <paramref name="maxResults"/> non-overlapping centres of the densest groups among the valid
        /// enemies within <paramref name="searchRadius"/> of <paramref name="origin"/> (the hero). Returns how many were
        /// written. With <paramref name="preferredMinDistance"/> (22.4f) groups whose centre is at least that far from
        /// the hero come first, however dense the near ones (<see cref="AwayFromHeroAim"/>).
        /// </summary>
        public static int FindDensestGroups(Vector3 origin, float searchRadius, float clusterRadius, int maxResults,
            LayerMask layer, Collider[] hitBuffer, Vector3[] candidates, Vector3[] results, float preferredMinDistance = 0f)
        {
            if (hitBuffer == null || candidates == null || results == null || maxResults <= 0) return 0;
            int found = Physics.OverlapSphereNonAlloc(origin, searchRadius, hitBuffer, layer);
            int count = 0;
            for (int i = 0; i < found && count < candidates.Length; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null || !col.TryGetComponent<IDamageable>(out var damageable) || damageable.IsDead) continue;
                if (!CombatTargetFilter.IsValidAutoAimTarget(col, damageable, layer)) continue;
                candidates[count++] = col.transform.position;
            }

            return SkyfallSpireAbility.SelectDensestPoints(candidates, count, clusterRadius,
                Mathf.Min(maxResults, results.Length), results, origin, preferredMinDistance);
        }
    }
}

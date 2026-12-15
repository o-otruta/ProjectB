using UnityEngine;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Elements;
using ProjectB.Enemies;

namespace ProjectB.Abilities
{
    /// <summary>
    /// Skyfall Spire (Epic): telegraphs and drops a lightning spire onto the densest enemy cluster. The spire starts
    /// above the game camera and falls in the last <see cref="SkyfallSpireAbilityData.fallDuration"/> of the telegraph.
    /// Sprint 21.7d: the strike is lightning — it shocks and blinds the enemies it hits and electrifies water and
    /// steam in its radius.
    /// </summary>
    public class SkyfallSpireAbility : ActiveAbility
    {
        private float FireInterval => GetEffectiveCooldown(currentCooldown, 1.2f);
        public override AbilityReadout Readout =>
            new AbilityReadout(GetScaledDamage(currentDamage), FireInterval, currentStrikeCount, EffectiveStrikeRadius);

        private const int INITIAL_STRIKE_CAPACITY = 6;
        private const int MAX_CANDIDATES = 64;

        private struct StrikeState
        {
            public bool active;
            public Vector3 position;
            public float timer;
            public float dropHeight;
        }

        private SkyfallSpireAbilityData SpireData => Data as SkyfallSpireAbilityData;

        private readonly Collider[] hitBuffer = new Collider[128];
        private readonly Vector3[] candidatePositions = new Vector3[MAX_CANDIDATES];
        private StrikeState[] strikes = new StrikeState[INITIAL_STRIKE_CAPACITY];
        private Transform[] spireVisuals = new Transform[INITIAL_STRIKE_CAPACITY];
        private Vector3[] chosenBuffer = new Vector3[INITIAL_STRIKE_CAPACITY];
        private Transform visualRoot;
        private Camera viewCamera;

        private float currentDamage;
        private float currentCooldown;
        private int currentStrikeCount;
        private float currentStrikeRadius;

        public int ActiveStrikeCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < strikes.Length; i++) if (strikes[i].active) c++;
                return c;
            }
        }

        public float EffectiveStrikeRadius => ScaleArea(currentStrikeRadius);

        public override void Initialize(AbilityData data)
        {
            base.Initialize(data);
            var d = SpireData;
            if (d != null)
            {
                currentDamage = d.baseDamage;
                currentCooldown = d.baseCooldown;
                currentStrikeCount = d.strikeCount;
                currentStrikeRadius = d.strikeRadius;
            }
            BuildVisuals();
        }

        private void BuildVisuals()
        {
            visualRoot = new GameObject("SkyfallSpire_Visuals").transform;
            var d = SpireData;
            for (int i = 0; i < strikes.Length; i++)
            {
                spireVisuals[i] = SpawnVisual(d != null ? d.spirePrefab : null, $"Spire_{i}");
            }
        }

        private void EnsureStrikeCapacity(int needed)
        {
            if (needed <= strikes.Length) return;
            int oldLen = strikes.Length;
            int newLen = Mathf.Max(needed, oldLen * 2);
            System.Array.Resize(ref strikes, newLen);
            System.Array.Resize(ref spireVisuals, newLen);
            System.Array.Resize(ref chosenBuffer, newLen);
            if (visualRoot != null)
            {
                var d = SpireData;
                GameObject prefab = d != null ? d.spirePrefab : null;
                for (int i = oldLen; i < newLen; i++)
                {
                    spireVisuals[i] = SpawnVisual(prefab, $"Spire_{i}");
                }
            }
        }

        private Transform SpawnVisual(GameObject prefab, string visualName)
        {
            GameObject go = prefab != null ? Instantiate(prefab, visualRoot) : new GameObject(visualName);
            go.name = visualName;
            go.transform.SetParent(visualRoot, false);
            var renderers = go.GetComponentsInChildren<MeshRenderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                renderers[r].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderers[r].receiveShadows = false;
            }
            go.SetActive(false);
            return go.transform;
        }

        public override void ApplyModifier(ModifierType type, float value)
        {
            switch (type)
            {
                case ModifierType.Damage: currentDamage += value; break;
                case ModifierType.Cooldown: currentCooldown = Mathf.Max(1.2f, currentCooldown - value); break;
                case ModifierType.Count:
                    currentStrikeCount += Mathf.Max(1, Mathf.RoundToInt(value));
                    EnsureStrikeCapacity(currentStrikeCount);
                    break;
                case ModifierType.Radius:
                case ModifierType.Area: currentStrikeRadius += value; break;
            }
        }

        protected override void OnOverdriveTierReached(int tier)
        {
            if (tier == 1) currentStrikeRadius *= 1.2f;
            else if (tier == 2)
            {
                currentStrikeCount += 1;
                EnsureStrikeCapacity(currentStrikeCount);
            }
        }

        public override void SimulateFrameTick()
        {
            Update();
        }

        private void Update()
        {
            if (Data == null || Time.deltaTime <= 0f) return;

            StepStrikes(Time.deltaTime);

            if (IsCooldownReady)
            {
                int launched = Fire();
                if (launched > 0) StartCooldown(FireInterval);
                else DelayActivationRetry(0.3f);
            }
        }

        /// <summary>Picks the densest clusters and starts telegraphed strikes. Returns strikes launched.</summary>
        public int Fire()
        {
            var d = SpireData;
            if (d == null) return 0;

            EnsureStrikeCapacity(currentStrikeCount);
            int chosen = FindDensestClusters(transform.position, d.searchRadius, d.clusterRadius, currentStrikeCount, d.targetLayer, chosenBuffer);
            int launched = 0;
            for (int c = 0; c < chosen; c++)
            {
                if (StartStrike(chosenBuffer[c])) launched++;
            }
            return launched;
        }

        public bool StartStrike(Vector3 position)
        {
            var d = SpireData;
            if (d == null) return false;

            int freeSlot = -1;
            for (int i = 0; i < strikes.Length; i++)
            {
                if (!strikes[i].active)
                {
                    freeSlot = i;
                    break;
                }
            }
            if (freeSlot < 0)
            {
                freeSlot = strikes.Length;
                EnsureStrikeCapacity(Mathf.Max(strikes.Length + 4, currentStrikeCount));
            }

            position.y = 0f;
            strikes[freeSlot].active = true;
            strikes[freeSlot].position = position;
            strikes[freeSlot].timer = d.telegraphDelay;

            strikes[freeSlot].dropHeight = DropHeight(position, d);

            float r = EffectiveStrikeRadius;
            if (spireVisuals[freeSlot] != null)
            {
                // Hidden during the telegraph; it appears above the camera and falls in the last fallDuration.
                spireVisuals[freeSlot].gameObject.SetActive(false);
                spireVisuals[freeSlot].localScale = Vector3.one * VisualScaleMultiplier;
            }

            eventBus?.Publish(new AbilityVfxEvent(AbilityVfxType.SkyfallTelegraph, position, r));
            return true;
        }

        /// <summary>Advances telegraphs/drops and resolves impacts (exposed for tests).</summary>
        public void StepStrikes(float dt)
        {
            var d = SpireData;
            if (d == null) return;

            for (int i = 0; i < strikes.Length; i++)
            {
                if (!strikes[i].active) continue;

                strikes[i].timer -= dt;

                Transform visual = spireVisuals[i];
                float fall = Mathf.Min(d.fallDuration, d.telegraphDelay);
                if (visual != null && strikes[i].timer > 0f && strikes[i].timer <= fall)
                {
                    float t = 1f - strikes[i].timer / Mathf.Max(0.01f, fall);
                    float height = Mathf.Lerp(strikes[i].dropHeight, 0f, t * t);
                    visual.position = strikes[i].position + Vector3.up * height;
                    if (!visual.gameObject.activeSelf) visual.gameObject.SetActive(true);
                }

                if (strikes[i].timer <= 0f)
                {
                    ResolveImpact(strikes[i].position);
                    strikes[i].active = false;
                    if (spireVisuals[i] != null) spireVisuals[i].gameObject.SetActive(false);
                }
            }
        }

        /// <summary>Height the spire falls from: above the game camera, so it never appears inside the frame.</summary>
        private float DropHeight(Vector3 ground, SkyfallSpireAbilityData d)
        {
            if (viewCamera == null || !viewCamera.isActiveAndEnabled) viewCamera = Camera.main;
            if (viewCamera == null) return d.spireDropHeight;
            return Mathf.Max(d.spireDropHeight, viewCamera.transform.position.y - ground.y + d.aboveCameraMargin);
        }

        /// <summary>Height of strike <paramref name="index"/>'s spire above the ground now; -1 while it is hidden.</summary>
        public float GetSpireHeight(int index) =>
            index >= 0 && index < spireVisuals.Length && spireVisuals[index] != null &&
            spireVisuals[index].gameObject.activeSelf
                ? spireVisuals[index].position.y - strikes[index].position.y
                : -1f;

        /// <summary>Deals the pillar damage. Returns enemies hit.</summary>
        public int ResolveImpact(Vector3 point)
        {
            var d = SpireData;
            if (d == null) return 0;

            float radius = EffectiveStrikeRadius;
            float raw = currentDamage;
            int found = Physics.OverlapSphereNonAlloc(point, radius, hitBuffer, d.targetLayer);
            int hitCount = 0;
            for (int i = 0; i < found; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null || !col.TryGetComponent<IDamageable>(out var damageable) || damageable.IsDead) continue;

                int dmg = RollScaledDamage(raw, out bool isCrit);
                DealDamage(damageable, dmg, isCrit, null, isAoE: true, sourcePosition: point, knockbackScale: ProjectB.Data.HitFeelConfig.Default.blastScale);
                if (d.blindDuration > 0f && damageable is EnemyBase enemy && !enemy.IsDead) enemy.ApplyBlind(d.blindDuration);
                hitCount++;
            }

            if (Element != Element.None && Surfaces != null)
            {
                Surfaces.Touch(Element, point, radius, ElementOwner.Hero);
            }

            eventBus?.Publish(new AbilityVfxEvent(AbilityVfxType.SkyfallStrike, point, radius));
            return hitCount;
        }

        /// <summary>
        /// Zero-GC density search: for each enemy within <paramref name="searchRadius"/> counts neighbours inside
        /// <paramref name="clusterRadius"/> and returns up to <paramref name="maxResults"/> non-overlapping cluster centres.
        /// </summary>
        public int FindDensestClusters(Vector3 origin, float searchRadius, float clusterRadius, int maxResults, LayerMask layer, Vector3[] results)
        {
            int found = Physics.OverlapSphereNonAlloc(origin, searchRadius, hitBuffer, layer);
            int candidateCount = 0;
            for (int i = 0; i < found && candidateCount < MAX_CANDIDATES; i++)
            {
                Collider col = hitBuffer[i];
                if (col == null || !col.TryGetComponent<IDamageable>(out var dmg) || dmg.IsDead) continue;
                if (!CombatTargetFilter.IsValidAutoAimTarget(col, dmg, layer)) continue;
                candidatePositions[candidateCount++] = col.transform.position;
            }

            return SelectDensestPoints(candidatePositions, candidateCount, clusterRadius, Mathf.Min(maxResults, results.Length), results);
        }

        /// <summary>Pure helper (testable without physics): greedy densest non-overlapping centres.</summary>
        public static int SelectDensestPoints(Vector3[] points, int count, float clusterRadius, int maxResults, Vector3[] results) =>
            SelectDensestPoints(points, count, clusterRadius, maxResults, results, Vector3.zero, 0f);

        /// <summary>
        /// Greedy densest non-overlapping centres; a centre at least <paramref name="preferredMinDistance"/> from
        /// <paramref name="hero"/> beats any nearer one, then the denser wins (22.4f, <see cref="AwayFromHeroAim"/>).
        /// </summary>
        public static int SelectDensestPoints(Vector3[] points, int count, float clusterRadius, int maxResults,
            Vector3[] results, Vector3 hero, float preferredMinDistance)
        {
            if (points == null || results == null || count <= 0 || maxResults <= 0) return 0;

            float clusterSqr = clusterRadius * clusterRadius;
            int chosenCount = 0;

            while (chosenCount < maxResults)
            {
                int bestIndex = -1;
                int bestScore = -1;
                bool bestFar = false;
                for (int i = 0; i < count; i++)
                {
                    bool excluded = false;
                    for (int c = 0; c < chosenCount; c++)
                    {
                        Vector3 dc = points[i] - results[c];
                        dc.y = 0f;
                        if (dc.sqrMagnitude < clusterSqr) { excluded = true; break; }
                    }
                    if (excluded) continue;

                    int score = 0;
                    for (int j = 0; j < count; j++)
                    {
                        Vector3 dj = points[i] - points[j];
                        dj.y = 0f;
                        if (dj.sqrMagnitude <= clusterSqr) score++;
                    }

                    bool far = AwayFromHeroAim.IsFar(points[i], hero, preferredMinDistance);
                    if (AwayFromHeroAim.BeatsDenser(far, score, bestFar, bestScore))
                    {
                        bestScore = score;
                        bestFar = far;
                        bestIndex = i;
                    }
                }

                if (bestIndex < 0) break;
                results[chosenCount++] = points[bestIndex];
            }

            return chosenCount;
        }

        private void OnDestroy()
        {
            if (visualRoot != null)
            {
                if (Application.isPlaying) Destroy(visualRoot.gameObject);
                else DestroyImmediate(visualRoot.gameObject);
            }
        }
    }
}

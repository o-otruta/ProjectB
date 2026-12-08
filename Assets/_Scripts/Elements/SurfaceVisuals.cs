using System;
using ProjectB.Visuals;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.7g: the look of surfaces. One pooled quad per puddle with the <c>ProjectB/ElementSurface</c> material
    /// of its kind; neighbouring puddles of the same kind and side melt into one shape in the shader (up to
    /// <see cref="MaxNeighbours"/> each, every pixel drawn once). Puddles splash out when placed, shrink away when
    /// removed and cross-fade when they turn into another kind. <see cref="SurfaceParticles"/> adds flames and embers
    /// over fire, sparks over live current, fumes and drops over poison and drops over tar; burning ground and live
    /// current light the scene through <see cref="EffectLightBuffer"/>. Zero allocations once the pool has grown.
    /// </summary>
    public sealed class SurfaceVisuals : IDisposable
    {
        public const int MaxNeighbours = 4;
        public const int Capacity = 128;
        private const int IndexBits = 7;
        private const int IndexMask = (1 << IndexBits) - 1;
        private const int GrowChunk = 8;

        private static readonly ProfilerMarker TickMarker = new("Elements.SurfaceVisuals");
        private static readonly int CircleId = Shader.PropertyToID("_Circle");
        private static readonly int InfoId = Shader.PropertyToID("_Info");
        private static readonly int EdgeId = Shader.PropertyToID("_Edge");
        // A soft edge reaches this share of its width past the border: half the band plus its patches (a quarter).
        private const float SoftEdgeReach = 0.8f;
        private static readonly int[] NeighbourIds =
        {
            Shader.PropertyToID("_N0"), Shader.PropertyToID("_N1"), Shader.PropertyToID("_N2"), Shader.PropertyToID("_N3")
        };
        private static readonly Vector4 NoNeighbour = new(0f, 0f, -10000f, 0f);

        private struct Visual
        {
            public int Handle;
            /// <summary>The slot shows something: alive, shrinking away or cross-fading out.</summary>
            public bool Active;
            /// <summary>A surface owns it.</summary>
            public bool Alive;
            public bool Removing;
            public SurfaceType Type;
            public bool Danger;
            public Vector2 Center;
            public Vector2 TargetCenter;
            public float Radius;
            public float TargetRadius;
            public float Grow;
            public float Fade;
            public float Alpha;
            public float AlphaTarget;
            public float Flash;
            public float Seed;
            public Vector2 ShownCenter;
            public float ShownRadius;
            public float ShownAlpha;
            public float ShownFlash;
            public float EmitA;
            public float EmitB;
            public bool Moved;
            public bool Dirty;
            public MeshRenderer Renderer;
            public Transform Transform;
            public GameObject Object;
        }

        private readonly SurfaceVisualConfig config;
        private readonly EffectLightBuffer lights;
        private readonly Visual[] visuals = new Visual[Capacity];
        private readonly int[] neighbours = new int[Capacity * MaxNeighbours];
        private readonly float[] neighbourScore = new float[MaxNeighbours];
        private readonly int[] neighbourCounts = new int[Capacity];
        private readonly int[] pickedLights = new int[EffectLightBuffer.Capacity];
        private readonly float[] pickedDistSq = new float[EffectLightBuffer.Capacity];
        private readonly MaterialPropertyBlock block = new();
        private GameObject root;
        private Mesh quad;
        private SurfaceParticles particles;
        private Transform focus;
        private int created;
        private int generation;
        private bool structureChanged;
        private bool lightsWritten;
        private bool disposed;
        // Edge override (benchmark A/B shots): negative = the config's value.
        private float softEdgeOverride = -1f;
        private float dangerSoftEdgeOverride = -1f;
        private float softEdgeRimOverride = -1f;

        /// <summary>Slots showing something, including puddles shrinking away.</summary>
        public int ActiveCount { get; private set; }
        /// <summary>Puddles owned by a surface.</summary>
        public int AliveCount { get; private set; }
        public int ParticlesEmittedThisFrame => particles != null ? particles.EmittedThisFrame : 0;
        public int LightsWritten { get; private set; }

        public SurfaceVisuals(SurfaceVisualConfig config, EffectLightBuffer lights = null)
        {
            this.config = config;
            this.lights = lights;
            for (int i = 0; i < Capacity; i++) visuals[i].Handle = 0;
        }

        /// <summary>The point lights are chosen around (the hero).</summary>
        public void SetFocus(Transform target) => focus = target;

        // ── Requests from SurfaceSystem ──────────────────────────────────────────────────────

        /// <summary>A new puddle that splashes out to its radius. Returns its handle, or 0 without a material or slot.</summary>
        public int Spawn(SurfaceType type, ElementOwner owner, Vector2 center, float radius)
        {
            return SpawnInternal(type, owner, center, radius, center, radius, 0f, false);
        }

        /// <summary>Moves or resizes a puddle (merged with another): it eases to the new disc.</summary>
        public void Resize(int handle, Vector2 center, float radius)
        {
            if (!TryGetIndex(handle, out int index)) return;
            ref Visual v = ref visuals[index];
            v.TargetCenter = center;
            v.TargetRadius = Mathf.Max(0f, radius);
        }

        /// <summary>
        /// The puddle turned into another kind or changed sides: the old look cross-fades into the new one, which
        /// flares. Returns the handle of the new look (the same handle when nothing changed, 0 for an unknown handle).
        /// </summary>
        public int Restyle(int handle, SurfaceType type, ElementOwner owner)
        {
            if (!TryGetIndex(handle, out int index)) return 0;
            ref Visual old = ref visuals[index];
            bool danger = owner == ElementOwner.Enemy;
            if (old.Type == type && old.Danger == danger) return handle;

            Vector2 target = old.TargetCenter;
            float targetRadius = old.TargetRadius;
            Vector2 center = old.Center;
            float radius = old.Radius;
            float grow = old.Grow;
            old.Alive = false;
            old.AlphaTarget = 0f;
            AliveCount--;
            structureChanged = true;
            return SpawnInternal(type, owner, target, targetRadius, center, radius, grow, true);
        }

        /// <summary>The surface is gone: its puddle shrinks away. Clears the handle.</summary>
        public void Release(ref int handle)
        {
            if (TryGetIndex(handle, out int index))
            {
                ref Visual v = ref visuals[index];
                if (v.Alive)
                {
                    v.Alive = false;
                    AliveCount--;
                }
                v.Removing = true;
                structureChanged = true;
            }
            handle = 0;
        }

        // ── Frame ────────────────────────────────────────────────────────────────────────────

        public void Tick(float deltaTime)
        {
            if (disposed) return;
            if (ActiveCount == 0)
            {
                if (lightsWritten) ClearLights();
                return;
            }
            using var sample = TickMarker.Auto();
            deltaTime = Mathf.Max(0f, deltaTime);

            bool geometryChanged = structureChanged;
            for (int i = 0; i < created; i++)
            {
                ref Visual v = ref visuals[i];
                if (!v.Active) continue;
                if (Animate(ref v, deltaTime))
                {
                    Deactivate(i);
                    geometryChanged = true;
                    continue;
                }
                geometryChanged |= v.Moved;
            }

            if (geometryChanged) RecomputeNeighbours();
            structureChanged = false;

            for (int i = 0; i < created; i++)
            {
                ref Visual v = ref visuals[i];
                if (!v.Active) continue;
                if (v.Moved) UpdateTransform(ref v);
                if (v.Dirty) Push(i);
            }
            for (int i = 0; i < created; i++) visuals[i].Moved = false;

            if (particles != null && deltaTime > 0f) EmitParticles(deltaTime);
            WriteLights();
        }

        /// <summary>
        /// Draws every puddle with this edge instead of the config's, at once (no waiting for the next tick), so the
        /// same frame can be shot with a crisp and a soft edge. A negative value keeps the config's.
        /// </summary>
        public void SetEdgeOverride(float softEdge, float dangerSoftEdge, float softEdgeRim)
        {
            softEdgeOverride = softEdge;
            dangerSoftEdgeOverride = dangerSoftEdge;
            softEdgeRimOverride = softEdgeRim;
            RefreshAll();
        }

        public void ClearEdgeOverride() => SetEdgeOverride(-1f, -1f, -1f);

        /// <summary>Width of the soft fade at the edge of the hero's (or enemy) puddles, metres; 0 = crisp.</summary>
        public float SoftEdgeWidth(bool danger)
        {
            float value = danger ? dangerSoftEdgeOverride : softEdgeOverride;
            if (value < 0f && config != null) value = danger ? config.dangerSoftEdge : config.softEdge;
            return Mathf.Max(0f, value);
        }

        private float SoftEdgeRim()
        {
            float value = softEdgeRimOverride;
            if (value < 0f && config != null) value = config.softEdgeRim;
            return Mathf.Clamp01(value);
        }

        /// <summary>Hides every puddle at once (no shrinking).</summary>
        public void Clear()
        {
            for (int i = 0; i < created; i++)
            {
                if (visuals[i].Active) Deactivate(i);
            }
            AliveCount = 0;
            ClearLights();
        }

        // ── Queries (tests, debug) ───────────────────────────────────────────────────────────

        public bool TryGetShown(int handle, out SurfaceType type, out bool danger, out Vector2 center, out float radius,
            out float alpha)
        {
            type = SurfaceType.None;
            danger = false;
            center = default;
            radius = 0f;
            alpha = 0f;
            if (!TryGetIndex(handle, out int index)) return false;
            ref Visual v = ref visuals[index];
            type = v.Type;
            danger = v.Danger;
            center = v.ShownCenter;
            radius = v.ShownRadius;
            alpha = v.ShownAlpha;
            return true;
        }

        public int NeighbourCount(int handle) => TryGetIndex(handle, out int index) ? neighbourCounts[index] : 0;

        public bool IsNeighbour(int handle, int other)
        {
            if (!TryGetIndex(handle, out int index) || !TryGetIndex(other, out int otherIndex)) return false;
            for (int n = 0; n < neighbourCounts[index]; n++)
            {
                if (neighbours[index * MaxNeighbours + n] == otherIndex) return true;
            }
            return false;
        }

        /// <summary>Puddles of this kind owned by a surface.</summary>
        public int CountAlive(SurfaceType type)
        {
            int count = 0;
            for (int i = 0; i < created; i++)
            {
                if (visuals[i].Alive && visuals[i].Type == type) count++;
            }
            return count;
        }

        /// <summary>Puddles of this kind and side owned by a surface.</summary>
        public int CountAlive(SurfaceType type, ElementOwner owner)
        {
            bool danger = owner == ElementOwner.Enemy;
            int count = 0;
            for (int i = 0; i < created; i++)
            {
                if (visuals[i].Alive && visuals[i].Type == type && visuals[i].Danger == danger) count++;
            }
            return count;
        }

        /// <summary>The quad of a puddle, for checks of its material and properties.</summary>
        public MeshRenderer GetRenderer(int handle) => TryGetIndex(handle, out int index) ? visuals[index].Renderer : null;

        // ── Internals ────────────────────────────────────────────────────────────────────────

        private int SpawnInternal(SurfaceType type, ElementOwner owner, Vector2 target, float targetRadius,
            Vector2 center, float radius, float grow, bool crossFade)
        {
            if (disposed || config == null || type == SurfaceType.None) return 0;
            Material material = config.GetMaterial(type);
            if (material == null) return 0;
            int index = AllocateIndex();
            if (index < 0) return 0;

            ref Visual v = ref visuals[index];
            generation = generation >= 0xFFFFF ? 1 : generation + 1;
            v.Handle = (generation << IndexBits) | index;
            v.Active = true;
            v.Alive = true;
            v.Removing = false;
            v.Type = type;
            v.Danger = owner == ElementOwner.Enemy;
            v.Center = center;
            v.TargetCenter = target;
            v.Radius = Mathf.Max(0f, radius);
            v.TargetRadius = Mathf.Max(0f, targetRadius);
            v.Grow = Mathf.Clamp01(grow);
            v.Fade = 0f;
            v.Alpha = crossFade ? 0f : 1f;
            v.AlphaTarget = 1f;
            v.Flash = 1f;
            v.Seed = UnityEngine.Random.value;
            v.ShownRadius = -1f;
            v.ShownAlpha = -1f;
            v.ShownFlash = -1f;
            v.EmitA = 0f;
            v.EmitB = 0f;
            v.Moved = true;
            v.Dirty = true;
            v.Renderer.sharedMaterial = material;
            ActiveCount++;
            AliveCount++;
            structureChanged = true;
            // The first frame shows the start of the splash, not a full puddle.
            Animate(ref v, 0f);
            UpdateTransform(ref v);
            Push(index);
            v.Object.SetActive(true);
            return v.Handle;
        }

        private int AllocateIndex()
        {
            for (int i = 0; i < created; i++)
            {
                if (!visuals[i].Active) return i;
            }
            if (created < Capacity)
            {
                int first = created;
                Grow(Mathf.Min(Capacity, created + GrowChunk));
                return created > first ? first : -1;
            }
            // Full: the puddle furthest into its fade goes first, then any cross-fading one.
            int victim = -1;
            float best = -1f;
            for (int i = 0; i < created; i++)
            {
                ref Visual v = ref visuals[i];
                if (v.Alive) continue;
                float progress = v.Removing ? 1f + v.Fade : 1f - v.Alpha;
                if (progress > best)
                {
                    best = progress;
                    victim = i;
                }
            }
            if (victim >= 0) Deactivate(victim);
            return victim;
        }

        private void Grow(int target)
        {
            if (root == null)
            {
                root = new GameObject("Surface Visuals") { hideFlags = HideFlags.DontSave };
                quad = new Mesh { name = "Surface Quad", hideFlags = HideFlags.DontSave };
                quad.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f),
                    new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) };
                quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                quad.bounds = new Bounds(Vector3.zero, new Vector3(1f, 0.1f, 1f));
                quad.UploadMeshData(true);
                particles = new SurfaceParticles(config, root.transform);
            }

            for (int i = created; i < target; i++)
            {
                var child = new GameObject("Surface", typeof(MeshFilter), typeof(MeshRenderer));
                child.SetActive(false);
                child.transform.SetParent(root.transform, false);
                child.GetComponent<MeshFilter>().sharedMesh = quad;
                var renderer = child.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                renderer.allowOcclusionWhenDynamic = false;
                visuals[i].Renderer = renderer;
                visuals[i].Transform = child.transform;
                visuals[i].Object = child;
            }
            created = target;
        }

        /// <summary>Advances one puddle; true when it has finished leaving.</summary>
        private bool Animate(ref Visual v, float dt)
        {
            if (dt > 0f)
            {
                float step = config.resizeSpeed * dt;
                if (v.Center != v.TargetCenter) v.Center = Vector2.MoveTowards(v.Center, v.TargetCenter, step);
                if (v.Radius != v.TargetRadius) v.Radius = Mathf.MoveTowards(v.Radius, v.TargetRadius, step);
                if (v.Grow < 1f) v.Grow = Mathf.Min(1f, v.Grow + dt / config.growSeconds);
                if (v.Removing) v.Fade = Mathf.Min(1f, v.Fade + dt / config.fadeSeconds);
                if (v.Alpha != v.AlphaTarget) v.Alpha = Mathf.MoveTowards(v.Alpha, v.AlphaTarget, dt / config.restyleSeconds);
                if (v.Flash > 0f) v.Flash = Mathf.Max(0f, v.Flash - dt / config.flashSeconds);
            }

            if (v.Removing && v.Fade >= 1f) return true;
            if (!v.Alive && !v.Removing && v.AlphaTarget <= 0f && v.Alpha <= 0f) return true;

            float radius = v.Radius * GrowCurve(v.Grow) * (1f - v.Fade * v.Fade);
            float alpha = v.Alpha * (v.Removing ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, v.Fade)) : 1f);
            if (radius != v.ShownRadius || v.Center != v.ShownCenter)
            {
                v.ShownRadius = radius;
                v.ShownCenter = v.Center;
                v.Moved = true;
                v.Dirty = true;
            }
            if (alpha != v.ShownAlpha || v.Flash != v.ShownFlash)
            {
                v.ShownAlpha = alpha;
                v.ShownFlash = v.Flash;
                v.Dirty = true;
            }
            return false;
        }

        /// <summary>Splash: from a third of the radius with a small overshoot (ease-out back).</summary>
        private static float GrowCurve(float x)
        {
            if (x >= 1f) return 1f;
            const float c1 = 1.4f;
            const float c3 = c1 + 1f;
            float u = x - 1f;
            float back = 1f + c3 * u * u * u + c1 * u * u;
            return 0.35f + 0.65f * back;
        }

        private void Deactivate(int index)
        {
            ref Visual v = ref visuals[index];
            if (!v.Active) return;
            if (v.Alive) AliveCount--;
            v.Active = false;
            v.Alive = false;
            v.Removing = false;
            v.Handle = 0;
            v.Object.SetActive(false);
            neighbourCounts[index] = 0;
            ActiveCount--;
            structureChanged = true;
        }

        /// <summary>
        /// Each puddle's most overlapping neighbours of the same kind and side (within the merge radius, plus the
        /// reach of a soft edge, so overlapping fades are drawn once too). A puddle whose list changed, or whose
        /// neighbour moved, is pushed again.
        /// </summary>
        private void RecomputeNeighbours()
        {
            float heroReach = config.mergeRadius + SoftEdgeReach * SoftEdgeWidth(false);
            float enemyReach = config.mergeRadius + SoftEdgeReach * SoftEdgeWidth(true);
            for (int i = 0; i < created; i++)
            {
                ref Visual a = ref visuals[i];
                if (!a.Active) continue;
                float reach = a.Danger ? enemyReach : heroReach;
                int baseIndex = i * MaxNeighbours;
                int count = 0;
                bool neighbourMoved = false;
                for (int j = 0; j < created; j++)
                {
                    if (j == i) continue;
                    ref Visual b = ref visuals[j];
                    if (!b.Active || b.Type != a.Type || b.Danger != a.Danger || b.ShownRadius <= 0f) continue;
                    float gap = Vector2.Distance(a.ShownCenter, b.ShownCenter) - a.ShownRadius - b.ShownRadius;
                    if (gap >= reach) continue;
                    // Insertion by gap (most overlapping first) into the short list.
                    int at = count < MaxNeighbours ? count++ : MaxNeighbours;
                    while (at > 0 && neighbourScore[at - 1] > gap)
                    {
                        if (at < MaxNeighbours)
                        {
                            neighbourScore[at] = neighbourScore[at - 1];
                            scratch[at] = scratch[at - 1];
                        }
                        at--;
                    }
                    if (at < MaxNeighbours)
                    {
                        neighbourScore[at] = gap;
                        scratch[at] = j;
                    }
                }

                bool changed = count != neighbourCounts[i];
                for (int n = 0; n < count; n++)
                {
                    int j = scratch[n];
                    if (!changed && neighbours[baseIndex + n] != j) changed = true;
                    neighbours[baseIndex + n] = j;
                    neighbourMoved |= visuals[j].Moved;
                }
                neighbourCounts[i] = count;
                if (changed || neighbourMoved) a.Dirty = true;
            }
        }

        private readonly int[] scratch = new int[MaxNeighbours];

        /// <summary>Re-sizes and pushes every shown puddle now (after an edge change).</summary>
        private void RefreshAll()
        {
            if (disposed || config == null || ActiveCount == 0) return;
            for (int i = 0; i < created; i++)
            {
                ref Visual v = ref visuals[i];
                if (!v.Active) continue;
                UpdateTransform(ref v);
                v.Dirty = true;
            }
            RecomputeNeighbours();
            for (int i = 0; i < created; i++)
            {
                if (visuals[i].Active && visuals[i].Dirty) Push(i);
            }
        }

        private void UpdateTransform(ref Visual v)
        {
            float half = Mathf.Max(0.01f, v.ShownRadius) + config.edgeMargin + config.mergeRadius * 0.25f + 0.1f
                + SoftEdgeReach * SoftEdgeWidth(v.Danger);
            v.Transform.SetPositionAndRotation(new Vector3(v.ShownCenter.x, config.height, v.ShownCenter.y), Quaternion.identity);
            v.Transform.localScale = new Vector3(half * 2f, 1f, half * 2f);
        }

        private void Push(int index)
        {
            ref Visual v = ref visuals[index];
            block.SetVector(CircleId, new Vector4(v.ShownCenter.x, v.ShownCenter.y, Mathf.Max(0f, v.ShownRadius),
                Mathf.Clamp01(v.ShownAlpha)));
            // w: merge radius, the same one the neighbour lists were built with.
            block.SetVector(InfoId, new Vector4(v.Seed, v.Danger ? 1f : 0f, v.Flash, config.mergeRadius));
            block.SetVector(EdgeId, new Vector4(SoftEdgeWidth(v.Danger), SoftEdgeRim(), 0f, 0f));
            int count = neighbourCounts[index];
            int baseIndex = index * MaxNeighbours;
            for (int n = 0; n < MaxNeighbours; n++)
            {
                if (n < count)
                {
                    int j = neighbours[baseIndex + n];
                    ref Visual b = ref visuals[j];
                    // The lower slot wins exact ties, so a pixel is never drawn twice or skipped.
                    block.SetVector(NeighbourIds[n], new Vector4(b.ShownCenter.x, b.ShownCenter.y,
                        Mathf.Max(0f, b.ShownRadius), j < index ? 1f : 0f));
                }
                else
                {
                    block.SetVector(NeighbourIds[n], NoNeighbour);
                }
            }
            v.Renderer.SetPropertyBlock(block);
            v.Dirty = false;
        }

        private void EmitParticles(float dt)
        {
            particles.BeginFrame();
            float time = Time.timeSinceLevelLoad;
            for (int i = 0; i < created; i++)
            {
                ref Visual v = ref visuals[i];
                if (!v.Alive || v.ShownRadius <= 0.05f) continue;
                if (!particles.HasBudget) break;
                float r = v.ShownRadius;
                float area = Mathf.PI * r * r;
                switch (v.Type)
                {
                    case SurfaceType.Fire:
                    {
                        // Flames rise in columns that hop to new spots, so the fire reads as tongues of flame.
                        int sources = Mathf.Clamp(Mathf.RoundToInt(area * config.flameSourcesPerSquareMetre), 2,
                            Mathf.Max(2, config.maxFlameSources));
                        float rate = Mathf.Min(sources * config.flamesPerSource, config.maxFlamesPerSecond);
                        Color flameColor = v.Danger ? config.dangerFlameColor : config.flameColor;
                        v.EmitA = Mathf.Min(4f, v.EmitA + rate * dt);
                        while (v.EmitA >= 1f)
                        {
                            Vector2 at = FlameSource(ref v, UnityEngine.Random.Range(0, sources), time, r);
                            if (!particles.Flame(at, flameColor)) break;
                            v.EmitA -= 1f;
                        }
                        v.EmitB = Mathf.Min(3f, v.EmitB + config.embersPerSquareMetre * area * dt);
                        while (v.EmitB >= 1f && particles.Ember(v.ShownCenter, r)) v.EmitB -= 1f;
                        break;
                    }
                    case SurfaceType.ElectrifiedWater:
                        v.EmitA -= dt;
                        if (v.EmitA <= 0f)
                        {
                            v.EmitA = UnityEngine.Random.Range(config.sparkBurstInterval.x, config.sparkBurstInterval.y);
                            particles.SparkBurst(v.ShownCenter, r);
                        }
                        break;
                    case SurfaceType.Poison:
                        v.EmitA = Mathf.Min(3f, v.EmitA + config.fumesPerSquareMetre * area * dt);
                        while (v.EmitA >= 1f && particles.Fume(v.ShownCenter, r)) v.EmitA -= 1f;
                        v.EmitB = Mathf.Min(3f, v.EmitB + config.poisonDropsPerSquareMetre * area * dt);
                        if (v.EmitB >= 1f && particles.DropBurst(v.ShownCenter, r, config.poisonDropColor)) v.EmitB -= 1f;
                        break;
                    case SurfaceType.Tar:
                        v.EmitB = Mathf.Min(2f, v.EmitB + config.tarDropsPerSquareMetre * area * dt);
                        if (v.EmitB >= 1f && particles.DropBurst(v.ShownCenter, r, config.tarDropColor)) v.EmitB -= 1f;
                        break;
                }
            }
        }

        /// <summary>
        /// Where flame column <paramref name="source"/> of a burning puddle stands now: a hashed spot inside the
        /// puddle that changes every 0.7–1.4 s (per column, out of step with the others). No state per column.
        /// </summary>
        private Vector2 FlameSource(ref Visual v, int source, float time, float radius)
        {
            float life = Mathf.Lerp(config.flameSourceLife.x, config.flameSourceLife.y, Hash(v.Seed * 71f + source * 13.7f));
            float phase = Hash(v.Seed * 19f + source * 3.1f);
            float epoch = Mathf.Floor(time / Mathf.Max(0.05f, life) + phase);
            float h1 = Hash(v.Seed * 131f + source * 17.3f + epoch * 1.618f);
            float h2 = Hash(v.Seed * 57f + source * 29.1f + epoch * 2.414f);
            float distance = Mathf.Sqrt(h1) * radius * 0.8f;
            float angle = h2 * Mathf.PI * 2f;
            return v.ShownCenter + new Vector2(Mathf.Cos(angle) * distance, Mathf.Sin(angle) * distance);
        }

        /// <summary>The nearest burning ground and live current to the focus become effect lights.</summary>
        private void WriteLights()
        {
            if (lights == null) return;
            lights.Clear();
            lightsWritten = true;
            int max = Mathf.Min(config.maxLights, EffectLightBuffer.Capacity);
            LightsWritten = 0;
            if (max <= 0) return;

            Vector3 f = focus != null ? focus.position : Vector3.zero;
            int found = 0;
            for (int i = 0; i < created; i++)
            {
                ref Visual v = ref visuals[i];
                if (!v.Active || v.ShownRadius <= 0.1f || v.ShownAlpha <= 0.05f) continue;
                if (v.Type != SurfaceType.Fire && v.Type != SurfaceType.ElectrifiedWater) continue;
                float dx = v.ShownCenter.x - f.x;
                float dz = v.ShownCenter.y - f.z;
                float distSq = dx * dx + dz * dz;
                int at = found < max ? found++ : max;
                while (at > 0 && pickedDistSq[at - 1] > distSq)
                {
                    if (at < max)
                    {
                        pickedLights[at] = pickedLights[at - 1];
                        pickedDistSq[at] = pickedDistSq[at - 1];
                    }
                    at--;
                }
                if (at < max)
                {
                    pickedLights[at] = i;
                    pickedDistSq[at] = distSq;
                }
            }

            float time = Time.timeSinceLevelLoad;
            for (int n = 0; n < found; n++)
            {
                ref Visual v = ref visuals[pickedLights[n]];
                float radius = v.ShownRadius + config.lightReach;
                if (v.Type == SurfaceType.Fire)
                {
                    float size = Mathf.Clamp(v.ShownRadius / 1.5f, 0.5f, 1.3f);
                    float flicker = 1f + config.fireLightFlicker * (Mathf.PerlinNoise(time * 6.3f, v.Seed * 37f) * 2f - 1f);
                    float intensity = config.fireLightIntensity * size * flicker * v.ShownAlpha * (1f + v.Flash);
                    if (lights.Add(new Vector3(v.ShownCenter.x, config.fireLightHeight, v.ShownCenter.y), radius,
                            config.fireLightColor, intensity, config.fireLightHaze)) LightsWritten++;
                }
                else
                {
                    // Strobes with the veins of the shader (re-seeded 13 times a second).
                    float jump = Mathf.Floor(time * 13f);
                    float strobe = 0.45f + 0.55f * Hash(jump + v.Seed * 101f);
                    float intensity = config.electricLightIntensity * strobe * v.ShownAlpha * (1f + v.Flash * 1.5f);
                    if (lights.Add(new Vector3(v.ShownCenter.x, config.electricLightHeight, v.ShownCenter.y), radius,
                            config.electricLightColor, intensity, config.electricLightHaze)) LightsWritten++;
                }
            }
        }

        private void ClearLights()
        {
            lights?.Clear();
            lightsWritten = false;
            LightsWritten = 0;
        }

        private static float Hash(float n)
        {
            float s = Mathf.Sin(n * 12.9898f) * 43758.5453f;
            return s - Mathf.Floor(s);
        }

        private bool TryGetIndex(int handle, out int index)
        {
            index = handle & IndexMask;
            return !disposed && handle > 0 && index < created && visuals[index].Active && visuals[index].Handle == handle;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearLights();
            particles?.Dispose();
            particles = null;
            if (root != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(root);
                else UnityEngine.Object.DestroyImmediate(root);
            }
            if (quad != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(quad);
                else UnityEngine.Object.DestroyImmediate(quad);
            }
            root = null;
            quad = null;
            ActiveCount = 0;
            AliveCount = 0;
        }
    }
}

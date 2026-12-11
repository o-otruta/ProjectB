using System;
using ProjectB.Visuals;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.18: the look of surfaces, drawn from the cell map of <see cref="SurfaceSystem"/>. The cells around
    /// the camera go into one small texture (<see cref="SurfaceMapTexture"/>: kind, side, edge distance, splash and
    /// cross-fade per 0.5 m cell); each surface kind is one mesh of the 2 × 2 m tiles it reaches, drawn with the
    /// <c>ProjectB/ElementSurface</c> material of that kind, which turns the edge distances into smooth organic borders.
    /// So a puddle can have any shape, neighbouring cells of one kind are one puddle, and the cost depends on the
    /// covered ground, not on the number of puddles (at most six draws). Cells splash out when placed, shrink away as
    /// they dry and cross-fade when they turn into another kind. <see cref="SurfaceParticles"/> adds flames and embers
    /// over fire, sparks over live current, fumes and drops over poison and drops over tar; burning ground and live
    /// current light the scene through <see cref="EffectLightBuffer"/>. Zero allocations once built.
    /// </summary>
    public sealed class SurfaceVisuals : IDisposable
    {
        private static readonly ProfilerMarker TickMarker = new("Elements.SurfaceVisuals");
        private static readonly int MapId = Shader.PropertyToID("_SurfaceMap");
        private static readonly int MapInfoId = Shader.PropertyToID("_SurfaceMapInfo");
        private static readonly int MapGridId = Shader.PropertyToID("_SurfaceMapGrid");
        private static readonly int EdgeId = Shader.PropertyToID("_SurfaceEdge");
        /// <summary>B of a settled cell in the map texture (presence 1; the channel leaves room for the splash overshoot).</summary>
        public const byte PresenceFull = SurfaceMapTexture.PresenceFull;
        private const int Kinds = 7;
        /// <summary>A drying cell shrinks its puddle's edge by up to this much (metres) before it is gone.</summary>
        private const float Shrink = 0.8f;
        /// <summary>Draw order of the kinds that overlap at soft edges: liquids first, fire on top.</summary>
        private static readonly int[] SortingOrder = { 0, 5, 1, 0, 2, 4, 3 };

        private readonly SurfaceVisualConfig config;
        private readonly EffectLightBuffer lights;
        private readonly Mesh[] meshes = new Mesh[Kinds];
        private readonly MeshRenderer[] renderers = new MeshRenderer[Kinds];
        private readonly int[] quads = new int[Kinds];
        private readonly int[] pickedLights = new int[EffectLightBuffer.Capacity];
        private readonly float[] pickedDistSq = new float[EffectLightBuffer.Capacity];
        private SurfaceSystem system;
        private SurfaceMapTexture mapTexture;
        private GameObject root;
        private SurfaceParticles particles;
        private Vector3[] vertices;
        private int[] indices;
        private float[] emitA;
        private float[] emitB;
        private Transform focus;
        private Camera viewCamera;
        private bool shown;
        private bool lightsWritten;
        private bool disposed;
        // Edge override (benchmark A/B shots): negative = the config's value.
        private float softEdgeOverride = -1f;
        private float dangerSoftEdgeOverride = -1f;
        private float softEdgeRimOverride = -1f;

        /// <summary>Quads drawn this frame over all kinds (merged runs of tiles).</summary>
        public int ActiveCount { get; private set; }
        /// <summary>Cells holding a surface (what the look shows).</summary>
        public int AliveCount => system != null ? system.Map.OccupiedCells : 0;
        public int ParticlesEmittedThisFrame => particles != null ? particles.EmittedThisFrame : 0;
        public int LightsWritten { get; private set; }
        /// <summary>Texture uploads so far (tests: nothing uploads while nothing changes).</summary>
        public int Uploads => mapTexture != null ? mapTexture.Uploads : 0;
        /// <summary>Mesh rebuilds so far.</summary>
        public int MeshBuilds { get; private set; }

        public SurfaceVisuals(SurfaceVisualConfig config, EffectLightBuffer lights = null)
        {
            this.config = config;
            this.lights = lights;
        }

        /// <summary>The point lights are chosen around (the hero); the map window follows the camera.</summary>
        public void SetFocus(Transform target) => focus = target;

        /// <summary>The camera whose ground footprint the map window covers (default: the main camera).</summary>
        public void SetCamera(Camera target) => viewCamera = target;

        internal void Bind(SurfaceSystem surfaces)
        {
            system = surfaces;
        }

        // ── Frame ────────────────────────────────────────────────────────────────────────────

        public void Tick(float deltaTime)
        {
            if (disposed || system == null || config == null) return;
            SurfaceCellMap map = system.Map;
            if (map.ActiveChunks == 0 && !shown)
            {
                if (lightsWritten) ClearLights();
                return;
            }
            using var sample = TickMarker.Auto();
            EnsureBuilt(map);

            mapTexture.Update(map, system.Spills, config, system.Now, ViewCenter());
            if (mapTexture.TilesChanged) RebuildMeshes();
            PushGlobals();
            shown = map.ActiveChunks > 0;

            if (particles != null && deltaTime > 0f && map.OccupiedCells > 0) EmitParticles(map, deltaTime);
            WriteLights(map);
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
            PushGlobals();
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

        /// <summary>Hides every puddle at once (the map is redrawn from scratch on the next tick).</summary>
        public void Clear()
        {
            mapTexture?.Reset();
            for (int k = 0; k < Kinds; k++)
            {
                quads[k] = 0;
                if (renderers[k] != null) renderers[k].enabled = false;
            }
            ActiveCount = 0;
            shown = true;
            ClearLights();
        }

        // ── Queries (tests, debug) ───────────────────────────────────────────────────────────

        /// <summary>The mesh renderer of a kind, for checks of its material; null before anything was drawn.</summary>
        public MeshRenderer GetRenderer(SurfaceType type) =>
            type > SurfaceType.None && (int)type < Kinds ? renderers[(int)type] : null;

        /// <summary>Quads drawn for a kind (0 = nothing of it in view).</summary>
        public int QuadsOf(SurfaceType type) => type > SurfaceType.None && (int)type < Kinds ? quads[(int)type] : 0;

        /// <summary>Puddles (connected areas) of this kind and side the look shows.</summary>
        public int CountAlive(SurfaceType type, ElementOwner owner)
        {
            if (system == null || config == null || config.GetMaterial(type) == null) return 0;
            return system.CountOf(type, owner);
        }

        /// <summary>Puddles of this kind the look shows.</summary>
        public int CountAlive(SurfaceType type)
        {
            if (system == null || config == null || config.GetMaterial(type) == null) return 0;
            return system.CountOf(type);
        }

        /// <summary>The map texel of the cell under a world point (R kind and flags, G distance, B splash, A fade).</summary>
        public bool TryGetTexel(Vector3 point, out Color32 texel)
        {
            texel = default;
            return mapTexture != null && mapTexture.TryGetTexel(SurfaceCellMap.CellOf(point.x),
                SurfaceCellMap.CellOf(point.z), out texel);
        }

        // ── Building ─────────────────────────────────────────────────────────────────────────

        private void EnsureBuilt(SurfaceCellMap map)
        {
            if (mapTexture != null) return;
            mapTexture = new SurfaceMapTexture(config.mapWindowCells, config.mapWindowCells);
            // Worst case: every other tile of a row (no runs to merge).
            int maxQuads = (mapTexture.TilesX + 1) / 2 * mapTexture.TilesZ;
            vertices = new Vector3[maxQuads * 4];
            indices = new int[maxQuads * 6];
            emitA = new float[map.MaxChunks];
            emitB = new float[map.MaxChunks];

            root = new GameObject("Surface Visuals") { hideFlags = HideFlags.DontSave };
            particles = new SurfaceParticles(config, root.transform);
            for (int k = 1; k < Kinds; k++)
            {
                Material material = config.GetMaterial((SurfaceType)k);
                if (material == null) continue;
                var mesh = new Mesh { name = "Surface " + (SurfaceType)k, hideFlags = HideFlags.DontSave };
                mesh.MarkDynamic();
                var child = new GameObject("Surface " + (SurfaceType)k, typeof(MeshFilter), typeof(MeshRenderer));
                child.transform.SetParent(root.transform, false);
                child.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = child.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                renderer.allowOcclusionWhenDynamic = false;
                renderer.sortingOrder = SortingOrder[k];
                renderer.enabled = false;
                meshes[k] = mesh;
                renderers[k] = renderer;
            }
        }

        /// <summary>One mesh per kind: the tiles it reaches, merged into runs along each row.</summary>
        private void RebuildMeshes()
        {
            MeshBuilds++;
            int tilesX = mapTexture.TilesX;
            int tilesZ = mapTexture.TilesZ;
            float tile = SurfaceMapTexture.TileCells * SurfaceCellMap.CellSize;
            float originX = SurfaceCellMap.Origin + mapTexture.WindowX * SurfaceCellMap.CellSize;
            float originZ = SurfaceCellMap.Origin + mapTexture.WindowZ * SurfaceCellMap.CellSize;
            float y = config.height;
            var bounds = new Bounds(
                new Vector3(originX + tilesX * tile * 0.5f, y, originZ + tilesZ * tile * 0.5f),
                new Vector3(tilesX * tile, 0.2f, tilesZ * tile));
            ActiveCount = 0;

            for (int k = 1; k < Kinds; k++)
            {
                Mesh mesh = meshes[k];
                if (mesh == null) continue;
                byte bit = (byte)(1 << k);
                int count = 0;
                for (int tz = 0; tz < tilesZ; tz++)
                {
                    int tx = 0;
                    while (tx < tilesX)
                    {
                        if ((mapTexture.TileKinds(tx, tz) & bit) == 0)
                        {
                            tx++;
                            continue;
                        }
                        int start = tx;
                        while (tx < tilesX && (mapTexture.TileKinds(tx, tz) & bit) != 0) tx++;
                        float x0 = originX + start * tile;
                        float x1 = originX + tx * tile;
                        float z0 = originZ + tz * tile;
                        float z1 = z0 + tile;
                        int v = count * 4;
                        vertices[v] = new Vector3(x0, y, z0);
                        vertices[v + 1] = new Vector3(x0, y, z1);
                        vertices[v + 2] = new Vector3(x1, y, z1);
                        vertices[v + 3] = new Vector3(x1, y, z0);
                        int i = count * 6;
                        indices[i] = v;
                        indices[i + 1] = v + 1;
                        indices[i + 2] = v + 2;
                        indices[i + 3] = v;
                        indices[i + 4] = v + 2;
                        indices[i + 5] = v + 3;
                        count++;
                    }
                }

                quads[k] = count;
                ActiveCount += count;
                mesh.Clear(true);
                if (count == 0)
                {
                    renderers[k].enabled = false;
                    continue;
                }
                mesh.SetVertices(vertices, 0, count * 4, MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds);
                mesh.SetIndices(indices, 0, count * 6, MeshTopology.Triangles, 0, false);
                mesh.bounds = bounds;
                renderers[k].enabled = true;
            }
        }

        private void PushGlobals()
        {
            if (mapTexture == null) return;
            Shader.SetGlobalTexture(MapId, mapTexture.Texture);
            Shader.SetGlobalVector(MapInfoId, new Vector4(mapTexture.WindowX, mapTexture.WindowZ, mapTexture.Width,
                mapTexture.Height));
            Shader.SetGlobalVector(MapGridId, new Vector4(SurfaceCellMap.Origin, SurfaceCellMap.InvCellSize,
                SurfaceCellMap.DistanceRange, Shrink));
            Shader.SetGlobalVector(EdgeId, new Vector4(SoftEdgeWidth(false), SoftEdgeWidth(true), SoftEdgeRim(), 0f));
        }

        /// <summary>Where the camera looks at the ground (the middle of the map window).</summary>
        private Vector2 ViewCenter()
        {
            Camera cam = viewCamera != null ? viewCamera : Camera.main;
            if (cam != null)
            {
                Transform t = cam.transform;
                Vector3 p = t.position;
                Vector3 d = t.forward;
                if (d.y < -0.05f)
                {
                    float distance = -p.y / d.y;
                    return new Vector2(p.x + d.x * distance, p.z + d.z * distance);
                }
                return new Vector2(p.x, p.z);
            }
            if (focus != null)
            {
                Vector3 f = focus.position;
                return new Vector2(f.x, f.z);
            }
            return Vector2.zero;
        }

        // ── Particles ────────────────────────────────────────────────────────────────────────

        private void EmitParticles(SurfaceCellMap map, float dt)
        {
            particles.BeginFrame();
            float time = Time.timeSinceLevelLoad;
            const float cellArea = SurfaceCellMap.CellSize * SurfaceCellMap.CellSize;
            for (int i = 0; i < map.ActiveChunks; i++)
            {
                if (!particles.HasBudget) break;
                SurfaceCellMap.Chunk chunk = map.GetActive(i);
                if (chunk.Occupied == 0) continue;
                int slot = chunk.PoolIndex;
                float seed = chunk.X * 73.13f + chunk.Z * 19.71f;

                int fire = chunk.KindCount[(int)SurfaceType.Fire];
                if (fire > 0)
                {
                    // Flames rise in columns that hop to new cells, so the fire reads as tongues of flame.
                    float area = fire * cellArea;
                    int sources = Mathf.Clamp(Mathf.RoundToInt(area * config.flameSourcesPerSquareMetre), 1,
                        Mathf.Max(1, config.maxFlameSources));
                    float rate = Mathf.Min(sources * config.flamesPerSource, config.maxFlamesPerSecond);
                    emitA[slot] = Mathf.Min(4f, emitA[slot] + rate * dt);
                    while (emitA[slot] >= 1f)
                    {
                        if (!TryFlameSource(chunk, UnityEngine.Random.Range(0, sources), seed, time, out Vector2 at)) break;
                        if (!particles.Flame(at, config.flameColor)) break;
                        emitA[slot] -= 1f;
                    }
                    emitB[slot] = Mathf.Min(3f, emitB[slot] + config.embersPerSquareMetre * area * dt);
                    while (emitB[slot] >= 1f && TryRandomCell(chunk, SurfaceType.Fire, out Vector2 c)
                           && particles.Ember(c, 0.35f)) emitB[slot] -= 1f;
                    continue;
                }

                int electric = chunk.KindCount[(int)SurfaceType.ElectrifiedWater];
                if (electric > 0)
                {
                    // Bursts come faster from a chunk full of live water than from a corner of it.
                    emitA[slot] -= dt * Mathf.Clamp(electric / 48f, 0.35f, 1.5f);
                    if (emitA[slot] <= 0f)
                    {
                        emitA[slot] = UnityEngine.Random.Range(config.sparkBurstInterval.x, config.sparkBurstInterval.y);
                        if (TryRandomCell(chunk, SurfaceType.ElectrifiedWater, out Vector2 c)) particles.SparkBurst(c, 0.4f);
                    }
                    continue;
                }

                int poison = chunk.KindCount[(int)SurfaceType.Poison];
                if (poison > 0)
                {
                    float area = poison * cellArea;
                    emitA[slot] = Mathf.Min(3f, emitA[slot] + config.fumesPerSquareMetre * area * dt);
                    while (emitA[slot] >= 1f && TryRandomCell(chunk, SurfaceType.Poison, out Vector2 c)
                           && particles.Fume(c, 0.4f)) emitA[slot] -= 1f;
                    emitB[slot] = Mathf.Min(3f, emitB[slot] + config.poisonDropsPerSquareMetre * area * dt);
                    if (emitB[slot] >= 1f && TryRandomCell(chunk, SurfaceType.Poison, out Vector2 d)
                        && particles.DropBurst(d, 0.35f, config.poisonDropColor)) emitB[slot] -= 1f;
                    continue;
                }

                int tar = chunk.KindCount[(int)SurfaceType.Tar];
                if (tar > 0)
                {
                    emitB[slot] = Mathf.Min(2f, emitB[slot] + config.tarDropsPerSquareMetre * tar * cellArea * dt);
                    if (emitB[slot] >= 1f && TryRandomCell(chunk, SurfaceType.Tar, out Vector2 c)
                        && particles.DropBurst(c, 0.35f, config.tarDropColor)) emitB[slot] -= 1f;
                }
            }
        }

        /// <summary>
        /// Where flame column <paramref name="source"/> of a chunk stands now: a hashed burning cell that changes every
        /// 0.7–1.4 s (per column, out of step with the others). No state per column.
        /// </summary>
        private bool TryFlameSource(SurfaceCellMap.Chunk chunk, int source, float seed, float time, out Vector2 at)
        {
            float life = Mathf.Lerp(config.flameSourceLife.x, config.flameSourceLife.y, Hash(seed * 0.71f + source * 13.7f));
            float phase = Hash(seed * 0.19f + source * 3.1f);
            float epoch = Mathf.Floor(time / Mathf.Max(0.05f, life) + phase);
            float h1 = Hash(seed * 1.31f + source * 17.3f + epoch * 1.618f);
            float h2 = Hash(seed * 0.57f + source * 29.1f + epoch * 2.414f);
            if (!TryCellFrom(chunk, SurfaceType.Fire, (int)(h1 * SurfaceCellMap.ChunkCells), out at)) return false;
            float angle = h2 * Mathf.PI * 2f;
            at += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (0.18f * h1);
            return true;
        }

        private static bool TryRandomCell(SurfaceCellMap.Chunk chunk, SurfaceType type, out Vector2 at) =>
            TryCellFrom(chunk, type, UnityEngine.Random.Range(0, SurfaceCellMap.ChunkCells), out at);

        /// <summary>The centre of the first cell of the kind at or after <paramref name="start"/> (wrapping).</summary>
        private static bool TryCellFrom(SurfaceCellMap.Chunk chunk, SurfaceType type, int start, out Vector2 at)
        {
            byte value = (byte)type;
            for (int n = 0; n < SurfaceCellMap.ChunkCells; n++)
            {
                int local = (start + n) & (SurfaceCellMap.ChunkCells - 1);
                if (chunk.Type[local] != value) continue;
                at = SurfaceCellMap.CellCenter((chunk.X << SurfaceCellMap.ChunkShift) + (local & SurfaceCellMap.ChunkMask),
                    (chunk.Z << SurfaceCellMap.ChunkShift) + (local >> SurfaceCellMap.ChunkShift));
                return true;
            }
            at = default;
            return false;
        }

        // ── Lights ───────────────────────────────────────────────────────────────────────────

        /// <summary>The burning ground and live current nearest to the focus become effect lights (one per chunk).</summary>
        private void WriteLights(SurfaceCellMap map)
        {
            if (lights == null) return;
            lights.Clear();
            lightsWritten = true;
            int max = Mathf.Min(config.maxLights, EffectLightBuffer.Capacity);
            LightsWritten = 0;
            if (max <= 0 || (!system.HasAny(SurfaceType.Fire) && !system.HasAny(SurfaceType.ElectrifiedWater))) return;

            Vector3 f = focus != null ? focus.position : Vector3.zero;
            int found = 0;
            for (int i = 0; i < map.ActiveChunks; i++)
            {
                SurfaceCellMap.Chunk chunk = map.GetActive(i);
                if (chunk.KindCount[(int)SurfaceType.Fire] == 0 && chunk.KindCount[(int)SurfaceType.ElectrifiedWater] == 0)
                    continue;
                float half = SurfaceCellMap.ChunkSize * 0.5f;
                float dx = SurfaceCellMap.Origin + (chunk.X * SurfaceCellMap.ChunkSize + half) * SurfaceCellMap.CellSize - f.x;
                float dz = SurfaceCellMap.Origin + (chunk.Z * SurfaceCellMap.ChunkSize + half) * SurfaceCellMap.CellSize - f.z;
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
            float now = system.Now;
            for (int n = 0; n < found; n++)
            {
                SurfaceCellMap.Chunk chunk = map.GetActive(pickedLights[n]);
                bool fire = chunk.KindCount[(int)SurfaceType.Fire] >= chunk.KindCount[(int)SurfaceType.ElectrifiedWater];
                SurfaceType kind = fire ? SurfaceType.Fire : SurfaceType.ElectrifiedWater;
                if (!TryCentroid(chunk, kind, now, out Vector2 center, out float area, out float fresh)) continue;
                float radiusOfArea = Mathf.Sqrt(area / Mathf.PI);
                float radius = radiusOfArea + config.lightReach;
                float seed = chunk.X * 37.1f + chunk.Z * 11.3f;
                if (fire)
                {
                    float size = Mathf.Clamp(radiusOfArea / 1.5f, 0.5f, 1.3f);
                    float flicker = 1f + config.fireLightFlicker * (Mathf.PerlinNoise(time * 6.3f, seed) * 2f - 1f);
                    float intensity = config.fireLightIntensity * size * flicker * (1f + fresh);
                    if (lights.Add(new Vector3(center.x, config.fireLightHeight, center.y), radius,
                            config.fireLightColor, intensity, config.fireLightHaze)) LightsWritten++;
                }
                else
                {
                    // Strobes with the veins of the shader (re-seeded 13 times a second).
                    float jump = Mathf.Floor(time * 13f);
                    float strobe = 0.45f + 0.55f * Hash(jump + seed);
                    float intensity = config.electricLightIntensity * strobe * (1f + fresh * 1.5f);
                    if (lights.Add(new Vector3(center.x, config.electricLightHeight, center.y), radius,
                            config.electricLightColor, intensity, config.electricLightHaze)) LightsWritten++;
                }
            }
        }

        /// <summary>
        /// Centre and area of a kind's cells in a chunk, faded by drying; <paramref name="fresh"/> is the share of them
        /// that just appeared or changed (the light flares with them).
        /// </summary>
        private bool TryCentroid(SurfaceCellMap.Chunk chunk, SurfaceType kind, float now, out Vector2 center,
            out float area, out float fresh)
        {
            byte value = (byte)kind;
            float sumX = 0f, sumZ = 0f, weight = 0f, flare = 0f;
            int count = 0;
            float fade = Mathf.Max(0.01f, config.fadeSeconds);
            float flash = Mathf.Max(0.01f, config.flashSeconds);
            for (int local = 0; local < SurfaceCellMap.ChunkCells; local++)
            {
                if (chunk.Type[local] != value) continue;
                float w = Mathf.Clamp01((chunk.Expire[local] - now) / fade);
                sumX += (local & SurfaceCellMap.ChunkMask) * w;
                sumZ += (local >> SurfaceCellMap.ChunkShift) * w;
                weight += w;
                flare += Mathf.Clamp01(1f - (now - chunk.Changed[local]) / flash);
                count++;
            }
            if (count == 0 || weight <= 0.01f)
            {
                center = default;
                area = 0f;
                fresh = 0f;
                return false;
            }
            int bx = chunk.X << SurfaceCellMap.ChunkShift;
            int bz = chunk.Z << SurfaceCellMap.ChunkShift;
            center = new Vector2(SurfaceCellMap.Origin + (bx + sumX / weight + 0.5f) * SurfaceCellMap.CellSize,
                SurfaceCellMap.Origin + (bz + sumZ / weight + 0.5f) * SurfaceCellMap.CellSize);
            area = weight * SurfaceCellMap.CellSize * SurfaceCellMap.CellSize;
            fresh = flare / count;
            return true;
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

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearLights();
            particles?.Dispose();
            particles = null;
            for (int k = 0; k < Kinds; k++)
            {
                if (meshes[k] == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(meshes[k]);
                else UnityEngine.Object.DestroyImmediate(meshes[k]);
                meshes[k] = null;
                renderers[k] = null;
            }
            if (root != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(root);
                else UnityEngine.Object.DestroyImmediate(root);
            }
            root = null;
            mapTexture?.Dispose();
            mapTexture = null;
            ActiveCount = 0;
        }
    }
}

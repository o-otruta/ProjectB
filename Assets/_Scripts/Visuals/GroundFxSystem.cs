using System;
using UnityEngine;
using UnityEngine.Rendering;
using VContainer.Unity;

namespace ProjectB.Visuals
{
    /// <summary>Run-scoped renderer. The pool owns the visuals and validates generations on recycled handles.</summary>
    public sealed class GroundFxSystem : ILateTickable, IDisposable
    {
        private static readonly int FillId = Shader.PropertyToID("_FillColor");
        private static readonly int RimId = Shader.PropertyToID("_RimColor");
        private static readonly int GeometryId = Shader.PropertyToID("_Geometry");
        private static readonly int StateId = Shader.PropertyToID("_State");
        private static readonly int StyleId = Shader.PropertyToID("_Style");

        private struct Zone
        {
            public MeshRenderer Renderer;
            public Transform Transform;
            public GameObject Object;
            public GameObject OwnerObject;
            public GroundFxRequest Request;
            public int Handle;
            public int Older;
            public int Newer;
            public float Age;
            public float LastFillScale;
            public bool HasOwner;
            public bool Dirty;
        }

        private readonly GroundFxConfig config;
        private readonly GameObject root;
        private readonly Mesh quad;
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private readonly Zone[] zones;
        private readonly int[] freeSlots;
        private readonly ParticleSystem bubbles;
        private int freeCount;
        private int newest = -1;
        private int generation;
        private bool disposed;

        public int ActiveCount => zones.Length - freeCount;
        public int Capacity => zones.Length;
        public Color GetRimColor(GroundFxPalette palette) => config.GetColors(palette).Rim;
        public int ExplosionParticles => Mathf.Clamp(config.explosionParticles, 6, 10);

        public GroundFxSystem(GroundFxConfig config)
        {
            this.config = config;
            freeCount = Mathf.Clamp(config.capacity, 1, 1024);
            zones = new Zone[freeCount];
            freeSlots = new int[freeCount];

            root = new GameObject("GroundFX") { hideFlags = HideFlags.DontSave };
            quad = new Mesh { name = "GroundFX Quad", hideFlags = HideFlags.DontSave };
            quad.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f),
                new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) };
            quad.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            quad.UploadMeshData(true);

            for (int i = 0; i < zones.Length; i++)
            {
                var child = new GameObject("GroundFX Quad", typeof(MeshFilter), typeof(MeshRenderer));
                child.SetActive(false);
                child.transform.SetParent(root.transform, false);
                child.GetComponent<MeshFilter>().sharedMesh = quad;
                var renderer = child.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = config.material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                zones[i].Renderer = renderer;
                zones[i].Object = child;
                zones[i].Transform = child.transform;
                freeSlots[i] = zones.Length - 1 - i;
            }

            if (config.bubbleMaterial != null)
            {
                var child = new GameObject("GroundFX Bubbles");
                child.transform.SetParent(root.transform, false);
                bubbles = child.AddComponent<ParticleSystem>();
                bubbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = bubbles.main;
                main.playOnAwake = false;
                main.loop = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = config.bubbleCapacity;
                var emission = bubbles.emission;
                emission.enabled = false;
                var shape = bubbles.shape;
                shape.enabled = false;
                var renderer = child.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                renderer.sharedMaterial = config.bubbleMaterial;
                renderer.enableGPUInstancing = true;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        public int Spawn(in GroundFxRequest request)
        {
            if (disposed || config.material == null || freeCount == 0) return 0;
            if (!IsDanger(request.Palette) && freeCount <= Mathf.Min(config.dangerReserve, zones.Length - 1)) return 0;

            int index = freeSlots[--freeCount];
            ref Zone zone = ref zones[index];
            generation = generation == 0x1fffff ? 1 : generation + 1;
            zone.Handle = (generation << 10) | index;
            zone.Request = request;
            zone.OwnerObject = request.Owner != null ? request.Owner.gameObject : null;
            zone.HasOwner = zone.OwnerObject != null;
            zone.Age = 0f;
            zone.LastFillScale = -1f;
            zone.Newer = -1;
            zone.Older = newest;
            if (newest >= 0) zones[newest].Newer = index;
            newest = index;

            SetTransform(ref zone);
            PushProperties(ref zone, 1f);
            zone.Object.SetActive(true);
            return zone.Handle;
        }

        public int SpawnWave(Vector3 position, float radius, GroundFxPalette palette, float duration = 0f, Transform owner = null)
        {
            return Spawn(new GroundFxRequest(owner, position, radius, palette, GroundFxMotion.Wave,
                duration > 0f ? duration : config.explosionDuration) { Shape = GroundFxShape.Ring });
        }

        public void Update(int handle, Vector3 position, float radius)
        {
            if (!TryGetIndex(handle, out int index)) return;
            ref Zone zone = ref zones[index];
            position.y = 0f;
            Vector3 previous = zone.Request.Position;
            if (previous.x != position.x || previous.z != position.z)
            {
                zone.Request.Position = position;
                zone.Transform.position = new Vector3(position.x, config.floorOffset, position.z);
            }
            if (zone.Request.Radius != radius)
            {
                zone.Request.Radius = radius;
                SetTransform(ref zone);
                zone.Dirty = true;
            }
        }

        public void SetPalette(int handle, GroundFxPalette palette)
        {
            if (!TryGetIndex(handle, out int index)) return;
            zones[index].Request.Palette = palette;
            zones[index].Dirty = true;
        }

        /// <summary>Changes colours and motion of a live zone (a steam cloud electrified or calming down, 21.7c).</summary>
        public void SetStyle(int handle, GroundFxPalette palette, GroundFxMotion motion)
        {
            if (!TryGetIndex(handle, out int index)) return;
            ref Zone zone = ref zones[index];
            if (zone.Request.Palette == palette && zone.Request.Motion == motion) return;
            zone.Request.Palette = palette;
            zone.Request.Motion = motion;
            zone.Dirty = true;
        }

        /// <summary>
        /// Sets how long a timed zone has left (a steam cloud refreshed or electrified, 21.7c). The zone fades
        /// out at the new end; it is still released by its owner.
        /// </summary>
        public void SetRemaining(int handle, float remaining)
        {
            if (!TryGetIndex(handle, out int index)) return;
            ref Zone zone = ref zones[index];
            float duration = zone.Age + Mathf.Max(0f, remaining);
            if (Mathf.Abs(zone.Request.Duration - duration) < 0.01f) return;
            zone.Request.Duration = duration;
            zone.Dirty = true;
        }

        public void Impact(ref int handle)
        {
            if (TryGetIndex(handle, out int index))
            {
                ref Zone zone = ref zones[index];
                zone.Request.Motion = GroundFxMotion.Impact;
                zone.Request.Duration = config.impactDuration;
                zone.Request.Owner = null;
                zone.OwnerObject = null;
                zone.HasOwner = false;
                zone.Age = 0f;
                zone.Dirty = true;
            }
            handle = 0;
        }

        public void Release(ref int handle)
        {
            Release(handle);
            handle = 0;
        }

        public void Release(int handle)
        {
            if (TryGetIndex(handle, out int index)) ReturnSlot(index);
        }

        public void EmitBubble(int handle)
        {
            if (bubbles == null || !TryGetIndex(handle, out int index)) return;
            ref Zone zone = ref zones[index];
            float angle = zone.Age * 11f + (handle & 31);
            float distance = zone.Request.Radius * (0.38f + 0.40f * Mathf.Abs(Mathf.Sin(angle * 1.7f)));
            Vector3 position = zone.Transform.position + new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);
            Color bubbleColor = config.GetColors(zone.Request.Palette).Rim;
            bubbleColor.a = config.bubbleOpacity;
            bubbles.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = Vector3.up * config.bubbleSpeed,
                startSize = config.bubbleSize,
                startLifetime = config.bubbleLifetime,
                startColor = bubbleColor,
                randomSeed = (uint)handle
            }, 1);
        }

        public void LateTick() => Tick(Time.deltaTime);

        public void Tick(float deltaTime)
        {
            if (disposed) return;
            int largeFills = 0;
            for (int index = newest; index >= 0;)
            {
                ref Zone zone = ref zones[index];
                int older = zone.Older;
                zone.Age += deltaTime;
                GroundFxMotion motion = zone.Request.Motion;
                bool oneShot = motion == GroundFxMotion.Wave || motion == GroundFxMotion.Impact;
                GameObject owner = zone.OwnerObject;

                if ((zone.HasOwner && (owner == null || !owner.activeInHierarchy)) ||
                    (oneShot && zone.Age >= zone.Request.Duration))
                {
                    ReturnSlot(index);
                }
                else
                {
                    float fillScale = 1f;
                    float extent = zone.Request.Radius + zone.Request.Length * 0.5f;
                    if (extent > config.largeRadius)
                    {
                        fillScale = config.largeRadius / extent;
                        if (motion != GroundFxMotion.Outline && !oneShot && largeFills++ >= config.maxLargeFills)
                            fillScale = 0f;
                    }

                    float previousAge = zone.Age - deltaTime;
                    bool animating = motion switch
                    {
                        GroundFxMotion.Telegraph or GroundFxMotion.Wave or GroundFxMotion.Impact => true,
                        GroundFxMotion.Outline => previousAge < Mathf.Min(config.skyfallPulseDuration, zone.Request.Duration),
                        _ => previousAge < config.fieldFadeDuration ||
                             (zone.Request.Duration > 0f && previousAge < zone.Request.Duration &&
                              zone.Age >= zone.Request.Duration - config.fieldFadeDuration)
                    };
                    if (zone.Dirty || (animating && deltaTime > 0f) || fillScale != zone.LastFillScale)
                        PushProperties(ref zone, fillScale);
                }

                index = older;
            }
        }

        public Transform GetVisualTransform(int handle) =>
            TryGetIndex(handle, out int index) ? zones[index].Transform : null;

        private bool TryGetIndex(int handle, out int index)
        {
            index = handle & 1023;
            return !disposed && handle > 0 && index < zones.Length && zones[index].Handle == handle;
        }

        private void ReturnSlot(int index)
        {
            ref Zone zone = ref zones[index];
            if (zone.Newer >= 0) zones[zone.Newer].Older = zone.Older;
            else newest = zone.Older;
            if (zone.Older >= 0) zones[zone.Older].Newer = zone.Newer;
            zone.Object.SetActive(false);
            zone.Handle = 0;
            zone.Request = default;
            zone.OwnerObject = null;
            freeSlots[freeCount++] = index;
        }

        private void SetTransform(ref Zone zone)
        {
            GroundFxRequest request = zone.Request;
            float diameter = 2f * Mathf.Max(0.01f, request.Radius);
            Vector3 position = request.Position;
            position.y = config.floorOffset;
            zone.Transform.SetPositionAndRotation(position, Quaternion.Euler(0f, request.YawDegrees, 0f));
            zone.Transform.localScale = new Vector3(diameter, 1f, diameter + Mathf.Max(0f, request.Length));
        }

        private void PushProperties(ref Zone zone, float fillScale)
        {
            GroundFxRequest request = zone.Request;
            GroundFxColors colors = config.GetColors(request.Palette);
            bool telegraph = request.Motion == GroundFxMotion.Telegraph;
            bool impact = request.Motion == GroundFxMotion.Impact;
            bool wave = request.Motion == GroundFxMotion.Wave;
            float progress = request.Duration > 0f ? Mathf.Clamp01(zone.Age / request.Duration) : 1f;
            float alpha = 1f;
            if (impact || wave)
            {
                alpha = 1f - progress * progress;
            }
            else if (request.Motion is GroundFxMotion.Field or GroundFxMotion.Puddle or
                     GroundFxMotion.Vortex or GroundFxMotion.SoftPuddle or GroundFxMotion.Electric)
            {
                alpha = Mathf.Clamp01(zone.Age / config.fieldFadeDuration);
                if (request.Duration > 0f)
                    alpha = Mathf.Min(alpha, Mathf.Clamp01((request.Duration - zone.Age) / config.fieldFadeDuration));
            }
            // The disc under a steam cloud (and the poison palette since 19.4) keeps its own fill alpha, not the field limit.
            bool surface = (request.Motion is GroundFxMotion.SoftPuddle or GroundFxMotion.Electric) &&
                           IsSurface(request.Palette);
            float fillAlpha = telegraph || surface ? colors.Fill.a : Mathf.Min(config.fieldFillLimit, colors.Fill.a);
            colors.Fill.a = (impact || wave || request.Motion == GroundFxMotion.Outline) ? 0f : fillAlpha * fillScale;
            if (impact && request.Palette == GroundFxPalette.Danger) colors.Rim = config.impactRim;
            if (wave && config.waveFlashFraction > 0f)
            {
                float flash = 1f - Mathf.Clamp01(progress / config.waveFlashFraction);
                flash *= flash;
                if (flash > 0.001f)
                {
                    Color white = config.impactRim;
                    float boost = 1f + config.waveFlashBoost * flash;
                    colors.Rim.r = Mathf.Lerp(colors.Rim.r, white.r * boost, flash);
                    colors.Rim.g = Mathf.Lerp(colors.Rim.g, white.g * boost, flash);
                    colors.Rim.b = Mathf.Lerp(colors.Rim.b, white.b * boost, flash);
                    colors.Rim.a = Mathf.Lerp(colors.Rim.a, Mathf.Max(colors.Rim.a, white.a), flash);
                }
            }
            float pulse = request.Motion == GroundFxMotion.Outline && request.Duration > 0f
                ? 1f - Mathf.Clamp01(zone.Age / Mathf.Min(config.skyfallPulseDuration, request.Duration)) : 0f;
            float rimFadeStart = Mathf.Max(0.1f, config.rimFadeRadius);
            float rimScale = IsDanger(request.Palette) ? 1f :
                rimFadeStart / Mathf.Max(rimFadeStart, request.Radius + request.Length * 0.5f);
            colors.Rim.a = Mathf.Min(config.rimAlphaLimit, colors.Rim.a * (1f + pulse * 0.25f)) * rimScale;

            properties.SetColor(FillId, colors.Fill);
            properties.SetColor(RimId, colors.Rim);
            properties.SetVector(GeometryId, new Vector4(request.Radius, request.InnerRadius, request.Length,
                Mathf.Clamp(request.AngleDegrees, 1f, 359f) * (0.5f * Mathf.Deg2Rad)));
            float animationProgress = request.Motion == GroundFxMotion.Outline ? pulse : progress;
            properties.SetVector(StateId, new Vector4(animationProgress, alpha, (zone.Handle >> 10) & 255, (float)request.Shape));
            properties.SetVector(StyleId, new Vector4(config.voxelSize, config.rimWidth, config.waveWidth, (float)request.Motion));
            zone.Renderer.SetPropertyBlock(properties);
            zone.LastFillScale = fillScale;
            zone.Dirty = false;
        }

        private static bool IsDanger(GroundFxPalette palette) =>
            palette is GroundFxPalette.Danger or GroundFxPalette.FrostDanger;

        private static bool IsSurface(GroundFxPalette palette) =>
            palette is GroundFxPalette.Poison or GroundFxPalette.Steam;

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            freeCount = zones.Length;
            if (root != null) root.SetActive(false);
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(root);
                UnityEngine.Object.Destroy(quad);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(quad);
            }
        }
    }
}

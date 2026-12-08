using System;
using ProjectB.Visuals;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectB.Elements
{
    /// <summary>
    /// Sprint 21.7c: steam clouds. A cloud is a disc above the floor: a soft GroundFX disc marks the area and shared
    /// particle systems fill it (<see cref="ParticleSystem.Emit(ParticleSystem.EmitParams, int)"/> with a frame budget,
    /// no objects per cloud): soft puffs of steam that swell, turn and fade (21.7g; voxel cubes read as square
    /// glitches from above), and in electrified steam glowing sparks and forked lightning flashing in the air. Clouds
    /// do not drift. Lightning electrifies steam for a while. At most <see cref="ReactionConfig.maxClouds"/>; a new one
    /// over the limit replaces the oldest. Zero allocations after the particle systems are built.
    /// </summary>
    public sealed class CloudSystem : IDisposable
    {
        private static readonly ProfilerMarker TickMarker = new("Elements.Clouds");

        private struct Cloud
        {
            public bool Active;
            public CloudType Type;
            public ElementOwner Owner;
            public Vector2 Center;
            public float Radius;
            public float Potency;
            public float Remaining;
            public float ElectrifiedRemaining;
            public float Age;
            /// <summary>Seconds to the next lightning flash of electrified steam.</summary>
            public float BoltTimer;
            public int Key;
            public int GroundFx;
            public float EmitCarry;
        }

        private readonly ElementalSystem host;
        private readonly ReactionConfig rc;
        private readonly GroundFxSystem groundFx;
        private readonly Cloud[] clouds;
        private ParticleSystem particles;
        private ParticleSystem sparks;
        private ParticleSystem bolts;
        private GameObject root;
        private bool particlesBuilt;
        private int nextKey = -1;
        // The puff budget is per tick (one tick a frame), not per Time.frameCount: deterministic in EditMode tests.
        private int puffsThisFrame;
        private bool disposed;

        public int ActiveCount { get; private set; }
        public int Capacity => clouds.Length;
        /// <summary>Steam puffs alive (tests, debug).</summary>
        public int PuffCount => particles != null ? particles.particleCount : 0;
        /// <summary>Sparks of electrified steam alive (tests, debug).</summary>
        public int SparkCount => sparks != null ? sparks.particleCount : 0;
        /// <summary>Lightning flashes of electrified steam alive (tests, debug).</summary>
        public int BoltCount => bolts != null ? bolts.particleCount : 0;

        internal CloudSystem(ElementalSystem host, ReactionConfig config, GroundFxSystem groundFx)
        {
            this.host = host;
            rc = config != null ? config : ReactionConfig.Default;
            this.groundFx = groundFx;
            clouds = new Cloud[Mathf.Clamp(rc.maxClouds, 1, 32)];
        }

        /// <summary>
        /// Places a cloud. A cloud of the same type and owner overlapping enough merges with it (steam from several
        /// puddles boiling at once stays one cloud). Returns the cloud key.
        /// </summary>
        public int Create(CloudType type, Vector3 center, float radius, float duration, ElementOwner owner, float potency) =>
            Create(type, SurfaceSystem.ToXZ(center), radius, duration, owner, potency);

        internal int Create(CloudType type, Vector2 center, float radius, float duration, ElementOwner owner, float potency)
        {
            if (disposed || type == CloudType.None || radius <= 0f || duration <= 0f) return 0;

            int slot = FindMergeTarget(type, owner, center, radius);
            if (slot >= 0)
            {
                ref Cloud m = ref clouds[slot];
                float overlap = SurfaceRules.OverlapArea(m.Center, m.Radius, center, radius);
                m.Center = SurfaceRules.MergedCenter(m.Center, m.Radius, center, radius);
                m.Radius = SurfaceRules.MergedRadius(m.Radius, radius, overlap, rc.mergeMaxGrowth);
                m.Remaining = Mathf.Max(m.Remaining, duration);
                m.Potency = Mathf.Max(m.Potency, potency);
                if (type == CloudType.ElectrifiedSteam) m.ElectrifiedRemaining = Mathf.Max(m.ElectrifiedRemaining, rc.electrifyDuration);
                if (groundFx != null && m.GroundFx != 0)
                {
                    groundFx.Update(m.GroundFx, new Vector3(m.Center.x, 0f, m.Center.y), m.Radius);
                    groundFx.SetRemaining(m.GroundFx, m.Remaining);
                }
                return m.Key;
            }

            slot = AllocateSlot();
            ref Cloud c = ref clouds[slot];
            c.Active = true;
            c.Type = type;
            c.Owner = owner;
            c.Center = center;
            c.Radius = radius;
            c.Potency = Mathf.Max(0f, potency);
            c.Remaining = duration;
            c.ElectrifiedRemaining = type == CloudType.ElectrifiedSteam ? rc.electrifyDuration : 0f;
            c.Age = 0f;
            c.BoltTimer = 0f;
            c.Key = NextKey();
            c.EmitCarry = 1f;
            ActiveCount++;
            if (groundFx != null)
            {
                c.GroundFx = groundFx.Spawn(new GroundFxRequest(null, new Vector3(center.x, 0f, center.y), radius,
                    GroundFxPalette.Steam, MotionFor(type), duration));
            }
            return c.Key;
        }

        /// <summary>Lightning electrifies steam it touches; other elements leave clouds alone.</summary>
        internal void Touch(Element element, Vector2 center, float radius, ElementOwner owner, float potency)
        {
            if (element != Element.Lightning || ActiveCount == 0) return;
            for (int slot = 0; slot < clouds.Length; slot++)
            {
                ref Cloud c = ref clouds[slot];
                if (!c.Active || !SurfaceRules.Touches(center, radius, c.Center, c.Radius)) continue;
                if (SurfaceRules.ResolveCloud(c.Type, element) != SurfaceChange.Electrify) continue;

                c.Owner = SurfaceRules.Combine(c.Owner, owner);
                c.Potency = Mathf.Max(c.Potency, potency);
                c.ElectrifiedRemaining = Mathf.Max(c.ElectrifiedRemaining, rc.electrifyDuration);
                if (c.Type == CloudType.ElectrifiedSteam) continue;

                Retype(slot, CloudType.ElectrifiedSteam);
                host?.RecordReaction(ReactionId.Electrify, new Vector3(c.Center.x, 0f, c.Center.y), c.Radius);
            }
        }

        /// <summary>Clouds containing the point, written from <paramref name="start"/>; returns how many were written.</summary>
        public int Query(Vector3 point, EnvironmentContact[] buffer, int start)
        {
            if (ActiveCount == 0 || buffer == null) return 0;
            Vector2 p = SurfaceSystem.ToXZ(point);
            int written = 0;
            for (int slot = 0; slot < clouds.Length && start + written < buffer.Length; slot++)
            {
                ref Cloud c = ref clouds[slot];
                if (!c.Active || !SurfaceRules.Contains(c.Center, c.Radius, p)) continue;
                buffer[start + written] = new EnvironmentContact
                {
                    Surface = SurfaceType.None,
                    Cloud = c.Type,
                    Owner = c.Owner,
                    Potency = c.Potency,
                    Key = c.Key
                };
                written++;
            }
            return written;
        }

        /// <summary>Element of the newest cloud around the point.</summary>
        public bool TryGetElementAt(Vector3 point, out Element element)
        {
            bool found = TryGetNewestAt(point, out CloudType type);
            element = found ? SurfaceRules.ElementOf(type) : Element.None;
            return found;
        }

        /// <summary>The newest cloud around the point (projectile imbue, totems, 21.7d).</summary>
        public bool TryGetNewestAt(Vector3 point, out CloudType type)
        {
            int slot = NewestSlotAt(SurfaceSystem.ToXZ(point));
            type = slot >= 0 ? clouds[slot].Type : CloudType.None;
            return slot >= 0;
        }

        /// <summary>Elemental Vortex (21.7d): a tornado draws in the newest cloud around it and returns its type.</summary>
        public CloudType AbsorbAt(Vector3 point, out float radius)
        {
            int slot = NewestSlotAt(SurfaceSystem.ToXZ(point));
            radius = slot >= 0 ? clouds[slot].Radius : 0f;
            if (slot < 0) return CloudType.None;
            CloudType type = clouds[slot].Type;
            Remove(slot);
            return type;
        }

        /// <summary>
        /// Black Hole (21.7d): clouds whose edge is inside <paramref name="radius"/> drift towards the centre by up to
        /// <paramref name="step"/> metres. Returns how many moved.
        /// </summary>
        public int Pull(Vector3 center, float radius, float step)
        {
            if (disposed || ActiveCount == 0 || step <= 0f) return 0;
            Vector2 target = SurfaceSystem.ToXZ(center);
            int moved = 0;
            for (int slot = 0; slot < clouds.Length; slot++)
            {
                ref Cloud c = ref clouds[slot];
                if (!c.Active) continue;
                Vector2 toCenter = target - c.Center;
                float distance = toCenter.magnitude;
                if (distance < 0.05f || distance - c.Radius > radius) continue;
                c.Center += toCenter * (Mathf.Min(step, distance) / distance);
                if (groundFx != null && c.GroundFx != 0)
                {
                    groundFx.Update(c.GroundFx, new Vector3(c.Center.x, 0f, c.Center.y), c.Radius);
                }
                moved++;
            }
            return moved;
        }

        private int NewestSlotAt(Vector2 p)
        {
            if (ActiveCount == 0) return -1;
            int best = -1;
            float youngest = float.MaxValue;
            for (int slot = 0; slot < clouds.Length; slot++)
            {
                ref Cloud c = ref clouds[slot];
                if (!c.Active || c.Age >= youngest || !SurfaceRules.Contains(c.Center, c.Radius, p)) continue;
                youngest = c.Age;
                best = slot;
            }
            return best;
        }

        public int CountOf(CloudType type)
        {
            int count = 0;
            for (int i = 0; i < clouds.Length; i++)
            {
                if (clouds[i].Active && clouds[i].Type == type) count++;
            }
            return count;
        }

        public bool TryGetCloud(int slot, out CloudType type, out ElementOwner owner, out Vector3 center, out float radius)
        {
            if (slot < 0 || slot >= clouds.Length || !clouds[slot].Active)
            {
                type = CloudType.None;
                owner = ElementOwner.Hero;
                center = default;
                radius = 0f;
                return false;
            }
            ref Cloud c = ref clouds[slot];
            type = c.Type;
            owner = c.Owner;
            center = new Vector3(c.Center.x, 0f, c.Center.y);
            radius = c.Radius;
            return true;
        }

        public void Tick(float deltaTime)
        {
            if (disposed || deltaTime <= 0f || ActiveCount == 0) return;
            using var sample = TickMarker.Auto();
            puffsThisFrame = 0;

            for (int slot = 0; slot < clouds.Length; slot++)
            {
                ref Cloud c = ref clouds[slot];
                if (!c.Active) continue;
                c.Age += deltaTime;
                c.Remaining -= deltaTime;
                if (c.Remaining <= 0f)
                {
                    Remove(slot);
                    continue;
                }

                if (c.Type == CloudType.ElectrifiedSteam)
                {
                    c.ElectrifiedRemaining -= deltaTime;
                    if (c.ElectrifiedRemaining <= 0f) Retype(slot, CloudType.Steam);
                }

                EmitPuffs(ref c, deltaTime);
                if (c.Type == CloudType.ElectrifiedSteam) EmitBolts(ref c, deltaTime);
            }
        }

        public void Clear()
        {
            for (int slot = 0; slot < clouds.Length; slot++)
            {
                if (clouds[slot].Active) Remove(slot);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            Clear();
            disposed = true;
            if (root == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(root);
            else UnityEngine.Object.DestroyImmediate(root);
            root = null;
            particles = null;
            sparks = null;
            bolts = null;
        }

        private int FindMergeTarget(CloudType type, ElementOwner owner, Vector2 center, float radius)
        {
            int best = -1;
            float bestOverlap = rc.mergeOverlap;
            for (int slot = 0; slot < clouds.Length; slot++)
            {
                ref Cloud c = ref clouds[slot];
                if (!c.Active || c.Type != type || c.Owner != owner) continue;
                float overlap = SurfaceRules.OverlapFraction(center, radius, c.Center, c.Radius);
                if (overlap >= bestOverlap && overlap > 0f)
                {
                    bestOverlap = overlap;
                    best = slot;
                }
            }
            return best;
        }

        private int AllocateSlot()
        {
            int oldest = 0;
            for (int i = 0; i < clouds.Length; i++)
            {
                if (!clouds[i].Active) return i;
                if (clouds[i].Age > clouds[oldest].Age) oldest = i;
            }
            Remove(oldest);
            return oldest;
        }

        private void Retype(int slot, CloudType type)
        {
            ref Cloud c = ref clouds[slot];
            c.Type = type;
            c.Key = NextKey();
            if (type != CloudType.ElectrifiedSteam) c.ElectrifiedRemaining = 0f;
            if (groundFx != null && c.GroundFx != 0)
            {
                groundFx.SetStyle(c.GroundFx, GroundFxPalette.Steam, MotionFor(type));
                groundFx.SetRemaining(c.GroundFx, c.Remaining);
            }
        }

        private void Remove(int slot)
        {
            ref Cloud c = ref clouds[slot];
            if (!c.Active) return;
            if (groundFx != null && c.GroundFx != 0) groundFx.Release(ref c.GroundFx);
            c = default;
            ActiveCount--;
        }

        private int NextKey()
        {
            // Odd keys for clouds, even for surfaces: a cloud and a surface never share a key in an enemy's signature.
            nextKey = nextKey >= int.MaxValue - 2 ? 1 : nextKey + 2;
            return nextKey;
        }

        private static GroundFxMotion MotionFor(CloudType type) =>
            type == CloudType.ElectrifiedSteam ? GroundFxMotion.Electric : GroundFxMotion.SoftPuddle;

        // ── Puffs, sparks and lightning ──────────────────────────────────────────────────────

        private void EmitPuffs(ref Cloud c, float deltaTime)
        {
            if (!EnsureParticles()) return;

            float area = Mathf.PI * c.Radius * c.Radius;
            // Fade the puffing out with the cloud, so it does not vanish mid-puff.
            float fade = Mathf.Clamp01(c.Remaining / 0.6f);
            c.EmitCarry = Mathf.Min(3f, c.EmitCarry + deltaTime * rc.cloudPuffsPerSquareMetre * area * fade);
            bool electrified = c.Type == CloudType.ElectrifiedSteam;
            while (c.EmitCarry >= 1f && puffsThisFrame < rc.cloudPuffsPerFrame)
            {
                c.EmitCarry -= 1f;
                puffsThisFrame++;
                if (electrified && UnityEngine.Random.value < 0.3f) EmitSpark(in c);
                else EmitPuff(in c, electrified);
            }
        }

        private void EmitPuff(in Cloud c, bool electrified)
        {
            if (particles == null) return;
            // Big puffs start well inside the rim, so the mist stays over the cloud and overlapping puffs merge.
            Vector2 offset = UnityEngine.Random.insideUnitCircle * (c.Radius * 0.7f);
            var p = new ParticleSystem.EmitParams
            {
                position = new Vector3(c.Center.x + offset.x, UnityEngine.Random.Range(0.3f, 1f), c.Center.y + offset.y),
                velocity = new Vector3(offset.x * 0.06f, UnityEngine.Random.Range(0.2f, 0.45f), offset.y * 0.06f),
                startSize = UnityEngine.Random.Range(rc.cloudPuffSize.x, rc.cloudPuffSize.y),
                startLifetime = UnityEngine.Random.Range(rc.cloudPuffLifetime.x, rc.cloudPuffLifetime.y),
                startColor = electrified ? rc.electrifiedPuffColor : rc.steamPuffColor,
                rotation = UnityEngine.Random.Range(0f, 360f),
                angularVelocity = UnityEngine.Random.Range(-rc.cloudPuffSpin, rc.cloudPuffSpin)
            };
            particles.Emit(p, 1);
        }

        private void EmitSpark(in Cloud c)
        {
            ParticleSystem system = sparks != null ? sparks : particles;
            if (system == null) return;
            Vector2 offset = UnityEngine.Random.insideUnitCircle * (c.Radius * 0.8f);
            Vector3 direction = UnityEngine.Random.onUnitSphere;
            var p = new ParticleSystem.EmitParams
            {
                position = new Vector3(c.Center.x + offset.x, UnityEngine.Random.Range(0.2f, 1f), c.Center.y + offset.y),
                velocity = direction * UnityEngine.Random.Range(1.6f, 2.6f),
                startSize = 0.08f,
                startLifetime = UnityEngine.Random.Range(0.14f, 0.24f),
                startColor = rc.cloudSparkColor
            };
            system.Emit(p, 1);
        }

        /// <summary>
        /// Forked lightning flashing at random spots in electrified steam, a few times a second (more in bigger
        /// clouds): the cloud reads as charged, not as a lilac fog.
        /// </summary>
        private void EmitBolts(ref Cloud c, float deltaTime)
        {
            if (bolts == null) return;
            c.BoltTimer -= deltaTime;
            if (c.BoltTimer > 0f) return;
            float area = Mathf.PI * c.Radius * c.Radius;
            float often = Mathf.Clamp(area / 15f, 0.5f, 3f);
            c.BoltTimer = UnityEngine.Random.Range(rc.cloudBoltInterval.x, rc.cloudBoltInterval.y) / often;
            if (c.Remaining < 0.3f) return;

            Vector2 offset = UnityEngine.Random.insideUnitCircle * (c.Radius * 0.65f);
            var p = new ParticleSystem.EmitParams
            {
                position = new Vector3(c.Center.x + offset.x, UnityEngine.Random.Range(0.4f, 1.1f), c.Center.y + offset.y),
                startSize = Mathf.Min(UnityEngine.Random.Range(rc.cloudBoltSize.x, rc.cloudBoltSize.y), c.Radius * 1.6f),
                startLifetime = UnityEngine.Random.Range(rc.cloudBoltLifetime.x, rc.cloudBoltLifetime.y),
                startColor = rc.cloudBoltColor,
                rotation = UnityEngine.Random.Range(0f, 360f)
            };
            bolts.Emit(p, 1);
        }

        private bool EnsureParticles()
        {
            if (particlesBuilt) return root != null;
            particlesBuilt = true;
            if (rc.cloudParticleMaterial == null && rc.cloudSparkMaterial == null && rc.cloudBoltMaterial == null)
                return false;

            root = new GameObject("Steam Cloud Particles") { hideFlags = HideFlags.DontSave };
            int capacity = Mathf.Max(16, rc.cloudParticleCapacity);

            if (rc.cloudParticleMaterial != null)
            {
                // Puffs swell and turn slowly while they fade in and out; colour alpha carries the softness.
                particles = CreateSystem("Steam Puffs", rc.cloudParticleMaterial, ParticleSystemRenderMode.Billboard,
                    capacity, Fade(Color.white, Color.white, 0.2f, 0.6f, 0.85f),
                    AnimationCurve.Linear(0f, 0.55f, 1f, 1.35f));
            }

            if (rc.cloudSparkMaterial != null)
            {
                sparks = CreateSystem("Steam Sparks", rc.cloudSparkMaterial, ParticleSystemRenderMode.Stretch,
                    capacity / 4, Fade(Color.white, new Color(0.55f, 0.68f, 1f), 0f, 0.5f, 1f),
                    AnimationCurve.Linear(0f, 1f, 1f, 0.5f));
                var sparkRenderer = sparks.GetComponent<ParticleSystemRenderer>();
                sparkRenderer.velocityScale = 0.05f;
                sparkRenderer.lengthScale = 1.6f;
            }

            if (rc.cloudBoltMaterial != null)
            {
                // A flash: full at once, a short afterglow, gone. One random frame of the sheet for its whole life.
                bolts = CreateSystem("Steam Lightning", rc.cloudBoltMaterial, ParticleSystemRenderMode.Billboard, 48,
                    Fade(Color.white, new Color(0.6f, 0.72f, 1f), 0f, 0.35f, 1f), null);
                var sheet = bolts.textureSheetAnimation;
                sheet.enabled = true;
                sheet.mode = ParticleSystemAnimationMode.Grid;
                sheet.numTilesX = Mathf.Max(1, rc.cloudBoltSheetFrames);
                sheet.numTilesY = 1;
                sheet.animation = ParticleSystemAnimationType.WholeSheet;
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
            }
            return true;
        }

        /// <summary>
        /// Colour over lifetime: from <paramref name="from"/> to <paramref name="to"/>; alpha rises until
        /// <paramref name="fullAt"/>, holds <paramref name="hold"/> at <paramref name="holdAt"/> and ends at 0.
        /// </summary>
        private static Gradient Fade(Color from, Color to, float fullAt, float holdAt, float hold)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(from, 0f), new GradientColorKey(to, 1f) },
                fullAt > 0f
                    ? new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fullAt), new GradientAlphaKey(hold, holdAt), new GradientAlphaKey(0f, 1f) }
                    : new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(hold, holdAt), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        private ParticleSystem CreateSystem(string name, Material material, ParticleSystemRenderMode mode, int capacity,
            Gradient color, AnimationCurve size)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(root.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            // Looping keeps manually emitted particles simulating after an idle period.
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Max(8, capacity);
            main.startSpeed = 0f;
            main.gravityModifier = 0f;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(color);
            if (size != null)
            {
                var sizeOverLifetime = ps.sizeOverLifetime;
                sizeOverLifetime.enabled = true;
                sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, size);
            }

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = mode;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            ps.Play(false);
            return ps;
        }
    }
}

using System;
using System.Collections.Generic;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.Player;
using ProjectB.Visuals;
using UnityEngine;
using VContainer.Unity;

namespace ProjectB.Arena
{
    /// <summary>Keeps each vent's own clock; hitting actors and spawning ice only happen at phase changes.</summary>
    public sealed class IceGeyserSystem : IInitializable, ITickable, IDisposable
    {
        public const string SourceId = "cold_geyser";
        public enum Phase : byte { Idle, Warning, Eruption }

        private struct Vent
        {
            public Vector3 Center;
            public Phase Phase;
            public float Remaining;
            public float SteamRemaining;
            public int Warning;
            public bool Presented;
        }

        private readonly ArenaGenerator arena;
        private readonly GameManager game;
        private readonly RunStartGate gate;
        private readonly HeroHealth hero;
        private readonly GroundFxSystem ground;
        private readonly SurfaceSystem surfaces;
        private readonly FrostHazardImpact impact;
        private readonly GameEventBus events;
        private readonly EnemySpawner spawner;
        private readonly Action<RunPhaseChangedEvent> phaseChanged;
        private readonly Action<RunEndedEvent> runEnded;
        private bool bossFight;
        private Vent[] vents = Array.Empty<Vent>();
        private GameObject root;
        private ParticleSystem steam;
        private GeyserSettings settings;
        private System.Random random;
        private System.Random steamRandom;
        private uint particleSeed;

        public IceGeyserSystem(ArenaGenerator arena, GameManager game, RunStartGate gate, HeroHealth hero,
            GroundFxSystem ground, ElementalSystem elemental, FrostHazardImpact impact, GameEventBus events = null,
            EnemySpawner spawner = null)
        {
            this.arena = arena;
            this.game = game;
            this.gate = gate;
            this.hero = hero;
            this.ground = ground;
            surfaces = elemental.Surfaces;
            this.impact = impact;
            this.events = events;
            this.spawner = spawner;
            phaseChanged = OnPhaseChanged;
            runEnded = OnRunEnded;
        }

        public int Count => vents.Length;
        public Phase GetPhase(int index) => vents[index].Phase;

        public void Initialize()
        {
            arena.Generated += Rebuild;
            events?.Subscribe(phaseChanged);
            events?.Subscribe(runEnded);
            Rebuild();
        }

        private void Rebuild() => Build(arena.Config?.Geysers, arena.GeyserPositions, arena.CurrentSeed, arena.transform);

        internal void Build(GeyserSettings config, IReadOnlyList<Vector3> positions, int seed, Transform parent)
        {
            Clear();
            if (positions.Count == 0) return;
            settings = config;
            random = new System.Random(unchecked(seed * 257 + 22505));
            steamRandom = new System.Random(unchecked(seed * 263 + 22505));
            root = new GameObject("Cold Geysers");
            root.transform.SetParent(parent, false);
            steam = FrostHazardParticles.Create(root.transform, "Geyser Steam", settings.SteamMaterial, 192);
            vents = new Vent[positions.Count];
            for (int i = 0; i < vents.Length; i++)
            {
                Vector3 center = positions[i];
                vents[i] = new Vent
                {
                    Center = center,
                    Remaining = Next(0.15f, Next(settings.IdleSeconds.x, settings.IdleSeconds.y)),
                    SteamRemaining = SteamRange(0f, settings.IdleSteam.Interval)
                };
            }
        }

        public void Tick()
        {
            if (vents.Length == 0 || bossFight || gate.IsHolding || hero.IsDead || game.CurrentState != GameState.Playing)
                return;
            Advance(Time.deltaTime, hero.transform.position);
        }

        internal void Advance(float deltaTime, Vector3 focus)
        {
            if (deltaTime <= 0f || vents.Length == 0) return;
            // The spawner's outer radius tracks the camera's ground frustum, including wider framing.
            float range = Mathf.Max(spawner?.GetMaxOffscreenSpawnRadius() ?? 0f, spawner?.Config?.spawnRadiusMax ?? 0f)
                + settings.EffectMargin;
            float rangeSq = range * range;
            for (int i = 0; i < vents.Length; i++)
            {
                ref Vent vent = ref vents[i];
                bool nearby = IceGeyserLayout.DistanceSquared(vent.Center, focus) <= rangeSq;
                if (!nearby && vent.Presented) CancelPresentation(i, ref vent);
                vent.Remaining -= deltaTime;
                if (vent.Remaining <= 0f) NextPhase(i, ref vent, nearby);
                if (!nearby || (vent.Phase != Phase.Idle && !vent.Presented)) continue;

                if (vent.Phase == Phase.Warning)
                {
                    float progress = 1f - vent.Remaining / settings.WarningSeconds;
                    arena?.DecorationRenderer?.SetFixedOffset(i, Mathf.Sin(progress * 36f) * progress * settings.ShakeDistance);
                }

                vent.SteamRemaining -= deltaTime;
                if (vent.SteamRemaining <= 0f) EmitSteam(ref vent);
            }
        }

        private void NextPhase(int index, ref Vent vent, bool nearby)
        {
            switch (vent.Phase)
            {
                case Phase.Idle:
                    vent.Phase = Phase.Warning;
                    vent.Remaining = settings.WarningSeconds;
                    vent.SteamRemaining = 0f;
                    // A cycle that started offscreen stays quiet even if the hero teleports to it.
                    if (nearby)
                    {
                        vent.Warning = ground.Spawn(new GroundFxRequest(null, vent.Center, settings.Radius,
                            GroundFxPalette.Danger, GroundFxMotion.Telegraph, settings.WarningSeconds));
                        vent.Presented = vent.Warning != 0;
                    }
                    break;
                case Phase.Warning:
                    vent.Phase = Phase.Eruption;
                    vent.Remaining = settings.EruptionSeconds;
                    vent.SteamRemaining = 0f;
                    if (vent.Presented)
                    {
                        arena?.DecorationRenderer?.SetFixedOffset(index, 0f);
                        ground.Impact(ref vent.Warning);
                        impact.Hit(vent.Center, settings.Radius, freeze: true, SourceId);
                    }
                    break;
                case Phase.Eruption:
                    vent.Phase = Phase.Idle;
                    vent.Remaining = Next(settings.IdleSeconds.x, settings.IdleSeconds.y);
                    if (vent.Presented)
                    {
                        vent.Presented = false;
                        surfaces.Create(SurfaceType.Ice, vent.Center, settings.IceRadius, settings.IceSeconds,
                            ElementOwner.Enemy);
                    }
                    break;
            }
        }

        private void EmitSteam(ref Vent vent)
        {
            GeyserSteam emission = vent.Phase switch
            {
                Phase.Warning => settings.WarningSteam,
                Phase.Eruption => settings.EruptionSteam,
                _ => settings.IdleSteam
            };
            vent.SteamRemaining = emission.Interval;
            Color tint = settings.SteamTint;
            tint.a *= emission.Opacity;
            float spread = settings.SteamSpread;
            for (int i = 0; i < emission.Count; i++)
            {
                Vector3 offset = new(SteamRange(-spread, spread), settings.SteamOriginHeight, SteamRange(-spread, spread));
                Vector3 velocity = new(offset.x, SteamRange(emission.RiseSpeed.x, emission.RiseSpeed.y), offset.z);
                float size = SteamRange(emission.Size.x, emission.Size.y);
                float lifetime = SteamRange(emission.Lifetime.x, emission.Lifetime.y);
                FrostHazardParticles.Emit(steam, vent.Center + offset, velocity, tint, size, lifetime, ++particleSeed);
            }
        }

        private float Next(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

        private float SteamRange(float min, float max) => Mathf.Lerp(min, max, (float)steamRandom.NextDouble());

        private void OnPhaseChanged(RunPhaseChangedEvent change)
        {
            bossFight = change.Current != RunPhase.Horde;
            if (bossFight) QuenchVents();
        }

        private void OnRunEnded(RunEndedEvent _) => QuenchVents();

        private void CancelPresentation(int index, ref Vent vent)
        {
            ground.Release(ref vent.Warning);
            if (vent.Phase == Phase.Warning) arena?.DecorationRenderer?.SetFixedOffset(index, 0f);
            vent.Presented = false;
        }

        private void QuenchVents()
        {
            for (int i = 0; i < vents.Length; i++)
            {
                ref Vent vent = ref vents[i];
                if (vent.Presented) CancelPresentation(i, ref vent);
                vent.Phase = Phase.Idle;
                vent.Remaining = Next(settings.IdleSeconds.x, settings.IdleSeconds.y);
            }
            if (steam != null) steam.Clear();
        }

        private void Clear()
        {
            for (int i = 0; i < vents.Length; i++) ground.Release(ref vents[i].Warning);
            vents = Array.Empty<Vent>();
            if (root == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(root);
            else UnityEngine.Object.DestroyImmediate(root);
            root = null;
            steam = null;
        }

        public void Dispose()
        {
            if (arena != null) arena.Generated -= Rebuild;
            events?.Unsubscribe(phaseChanged);
            events?.Unsubscribe(runEnded);
            Clear();
        }
    }
}

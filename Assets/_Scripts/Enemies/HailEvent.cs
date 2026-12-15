using System;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Player;
using ProjectB.Visuals;
using UnityEngine;
using VContainer.Unity;

namespace ProjectB.Enemies
{
    /// <summary>Schedules warnings in a fixed array and resolves a strike when each warning expires.</summary>
    public sealed class HailEvent : IInitializable, ITickable, IDisposable
    {
        public const string SourceId = "hail";

        private struct Strike
        {
            public Vector3 Center;
            public float At;
            public int Warning;
        }

        private readonly HailConfig config;
        private readonly ArenaGenerator arena;
        private readonly GameManager game;
        private readonly RunStartGate gate;
        private readonly HeroHealth hero;
        private readonly MoveInputService move;
        private readonly HeroMovement movement;
        private readonly GroundFxSystem ground;
        private readonly SurfaceSystem surfaces;
        private readonly FrostHazardImpact impact;
        private readonly Strike[] pending;
        private readonly bool scheduledOnMap;
        private readonly float interval;
        private readonly float warning;
        private ParticleSystem particles;
        private uint randomState;
        private int starts;
        private int count;
        private float elapsed;
        private float nextNotice;

        public HailEvent(HailConfig config, ArenaGenerator arena, GameManager game, RunStartGate gate,
            HeroHealth hero, MoveInputService move, HeroMovement movement, GroundFxSystem ground,
            ElementalSystem elemental, FrostHazardImpact impact, RunScheduleProvider schedule = null)
        {
            this.config = config;
            this.arena = arena;
            this.game = game;
            this.gate = gate;
            this.hero = hero;
            this.move = move;
            this.movement = movement;
            this.ground = ground;
            surfaces = elemental.Surfaces;
            this.impact = impact;
            interval = Mathf.Max(0.05f, config.interval);
            warning = Mathf.Max(0.05f, config.warning);
            pending = new Strike[Mathf.CeilToInt(warning / interval) + 1];
            RunEventPoolEntry[] pool = schedule?.Schedule.eventPool;
            scheduledOnMap = pool != null && Array.Exists(pool, entry => entry.type == RunEventType.Hail);
        }

        public bool IsActive { get; private set; }
        public bool IsAvailable => scheduledOnMap && !game.IsAttractMode && !gate.IsHolding;
        public float Duration => config.duration;
        public HailConfig Atmosphere => config;

        public void Initialize()
        {
            arena.Generated += PrepareVisual;
            PrepareVisual();
        }

        private void PrepareVisual()
        {
            if (scheduledOnMap && !game.IsAttractMode && particles == null)
                particles = FrostHazardParticles.Create(null, "Hail Particles", config.particleMaterial, 80, config.stoneMesh);
        }

        public bool Start()
        {
            if (!IsAvailable) return false;
            PrepareVisual();
            Begin(arena.CurrentSeed);
            return true;
        }

        internal void Begin(int seed)
        {
            Stop();
            randomState = unchecked((uint)(seed * 317 + ++starts * 22055)) | 1u;
            elapsed = 0f;
            nextNotice = 0f;
            IsActive = true;
        }

        public void Tick()
        {
            if (!IsActive || hero.IsDead || game.CurrentState != GameState.Playing) return;
            Vector2 input = move.Direction;
            Vector3 velocity = new Vector3(input.x, 0f, input.y) * movement.EffectiveMoveSpeed;
            Advance(Time.deltaTime, hero.transform.position, velocity, arena.ArenaSize);
        }

        internal void Advance(float deltaTime, Vector3 heroPosition, Vector3 velocity, float arenaSize)
        {
            if (!IsActive || deltaTime <= 0f) return;
            elapsed += deltaTime;
            for (int i = count - 1; i >= 0 && IsActive; i--)
            {
                Strike strike = pending[i];
                if (strike.At > elapsed) continue;
                pending[i] = pending[--count];
                ground.Impact(ref strike.Warning);
                surfaces.FreezeWater(strike.Center, config.radius, ElementOwner.Enemy);
                impact.Hit(strike.Center, config.radius, freeze: false, SourceId);
                if (IsActive) EmitChips(strike.Center);
            }
            if (!IsActive || elapsed < nextNotice || elapsed + warning > Duration || count == pending.Length) return;
            // After a long frame, skip missed drops so each visible warning still lasts its full duration.
            nextNotice += interval * (1 + Mathf.Floor((elapsed - nextNotice) / interval));
            Vector3 center = Target(heroPosition, velocity, arenaSize);
            int handle = ground.Spawn(new GroundFxRequest(null, center, config.radius,
                GroundFxPalette.Danger, GroundFxMotion.Telegraph, warning));
            pending[count++] = new Strike { Center = center, Warning = handle, At = elapsed + warning };
            FrostHazardParticles.Emit(particles, center + Vector3.up * config.fallHeight,
                Vector3.down * (config.fallHeight / warning), config.iceTint, config.stoneSize, warning, randomState);
        }

        private Vector3 Target(Vector3 heroPosition, Vector3 velocity, float arenaSize)
        {
            float angle = Next() * (2f * Mathf.PI);
            float min = Mathf.Max(0f, config.distanceFromHero.x);
            float max = Mathf.Max(min, config.distanceFromHero.y);
            float range = Mathf.Lerp(min, max, Next());
            Vector3 direction = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            velocity.y = 0f;
            if (Next() < config.leadChance && velocity.sqrMagnitude > 0.01f)
            {
                range = Mathf.Clamp(velocity.magnitude * warning, min, max);
                direction = velocity.normalized;
            }
            float bound = Mathf.Max(0f, arenaSize * 0.5f - config.radius);
            Vector3 center = heroPosition + direction * range;
            // Point the throw back into the arena when the offset would cross a wall.
            if (Mathf.Abs(center.x) > bound) center.x = heroPosition.x - direction.x * range;
            if (Mathf.Abs(center.z) > bound) center.z = heroPosition.z - direction.z * range;
            return new Vector3(Mathf.Clamp(center.x, -bound, bound), 0f, Mathf.Clamp(center.z, -bound, bound));
        }

        private void EmitChips(Vector3 center)
        {
            float spread = config.chipSpreadSpeed;
            for (int i = 0; i < config.impactChips; i++)
            {
                Vector3 velocity = new((Next() * 2f - 1f) * spread,
                    Mathf.Lerp(config.chipRiseSpeed.x, config.chipRiseSpeed.y, Next()), (Next() * 2f - 1f) * spread);
                FrostHazardParticles.Emit(particles, center + Vector3.up * 0.1f, velocity,
                    config.iceTint, config.chipSize, config.chipLifetime, randomState);
            }
        }

        private float Next()
        {
            randomState ^= randomState << 13;
            randomState ^= randomState >> 17;
            randomState ^= randomState << 5;
            return (randomState >> 8) * (1f / 16777216f);
        }

        public void Stop()
        {
            IsActive = false;
            for (int i = 0; i < count; i++) ground.Release(ref pending[i].Warning);
            count = 0;
            if (particles != null) particles.Clear();
        }

        public void Dispose()
        {
            if (arena != null) arena.Generated -= PrepareVisual;
            Stop();
            if (particles == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(particles.gameObject);
            else UnityEngine.Object.DestroyImmediate(particles.gameObject);
        }
    }
}

using System;
using UnityEngine;
using VContainer.Unity;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Combat;
using ProjectB.Enemies;
using ProjectB.Player;

namespace ProjectB.Core.Attract
{
    /// <summary>
    /// Release-safe AI pilot for main-menu attract mode (Sprint 21.4b).
    /// Uses <see cref="CombatSteeringCore"/> for Zero-GC kiting, obstacle avoidance, and ultimate activation.
    /// </summary>
    public sealed class AttractPilot : IStartable, ITickable, IDisposable
    {
        private const float DECISION_INTERVAL = 0.10f;
        private const int ULT_MIN_NEARBY_ENEMIES = 5;

        private readonly CombatSteeringCore steering = new CombatSteeringCore();
        private readonly MoveInputService moveInput;
        private readonly GameManager gameManager;
        private readonly HeroHealth heroHealth;
        private readonly HeroCombat heroCombat;
        private readonly HeroAbilities heroAbilities;
        private readonly HeroUltimate heroUltimate;
        private readonly EnemySpawner enemySpawner;
        private readonly ArenaGenerator arenaGenerator;
        private readonly EnemyProjectilePool enemyProjectilePool;

        private CombatSteeringParams steeringParams;
        private Vector2 currentMoveDir = Vector2.right;
        private float decisionTimer;
        private bool started;

        public AttractPilot(
            MoveInputService moveInput,
            GameManager gameManager,
            HeroHealth heroHealth,
            HeroCombat heroCombat,
            HeroAbilities heroAbilities,
            HeroUltimate heroUltimate,
            EnemySpawner enemySpawner,
            ArenaGenerator arenaGenerator,
            EnemyProjectilePool enemyProjectilePool)
        {
            this.moveInput = moveInput;
            this.gameManager = gameManager;
            this.heroHealth = heroHealth;
            this.heroCombat = heroCombat;
            this.heroAbilities = heroAbilities;
            this.heroUltimate = heroUltimate;
            this.enemySpawner = enemySpawner;
            this.arenaGenerator = arenaGenerator;
            this.enemyProjectilePool = enemyProjectilePool;
        }

        public void Start()
        {
            if (started) return;
            started = true;
            ResetSteering();
        }

        public void ResetSteering()
        {
            float halfBound = arenaGenerator != null ? Mathf.Max(15f, arenaGenerator.ArenaSize * 0.5f - 8f) : 60f;
            steeringParams = CombatSteeringParams.CreateAttractDefaults(halfBound);
            steeringParams.CenterPullRadius = Mathf.Min(steeringParams.CenterPullRadius, halfBound * 0.65f);
            Vector3 startPos = heroHealth != null ? heroHealth.transform.position : Vector3.zero;
            steering.Reset(startPos, Environment.TickCount, steeringParams.StrafeFlipIntervalSeconds);
            decisionTimer = 0f;
            currentMoveDir = Vector2.right;
        }

        public void Tick()
        {
            if (!started || gameManager == null || !gameManager.IsAttractMode) return;
            if (Time.deltaTime <= 0f || heroHealth == null || heroHealth.IsDead)
            {
                moveInput?.SetOverride(Vector2.zero);
                return;
            }

            decisionTimer -= Time.deltaTime;
            if (decisionTimer <= 0f)
            {
                decisionTimer = DECISION_INTERVAL;
                float halfBound = arenaGenerator != null ? Mathf.Max(15f, arenaGenerator.ArenaSize * 0.5f - 8f) : 60f;
                steeringParams.ArenaHalfBound = halfBound;
                steeringParams.CenterPullRadius = Mathf.Min(38f, halfBound * 0.65f);

                steering.Canals = arenaGenerator != null ? arenaGenerator.Canals : null;
                currentMoveDir = steering.Step(
                    DECISION_INTERVAL,
                    in steeringParams,
                    heroHealth,
                    heroCombat,
                    heroAbilities,
                    enemySpawner,
                    enemyProjectilePool);

                if (heroUltimate != null && heroUltimate.IsReady && steering.EnemiesInUltRadius >= ULT_MIN_NEARBY_ENEMIES)
                {
                    heroUltimate.TryActivate();
                }
            }

            moveInput?.SetOverride(currentMoveDir);
        }

        public void Dispose()
        {
            started = false;
            moveInput?.SetOverride(null);
        }
    }
}

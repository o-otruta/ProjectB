using System;
using System.Collections.Generic;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Player;
using ProjectB.Visuals;

namespace ProjectB.Arena
{
    public enum ShrineState
    {
        Idle = 0,
        Active = 1,
        Completed = 2
    }

    /// <summary>
    /// Challenge Shrine spawned once per arena: stepping inside summons a ring of 6 elite enemies.
    /// Clearing all summoned elites awards +100 coins and a guaranteed Level Up.
    /// Visuals (v2): stone dais with rune obelisks; the runes, the floating crystal and its orbiting shards glow in the
    /// state colour (idle arcane violet, active danger red, completed gold that settles to a dim "spent" glow), together
    /// with a soft beacon beam, a light pool (<see cref="ArenaLightSource"/>) and a GroundFX disk on the trigger radius.
    /// </summary>
    public class ChallengeShrine : MonoBehaviour
    {
        private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorPropertyId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BeamColorPropertyId = Shader.PropertyToID("_Color");

        [Header("Challenge Settings")]
        [SerializeField] private float activationRadius = 2.6f;
        [SerializeField] private int eliteCount = 6;
        [SerializeField] private float ringSpawnRadius = 6.5f;
        [SerializeField] private int coinReward = 100;
        [SerializeField] private bool grantLevelUp = true;

        [Header("Visuals")]
        [SerializeField] private Transform visualRoot;
        [Tooltip("Shards orbiting the crystal; spins around Y, faster while the challenge is active.")]
        [SerializeField] private Transform runeRingVisual;
        [Tooltip("Floating crystal above the pedestal; bobs and spins, settles onto the pedestal once cleared.")]
        [SerializeField] private Transform crystalVisual;
        [Tooltip("Renderers of the glowing parts (runes, crystal, shards), tinted per state via _BaseColor / _EmissionColor.")]
        [SerializeField] private Renderer[] glowRenderers = Array.Empty<Renderer>();
        [SerializeField] private GameObject beaconBeam;
        [SerializeField] private ArenaLightSource glowLight;

        [Header("State Colours")]
        [SerializeField, ColorUsage(false)] private Color idleGlowColor = new Color(0.55f, 0.28f, 1f);
        [SerializeField, ColorUsage(false)] private Color activeGlowColor = new Color(1f, 0.2f, 0.24f);
        [SerializeField, ColorUsage(false)] private Color completedGlowColor = new Color(1f, 0.78f, 0.32f);

        [Header("Glow")]
        [SerializeField, Min(0f)] private float glowEmission = 1.0f;
        [Tooltip("Emission of the cleared shrine after the gold flash.")]
        [SerializeField, Min(0f)] private float spentEmission = 0.22f;
        [SerializeField, Min(0.1f)] private float completedFlashDuration = 1.8f;
        [SerializeField, Range(0f, 2f)] private float beamIntensity = 0.55f;
        [SerializeField, Min(0f)] private float lightIntensity = 1.0f;

        [Header("Motion")]
        [SerializeField, Min(0f)] private float crystalBobHeight = 0.12f;
        [SerializeField, Min(0f)] private float crystalBobSpeed = 1.7f;
        [SerializeField] private float crystalSpinSpeed = 30f;
        [Tooltip("How far the crystal sinks once the shrine is cleared, metres.")]
        [SerializeField, Min(0f)] private float crystalRestDrop = 0.32f;

        private readonly List<EnemyBase> trackedElites = new List<EnemyBase>(8);

        private HeroHealth heroHealth;
        private HeroEconomy heroEconomy;
        private HeroExperience heroExperience;
        private EnemySpawner enemySpawner;
        private GameManager gameManager;
        private GameEventBus eventBus;
        private Func<Vector3, EliteArchetype, EnemyBase> customEliteSpawner;

        private MaterialPropertyBlock propBlock;
        private int totalSpawned;
        private float nextValidationTime;
        private GroundFxSystem groundFx;
        private int groundFxHandle;
        private Vector3 crystalRestPosition;
        private bool crystalPositionCached;
        private float stateStartTime;
        private float crystalSpin;
        private Renderer beamRenderer;

        public ShrineState State { get; private set; } = ShrineState.Idle;
        public int SpawnedEliteCount => totalSpawned;
        public int RemainingEliteCount => trackedElites.Count;
        public int CoinReward => coinReward;

        public void Initialize(
            HeroHealth heroHealth,
            HeroEconomy heroEconomy,
            HeroExperience heroExperience,
            EnemySpawner enemySpawner,
            GameManager gameManager = null,
            GameEventBus eventBus = null,
            Func<Vector3, EliteArchetype, EnemyBase> customEliteSpawner = null)
        {
            this.heroHealth = heroHealth;
            this.heroEconomy = heroEconomy;
            this.heroExperience = heroExperience;
            this.enemySpawner = enemySpawner;
            this.gameManager = gameManager;
            this.eventBus = eventBus;
            this.customEliteSpawner = customEliteSpawner;

            ClearTrackedElites();
            totalSpawned = 0;
            EnterState(ShrineState.Idle);

            if (beaconBeam != null)
            {
                beaconBeam.SetActive(true);
            }

            ApplyVisuals(0f);
        }

        /// <summary>Shows the trigger radius as a GroundFX disk in the state colour (optional; no-op without the system).</summary>
        public void SetGroundFx(GroundFxSystem system)
        {
            ReleaseGroundFx();
            groundFx = system;
            if (groundFx == null || State == ShrineState.Completed) return;
            groundFxHandle = groundFx.Spawn(new GroundFxRequest(transform, transform.position, activationRadius,
                StatePalette(State), GroundFxMotion.Field));
        }

        private void Awake()
        {
            CacheCrystalRest();
            ApplyVisuals(0f);
        }

        private void OnDestroy()
        {
            ClearTrackedElites();
            ReleaseGroundFx();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            AnimateParts(dt);
            ApplyVisuals(Time.time - stateStartTime);

            if (State == ShrineState.Idle)
            {
                if (heroHealth == null || heroHealth.IsDead) return;
                if (gameManager != null && gameManager.CurrentState != GameState.Playing) return;

                Vector3 diff = heroHealth.transform.position - transform.position;
                diff.y = 0f;
                if (diff.sqrMagnitude <= activationRadius * activationRadius)
                {
                    ActivateChallenge();
                }
            }
            else if (State == ShrineState.Active && Time.time >= nextValidationTime)
            {
                nextValidationTime = Time.time + 0.25f;
                PruneDeadElites();
            }
        }

        public bool ActivateChallenge()
        {
            if (State != ShrineState.Idle) return false;

            ClearTrackedElites();
            int countToSpawn = Mathf.Max(1, eliteCount);
            Vector3 center = heroHealth != null ? heroHealth.transform.position : transform.position;
            center.y = 0f;
            float angleStep = (Mathf.PI * 2f) / countToSpawn;

            for (int i = 0; i < countToSpawn; i++)
            {
                float angle = angleStep * i;
                Vector3 desiredPos = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * ringSpawnRadius;
                desiredPos.y = 0f;

                EliteArchetype archetype = (i % 3) switch
                {
                    0 => EliteArchetype.Berserker,
                    1 => EliteArchetype.Juggernaut,
                    _ => EliteArchetype.HasteAura
                };

                EnemyBase elite = null;
                if (customEliteSpawner != null)
                {
                    elite = customEliteSpawner.Invoke(desiredPos, archetype);
                }
                else if (enemySpawner != null)
                {
                    Vector3 safePos = enemySpawner.GetValidPositionNear(desiredPos, 0f, 1.5f);
                    elite = enemySpawner.SpawnChallengeElite(safePos, archetype);
                }

                if (elite != null && !elite.IsDead)
                {
                    elite.OnDied -= HandleEliteDied;
                    elite.OnDied += HandleEliteDied;
                    trackedElites.Add(elite);
                }
            }

            if (trackedElites.Count == 0)
            {
                return false;
            }

            totalSpawned = trackedElites.Count;
            EnterState(ShrineState.Active);
            nextValidationTime = Time.time + 0.25f;

            eventBus?.Publish(new ChallengeShrineEvent(
                ShrineEventType.Started,
                transform.position,
                trackedElites.Count,
                totalSpawned,
                0));

            return true;
        }

        private void HandleEliteDied(EnemyBase enemy)
        {
            if (enemy != null)
            {
                enemy.OnDied -= HandleEliteDied;
                trackedElites.Remove(enemy);
            }

            if (State != ShrineState.Active) return;

            if (trackedElites.Count <= 0)
            {
                CompleteChallenge();
            }
            else
            {
                eventBus?.Publish(new ChallengeShrineEvent(
                    ShrineEventType.Progress,
                    transform.position,
                    trackedElites.Count,
                    totalSpawned,
                    0));
            }
        }

        private void PruneDeadElites()
        {
            if (State != ShrineState.Active) return;

            bool removedAny = false;
            for (int i = trackedElites.Count - 1; i >= 0; i--)
            {
                var elite = trackedElites[i];
                if (elite == null || elite.IsDead || !elite.gameObject.activeInHierarchy)
                {
                    if (elite != null) elite.OnDied -= HandleEliteDied;
                    trackedElites.RemoveAt(i);
                    removedAny = true;
                }
            }

            if (!removedAny) return;

            if (trackedElites.Count <= 0)
            {
                CompleteChallenge();
            }
            else
            {
                eventBus?.Publish(new ChallengeShrineEvent(
                    ShrineEventType.Progress,
                    transform.position,
                    trackedElites.Count,
                    totalSpawned,
                    0));
            }
        }

        private void CompleteChallenge()
        {
            if (State == ShrineState.Completed) return;
            EnterState(ShrineState.Completed);

            if (beaconBeam != null)
            {
                beaconBeam.SetActive(false);
            }

            int finalCoinReward = EffectiveCoinReward;
            if (finalCoinReward > 0)
            {
                heroEconomy?.AddCoin(finalCoinReward);
            }

            if (grantLevelUp)
            {
                heroExperience?.ForceLevelUp();
            }

            eventBus?.Publish(new ChallengeShrineEvent(
                ShrineEventType.Completed,
                transform.position,
                0,
                totalSpawned,
                finalCoinReward));
        }

        private float rewardMultiplier = 1f;

        /// <summary>Constellation "Secret &amp; Shrine" bonus (e.g. 1.3 = +30% coins).</summary>
        public void SetRewardMultiplier(float multiplier)
        {
            rewardMultiplier = Mathf.Max(0f, multiplier);
        }

        public int EffectiveCoinReward => coinReward > 0 ? Mathf.Max(1, Mathf.RoundToInt(coinReward * rewardMultiplier)) : 0;

        private void ClearTrackedElites()
        {
            for (int i = 0; i < trackedElites.Count; i++)
            {
                if (trackedElites[i] != null)
                {
                    trackedElites[i].OnDied -= HandleEliteDied;
                }
            }
            trackedElites.Clear();
        }

        private void EnterState(ShrineState state)
        {
            State = state;
            stateStartTime = Time.time;
            if (groundFxHandle != 0) groundFx?.SetPalette(groundFxHandle, StatePalette(state));
            ApplyVisuals(0f);
        }

        private static GroundFxPalette StatePalette(ShrineState state) => state switch
        {
            ShrineState.Active => GroundFxPalette.Danger,
            ShrineState.Completed => GroundFxPalette.Gold,
            _ => GroundFxPalette.Arcane
        };

        private void ReleaseGroundFx()
        {
            if (groundFxHandle != 0) groundFx?.Release(ref groundFxHandle);
            groundFxHandle = 0;
        }

        private void CacheCrystalRest()
        {
            if (crystalPositionCached || crystalVisual == null) return;
            crystalRestPosition = crystalVisual.localPosition;
            crystalPositionCached = true;
        }

        private void AnimateParts(float dt)
        {
            float elapsed = Time.time - stateStartTime;
            float settle = State == ShrineState.Completed
                ? Mathf.SmoothStep(0f, 1f, elapsed / completedFlashDuration)
                : 0f;

            if (runeRingVisual != null)
            {
                float spin = State switch
                {
                    ShrineState.Active => 110f,
                    ShrineState.Completed => Mathf.Lerp(160f, 8f, settle),
                    _ => 28f
                };
                runeRingVisual.Rotate(0f, spin * dt, 0f, Space.Self);
            }

            if (crystalVisual != null)
            {
                CacheCrystalRest();
                float spinSpeed = State == ShrineState.Active ? crystalSpinSpeed * 3f : crystalSpinSpeed * (1f - settle);
                crystalSpin = Mathf.Repeat(crystalSpin + spinSpeed * dt, 360f);
                float bobSpeed = State == ShrineState.Active ? crystalBobSpeed * 2.2f : crystalBobSpeed;
                float bob = Mathf.Sin(Time.time * bobSpeed) * crystalBobHeight * (1f - settle);
                crystalVisual.localPosition = crystalRestPosition + new Vector3(0f, bob - crystalRestDrop * settle, 0f);
                crystalVisual.localRotation = Quaternion.Euler(0f, crystalSpin, 0f);
            }

            if (State == ShrineState.Completed && groundFxHandle != 0 && elapsed >= completedFlashDuration)
            {
                ReleaseGroundFx();
            }
        }

        /// <summary>Tints the glow parts, the beam and the light pool for the current state.</summary>
        private void ApplyVisuals(float elapsed)
        {
            Color color;
            float emission;
            float beam;
            float light;
            float albedo = 1f;
            float t = Application.isPlaying ? Time.time : 0f;
            switch (State)
            {
                case ShrineState.Active:
                {
                    float pulse = 0.78f + 0.22f * Mathf.Sin(t * 6.5f);
                    color = activeGlowColor;
                    emission = glowEmission * 1.15f * pulse;
                    beam = beamIntensity * 1.3f * pulse;
                    light = lightIntensity * 1.15f * pulse;
                    break;
                }
                case ShrineState.Completed:
                {
                    float k = Mathf.Clamp01(elapsed / completedFlashDuration);
                    float fade = 1f - k * k * (3f - 2f * k);
                    color = completedGlowColor;
                    emission = Mathf.Lerp(spentEmission, glowEmission * 2.4f, fade);
                    albedo = Mathf.Lerp(0.4f, 1f, fade);   // spent runes read as dim amber, not lit gold
                    beam = 0f;
                    light = Mathf.Lerp(lightIntensity * 0.25f, lightIntensity * 2f, fade);
                    break;
                }
                default:
                {
                    float pulse = 0.86f + 0.14f * Mathf.Sin(t * 2.1f);
                    color = idleGlowColor;
                    emission = glowEmission * pulse;
                    beam = beamIntensity * (0.9f + 0.1f * Mathf.Sin(t * 1.3f));
                    light = lightIntensity * pulse;
                    break;
                }
            }

            propBlock ??= new MaterialPropertyBlock();
            propBlock.SetColor(BaseColorPropertyId, new Color(color.r * albedo, color.g * albedo, color.b * albedo, 1f));
            propBlock.SetColor(EmissionColorPropertyId, color * emission);
            propBlock.SetColor(BeamColorPropertyId, new Color(color.r, color.g, color.b, beam));
            if (glowRenderers != null)
            {
                for (int i = 0; i < glowRenderers.Length; i++)
                {
                    if (glowRenderers[i] != null) glowRenderers[i].SetPropertyBlock(propBlock);
                }
            }

            if (beamRenderer == null && beaconBeam != null) beamRenderer = beaconBeam.GetComponent<Renderer>();
            if (beamRenderer != null && beaconBeam.activeSelf)
            {
                beamRenderer.SetPropertyBlock(propBlock);
            }

            if (glowLight != null)
            {
                glowLight.color = color;
                glowLight.intensity = light;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using ProjectB.Abilities;
using ProjectB.Combat;
using ProjectB.Data;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;

namespace ProjectB.Core.Attract
{
    /// <summary>
    /// Orchestrates an isolated background attract fight in the main menu (Sprint 21.4b):
    /// mutes gameplay SFX, equips preset showcased abilities (excluding BlackHole),
    /// switches the hero the hub's card chose (a fresh fight under the menu's fade, 22.10), and performs a soft arena
    /// reset every ~90-120s.
    /// On a slow device (<see cref="MenuBackgroundState.IsLiveCalm"/>) the fight plays calm: slow motion and fewer
    /// enemies, switched behind the soft-reset fade.
    /// </summary>
    public sealed class AttractSessionController : IStartable, ITickable, IDisposable
    {
        private readonly RunLaunchContext launchContext;
        private readonly AttractModeConfig config;
        private readonly AttractPilot pilot;
        private readonly HeroHealth heroHealth;
        private readonly HeroMovement heroMovement;
        private readonly HeroCombat heroCombat;
        private readonly HeroUltimate heroUltimate;
        private readonly HeroAbilities heroAbilities;
        private readonly EnemySpawner enemySpawner;
        private readonly XpManager xpManager;
        private readonly CoinManager coinManager;
        private readonly CameraController cameraController;
        private readonly CardCatalog cardCatalog;
        private readonly AudioManager audioManager;
        private readonly SelectedHeroService selectedHeroService;
        private readonly MenuBackgroundState backgroundState;
        private readonly GameManager gameManager;
        private readonly SpawnDirector spawnDirector;
        private readonly ElementPower elementPower;

        private readonly Action<HeroData> cachedSwitchHeroHandler;
        private readonly Action cachedSoftResetAction;

        private float cycleTimer;
        private bool isResetting;
        private bool started;
        private bool disposed;
        private bool calmApplied;
        // Where the hero stood when the fight began: soft resets put it back here, at its own height.
        private Vector3 heroSpawn;
        private bool heroSpawnKnown;

        /// <summary>Where soft resets and hero switches put the hero back: its place when the fight began.</summary>
        public Vector3 HeroSpawn => heroSpawn;

        public bool IsCalm => calmApplied;

        [Inject]
        public AttractSessionController(
            RunLaunchContext launchContext,
            AttractPilot pilot,
            HeroHealth heroHealth,
            HeroMovement heroMovement,
            HeroCombat heroCombat,
            HeroUltimate heroUltimate,
            HeroAbilities heroAbilities,
            EnemySpawner enemySpawner,
            XpManager xpManager,
            CoinManager coinManager,
            CameraController cameraController,
            AttractModeConfig config = null,
            CardCatalog cardCatalog = null,
            AudioManager audioManager = null,
            SelectedHeroService selectedHeroService = null,
            MenuBackgroundState backgroundState = null,
            GameManager gameManager = null,
            SpawnDirector spawnDirector = null,
            ElementPower elementPower = null)
        {
            this.launchContext = launchContext;
            this.pilot = pilot;
            this.heroHealth = heroHealth;
            this.heroMovement = heroMovement;
            this.heroCombat = heroCombat;
            this.heroUltimate = heroUltimate;
            this.heroAbilities = heroAbilities;
            this.enemySpawner = enemySpawner;
            this.xpManager = xpManager;
            this.coinManager = coinManager;
            this.cameraController = cameraController;
            this.config = config != null ? config : AttractModeConfig.CreateRuntimeDefault();
            this.cardCatalog = cardCatalog;
            this.audioManager = audioManager;
            this.selectedHeroService = selectedHeroService;
            this.backgroundState = backgroundState;
            this.gameManager = gameManager;
            this.spawnDirector = spawnDirector;
            this.elementPower = elementPower;

            cachedSwitchHeroHandler = SwitchHero;
            cachedSoftResetAction = PerformSoftReset;
        }

        public void Start()
        {
            if (started || launchContext == null || !launchContext.IsAttract) return;
            started = true;
            cycleTimer = 0f;
            if (heroHealth != null)
            {
                heroSpawn = heroHealth.transform.position;
                heroSpawnKnown = true;
            }

            AudioCatalog audioCatalog = Resources.Load<AudioCatalog>(AudioManager.CATALOG_RESOURCE_PATH);
            float sfxMult = audioCatalog != null ? audioCatalog.attractModeSfxMultiplier : 0f;
            audioManager?.SetGameplaySfxMultiplier(sfxMult);

            // Puddles and reactions behind the menu hit as at the staged hero level, not the bot's (22.4a).
            elementPower?.PinHeroLevel(config.heroLevel);
            EquipPresetAbilities();
            launchContext.BindAttractSession(cachedSwitchHeroHandler);
            cameraController?.RefreshFromScreen(force: true);
            // A later menu visit in the same session starts calm at once (no fade needed: nothing was shown yet).
            if (WantsCalm) ApplyPace(calm: true);
        }

        private bool WantsCalm => backgroundState != null && backgroundState.IsLiveCalm;

        public void Tick()
        {
            if (!started || disposed || isResetting || launchContext == null || !launchContext.IsAttract) return;
            if (Time.deltaTime <= 0f) return;

            if (WantsCalm != calmApplied)
            {
                // The menu found the fight too slow: calm it and reset the arena behind the fade, so the surplus
                // enemies go at once and the slow motion starts on a fresh fight.
                ApplyPace(WantsCalm);
                isResetting = true;
                cycleTimer = 0f;
                launchContext.RequestAttractFade(cachedSoftResetAction);
                return;
            }

            cycleTimer += Time.deltaTime;
            float interval = config != null ? Mathf.Max(15f, config.cycleDurationSeconds) : 105f;
            if (cycleTimer >= interval)
            {
                isResetting = true;
                cycleTimer = 0f;
                launchContext.RequestAttractFade(cachedSoftResetAction);
            }
        }

        /// <summary>
        /// The hub's hero card chose <paramref name="hero"/>: the menu calls this under its fade (22.10), and the new hero
        /// starts a fresh fight where the first one began, its weapon pool filled now rather than on its first shots.
        /// </summary>
        public void SwitchHero(HeroData hero)
        {
            if (disposed || hero == null) return;
            heroHealth?.SetAttractHero(hero);
            heroMovement?.SetAttractHero(hero);
            heroCombat?.SetAttractHero(hero);
            heroUltimate?.SetAttractHero(hero);
            heroCombat?.PrewarmWeapons();
            if (started) PerformSoftReset();
        }

        public void PerformSoftReset()
        {
            if (disposed) return;

            try
            {
                enemySpawner?.DespawnAllActiveEnemies();
                xpManager?.ClearAllActive();
                coinManager?.ClearAllActive();

                if (heroHealth != null) PlaceHeroAtSpawn(heroHealth.transform);

                pilot?.ResetSteering();

                if (heroAbilities != null)
                {
                    heroAbilities.ClearAllForAttract();
                    EquipPresetAbilities();
                }

                HeroData currentHero = launchContext != null
                    ? launchContext.ResolveHero(selectedHeroService)
                    : selectedHeroService?.GetSelectedHero();
                if (currentHero != null)
                {
                    heroUltimate?.SetAttractHero(currentHero);
                }

                cameraController?.RefreshFromScreen(force: true);
            }
            finally
            {
                cycleTimer = 0f;
                isResetting = false;
            }
        }

        /// <summary>
        /// The hero back where the fight began. Its own height matters: the body's Y is frozen (Rigidbody constraints),
        /// and a reset to y = 0 left the hero sunk a metre into the floor for good - its lower half drawn as the
        /// occluded silhouette, its collider in the ground. Body and transform both move: the Rigidbody interpolates and
        /// writes the transform back from its own pose, so a transform-only move was mostly lost and sometimes kept
        /// (the trap 21.15 found for enemies).
        /// </summary>
        private void PlaceHeroAtSpawn(Transform hero)
        {
            Vector3 target = heroSpawnKnown ? heroSpawn : new Vector3(0f, hero.position.y, 0f);
            if (hero.TryGetComponent<Rigidbody>(out var rb))
            {
                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.position = target;
            }
            hero.position = target;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            launchContext?.UnbindAttractSession(cachedSwitchHeroHandler);
            audioManager?.SetGameplaySfxMultiplier(1f);
            if (calmApplied)
            {
                // The menu and the next scene run at normal speed; the GameManager may already be gone on unload.
                calmApplied = false;
                if (gameManager != null) gameManager.SetGameplaySpeed(1f);
                else Time.timeScale = 1f;
            }
        }

        private void ApplyPace(bool calm)
        {
            calmApplied = calm;
            gameManager?.SetGameplaySpeed(calm ? config.calmTimeScale : 1f);
            if (spawnDirector != null) spawnDirector.AttractPopulationScale = calm ? config.calmPopulationScale : 1f;
        }

        private void EquipPresetAbilities()
        {
            if (heroAbilities == null) return;

            CardCatalog catalog = cardCatalog != null
                ? cardCatalog
                : Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);
            if (catalog == null || catalog.cards == null || catalog.cards.Count == 0) return;

            string[] ids = config != null && config.presetAbilityIds != null && config.presetAbilityIds.Length > 0
                ? config.presetAbilityIds
                : new[] { "orbital_small_sword", "Fireball", "ChainLightning", "Boomerang" };
            int targetLevel = config != null ? Mathf.Clamp(config.presetAbilityLevel, 1, 20) : 7;

            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                if (string.IsNullOrEmpty(id) || string.Equals(id, "BlackHole", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                AbilityData abilityData = FindAbilityData(catalog.cards, id);
                if (abilityData == null) continue;

                if (heroAbilities.AddAbility(abilityData) && targetLevel > 1)
                {
                    LevelUpPresetAbility(catalog.cards, id, targetLevel);
                }
            }
        }

        private void LevelUpPresetAbility(List<CardData> cards, string abilityId, int targetLevel)
        {
            List<AbilityModifierCardData> matching = new List<AbilityModifierCardData>(8);
            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i] is AbilityModifierCardData mod &&
                    string.Equals(mod.targetAbilityId, abilityId, StringComparison.Ordinal))
                {
                    matching.Add(mod);
                }
            }

            if (matching.Count == 0) return;

            int steps = 0;
            int safety = targetLevel * 2;
            while (heroAbilities.GetAbilityLevel(abilityId) < targetLevel && steps < safety)
            {
                AbilityModifierCardData pick = matching[steps % matching.Count];
                steps++;
                if (!heroAbilities.UpgradeAbility(
                        abilityId,
                        pick.modifierType,
                        pick.value,
                        pick.hasSecondaryModifier,
                        pick.secondaryModifierType,
                        pick.secondaryValue))
                {
                    break;
                }
            }
        }

        private static AbilityData FindAbilityData(List<CardData> cards, string abilityId)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i] is AbilityCardData card &&
                    card.abilityData != null &&
                    string.Equals(card.abilityData.id, abilityId, StringComparison.Ordinal))
                {
                    return card.abilityData;
                }
            }
            return null;
        }
    }
}

using System;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Enemies;
using ProjectB.UI;
using ProjectB.Visuals;
using UnityEngine;
using VContainer.Unity;

namespace ProjectB.Core
{
    /// <summary>
    /// 19.6.5: one real boss encounter at a time — intro (slow-mo, pullback, crack ring, stinger) once the
    /// boss enters the frame, camera framing and the compass arrow while it lives.
    /// </summary>
    public sealed class BossEncounter : IInitializable, ITickable, IDisposable
    {
        private readonly BossEncounterConfig config;
        private readonly GameEventBus events;
        private readonly GameManager game;
        private readonly CameraController controller;
        private readonly Camera camera;
        private readonly HitStopService gameplayTime;
        private readonly GroundFxSystem groundFx;
        private readonly AudioManager audio;
        private readonly SecretCompassIndicatorUI compass;
        private readonly BossDeathSequence deathSequence;
        private readonly Action<BossBase> endEncounter;
        private BossBase boss;
        private bool pendingIntro;
        private bool playingIntro;
        private float elapsed;
        private float deathSlowMotionRemaining;
        private int crackHandle;

        internal bool SuppressIntro { get; set; }
        internal bool IsIntroPlaying => playingIntro;
        internal BossBase ActiveBoss => boss != null && !boss.IsDead && !game.IsGameOver ? boss : null;

        public BossEncounter(BossEncounterConfig config, GameEventBus events, GameManager game,
            CameraController controller, HitStopService gameplayTime, GroundFxSystem groundFx,
            AudioManager audio, SecretCompassIndicatorUI compass, BossDeathSequence deathSequence = null)
        {
            this.config = config;
            this.events = events;
            this.game = game;
            this.controller = controller;
            this.gameplayTime = gameplayTime;
            this.groundFx = groundFx;
            this.audio = audio;
            this.compass = compass;
            this.deathSequence = deathSequence;
            camera = controller != null ? controller.GetComponent<Camera>() : null;
            endEncounter = EndEncounter;
        }

        public void Initialize()
        {
            events.Subscribe<BossSpawnedEvent>(OnBossSpawned);
            events.Subscribe<GameOverEvent>(OnGameOver);
            game.OnHeroRevived += OnRevive;
        }

        private void OnBossSpawned(BossSpawnedEvent evt)
        {
            if (evt.IsMiniBoss || evt.Boss == null || evt.Boss == boss) return;
            EndEncounter(boss);
            boss = evt.Boss;
            boss.EncounterEnded += endEncounter;
            if (game.IsGameOver) return;

            SetTrackedBoss(boss);
            pendingIntro = !SuppressIntro;
            elapsed = 0f;
        }

        public void Tick() => Tick(Time.unscaledDeltaTime);

        internal void Tick(float deltaTime)
        {
            // Pause and LevelUp freeze the intro, so it resumes where it stopped instead of ending under the modal.
            if (game.CurrentState != GameState.Playing) return;

            if (deathSlowMotionRemaining > 0f)
            {
                deathSlowMotionRemaining -= deltaTime;
                if (deathSlowMotionRemaining <= 0f) UpdateSlowMotion();
            }

            if (playingIntro)
            {
                bool wasSlowing = elapsed < config.slowMotionDuration;
                elapsed += deltaTime;
                if (wasSlowing && elapsed >= config.slowMotionDuration) UpdateSlowMotion();
                if (elapsed >= config.introDuration) StopIntro();
                return;
            }

            if (!pendingIntro) return;
            elapsed += deltaTime;
            bool visible = camera != null &&
                CameraController.TryGetBossViewport(camera, boss.EncounterBounds, out Rect viewport) &&
                HasEnteredFrame(viewport);
            if (!visible && elapsed < config.entryTimeout) return;

            pendingIntro = false;
            playingIntro = true;
            elapsed = 0f;
            UpdateSlowMotion();
            controller?.SetIntroPullback(true);
            controller?.AddTrauma(config.introTrauma);
            audio?.PlaySfx(SfxType.BossSpawn, randomizePitch: false);
            if (groundFx != null)
            {
                var crack = new GroundFxRequest(boss.transform, boss.transform.position, config.crackRadius,
                    GroundFxPalette.Danger, GroundFxMotion.Wave, config.crackDuration) { Shape = GroundFxShape.CrackRing };
                crackHandle = groundFx.Spawn(crack);
            }
        }

        /// <summary>Visible share of the boss rect inside the play area below the top HUD (boss bar, wave strip).</summary>
        private bool HasEnteredFrame(Rect viewport)
        {
            float top = config.entryViewportTop;
            float visibleWidth = Mathf.Clamp01(viewport.xMax) - Mathf.Clamp01(viewport.xMin);
            float visibleHeight = Mathf.Clamp(viewport.yMax, 0f, top) - Mathf.Clamp(viewport.yMin, 0f, top);
            return visibleWidth * visibleHeight >= viewport.width * viewport.height * config.entryVisibleFraction;
        }

        private void StopIntro()
        {
            pendingIntro = false;
            if (!playingIntro) return;
            playingIntro = false;
            UpdateSlowMotion();
            controller?.SetIntroPullback(false);
            groundFx?.Release(ref crackHandle);
        }

        private void SetTrackedBoss(BossBase target)
        {
            controller?.SetFramedBoss(target);
            if (compass != null) compass.BossTarget = target;
        }

        private void OnGameOver(GameOverEvent evt)
        {
            if (evt.Outcome == RunOutcome.Victory)
            {
                // 22.1e: the map's boss keeps crumbling under the victory beat, which owns time from here.
                deathSlowMotionRemaining = 0f;
                UpdateSlowMotion();
            }
            else
            {
                CancelDeath();
            }
            StopIntro();
            SetTrackedBoss(null);
        }

        private void OnRevive()
        {
            if (boss != null && !boss.IsDead) SetTrackedBoss(boss);
        }

        private void EndEncounter(BossBase ended)
        {
            if (ended != boss || ReferenceEquals(boss, null)) return;
            boss.EncounterEnded -= endEncounter;
            StopIntro();
            if (ended != null && ended.IsDead && !game.IsGameOver && deathSequence?.Play(ended) == true)
            {
                deathSlowMotionRemaining = config.deathSlowMotionDuration;
                UpdateSlowMotion();
            }
            boss = null;
            SetTrackedBoss(null);
        }

        private void UpdateSlowMotion()
        {
            float intro = playingIntro && elapsed < config.slowMotionDuration ? config.slowMotionScale : 1f;
            float death = deathSlowMotionRemaining > 0f ? config.deathSlowMotionScale : 1f;
            gameplayTime.SetSlowMotion(Mathf.Min(intro, death));
        }

        private void CancelDeath()
        {
            deathSequence?.Cancel();
            deathSlowMotionRemaining = 0f;
            UpdateSlowMotion();
        }

        public void Dispose()
        {
            EndEncounter(boss);
            CancelDeath();
            events.Unsubscribe<BossSpawnedEvent>(OnBossSpawned);
            events.Unsubscribe<GameOverEvent>(OnGameOver);
            game.OnHeroRevived -= OnRevive;
        }
    }
}

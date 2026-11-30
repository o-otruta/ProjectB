#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Reflection;
using ProjectB.Abilities;
using ProjectB.Combat;
using ProjectB.Core.BalanceBot;
using ProjectB.Visuals;
using UnityEngine;

namespace ProjectB.Core.Benchmark
{
    public sealed partial class VisualBenchmarkRunner
    {
        internal static readonly string[] IsolatedAbilityIds =
        {
            "orbital_small_sword", "GuardianShield", "Shooter", "Fireball", "Boomerang",
            "ChainLightning", "BuzzsawChakram", "PoisonAlchemist", "GlacialShatter", "IceAura",
            "LaserTurret", "MiniDragon", "VoxelTornado", "SkyfallSpire", "ShadowDecoy",
            "BlackHole", "EarthquakeSlam"
        };

        private static readonly int[] AbilityLevels = { 1, 10, 30 };
        private int? previousAbilityQuality;

        private bool ApplyAbilityQuality()
        {
            if (previousAbilityQuality.HasValue) return true;
            int web = Array.IndexOf(QualitySettings.names, "Web");
            if (web < 0)
            {
                Abort("The Abilities pass requires the Web quality level.");
                return false;
            }
            previousAbilityQuality = QualitySettings.GetQualityLevel();
            QualitySettings.SetQualityLevel(web, true);
            return true;
        }

        private void RestoreAbilityQuality()
        {
            if (!previousAbilityQuality.HasValue) return;
            QualitySettings.SetQualityLevel(previousAbilityQuality.Value, true);
            previousAbilityQuality = null;
        }

        private IEnumerator RunAbilityPass(VisualBenchmarkPass pass, int completed, int total)
        {
            FindAnyObjectByType<BalanceBotBrain>()?.Unbind();
            if (heroHealth.TryGetComponent(out HeroCombat weapon)) weapon.enabled = false;
            heroAbilities.ClearActiveBuildForBenchmark();
            StageBuild(Array.Empty<string>());
            DamageNumberSettings.Current.SetMode(DamageNumberMode.Compact, persist: false);
            if (pass.IsLandscape && cameraController != null) cameraController.SetLandscapeFovOverride(pass.Fovs[0]);
            // The text announcements use their own canvas, separate from Compact damage numbers and the HP bar.
            Transform announcements = vfx != null ? vfx.transform.Find("TextPopupCanvas") : null;
            if (announcements != null) announcements.gameObject.AddComponent<CanvasGroup>().alpha = 0f;

            // Day is the first preset in LightingConfig. Fail if the configuration has drifted.
            lighting?.Apply(0);
            if (lighting?.Current?.id != "day")
            {
                Abort("The Abilities pass requires Day lighting.");
                yield break;
            }
            yield return WaitCleanFrames();

            FieldInfo fireTimer = null;
            ActiveAbility ability = null;
            for (int i = 0; i < AbilityLevels.Length; i++)
            {
                int level = AbilityLevels[i];
                Status = $"{pass.Label}: {pass.AbilityId} Lv {level}";
                cheatMenu.ClearAllMobs();

                // GrantOrUpgradeAbility already cycles through the asset's modifier list by current level.
                GrantUpTo(pass.AbilityId, level);
                if (heroAbilities.ActiveAbilities.Count != 1 || GetAbilityLevel(pass.AbilityId) != level)
                {
                    Abort($"Could not stage {pass.AbilityId} Lv {level} as the only active ability.");
                    yield break;
                }
                if (ability == null)
                {
                    ability = heroAbilities.ActiveAbilities[0];
                    fireTimer = FindAbilityFireTimer(ability.GetType());
                }
                fireTimer?.SetValue(ability, float.MaxValue);
                if (level == 30)
                {
                    GrantUpTo("AreaTome", settings.SynergyPassiveLevel);
                    if (ability is FireballAbility) heroAbilities.TryActivateSynergyById(SynergyIds.SteamBlast);
                }
                if (level > 1) yield return WaitGameSeconds(0.85f);

                // The same spawn seed is shared by both orientations and all levels.
                UnityEngine.Random.InitState(settings.Seed);
                SpawnRing(settings.RingEnemy, 18, 8f, 12f);
                // Inner targets let short-range abilities and the Fireball impact read in the same framing.
                SpawnRing(settings.RingEnemy, 3, 3.5f, 4.5f);
                if (level == 30 && ability is FireballAbility)
                {
                    foreach (var enemy in waveManager.ActiveEnemies)
                        if (enemy != null) enemy.ApplySlow(0.5f, 3f);
                }

                yield return WaitGameSeconds(0.25f);
                Physics.SyncTransforms();
                float captureAt = CueAbility(ability, fireTimer);
                string name = $"ab_{pass.AbilityId}_lv{level:00}_{(pass.IsLandscape ? "land" : "port")}";
                yield return MeasureAbilityWindow(pass, name, captureAt);
                Progress = (float)(completed + i + 1) / total;
            }
        }

        private static FieldInfo FindAbilityFireTimer(Type type)
        {
            // Set the existing cooldown deadline so the normal gameplay tick and target selection cast the effect.
            // Persistent effects already tick continuously and have no cast deadline.
            for (; type != typeof(ActiveAbility); type = type.BaseType)
            {
                var timer = type.GetField("nextFireTime", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (timer != null) return timer;
            }
            return null;
        }

        private float CueAbility(ActiveAbility ability, FieldInfo fireTimer)
        {
            if (ability is SkyfallSpireAbility skyfall)
            {
                skyfall.StartStrike(heroHealth.transform.position + new Vector3(-3f, 0f, 4f));
                return 0.60f;
            }

            fireTimer?.SetValue(ability, Time.time);
            switch (ability)
            {
                case PoisonFlaskAbility: return 0.60f;
                case FireballAbility: return 0.34f;
                case ShooterAbility: return 0.08f;
                case IceAuraAbility:
                case BlackHoleAbility: return 0.40f;
                default: return 0.15f;
            }
        }

        private IEnumerator MeasureAbilityWindow(VisualBenchmarkPass pass, string name, float captureAt)
        {
            frameCount = 0;
            skipFrames = 1;
            lastFrameRealTime = Time.realtimeSinceStartupAsDouble;
            float start = Time.time;
            float realStart = Time.realtimeSinceStartup;
            bool captured = !settings.CaptureScreenshots;
            while (Time.time - start < settings.MeasureSeconds &&
                   Time.realtimeSinceStartup - realStart < REAL_TIMEOUT_SECONDS)
            {
                Maintain();
                if (!captured && Time.time - start >= captureAt)
                {
                    yield return new WaitForEndOfFrame();
                    TakeShot(pass, VisualBenchmarkScene.Abilities, pass.Label, name);
                    captured = true;
                    skipFrames = 2;
                    lastFrameRealTime = Time.realtimeSinceStartupAsDouble;
                }
                yield return null;
                SampleFrame();
            }
            report.AddWindow(pass, VisualBenchmarkScene.Abilities, BuildWindowStats(), name);
        }
    }
}
#endif

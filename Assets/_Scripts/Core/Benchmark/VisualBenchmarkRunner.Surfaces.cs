#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using ProjectB.Abilities;
using ProjectB.Combat;
using ProjectB.Core.BalanceBot;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using UnityEngine;

namespace ProjectB.Core.Benchmark
{
    /// <summary>
    /// Sprint 21.18: the puddle scene. No enemies and no bot: first the puddle shape of every ability that spills
    /// one, at Lv 1 and Lv 20, each alone in front of the hero; then four strips of tar, poison and water set off at
    /// one end, shot frame by frame while the reaction fronts run along them; last, enemy puddles beside the hero's
    /// own. Shots are camera-only (no HUD).
    /// </summary>
    public sealed partial class VisualBenchmarkRunner
    {
        private static readonly string[] SurfaceShapeAbilityIds =
            { "Fireball", "PoisonAlchemist", "TarFlask", "RainCloud", "GlacialShatter", "MiniDragon" };

        private static readonly int[] SurfaceShapeLevels = { 1, 20 };

        /// <summary>Game seconds a spill gets to splash in before its shot; the rain cloud rains for longer.</summary>
        private const float SurfaceSettleSeconds = 1.2f;
        private const float RainSettleSeconds = 2.5f;

        /// <summary>Game seconds after the trigger at which the fronts are shot.</summary>
        private static readonly float[] FrontShotTimes = { 0.1f, 0.35f, 0.7f, 1.1f, 1.6f, 2.3f };
        private const float FrontStripLength = 16f;
        private const float FrontStripDuration = 14f;
        private const float FrontStripPotency = 20f;

        private static readonly SurfaceType[] FrontStrips =
            { SurfaceType.Tar, SurfaceType.Poison, SurfaceType.Water, SurfaceType.Water };

        private static readonly Element[] FrontTriggers =
            { Element.Fire, Element.Fire, Element.Lightning, Element.Frost };

        private IEnumerator RunSurfacesScene(VisualBenchmarkPass pass)
        {
            SurfaceSystem surfaces = waveManager.Elemental?.Surfaces;
            if (surfaces == null)
            {
                Abort("Surfaces scene: the run has no SurfaceSystem.");
                yield break;
            }

            Refreeze();
            FindAnyObjectByType<BalanceBotBrain>()?.Unbind();
            if (heroHealth.TryGetComponent(out HeroCombat weapon)) weapon.enabled = false;
            if (pass.IsLandscape && cameraController != null) cameraController.SetLandscapeFovOverride(pass.Fovs[0]);
            Transform announcements = vfx != null ? vfx.transform.Find("TextPopupCanvas") : null;
            if (announcements != null)
            {
                if (!announcements.TryGetComponent(out CanvasGroup group)) group = announcements.gameObject.AddComponent<CanvasGroup>();
                group.alpha = 0f;
            }
            string orientation = pass.IsLandscape ? "land" : "port";

            for (int a = 0; a < SurfaceShapeAbilityIds.Length; a++)
            {
                string id = SurfaceShapeAbilityIds[a];
                heroAbilities.ClearActiveBuildForBenchmark();
                for (int l = 0; l < SurfaceShapeLevels.Length; l++)
                {
                    int level = SurfaceShapeLevels[l];
                    Status = $"{pass.Label}: puddles {id} Lv {level}";
                    cheatMenu.ClearAllMobs();
                    GrantUpTo(id, level);
                    ActiveAbility ability = heroAbilities.GetActiveAbilityById(id);
                    if (ability == null || ability.Level != level)
                    {
                        Debug.LogWarning($"[VisualBenchmark] Surfaces: could not stage {id} Lv {level}.");
                        break;
                    }
                    // Only the staged spill: the ability does not cast on its own.
                    FindAbilityFireTimer(ability.GetType())?.SetValue(ability, float.MaxValue);
                    surfaces.Clear();
                    yield return WaitGameSeconds(0.2f);

                    Vector3 at = heroHealth.transform.position + new Vector3(0f, 0f, 1.5f);
                    if (!SpillForShot(ability, at))
                    {
                        Debug.LogWarning($"[VisualBenchmark] Surfaces: {id} Lv {level} spilled nothing.");
                        continue;
                    }
                    yield return WaitGameSeconds(ability is RainCloudAbility ? RainSettleSeconds : SurfaceSettleSeconds);
                    yield return WaitCleanFrames();
                    yield return new WaitForEndOfFrame();
                    TakeShot(pass, VisualBenchmarkScene.Surfaces, pass.Label, $"surf_{id}_lv{level:00}_{orientation}",
                        cameraOnly: true);
                }
            }

            heroAbilities.ClearActiveBuildForBenchmark();
            yield return RunFronts(pass, surfaces, orientation);
            yield return RunEnemyPuddles(pass, surfaces, orientation);
            surfaces.Clear();
        }

        /// <summary>Frost Wisp's frostZoneRadius / duration (FrostWispEnemyData defaults); the shot holds it longer.</summary>
        private const float WispIceRadius = 2.6f;
        private const float EnemyPuddleShotDuration = 10f;

        /// <summary>
        /// Enemy puddles next to the hero's own: Demon Lord's fire-charge fire and a Frost Wisp's ice (red rim only)
        /// beside a Lv 1 hero fireball's fire, so the author can tell the sides apart at a glance.
        /// </summary>
        private IEnumerator RunEnemyPuddles(VisualBenchmarkPass pass, SurfaceSystem surfaces, string orientation)
        {
            Status = $"{pass.Label}: enemy puddles";
            surfaces.Clear();
            Vector3 hero = heroHealth.transform.position;
            hero.y = 0f;
            Vector3 side = pass.IsLandscape ? new Vector3(4.5f, 0f, 0.5f) : new Vector3(0f, 0f, 4.5f);
            Vector3 own = pass.IsLandscape ? new Vector3(0f, 0f, 3.5f) : new Vector3(2.2f, 0f, 0f);

            var demon = settings.Boss as BossData;
            float chargeRadius = demon != null ? demon.demonChargePuddleRadius : 2f;
            surfaces.Create(SurfaceType.Fire, hero - side, chargeRadius, EnemyPuddleShotDuration, ElementOwner.Enemy, 10f,
                "DemonLord_FireCharge");
            surfaces.Create(SurfaceType.Ice, hero + side, WispIceRadius, EnemyPuddleShotDuration, ElementOwner.Enemy, 0f);

            GrantUpTo("Fireball", 1);
            if (heroAbilities.GetActiveAbilityById("Fireball") is FireballAbility fireball)
            {
                FindAbilityFireTimer(typeof(FireballAbility))?.SetValue(fireball, float.MaxValue);
                fireball.SpillFireAt(hero + own);
            }

            yield return WaitGameSeconds(SurfaceSettleSeconds);
            yield return WaitCleanFrames();
            yield return new WaitForEndOfFrame();
            TakeShot(pass, VisualBenchmarkScene.Surfaces, pass.Label, $"enemy_puddles_{orientation}", cameraOnly: true);
            heroAbilities.ClearActiveBuildForBenchmark();
        }

        /// <summary>One cast of <paramref name="ability"/> at its current level, as in a fight, at <paramref name="at"/>.</summary>
        private static bool SpillForShot(ActiveAbility ability, Vector3 at)
        {
            switch (ability)
            {
                case FireballAbility fireball:
                    return fireball.SpillFireAt(at) > 0;
                case PoisonFlaskAbility flask: // Tar Flask is the same ability with tar data
                    return flask.SpawnPuddleAt(at) > 0;
                case RainCloudAbility rain:
                    return rain.SummonAt(at) != null; // rains at once, then on by itself until the shot
                case GlacialShatterAbility glacial:
                    glacial.TriggerFreezeWave(); // the ice is left under the hero
                    return true;
                case MiniDragonAbility dragon:
                    return dragon.HandleFlameHit(at, 1f);
                default:
                    return false;
            }
        }

        /// <summary>
        /// Four strips (tar, poison, water, water) side by side across the frame, the hero between the middle two;
        /// each is set off at its start (fire, fire, lightning, frost) and shot while Wildfire, Explosion, Electrify
        /// and Freeze run along it. Landscape lays them left to right, portrait bottom to top.
        /// </summary>
        private IEnumerator RunFronts(VisualBenchmarkPass pass, SurfaceSystem surfaces, string orientation)
        {
            Status = $"{pass.Label}: reaction fronts";
            surfaces.Clear();
            Vector3 hero = heroHealth.transform.position;
            hero.y = 0f;
            Vector3 along = pass.IsLandscape ? Vector3.right : Vector3.forward;
            Vector3 across = pass.IsLandscape ? Vector3.forward : Vector3.right;
            float spacing = pass.IsLandscape ? 3f : 2.5f;
            float radius = pass.IsLandscape ? 0.9f : 0.8f;
            float half = FrontStripLength * 0.5f;

            for (int s = 0; s < FrontStrips.Length; s++)
            {
                Vector3 row = hero + across * ((1.5f - s) * spacing);
                for (float d = -half; d <= half + 0.001f; d += radius * 0.6f)
                {
                    surfaces.Create(FrontStrips[s], row + along * d, radius, FrontStripDuration, ElementOwner.Hero,
                        FrontStripPotency, "VisualBenchmark");
                }
            }
            yield return WaitGameSeconds(SurfaceSettleSeconds);
            yield return WaitCleanFrames();
            yield return new WaitForEndOfFrame();
            TakeShot(pass, VisualBenchmarkScene.Surfaces, pass.Label, $"front_{orientation}_0000ms", cameraOnly: true);

            for (int s = 0; s < FrontStrips.Length; s++)
            {
                Vector3 start = hero + across * ((1.5f - s) * spacing) - along * half;
                surfaces.Touch(FrontTriggers[s], start, radius, ElementOwner.Hero, FrontStripPotency, FrontStripPotency);
            }

            float triggered = Time.time;
            for (int i = 0; i < FrontShotTimes.Length; i++)
            {
                while (Time.time - triggered < FrontShotTimes[i])
                {
                    Maintain();
                    yield return null;
                }
                yield return new WaitForEndOfFrame();
                int ms = Mathf.RoundToInt((Time.time - triggered) * 1000f);
                TakeShot(pass, VisualBenchmarkScene.Surfaces, pass.Label, $"front_{orientation}_{ms:0000}ms", cameraOnly: true);
            }
        }
    }
}
#endif

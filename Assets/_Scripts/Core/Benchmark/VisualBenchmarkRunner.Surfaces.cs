#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using ProjectB.Abilities;
using ProjectB.Combat;
using ProjectB.Core.BalanceBot;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Player;
using UnityEngine;

namespace ProjectB.Core.Benchmark
{
    /// <summary>
    /// Sprint 21.18: the puddle scene. No enemies and no bot: first the fire scatters (fireball, dragon, meteor) at
    /// Lv 1 / 6 / 10 / 20, then the puddle shape of every other ability that spills one, at Lv 1 and Lv 20, each alone
    /// in front of the hero; then four strips of tar, poison and water set off at
    /// one end, shot frame by frame while the reaction fronts run along them; last, enemy puddles beside the hero's
    /// own. Shots are camera-only (no HUD).
    /// </summary>
    public sealed partial class VisualBenchmarkRunner
    {
        private static readonly string[] SurfaceShapeAbilityIds =
            { "PoisonAlchemist", "TarFlask", "RainCloud", "GlacialShatter" };

        private static readonly int[] SurfaceShapeLevels = { 1, 20 };

        /// <summary>
        /// Sprint 21.18: the fire scatters (fireball, dragon, Mage's meteors) at the levels a player reaches (Lv 6–10 in
        /// a 15-minute run) and at Lv 20. Only the fireball's fire grows with its level (its blast); the dragon's and the
        /// meteors' fire grow with the area bonus alone, so they are shot at the fireball's growth of that level.
        /// </summary>
        private static readonly int[] ScatterGrowthLevels = { 1, 6, 10, 20 };

        private const string MeteorShotId = "Meteor";
        private const float ScatterShotAhead = 3.5f;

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

            yield return RunScatterGrowth(pass, surfaces, orientation);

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

        /// <summary>
        /// The three fire scatters at <see cref="ScatterGrowthLevels"/>, each alone in front of the hero: the fireball at
        /// that level, then the dragon's and a meteor's fire at the same growth (area bonus) as that fireball.
        /// </summary>
        private IEnumerator RunScatterGrowth(VisualBenchmarkPass pass, SurfaceSystem surfaces, string orientation)
        {
            // One place on the arena (its safe centre) and one seed per spill, whatever the bot did before, so runs
            // with different shape data are shot alike. The spill lands far enough ahead not to hide behind the hero.
            yield return PlaceHeroForScatters();
            Vector3 at = heroHealth.transform.position + new Vector3(0f, 0f, ScatterShotAhead);
            for (int l = 0; l < ScatterGrowthLevels.Length; l++)
            {
                int level = ScatterGrowthLevels[l];
                Status = $"{pass.Label}: fire scatter Lv {level}";
                heroAbilities.ClearActiveBuildForBenchmark();
                cheatMenu.ClearAllMobs();
                GrantUpTo("Fireball", level);
                if (!(heroAbilities.GetActiveAbilityById("Fireball") is FireballAbility fireball) || fireball.Level != level)
                {
                    Debug.LogWarning($"[VisualBenchmark] Surfaces: could not stage Fireball Lv {level}.");
                    break;
                }
                FindAbilityFireTimer(typeof(FireballAbility))?.SetValue(fireball, float.MaxValue);
                float growth = FireballGrowth(fireball);
                surfaces.Clear();
                yield return WaitGameSeconds(0.2f);
                ReseedSurfaces(surfaces, ScatterSeed(l, 0));
                fireball.SpillFireAt(at);
                yield return ShootScatter(pass, $"growth_Fireball_lv{level:00}_{orientation}");
                DevLog.Log($"[VisualBenchmark] Surfaces: Fireball Lv {level} grows x{growth:0.00}; dragon and meteor shot at it.");
                heroAbilities.ClearActiveBuildForBenchmark();
                // The meta profile already brings an area bonus: add what takes the multiplier to the fireball's growth.
                float areaPercent = heroStats != null ? (growth - heroStats.GlobalAreaMultiplier) * 100f : 0f;
                heroStats?.AddAreaPercent(areaPercent);
                try
                {
                    GrantUpTo("MiniDragon", 1);
                    if (heroAbilities.GetActiveAbilityById("MiniDragon") is MiniDragonAbility dragon)
                    {
                        FindAbilityFireTimer(typeof(MiniDragonAbility))?.SetValue(dragon, float.MaxValue);
                        surfaces.Clear();
                        yield return WaitGameSeconds(0.6f); // past the dragon's puddle interval
                        if (!Mathf.Approximately(dragon.AreaMultiplier, growth))
                            Debug.LogWarning($"[VisualBenchmark] Surfaces: the dragon grows x{dragon.AreaMultiplier:0.00}, not x{growth:0.00}.");
                        ReseedSurfaces(surfaces, ScatterSeed(l, 1));
                        if (dragon.HandleFlameHit(at, 1f))
                            yield return ShootScatter(pass, $"growth_MiniDragon_lv{level:00}_{orientation}");
                        else Debug.LogWarning($"[VisualBenchmark] Surfaces: the dragon spilled nothing at Lv {level}.");
                    }
                    heroAbilities.ClearActiveBuildForBenchmark();

                    surfaces.Clear();
                    yield return WaitGameSeconds(0.2f);
                    ReseedSurfaces(surfaces, ScatterSeed(l, 2));
                    if (SpillMeteorFireForShot(surfaces, at, growth))
                        yield return ShootScatter(pass, $"growth_{MeteorShotId}_lv{level:00}_{orientation}");
                }
                finally
                {
                    heroStats?.AddAreaPercent(-areaPercent);
                }
            }
            heroAbilities.ClearActiveBuildForBenchmark();
            surfaces.Clear();
        }

        /// <summary>The hero on the arena's safe centre, the spill point at the centre itself; the camera settles.</summary>
        private IEnumerator PlaceHeroForScatters()
        {
            Transform hero = heroHealth.transform;
            Vector3 spot = new Vector3(0f, hero.position.y, -ScatterShotAhead);
            hero.position = spot;
            if (hero.TryGetComponent(out Rigidbody body))
            {
                body.position = spot;
                body.linearVelocity = Vector3.zero;
            }
            Physics.SyncTransforms();
            yield return WaitGameSeconds(1.5f);
        }

        private static readonly System.Reflection.FieldInfo SurfaceRandom = typeof(SurfaceSystem).GetField(
            "rng", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        private static uint ScatterSeed(int level, int ability) => 0x2118u + (uint)level * 97u + (uint)ability * 13u;

        /// <summary>Sets the surface system's random state, so the next spill is the same in every run.</summary>
        private static void ReseedSurfaces(SurfaceSystem surfaces, uint seed)
        {
            if (SurfaceRandom != null) SurfaceRandom.SetValue(surfaces, seed);
            else Debug.LogWarning("[VisualBenchmark] Surfaces: no SurfaceSystem.rng to reseed; spills differ between runs.");
        }

        private IEnumerator ShootScatter(VisualBenchmarkPass pass, string name)
        {
            yield return WaitGameSeconds(SurfaceSettleSeconds);
            yield return WaitCleanFrames();
            yield return new WaitForEndOfFrame();
            TakeShot(pass, VisualBenchmarkScene.Surfaces, pass.Label, name, cameraOnly: true);
        }

        private static readonly System.Reflection.PropertyInfo FireballBlastRadius = typeof(FireballAbility).GetProperty(
            "ReadoutRadius", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        /// <summary>The fireball's growth since level 1, as its fire sees it (blast radius over the authored one).</summary>
        private static float FireballGrowth(FireballAbility fireball)
        {
            float authored = fireball.Data is FireballAbilityData d ? d.explosionRadius : 0f;
            object radius = FireballBlastRadius?.GetValue(fireball);
            return authored > 0f && radius is float r ? r / authored : fireball.AreaMultiplier;
        }

        /// <summary>
        /// One meteor's fire at <paramref name="growth"/>, the way <c>HeroUltimate.LeaveMeteorFire</c> lays it (the
        /// meteor's fire grows with the area bonus only), from the hero's data.
        /// </summary>
        private bool SpillMeteorFireForShot(SurfaceSystem surfaces, Vector3 at, float growth)
        {
            if (heroUltimate == null) heroUltimate = FindAnyObjectByType<HeroUltimate>();
            HeroData data = heroUltimate != null ? heroUltimate.ActiveHeroData : null;
            if (data == null || data.meteorFirePuddleRadius <= 0f || data.meteorFirePuddleDuration <= 0f)
            {
                Debug.LogWarning("[VisualBenchmark] Surfaces: no hero data for the meteor fire.");
                return false;
            }
            float scaled = data.meteorFirePuddleRadius * growth;
            SurfaceShape shape = data.meteorFirePuddleShape.GrownFor(scaled, growth, out float reach);
            return surfaces.Create(SurfaceType.Fire, at, reach, in shape, data.meteorFirePuddleDuration, ElementOwner.Hero,
                data.meteorBaseDamage, DamageSourceIds.Ultimate) != 0;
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

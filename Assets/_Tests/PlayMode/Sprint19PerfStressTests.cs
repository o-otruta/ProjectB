#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.BalanceBot;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VContainer;
using VContainer.Unity;

namespace ProjectB.Tests.PlayMode
{
    public class Sprint19PerfStressTests
    {
        private const int Seed = 1900;
        private const int Wave = 34;
        private const int AbilityLevel = 20;
        private const int WarmupFrames = 240;

        private static readonly string[] AbilityIds =
        {
            "orbital_small_sword", "Fireball", "ChainLightning", "EarthquakeSlam", "SkyfallSpire", "Boomerang"
        };

        /// <summary>Sprint 21.7f: the Visual Benchmark "Reactions" build (Rain Cloud, Chain Lightning, Fireball,
        /// Poison Flask, Tar Flask, Glacial Shatter).</summary>
        private static readonly string[] ReactionBuildIds =
        {
            "RainCloud", "ChainLightning", "Fireball", "PoisonAlchemist", "TarFlask", "GlacialShatter"
        };

        /// <summary>The Reactions build with Arcane Tornado in place of Chain Lightning: the only source of the
        /// Elemental Vortex. Together the two builds meet all 11 reactions (this one lacks Stun and Electrify).</summary>
        private static readonly string[] VortexBuildIds =
        {
            "RainCloud", "VoxelTornado", "Fireball", "PoisonAlchemist", "TarFlask", "GlacialShatter"
        };

        /// <summary>Sprint 21.7f budgets: element markers per frame (Editor), surfaces and clouds alive.</summary>
        private const double ElementsBudgetMs = 0.6;
        /// <summary>Warm-up of the Reactions build: long enough for every reaction of the build to happen once
        /// (run statistics keys, achievement set entries) before the measured frames.</summary>
        private const int ReactionWarmupFrames = 900;
        /// <summary>21.18: puddles are cells with no count limit, so the guard is the covered area. The Reactions build
        /// covers up to ~260 m² with 300 enemies; before 21.18 the same build spread over ~4 600 m².</summary>
        private const float SurfaceAreaBudget = 600f;
        /// <summary>One puddle cell is 0.5 × 0.5 m (`SurfaceCellMap.CellSize`, internal to the runtime).</summary>
        private const float SurfaceCellArea = 0.25f;
        private const int CloudBudget = 10;

        [UnityTest]
        public IEnumerator Population_300_Quick() => Measure(300, 120, population: true, checkAllocations: true);

        /// <summary>
        /// Sprint 21.7b–c: the same population while every enemy keeps rotating statuses and reactions, and hero
        /// surfaces in the enemy ring keep exploding, burning and carrying current.
        /// </summary>
        [UnityTest]
        public IEnumerator Population_300_Elements_Quick() =>
            Measure(300, 120, population: true, checkAllocations: true, elements: true);

        /// <summary>
        /// Sprint 21.7f acceptance: 300 enemies against the real "Reactions" build at Lv 20 — the abilities themselves
        /// wet, burn, poison, tar, freeze and stun the crowd, so every reaction comes from play, not from a script.
        /// </summary>
        [UnityTest, Explicit, Category("Sprint21Elements")]
        public IEnumerator Population_300_Reactions() =>
            Measure(300, 600, population: true, checkAllocations: true, reactionBuildIds: ReactionBuildIds);

        /// <summary>The same acceptance for the Elemental Vortex: tornadoes draw in the build's puddles and carry them.</summary>
        [UnityTest, Explicit, Category("Sprint21Elements")]
        public IEnumerator Population_300_Reactions_Vortex() =>
            Measure(300, 600, population: true, checkAllocations: true, reactionBuildIds: VortexBuildIds,
                requiredReaction: ReactionId.Vortex);

        [UnityTest, Explicit, Category("Sprint19Perf")]
        public IEnumerator Population_300() => Measure(300, 600, population: true);
        [UnityTest, Explicit, Category("Sprint19Perf")]
        public IEnumerator Population_400() => Measure(400, 600, population: true);
        [UnityTest, Explicit, Category("Sprint19Perf")]
        public IEnumerator Population_500() => Measure(500, 600, population: true);
        [UnityTest, Explicit, Category("Sprint19Perf")]
        public IEnumerator Churn_300() => Measure(300, 600, population: false);
        [UnityTest, Explicit, Category("Sprint19Perf")]
        public IEnumerator Churn_400() => Measure(400, 600, population: false);
        [UnityTest, Explicit, Category("Sprint19Perf")]
        public IEnumerator Churn_500() => Measure(500, 600, population: false);

        private static IEnumerator Measure(int enemyCount, int frameCount, bool population, bool checkAllocations = false,
            bool elements = false, string[] reactionBuildIds = null, ReactionId requiredReaction = ReactionId.None)
        {
            bool reactionsBuild = reactionBuildIds != null;
            if (!RootServices.TryResolve<SaveManager>(out var save))
            {
                yield return SceneManager.LoadSceneAsync("MainMenu");
                Assert.That(RootServices.TryResolve(out save), Is.True);
            }

            using var saveIsolation = new BalanceBotSaveIsolationScope(save);
            RootServices.TryResolve<AudioManager>(out var audio);
            audio?.SetRequiresUserGestureForTesting(true);
            var profile = ScriptableObject.CreateInstance<BalanceBotMetaProfile>();
            var randomState = UnityEngine.Random.state;
            int oldVSync = QualitySettings.vSyncCount;
            int oldTargetRate = Application.targetFrameRate;
            int oldCaptureRate = Time.captureFramerate;
            float oldTimeScale = Time.timeScale;
            WaveManager waves = null;
            WaveConfig originalConfig = null;
            WaveConfig runtimeConfig = null;
            var configField = typeof(WaveManager).GetField("waveConfig", BindingFlags.Instance | BindingFlags.NonPublic);

            try
            {
                var data = profile.BuildSaveData("knight");
                data.bonusActiveSlots = AbilitySlotService.MAX_ACTIVE_SLOTS - AbilitySlotService.BASE_ACTIVE_SLOTS;
                if (reactionsBuild)
                {
                    // Steady combat, not a first meeting: a reaction the save already knows costs nothing (no toast).
                    foreach (ReactionId known in ReactionIds.All) data.discoveredReactions.Add(ReactionIds.Id(known));
                }
                save.ReplaceDataInMemory(data, saveToActiveStorage: true);
                UnityEngine.Random.InitState(Seed);
                ArenaGenerator.SetNextRunSeedOverride(Seed);
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                Time.captureFramerate = 60;
                Time.timeScale = 1f;

                yield return SceneManager.LoadSceneAsync("Gameplay");
                var game = UnityEngine.Object.FindAnyObjectByType<GameManager>();
                for (int frame = 0; frame < 180 && game.CurrentState != GameState.Playing; frame++) yield return null;
                Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));

                waves = UnityEngine.Object.FindAnyObjectByType<WaveManager>();
                var statistics = UnityEngine.Object.FindAnyObjectByType<GameLifetimeScope>().Container.Resolve<RunStatistics>();
                float hpScale = population ? 1000f : 1f;
                originalConfig = waves.Config;
                if (enemyCount > waves.MaxActiveEnemies)
                {
                    runtimeConfig = UnityEngine.Object.Instantiate(originalConfig);
                    runtimeConfig.maxActiveEnemies = enemyCount;
                    configField.SetValue(waves, runtimeConfig);
                }

                var hero = UnityEngine.Object.FindAnyObjectByType<HeroHealth>();
                hero.SetGodMode(true);
                // Keep fighting on W34 when XP crosses a level-up threshold.
                UnityEngine.Object.FindAnyObjectByType<HeroExperience>().enabled = false;
                StageBuild(UnityEngine.Object.FindAnyObjectByType<HeroAbilities>(),
                    UnityEngine.Object.FindAnyObjectByType<DebugCheatMenu>(), reactionBuildIds ?? AbilityIds);

                waves.JumpToWave(Wave);
                waves.SetWavesFrozen(true);
                // Since 22.1d2 the wave number follows the run clock, which a frozen spawn flow does not stop: the
                // warm-up and the measured frames (25 s) would cross into W35 and unlock "reach W35" mid-measurement
                // (save commit, slot refresh, popup) - a one-off, not steady combat. Hold the number as the attract
                // fight does.
                waves.WaveCounter.Pin(Wave);
                waves.DespawnAllActiveEnemies();
                var mix = new EnemyData[4];
                string[] names = { "SkeletonData", "SlimeData", "OrcChargerData", "ShieldOrcData" };
                for (int type = 0; type < names.Length; type++)
                {
                    mix[type] = originalConfig.enemySchedule.Find(entry => entry.enemy != null && entry.enemy.name == names[type]).enemy;
                    Assert.That(mix[type], Is.Not.Null, names[type]);
                }

                int spawnIndex = 0;
                int elementStep = 0;
                int elementHitAllocations = 0;
                int surfaceAllocations = 0;
                ElementalSystem elemental = elements || reactionsBuild
                    ? UnityEngine.Object.FindAnyObjectByType<GameLifetimeScope>().Container.Resolve<ElementalSystem>()
                    : null;
                TopUp(waves, mix, enemyCount, ref spawnIndex, hpScale);
                Assert.That(waves.EnemiesAlive, Is.EqualTo(enemyCount));
                GameEventBus bus = reactionsBuild
                    ? UnityEngine.Object.FindAnyObjectByType<GameLifetimeScope>().Container.Resolve<GameEventBus>()
                    : null;
                var firstSeen = new ReactionFirstSeen();
                if (bus != null) bus.Subscribe(firstSeen.Handler);
                int warmupFrames = reactionsBuild ? ReactionWarmupFrames : WarmupFrames;
                for (int frame = 0; frame < warmupFrames; frame++)
                {
                    TopUp(waves, mix, enemyCount, ref spawnIndex, hpScale);
                    if (elements && frame >= WarmupFrames - ElementWarmupWaves * ElementWaveFrames && frame % ElementWaveFrames == 0)
                    {
                        ApplySurfaceWave(elemental, hero.transform.position, elementStep);
                        ApplyElementWave(waves, elementStep++);
                    }
                    yield return null;
                }

                var frameTimes = new double[frameCount];
                var mainTimes = new double[frameCount];
                var enemyTimes = new double[frameCount];
                long gcTotal = 0;
                long gcMax = 0;
                long aliveBeforeTopUp = 0;
                int minimumAfterTopUp = enemyCount;
                int initialKills = statistics.EnemiesKilled;
                float startedGameTime = Time.time;
                using var death = new DeathMeasurement(!population);
                using var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
                using var gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
                using var enemy = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "EnemyTickSystem.Tick", 1);
                using var knockback = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "HitFeel.Knockback", 1);
                using var squash = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "HitFeel.Squash", 1);
                using var debris = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "HitFeel.Debris", 1);
                using var groundMarks = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "HitFeel.GroundMarks", 1);
                using var elementTimes = elements || reactionsBuild ? new ElementMarkers(frameCount) : null;
                long explosionsBefore = elemental != null ? elemental.Surfaces.ExplosionsTotal : 0;
                int reactionsBefore = elemental != null ? elemental.TotalReactions : 0;
                int surfacesMax = 0;
                int cloudsMax = 0;
                var feelTimes = new double[frameCount];
                var knockbackTimes = new double[frameCount];
                var squashTimes = new double[frameCount];
                var debrisTimes = new double[frameCount];
                var groundMarkTimes = new double[frameCount];
                Assert.That(main.Valid && gc.Valid && enemy.Valid, Is.True, "Required performance counters are unavailable");
                if (checkAllocations || elements) Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
                using var allocations = checkAllocations ? new EnemyLoopAllocations() : null;
                if (allocations != null)
                {
                    TopUp(waves, mix, enemyCount, ref spawnIndex, hpScale);
                    yield return null; // The new loop takes effect on the next frame.
                }
                firstSeen.MeasureStarted();
                for (int frame = 0; frame < frameCount; frame++)
                {
                    firstSeen.Frame = frame;
                    aliveBeforeTopUp += waves.EnemiesAlive;
                    TopUp(waves, mix, enemyCount, ref spawnIndex, hpScale);
                    if (elements && frame % ElementWaveFrames == 0)
                    {
                        surfaceAllocations += ApplySurfaceWave(elemental, hero.transform.position, elementStep);
                        elementHitAllocations += ApplyElementWave(waves, elementStep++);
                    }
                    minimumAfterTopUp = Math.Min(minimumAfterTopUp, waves.EnemiesAlive);
                    double started = Time.realtimeSinceStartupAsDouble;
                    yield return null;

                    frameTimes[frame] = (Time.realtimeSinceStartupAsDouble - started) * 1000.0;
                    mainTimes[frame] = main.LastValue / 1_000_000.0;
                    enemyTimes[frame] = enemy.LastValue / 1_000_000.0;
                    knockbackTimes[frame] = knockback.LastValue / 1_000_000.0;
                    squashTimes[frame] = squash.LastValue / 1_000_000.0;
                    debrisTimes[frame] = debris.LastValue / 1_000_000.0;
                    groundMarkTimes[frame] = groundMarks.LastValue / 1_000_000.0;
                    feelTimes[frame] = knockbackTimes[frame] + squashTimes[frame] + debrisTimes[frame] + groundMarkTimes[frame];
                    gcTotal += gc.LastValue;
                    gcMax = Math.Max(gcMax, gc.LastValue);
                    elementTimes?.Sample(frame);
                    if (elemental != null)
                    {
                        surfacesMax = Math.Max(surfacesMax, elemental.Surfaces.ActiveCount);
                        cloudsMax = Math.Max(cloudsMax, elemental.Clouds.ActiveCount);
                    }
                    death.Sample();
                }

                int kills = statistics.EnemiesKilled - initialKills;
                float killsPerSecond = kills / Mathf.Max(0.001f, Time.time - startedGameTime);
                death.Print(enemyCount, kills);
                if (population) Assert.That(kills, Is.Zero, "Population must measure surviving enemies");
                double enemyMean = Mean(enemyTimes);
                double hitFeelMean = Mean(feelTimes);
                Array.Sort(frameTimes);
                Array.Sort(mainTimes);
                Array.Sort(enemyTimes);
                Array.Sort(feelTimes);
                Array.Sort(knockbackTimes);
                Array.Sort(squashTimes);
                Array.Sort(debrisTimes);
                Array.Sort(groundMarkTimes);
                UnityEngine.Debug.Log(FormattableString.Invariant(
                    $"[Sprint19Perf] mode={(population ? "Population" : "Churn")} n={enemyCount} kills={kills} kills/s={killsPerSecond:F1} frames={frameCount} aliveMean={(double)aliveBeforeTopUp / frameCount:F1} minAfterTopUp={minimumAfterTopUp} frameP50={Percentile(frameTimes, 0.50):F3} frameP95={Percentile(frameTimes, 0.95):F3} mainP50={Percentile(mainTimes, 0.50):F3} mainP95={Percentile(mainTimes, 0.95):F3} enemyMean={enemyMean:F3} enemyP95={Percentile(enemyTimes, 0.95):F3} hitFeelMean={hitFeelMean:F3} hitFeelP95={Percentile(feelTimes, 0.95):F3} knockbackP95={Percentile(knockbackTimes, 0.95):F3} squashP95={Percentile(squashTimes, 0.95):F3} debrisP95={Percentile(debrisTimes, 0.95):F3} groundMarksP95={Percentile(groundMarkTimes, 0.95):F3} gcMean={(double)gcTotal / frameCount:F1} gcMax={gcMax}"));
                Assert.That(minimumAfterTopUp, Is.EqualTo(enemyCount), "The stress workload did not reach the requested population");
                Assert.That(enemyMean, Is.GreaterThan(0.0), "The enemy tick marker was never sampled");
                if (enemyCount == 300)
                {
                    Assert.That(enemyMean, Is.LessThanOrEqualTo(2.5), "Mean enemy tick exceeded 2.5 ms");
                    Assert.That(hitFeelMean, Is.LessThanOrEqualTo(0.3), "Mean HitFeel marker sum exceeded 0.3 ms");
                }
                if (elements)
                {
                    long explosions = elemental.Surfaces.ExplosionsTotal - explosionsBefore;
                    UnityEngine.Debug.Log($"[Sprint19Perf] elements reactions={elemental.TotalReactions} statuses applied in {elementStep} waves, hit path allocations={elementHitAllocations}, surface allocations={surfaceAllocations}, explosions measured={explosions}, surfaces active={elemental.Surfaces.ActiveCount}/{elemental.Surfaces.Capacity}, clouds={elemental.Clouds.ActiveCount}");
                    UnityEngine.Debug.Log("[Sprint19Perf] " + elementTimes.Report());
                    Assert.That(elementHitAllocations, Is.Zero, "GC in elemental hits, reactions and their listeners");
                    Assert.That(surfaceAllocations, Is.Zero, "GC in placing and touching surfaces, chains and their listeners");
                    Assert.That(elemental.TotalReactions, Is.GreaterThan(0), "The element workload produced no reactions");
                    Assert.That(explosions, Is.GreaterThan(0), "The surface workload produced no explosions while measured");
                }
                if (bus != null) bus.Unsubscribe(firstSeen.Handler);
                if (reactionsBuild)
                {
                    UnityEngine.Debug.Log("[Sprint21Elements] " + firstSeen.Report() +
                        (allocations != null ? $"; first scoped update allocation at measured update #{allocations.FirstUpdateAllocationSample}" : string.Empty));
                    int reactions = elemental.TotalReactions - reactionsBefore;
                    long explosions = elemental.Surfaces.ExplosionsTotal - explosionsBefore;
                    float surfaceAreaMax = surfacesMax * SurfaceCellArea;
                    UnityEngine.Debug.Log(FormattableString.Invariant(
                        $"[Sprint21Elements] reactions build: reactions measured={reactions}, explosions={explosions}, surface cells max={surfacesMax} ({surfaceAreaMax:F0} m²), clouds max={cloudsMax}/{elemental.Clouds.Capacity}, gcMean={(double)gcTotal / frameCount:F1} B, gcMax={gcMax} B"));
                    UnityEngine.Debug.Log("[Sprint21Elements] " + elementTimes.Report());
                    Assert.That(reactions, Is.GreaterThan(0), "The Reactions build produced no reactions while measured");
                    if (requiredReaction != ReactionId.None)
                    {
                        Assert.That(firstSeen.Count(requiredReaction), Is.GreaterThan(0),
                            ReactionIds.Id(requiredReaction) + " never happened in its build");
                    }
                    Assert.That(elementTimes.MeanTotal, Is.LessThanOrEqualTo(ElementsBudgetMs), "Mean Elements.* time exceeded the 21.7f budget");
                    Assert.That(surfaceAreaMax, Is.LessThanOrEqualTo(SurfaceAreaBudget), "Puddles cover too much ground");
                    Assert.That(cloudsMax, Is.LessThanOrEqualTo(CloudBudget), "Too many clouds alive");
                }
                if (allocations != null)
                {
                    UnityEngine.Debug.Log($"[Sprint19Perf] scoped GC allocations per frame, max: update={allocations.MaxUpdateAllocations}, late update={allocations.MaxLateUpdateAllocations}");
                    Assert.That(allocations.UpdateSamples, Is.GreaterThanOrEqualTo(frameCount));
                    Assert.That(allocations.LateUpdateSamples, Is.GreaterThanOrEqualTo(frameCount));
                    Assert.That(allocations.MaxUpdateAllocations, Is.Zero, "GC in the scoped update phase (enemy tick and separation)");
                    Assert.That(allocations.MaxLateUpdateAllocations, Is.Zero, "GC in the scoped late update phase (blob shadows)");
                }
            }
            finally
            {
                if (waves != null) waves.WaveCounter.Unpin();
                if (waves != null && runtimeConfig != null) configField.SetValue(waves, originalConfig);
                UnityEngine.Object.Destroy(runtimeConfig);
                UnityEngine.Object.Destroy(profile);
                ArenaGenerator.SetNextRunSeedOverride(null);
                audio?.SetRequiresUserGestureForTesting(false);
                UnityEngine.Random.state = randomState;
                QualitySettings.vSyncCount = oldVSync;
                Application.targetFrameRate = oldTargetRate;
                Time.captureFramerate = oldCaptureRate;
                Time.timeScale = oldTimeScale;
            }
        }

        private static void StageBuild(HeroAbilities abilities, DebugCheatMenu cheats, string[] abilityIds)
        {
            abilities.SetAbilityLevelCapOverride(AbilityLevel);
            var cards = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH).cards;
            foreach (string id in abilityIds)
            {
                var card = cards.Find(item => item is AbilityCardData ability && ability.abilityData.id == id) as AbilityCardData;
                Assert.That(card, Is.Not.Null, id);
                while (abilities.GetAbilityLevel(id) < AbilityLevel)
                {
                    Assert.That(cheats.GrantOrUpgradeAbility(card), Is.True, id);
                }
            }
            Assert.That(abilities.ActiveAbilities.Count, Is.EqualTo(abilityIds.Length));
        }

        private const int ElementWaveFrames = 20;
        // A full element cycle and then some: every enemy has been frozen and stunned and every reaction type has
        // fired once (first achievement progress, first statistics keys) before the measured frames.
        private const int ElementWarmupWaves = 9;
        private static readonly Element[] ElementCycle =
        {
            Element.Water, Element.Frost, Element.Fire, Element.Lightning, Element.Poison, Element.Tar
        };
        private static readonly int ElementSourceA = ElementSource.FromId("stress_element_a");
        private static readonly int ElementSourceB = ElementSource.FromId("stress_element_b");
        private static readonly System.Collections.Generic.List<EnemyBase> ElementTargets =
            new System.Collections.Generic.List<EnemyBase>(512);

        // Sprint 21.7b: each enemy gets the next element of the cycle from alternating sources, so Burning,
        // Poisoned, Wet, Freeze, Stun, Thermal Shock and Wildfire all tick inside the measured enemy loop.
        // Returns the allocations of the hits themselves (statuses, reactions, events and their listeners).
        private static int ApplyElementWave(WaveManager waves, int step)
        {
            ElementTargets.Clear();
            ElementTargets.AddRange(waves.ActiveEnemies);
            GcAllocs.Begin();
            for (int i = 0; i < ElementTargets.Count; i++)
            {
                EnemyBase enemy = ElementTargets[i];
                if (enemy == null || enemy.IsDead) continue;
                int slot = i + step;
                enemy.TakeDamageFrom(1, false, enemy.transform.position + Vector3.forward, isAoE: true, knockbackScale: 0f,
                    element: ElementCycle[slot % ElementCycle.Length],
                    elementSource: slot % 2 == 0 ? ElementSourceA : ElementSourceB);
            }
            int allocations = GcAllocs.End();
            ElementTargets.Clear();
            return allocations;
        }

        // Sprint 21.7c: four rays from the hero through the enemy ring, two touching surfaces on each. Fire on the
        // poison explodes it and the tar behind catches fire; lightning electrifies water (fire on it boils it into
        // steam every other wave); poison pairs and tar next to ice keep statuses and slips coming. Surfaces live 3 s,
        // so the limit is reached and the oldest hero surfaces are evicted. Returns the allocations of placing and
        // touching them (reactions, chain queueing and their listeners included).
        private static readonly SurfaceType[] SurfaceNear = { SurfaceType.Poison, SurfaceType.Water, SurfaceType.Poison, SurfaceType.Tar };
        private static readonly SurfaceType[] SurfaceFar = { SurfaceType.Tar, SurfaceType.Water, SurfaceType.Poison, SurfaceType.Ice };

        private static int ApplySurfaceWave(ElementalSystem elemental, Vector3 heroPosition, int step)
        {
            SurfaceSystem surfaces = elemental.Surfaces;
            GcAllocs.Begin();
            for (int ray = 0; ray < SurfaceNear.Length; ray++)
            {
                float angle = (step * 41f + ray * 90f) * Mathf.Deg2Rad;
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                surfaces.Create(SurfaceNear[ray], heroPosition + direction * 8f, 2.2f, 3f, ElementOwner.Hero);
                surfaces.Create(SurfaceFar[ray], heroPosition + direction * 11.5f, 2.2f, 3f, ElementOwner.Hero);
                if (ray == 0)
                    surfaces.Touch(Element.Fire, heroPosition + direction * 8f, 1f, ElementOwner.Hero);
                else if (ray == 1)
                    surfaces.Touch(step % 2 == 0 ? Element.Lightning : Element.Fire, heroPosition + direction * 8f, 1f,
                        ElementOwner.Hero);
            }
            int allocations = GcAllocs.End();
            return allocations;
        }

        /// <summary>
        /// Per-frame time of the element markers; Explosion and Shatter can run inside Surfaces, so they are reported
        /// apart. SurfaceVisuals is the look of the puddles (21.7g): quads, particles and lights.
        /// </summary>
        private sealed class ElementMarkers : IDisposable
        {
            private static readonly string[] Names = { "Elements.Surfaces", "Elements.Clouds", "Elements.Poll", "Elements.Particles", "Elements.SurfaceVisuals", "Elements.Explosion", "Elements.Shatter" };
            private const int TopLevelCount = 5;
            private readonly ProfilerRecorder[] recorders = new ProfilerRecorder[Names.Length];
            private readonly double[][] times;
            private readonly double[] totals;

            public ElementMarkers(int frameCount)
            {
                times = new double[Names.Length][];
                for (int i = 0; i < Names.Length; i++)
                {
                    recorders[i] = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, Names[i], 1);
                    times[i] = new double[frameCount];
                }
                totals = new double[frameCount];
            }

            public void Sample(int frame)
            {
                double total = 0.0;
                for (int i = 0; i < Names.Length; i++)
                {
                    double ms = recorders[i].LastValue / 1_000_000.0;
                    times[i][frame] = ms;
                    if (i < TopLevelCount) total += ms;
                }
                totals[frame] = total;
            }

            /// <summary>Mean per-frame time of the top-level markers (ms).</summary>
            public double MeanTotal => Mean(totals);

            public string Report()
            {
                var text = new System.Text.StringBuilder("elements ms");
                text.Append(FormattableString.Invariant($" total(mean/p95)={Mean(totals):F3}/{SortedP95(totals):F3}"));
                for (int i = 0; i < Names.Length; i++)
                    text.Append(FormattableString.Invariant($" {Names[i].Substring(9)}={Mean(times[i]):F3}/{SortedP95(times[i]):F3}"));
                return text.ToString();
            }

            private static double SortedP95(double[] values)
            {
                var copy = (double[])values.Clone();
                Array.Sort(copy);
                return Percentile(copy, 0.95);
            }

            public void Dispose()
            {
                for (int i = 0; i < recorders.Length; i++) recorders[i].Dispose();
            }
        }

        private static void TopUp(WaveManager waves, EnemyData[] mix, int target, ref int spawnIndex, float hpScale)
        {
            int missing = target - waves.EnemiesAlive;
            for (int i = 0; i < missing; i++, spawnIndex++)
            {
                waves.DebugSpawnEnemyNearHero(mix[spawnIndex % mix.Length], 7f + spawnIndex % 9, hpScale: hpScale);
            }
        }

        private sealed class DeathMeasurement : IDisposable
        {
            private static readonly string[] Markers =
            {
                "Total", "Handler", "XpDrop", "CoinDrop", "Vfx", "DamageNumber", "PoolReturn"
            };

            private readonly ProfilerRecorder[] recorders;
            private readonly long[] nanoseconds;

            public DeathMeasurement(bool enabled)
            {
                if (!enabled) return;
                recorders = new ProfilerRecorder[Markers.Length];
                nanoseconds = new long[Markers.Length];
                for (int i = 0; i < Markers.Length; i++)
                    recorders[i] = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "EnemyDeath." + Markers[i], 1);
            }

            public void Sample()
            {
                if (recorders == null) return;
                for (int i = 0; i < Markers.Length; i++)
                    if (recorders[i].Valid) nanoseconds[i] += recorders[i].LastValue;
            }

            public void Print(int population, int kills)
            {
                if (recorders == null || kills == 0) return;
                for (int i = 0; i < Markers.Length; i++)
                    if (recorders[i].Valid)
                        UnityEngine.Debug.Log(FormattableString.Invariant(
                            $"[Sprint19Death] n={population} marker={Markers[i]} us/kill={nanoseconds[i] / (1000.0 * kills):F3}"));
            }

            public void Dispose()
            {
                if (recorders == null) return;
                for (int i = 0; i < Markers.Length; i++) recorders[i].Dispose();
            }
        }

        private static double Mean(double[] values)
        {
            double sum = 0;
            for (int i = 0; i < values.Length; i++) sum += values[i];
            return sum / values.Length;
        }

        private static double Percentile(double[] sorted, double percentile) =>
            sorted[(int)Math.Ceiling(sorted.Length * percentile) - 1];

        // The whole-frame counter also sees the Unity Editor and the Test Runner.
        // Wrap the real VContainer callbacks to assert managed allocations in both enemy phases.
        /// <summary>Which reactions happened for the first time during the warm-up and which only while measured.</summary>
        private sealed class ReactionFirstSeen
        {
            private readonly int[] firstFrame = new int[ReactionIds.Count];
            private readonly int[] counts = new int[ReactionIds.Count];
            private bool measuring;
            public int Frame;
            public readonly Action<ReactionTriggeredEvent> Handler;

            public ReactionFirstSeen()
            {
                for (int i = 0; i < firstFrame.Length; i++) firstFrame[i] = int.MinValue;
                Handler = OnReaction;
            }

            public void MeasureStarted() => measuring = true;

            public int Count(ReactionId reaction) => counts[(int)reaction];

            private void OnReaction(ReactionTriggeredEvent evt)
            {
                int index = (int)evt.Reaction;
                if (index <= 0 || index >= counts.Length) return;
                counts[index]++;
                if (firstFrame[index] == int.MinValue) firstFrame[index] = measuring ? Frame : -1;
            }

            public string Report()
            {
                var text = new System.Text.StringBuilder("reactions (count, first measured frame or warm-up):");
                foreach (ReactionId reaction in ReactionIds.All)
                {
                    int i = (int)reaction;
                    text.Append(' ').Append(ReactionIds.Id(reaction)).Append('=').Append(counts[i]);
                    if (firstFrame[i] >= 0) text.Append("@").Append(firstFrame[i]);
                }
                return text.ToString();
            }
        }

        private sealed class EnemyLoopAllocations : IDisposable
        {
            private readonly PlayerLoopSystem previousLoop = PlayerLoop.GetCurrentPlayerLoop();
            public int UpdateSamples { get; private set; }
            public int LateUpdateSamples { get; private set; }
            public int MaxUpdateAllocations { get; private set; }
            public int MaxLateUpdateAllocations { get; private set; }
            /// <summary>Update sample (0-based) with the first allocation; −1 when there was none.</summary>
            public int FirstUpdateAllocationSample { get; private set; } = -1;

            public EnemyLoopAllocations()
            {
                var loop = previousLoop;
                loop.subSystemList = (PlayerLoopSystem[])loop.subSystemList.Clone();
                Wrap(loop.subSystemList, typeof(UnityEngine.PlayerLoop.Update), typeof(VContainerUpdate), update => () =>
                {
                    GcAllocs.Begin();
                    update();
                    int allocated = GcAllocs.End();
                    if (allocated > 0 && FirstUpdateAllocationSample < 0) FirstUpdateAllocationSample = UpdateSamples;
                    MaxUpdateAllocations = Math.Max(MaxUpdateAllocations, allocated);
                    UpdateSamples++;
                });
                Wrap(loop.subSystemList, typeof(UnityEngine.PlayerLoop.PreLateUpdate), typeof(VContainerLateUpdate), update => () =>
                {
                    GcAllocs.Begin();
                    update();
                    MaxLateUpdateAllocations = Math.Max(MaxLateUpdateAllocations, GcAllocs.End());
                    LateUpdateSamples++;
                });
                PlayerLoop.SetPlayerLoop(loop);
            }

            private static void Wrap(PlayerLoopSystem[] root, Type phase, Type callback,
                Func<PlayerLoopSystem.UpdateFunction, PlayerLoopSystem.UpdateFunction> wrap)
            {
                int phaseIndex = Array.FindIndex(root, system => system.type == phase);
                Assert.That(phaseIndex, Is.GreaterThanOrEqualTo(0), phase.Name);
                var systems = (PlayerLoopSystem[])root[phaseIndex].subSystemList.Clone();
                int callbackIndex = Array.FindIndex(systems, system => system.type == callback);
                Assert.That(callbackIndex, Is.GreaterThanOrEqualTo(0), callback.Name);
                systems[callbackIndex].updateDelegate = wrap(systems[callbackIndex].updateDelegate);
                root[phaseIndex].subSystemList = systems;
            }

            public void Dispose() => PlayerLoop.SetPlayerLoop(previousLoop);
        }
    }
}
#endif

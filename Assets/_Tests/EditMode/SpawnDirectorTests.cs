using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Data.Platform;
using ProjectB.Enemies;
using ProjectB.Player;

namespace ProjectB.Tests.EditMode
{
    public class SpawnDirectorTests
    {
        private readonly List<UnityEngine.Object> tracked = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = tracked.Count - 1; i >= 0; i--)
            {
                if (tracked[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(tracked[i]);
                }
            }
            tracked.Clear();

            // EditMode does not run WaveManager.OnDestroy: drop the pooled enemies' and zones' root containers.
            DestroyRoots("EnemyContainer");
            DestroyRoots("FrostZoneContainer");
            Physics.SyncTransforms();
        }

        private static void DestroyRoots(string name)
        {
            for (GameObject root = GameObject.Find(name); root != null; root = GameObject.Find(name))
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null) tracked.Add(obj);
            return obj;
        }

        private static void SetPrivate(object target, string fieldName, object value)
        {
            FieldInfo fi = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(fi, $"Field '{fieldName}' not found on {target.GetType().Name}");
            fi.SetValue(target, value);
        }

        private EnemyData CreateTestEnemy(string name, EnemyTier tier = EnemyTier.Fodder, int hp = 20, float speed = 4f)
        {
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.name = name;
            data.tier = tier;
            data.hp = hp;
            data.speed = speed;
            data.contactDamage = 5;
            data.xpDrop = 2;
            return data;
        }

        private WaveConfig CreateMinimalWaveConfig(EnemyData enemy, int maxActive = 300)
        {
            WaveConfig asset = AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/_ScriptableObjects/WaveConfig.asset");
            Assert.IsNotNull(asset);
            WaveConfig cfg = Track(UnityEngine.Object.Instantiate(asset));
            cfg.maxActiveEnemies = maxActive;
            cfg.bosses = new List<BossData>();
            cfg.enemySchedule = new List<EnemyWaveEntry>
            {
                new EnemyWaveEntry
                {
                    enemy = enemy,
                    minWave = 1,
                    maxWave = 0,
                    spawnWeight = 1f
                }
            };
            return cfg;
        }

        private (WaveManager wm, HeroHealth hh, GameEventBus bus) CreateWaveManager(WaveConfig cfg, DensityCurveConfig density = null)
        {
            var bus = new GameEventBus();
            var heroGo = Track(new GameObject("DirectorTestHero"));
            var hh = heroGo.AddComponent<HeroHealth>();
            hh.Construct(new HeroRuntimeStats(), bus, null);

            var wmGo = Track(new GameObject("DirectorTestWaveMgr", typeof(WaveManager)));
            var wm = wmGo.GetComponent<WaveManager>();
            SetPrivate(wm, "waveConfig", cfg);
            wm.Construct(hh, null, bus, null, null, null, null, null, null, null, null, null, density);
            wm.SetRunSchedule(TestRunSchedules.FromWaveConfig(cfg, density));
            wm.EnsurePoolsInitialized();
            // The horde starts with the run clock (22.1d2), without the start delay in these tests.
            if (density != null) density.initialStartDelay = 0f;
            return (wm, hh, bus);
        }

        [Test]
        public void ComputeSpawnRate_ZeroWhenAtOrAboveTarget_ClampsToMaxRate_AndAccumulatorCarriesFractionalBudget()
        {
            Assert.AreEqual(0f, DensityCurveConfig.ComputeSpawnRate(50f, 50, 1.0f, 0.5f, 40f), 1e-5f);
            Assert.AreEqual(0f, DensityCurveConfig.ComputeSpawnRate(50f, 80, 1.0f, 0.5f, 40f), 1e-5f);
            Assert.AreEqual(40f, DensityCurveConfig.ComputeSpawnRate(200f, 10, 1.0f, 0.5f, 40f), 1e-5f);
            Assert.AreEqual(0.5f, DensityCurveConfig.ComputeSpawnRate(20f, 19, 0.2f, 0.5f, 40f), 1e-5f);

            var enemy = CreateTestEnemy("AccumSlime");
            var cfg = CreateMinimalWaveConfig(enemy, maxActive: 300);
            var density = Track(ScriptableObject.CreateInstance<DensityCurveConfig>());
            density.targetAliveByMinute = new AnimationCurve(new Keyframe(0f, 10f), new Keyframe(10f, 10f));
            density.spawnRateGainK = 0.2f;
            density.minSpawnRate = 0.5f;
            density.maxSpawnRate = 10f;
            density.fodderPackMin = 1;
            density.fodderPackMax = 1;
            density.patterns = new List<SpawnPatternData>();

            var (wm, _, _) = CreateWaveManager(cfg, density);
            var director = new SpawnDirector(wm, density);
            director.Initialize();

            // deficit = 10, rate = 2.0/s -> after 0.2s acc = 0.4 (< 1, 0 spawned); after 0.5s total -> 1 spawned cleanly
            director.TickWithDeltaTime(0.2f);
            Assert.AreEqual(0, wm.EnemiesAlive);
            Assert.Greater(director.SpawnAccumulator, 0.35f);

            director.TickWithDeltaTime(0.35f);
            Assert.GreaterOrEqual(wm.EnemiesAlive, 1);
        }

        [Test]
        public void SpawnDirector_FormationsAndPacks_NeverExceedMaxActiveEnemiesOrAvailableSlots()
        {
            var fodder = CreateTestEnemy("CapFodder", EnemyTier.Fodder);
            var cfg = CreateMinimalWaveConfig(fodder, maxActive: 300);
            var density = Track(ScriptableObject.CreateInstance<DensityCurveConfig>());
            density.targetAliveByMinute = new AnimationCurve(new Keyframe(0f, 300f), new Keyframe(10f, 300f));
            density.spawnRateGainK = 2.0f;
            density.maxSpawnRate = 60f;
            density.fodderPackMin = 6;
            density.fodderPackMax = 12;
            density.patterns = new List<SpawnPatternData>();

            var (wm, _, _) = CreateWaveManager(cfg, density);
            var director = new SpawnDirector(wm, density);
            director.Initialize();

            for (int i = 0; i < 600; i++)
            {
                director.TickWithDeltaTime(0.05f);
                Assert.LessOrEqual(wm.EnemiesAlive, 300);
            }
            Assert.AreEqual(300, wm.EnemiesAlive);
            Assert.AreEqual(0, wm.AvailableEnemySlots);

            // Every formation must cleanly return 0 when at global cap 300
            foreach (SpawnFormationType fType in Enum.GetValues(typeof(SpawnFormationType)))
            {
                int spawned = director.SpawnFormation(fType, fodder, 24);
                Assert.AreEqual(0, spawned, $"Formation {fType} bypassed MaxActiveEnemies=300 cap");
                Assert.AreEqual(300, wm.EnemiesAlive);
            }

            // Free 5 slots -> formation of 20 spawns strictly 5 (AvailableEnemySlots)
            var buffer = new List<EnemyBase>(wm.ActiveEnemies);
            for (int i = 0; i < 5; i++) wm.DespawnTrackedEnemy(buffer[i]);
            Assert.AreEqual(5, wm.AvailableEnemySlots);

            int partial = director.SpawnFormation(SpawnFormationType.Ring, fodder, 20);
            Assert.AreEqual(5, partial);
            Assert.AreEqual(300, wm.EnemiesAlive);
        }

        [Test]
        public void SpawnFormationMath_AllFormations_StrictlyOffscreen_AcrossAllFourAspectRatios()
        {
            Vector2[] aspects =
            {
                new Vector2(9f, 16f),
                new Vector2(9f, 21f),
                new Vector2(16f, 9f),
                new Vector2(21f, 9f)
            };

            CameraConfig camCfg = Track(ScriptableObject.CreateInstance<CameraConfig>());
            var camGo = Track(new GameObject("FormationAspectCam", typeof(Camera), typeof(CameraController)));
            Camera cam = camGo.GetComponent<Camera>();
            CameraController ctrl = camGo.GetComponent<CameraController>();
            ctrl.offset = new Vector3(0f, 20f, -12f);
            camGo.transform.position = ctrl.offset;
            camGo.transform.rotation = Quaternion.LookRotation(-ctrl.offset);
            ctrl.BindServices(null, camCfg);

            Vector3 heroPos = Vector3.zero;
            Vector3[] buffer = new Vector3[64];
            foreach (Vector2 aspectRatio in aspects)
            {
                float ratio = aspectRatio.x / aspectRatio.y;
                cam.aspect = ratio;
                ctrl.RefreshForAspect(ratio, force: true);

                float offscreenResolver(Vector3 d, float margin) => ctrl.GetOffscreenSpawnDistance(d, margin);

                foreach (SpawnFormationType fType in Enum.GetValues(typeof(SpawnFormationType)))
                {
                    int generated = SpawnFormationMath.ComputePositions(
                        fType,
                        heroPos,
                        new Vector3(0.6f, 0f, 0.8f).normalized,
                        count: 16,
                        arcAngleDeg: 110f,
                        spreadRadius: 1.5f,
                        extraMargin: 1.5f,
                        minRadiusOverride: 0f,
                        baseAngleRad: 0.35f,
                        offscreenResolver,
                        buffer,
                        out _);

                    Assert.AreEqual(16, generated);
                    for (int i = 0; i < generated; i++)
                    {
                        Vector3 offset = buffer[i] - heroPos;
                        Assert.IsFalse(ctrl.IsWorldOffsetInsideFrustum(offset, margin: 0f),
                            $"{fType} point #{i} at offset {offset} is inside frustum for aspect {aspectRatio.x}:{aspectRatio.y}");

                        Vector3 vp = cam.WorldToViewportPoint(buffer[i]);
                        bool inViewport = vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f;
                        Assert.IsFalse(inViewport,
                            $"{fType} point #{i} at {buffer[i]} (vp={vp}) appeared inside {aspectRatio.x}:{aspectRatio.y} viewport");
                    }
                }
            }
        }

        [Test]
        public void SpawnFormationMath_Ring_CoversAllFourSurroundSectors()
        {
            Vector3[] buffer = new Vector3[24];
            int count = SpawnFormationMath.ComputePositions(
                SpawnFormationType.Ring,
                Vector3.zero,
                Vector3.forward,
                count: 16,
                arcAngleDeg: 360f,
                spreadRadius: 0f,
                extraMargin: 1.5f,
                minRadiusOverride: 10f,
                baseAngleRad: 0.25f,
                (_, m) => 10f + m,
                buffer,
                out _);

            Assert.AreEqual(16, count);
            int c0 = 0, c1 = 0, c2 = 0, c3 = 0;
            for (int i = 0; i < count; i++)
            {
                switch (HordeSurroundMath.GetSector(buffer[i].x, buffer[i].z))
                {
                    case 0: c0++; break;
                    case 1: c1++; break;
                    case 2: c2++; break;
                    case 3: c3++; break;
                }
            }

            Assert.AreEqual(4, HordeSurroundMath.CountOccupied(c0, c1, c2, c3, minPerSector: 2),
                $"Ring should occupy all 4 surround sectors (>=2 each); counts=({c0},{c1},{c2},{c3})");
        }

        [Test]
        public void SpawnDirector_RespectsFtueTarget_WaveFreeze_AndBossPhaseFodderShare()
        {
            var fodder = CreateTestEnemy("FtueFodder", EnemyTier.Fodder);
            var heavy = CreateTestEnemy("HeavyGolemite", EnemyTier.Heavy);
            // The forest's map boss (Stone Golem): the director spawns its real prefab at the boss moment.
            BossData boss = RunScheduleProvider.LoadDefault().boss;
            Assert.IsNotNull(boss);

            var cfg = CreateMinimalWaveConfig(fodder, maxActive: 300);
            cfg.enemySchedule.Add(new EnemyWaveEntry
            {
                enemy = heavy,
                minWave = 1,
                maxWave = 0,
                spawnWeight = 10f
            });

            var density = Track(ScriptableObject.CreateInstance<DensityCurveConfig>());
            density.targetAliveByMinute = new AnimationCurve(new Keyframe(0f, 100f), new Keyframe(10f, 200f));
            density.patterns = new List<SpawnPatternData>();

            var (wm, _, bus) = CreateWaveManager(cfg, density);
            RunScheduleConfig schedule = Track(TestRunSchedules.FromWaveConfig(cfg, density));
            schedule.ftueWindows = new[] { new RunFtueWindow { endSeconds = 16.5f, hpMultiplier = 1f, damageMultiplier = 1f, targetAlive = 6 } };
            schedule.boss = boss;
            schedule.bossTimeSeconds = 600f;
            schedule.bossFodderShare = 0.5f;
            wm.SetRunSchedule(schedule);
            var clock = new RunClock();
            var bossDirector = new MapBossDirector(wm, new RunScheduleProvider(schedule), clock, bus);
            var director = new SpawnDirector(wm, density, runClock: clock, bossDirector: bossDirector);
            director.Initialize();

            // 1. FTUE window target
            wm.SetFtueRun(true);
            Assert.AreEqual(6f, director.EvaluateTargetAliveForState(0.1f), 1e-4f, "First FTUE window (0:00-0:16.5) by run time");
            wm.SetFtueRun(false);

            // 2. The boss phase keeps the schedule's fodder share (0.5) and spawns Fodder only
            clock.JumpTo(600f);
            bossDirector.Advance();
            Assert.IsTrue(director.IsBossPhase);
            float bossTarget = director.EvaluateTargetAliveForState(10f);
            Assert.AreEqual(100f, bossTarget, 0.5f, "The boss phase should scale the 200 target by bossFodderShare=0.5");

            for (int i = 0; i < 40; i++)
            {
                clock.Tick(0.1f, GameState.Playing);
                director.TickWithDeltaTime(0.1f);
            }
            int nonBossFodder = 0;
            int nonBossHeavy = 0;
            foreach (EnemyBase e in wm.ActiveEnemies)
            {
                if (e.IsBoss || e.EnemyData is BossData) continue;
                if (e.EnemyData.tier == EnemyTier.Fodder) nonBossFodder++;
                else nonBossHeavy++;
            }
            Assert.Greater(nonBossFodder, 0, "The boss phase must spawn Fodder support");
            Assert.AreEqual(0, nonBossHeavy, "The boss phase must restrict support spawns to Fodder even when Heavy has higher weight");

            // 3. Wave freeze halts director spawning
            int beforeFreeze = wm.EnemiesAlive;
            PropertyInfo frozenProp = typeof(WaveManager).GetProperty("IsWaveFrozen");
            Assert.IsNotNull(frozenProp);
            frozenProp.SetValue(wm, true);
            for (int i = 0; i < 20; i++) director.TickWithDeltaTime(0.1f);
            Assert.AreEqual(beforeFreeze, wm.EnemiesAlive, "Frozen wave must stop SpawnDirector from spawning");
        }

        [Test]
        public void EnemyBase_ComputeFlankApproachDirection_CurvesOutsideDirectRadius_AndGoesDirectInside4Meters()
        {
            Vector3 heroPos = Vector3.zero;
            Vector3 farEnemy = new Vector3(12f, 0f, 0f);
            Vector3 directDir = (heroPos - farEnemy).normalized;

            Vector3 flankDir = EnemyBase.ComputeFlankApproachDirection(farEnemy, heroPos, 60f, 4f);
            Assert.Greater(Vector3.Dot(flankDir, directDir), 0.1f, "Flank direction must still advance toward hero");
            Assert.Greater(Mathf.Abs(flankDir.z), 0.2f, "60 deg flank angle at 12m must create lateral approach velocity");

            // Inside direct radius (<= 4m): strictly direct straight at hero
            Vector3 closeEnemy = new Vector3(3.5f, 0f, 0f);
            Vector3 closeFlank = EnemyBase.ComputeFlankApproachDirection(closeEnemy, heroPos, 60f, 4f);
            Assert.AreEqual(-1f, closeFlank.x, 1e-4f);
            Assert.AreEqual(0f, closeFlank.z, 1e-4f);

            // ConfigureStampede disables leashing
            var go = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            var mob = go.AddComponent<EnemyBase>();
            mob.ConfigureStampede(Vector3.right, 5f, 1.2f);
            Assert.IsTrue(mob.IsStampeding);
            Assert.IsFalse(mob.CanBeLeashed);

            // ShootingEnemy, SummonerEnemy, FleeingLootEnemy opt out of flanking
            BindingFlags instNonPublic = BindingFlags.Instance | BindingFlags.NonPublic;
            PropertyInfo prop = typeof(EnemyBase).GetProperty("UsesFlankApproach", instNonPublic);
            Assert.IsNotNull(prop);
            var shooter = Track(new GameObject("S", typeof(ShootingEnemy))).GetComponent<ShootingEnemy>();
            var summoner = Track(new GameObject("Su", typeof(SummonerEnemy))).GetComponent<SummonerEnemy>();
            var loot = Track(new GameObject("L", typeof(FleeingLootEnemy))).GetComponent<FleeingLootEnemy>();
            Assert.IsFalse((bool)prop.GetValue(shooter));
            Assert.IsFalse((bool)prop.GetValue(summoner));
            Assert.IsFalse((bool)prop.GetValue(loot));
        }

        [Test]
        public void AllEnemyDataAssets_HaveValidTier_AndDensityCurveConfigLoadsWithSevenPatterns()
        {
            DensityCurveConfig density = Resources.Load<DensityCurveConfig>(DensityCurveConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(density, "Assets/Resources/DensityCurveConfig.asset must exist");
            Assert.IsNotNull(density.patterns);
            Assert.AreEqual(7, density.patterns.Count,
                "DensityCurveConfig must wire the 5 horde patterns, the bat ring and the goblin corridor (22.3b)");

            HashSet<SpawnFormationType> types = new HashSet<SpawnFormationType>();
            foreach (SpawnPatternData p in density.patterns)
            {
                Assert.IsNotNull(p);
                types.Add(p.formationType);
            }
            Assert.AreEqual(6, types.Count,
                "All 6 formation types (Ring, ArcWall, Pincer, Stampede, Cluster, Corridor) must be configured");

            string[] guids = AssetDatabase.FindAssets("t:EnemyData", new[] { "Assets/_ScriptableObjects/Enemies" });
            Assert.GreaterOrEqual(guids.Length, 14, "Expected at least 14 EnemyData assets");
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                EnemyData data = AssetDatabase.LoadAssetAtPath<EnemyData>(path);
                Assert.IsNotNull(data);
                Assert.IsTrue(Enum.IsDefined(typeof(EnemyTier), data.tier), $"EnemyData '{path}' has invalid tier");
            }
        }

        // --- 22.3b: formations with their own enemy and a pause ---

        private (WaveManager wm, SpawnDirector director, RunClock clock, DensityCurveConfig density) CreatePatternRig(
            EnemyData horde, EnemyData own, float ownDebutSeconds, SpawnPatternData pattern)
        {
            var cfg = CreateMinimalWaveConfig(horde, maxActive: 300);
            var density = Track(ScriptableObject.CreateInstance<DensityCurveConfig>());
            // A tiny horde so formations are never held back by the crowd.
            density.targetAliveByMinute = new AnimationCurve(new Keyframe(0f, 2f), new Keyframe(20f, 2f));
            density.fodderPackMin = 1;
            density.fodderPackMax = 1;
            density.firstFormationDelay = 1f;
            density.formationIntervalMin = 5f;
            density.formationIntervalMax = 5f;
            density.formationMaxOvershoot = 250f;
            density.patterns = new List<SpawnPatternData> { pattern };

            var (wm, _, _) = CreateWaveManager(cfg, density);
            RunScheduleConfig schedule = Track(TestRunSchedules.FromWaveConfig(cfg, density));
            schedule.enemies = new[]
            {
                new RunEnemyEntry { enemy = horde, debutSeconds = 0f, spawnWeight = 1f },
                // A tiny weight: the horde hardly picks it, its formation brings it. Weight 0 would take it off the map.
                new RunEnemyEntry { enemy = own, debutSeconds = ownDebutSeconds, spawnWeight = 0.001f }
            };
            wm.SetRunSchedule(schedule);
            var clock = new RunClock();
            var director = new SpawnDirector(wm, density, runClock: clock);
            director.Initialize();
            return (wm, director, clock, density);
        }

        private SpawnPatternData CreateRingPattern(EnemyData own, float cooldownSeconds)
        {
            var p = Track(ScriptableObject.CreateInstance<SpawnPatternData>());
            p.patternId = "test_ring";
            p.formationType = SpawnFormationType.Ring;
            p.weight = 1f;
            p.overrideEnemy = own;
            p.countByMinute = new AnimationCurve(new Keyframe(0f, 8f), new Keyframe(20f, 8f));
            p.arcAngleDegrees = 360f;
            p.spreadRadius = 0f;
            p.cooldownSeconds = cooldownSeconds;
            return p;
        }

        private static void Run(SpawnDirector director, RunClock clock, float seconds)
        {
            for (float t = 0f; t < seconds; t += 0.25f)
            {
                clock.Tick(0.25f, GameState.Playing);
                director.TickWithDeltaTime(0.25f);
            }
        }

        private static int Count(WaveManager wm, EnemyData data)
        {
            int count = 0;
            foreach (EnemyBase e in wm.ActiveEnemies)
            {
                if (e.EnemyData == data) count++;
            }
            return count;
        }

        [Test]
        public void Formation_WithItsOwnEnemy_WaitsForThatEnemysDebut()
        {
            var slime = CreateTestEnemy("DebutSlime");
            var bat = CreateTestEnemy("DebutBat");
            SpawnPatternData ring = CreateRingPattern(bat, cooldownSeconds: 0f);
            var (wm, director, clock, _) = CreatePatternRig(slime, bat, ownDebutSeconds: 120f, ring);

            clock.JumpTo(60f);
            Assert.IsFalse(director.IsPatternAvailable(ring, 60f), "The bat is not on the map before 2:00");
            Run(director, clock, 20f);
            Assert.AreEqual(0, Count(wm, bat), "No bat ring before the bat's debut");

            clock.JumpTo(130f);
            Assert.IsTrue(director.IsPatternAvailable(ring, 130f));
            Run(director, clock, 6f);
            Assert.GreaterOrEqual(Count(wm, bat), 8, "The ring comes once the bat is on the map");
            Assert.AreEqual(SpawnFormationType.Ring, director.LastFormationType);

            // An enemy that is not on this map never brings its formation.
            var stranger = CreateTestEnemy("StrangerWisp");
            SpawnPatternData strangerRing = CreateRingPattern(stranger, cooldownSeconds: 0f);
            Assert.IsFalse(director.IsPatternAvailable(strangerRing, 600f));
        }

        [Test]
        public void Formation_Cooldown_KeepsItAwayForItsSeconds()
        {
            var slime = CreateTestEnemy("PauseSlime");
            var bat = CreateTestEnemy("PauseBat");
            SpawnPatternData ring = CreateRingPattern(bat, cooldownSeconds: 30f);
            var (wm, director, clock, _) = CreatePatternRig(slime, bat, ownDebutSeconds: 0f, ring);

            Run(director, clock, 2f);
            Assert.AreEqual(8, director.TotalFormationSpawns, "The ring fires at 1 s");
            Assert.Greater(director.CooldownRemaining(ring), 27f);
            Assert.IsFalse(director.IsPatternAvailable(ring, clock.Seconds), "Paused right after it fired");

            // The scheduler wakes every 5 s, but the ring sits out its 30 s.
            Run(director, clock, 25f);
            Assert.AreEqual(8, director.TotalFormationSpawns, "No ring during its pause");

            Run(director, clock, 10f);
            Assert.AreEqual(16, director.TotalFormationSpawns, "The ring comes back after its pause");
        }

        [Test]
        public void Formation_UsesItsOwnRadiusHpAndElites()
        {
            var slime = CreateTestEnemy("OwnSlime");
            var bat = CreateTestEnemy("OwnBat", EnemyTier.Fodder, hp: 40);
            SpawnPatternData ring = CreateRingPattern(bat, cooldownSeconds: 0f);
            ring.minRadius = 15f;
            ring.ignoreTierMultipliers = true;
            ring.allowElite = false;
            var (wm, director, _, density) = CreatePatternRig(slime, bat, ownDebutSeconds: 0f, ring);
            density.fodderHpMultiplier = 0.5f;

            Assert.AreEqual(8, director.SpawnPattern(ring));
            foreach (EnemyBase e in wm.ActiveEnemies)
            {
                if (e.EnemyData != bat) continue;
                Assert.AreEqual(40, e.MaxHp, "The ring skips the tier multiplier");
                Assert.IsFalse(e.IsElite);
                Vector3 offset = e.transform.position - wm.HeroPosition;
                offset.y = 0f;
                Assert.GreaterOrEqual(offset.magnitude, 14.9f, "The ring stands at its minimum radius");
            }
        }

        private List<string> RunSeededSpawn(int seed, int unityRandomNoiseSeed)
        {
            var a = CreateTestEnemy("SeedSlimeA");
            var b = CreateTestEnemy("SeedSlimeB");
            var c = CreateTestEnemy("SeedSlimeC", EnemyTier.Regular);
            var cfg = CreateMinimalWaveConfig(a, maxActive: 300);
            cfg.enemySchedule.Add(new EnemyWaveEntry { enemy = b, minWave = 1, spawnWeight = 1f });
            cfg.enemySchedule.Add(new EnemyWaveEntry { enemy = c, minWave = 1, spawnWeight = 1f });

            var density = Track(ScriptableObject.CreateInstance<DensityCurveConfig>());
            density.targetAliveByMinute = new AnimationCurve(new Keyframe(0f, 60f), new Keyframe(10f, 60f));
            density.patterns = new List<SpawnPatternData>();

            var (wm, _, _) = CreateWaveManager(cfg, density);
            wm.SpawnRng.Reseed(seed);
            var director = new SpawnDirector(wm, density);
            director.Initialize();

            // Other systems draw from UnityEngine.Random in between; the spawn stream must not care.
            UnityEngine.Random.InitState(unityRandomNoiseSeed);
            for (int i = 0; i < 40; i++)
            {
                int noise = UnityEngine.Random.Range(0, 5);
                for (int n = 0; n < noise; n++) UnityEngine.Random.Range(0f, 1f);
                director.TickWithDeltaTime(0.1f);
            }

            var result = new List<string>(wm.EnemiesAlive);
            foreach (EnemyBase e in wm.ActiveEnemies)
            {
                Vector3 p = e.transform.position;
                result.Add($"{e.EnemyData.name}@{p.x:F2},{p.z:F2}");
            }
            result.Sort(StringComparer.Ordinal);

            var buffer = new List<EnemyBase>(wm.ActiveEnemies);
            for (int i = 0; i < buffer.Count; i++) wm.DespawnTrackedEnemy(buffer[i]);
            return result;
        }

        [Test]
        public void SpawnDirector_SameSpawnSeed_GivesSameSpawn_IndependentOfUnityRandom()
        {
            List<string> first = RunSeededSpawn(seed: 4242, unityRandomNoiseSeed: 1);
            List<string> second = RunSeededSpawn(seed: 4242, unityRandomNoiseSeed: 999);
            List<string> other = RunSeededSpawn(seed: 7777, unityRandomNoiseSeed: 1);

            Assert.GreaterOrEqual(first.Count, 40, "The director must reach most of the 60 target in 4 s");
            CollectionAssert.AreEqual(first, second, "One spawn seed must give the same enemies at the same points");
            CollectionAssert.AreNotEqual(first, other, "Another seed must give another spawn");
            Assert.AreEqual(SpawnRandom.DeriveSeed(123), SpawnRandom.DeriveSeed(123));
            Assert.AreNotEqual(123, SpawnRandom.DeriveSeed(123), "The spawn stream must differ from the arena stream of the same seed");
        }

        [Test]
        public void SpawnDirector_Tick_ZeroGcAllocations_InSteadyCombat()
        {
            var mob = CreateTestEnemy("ZeroGcMob", EnemyTier.Fodder);
            var cfg = CreateMinimalWaveConfig(mob, maxActive: 300);
            var density = Track(ScriptableObject.CreateInstance<DensityCurveConfig>());
            density.targetAliveByMinute = new AnimationCurve(new Keyframe(0f, 30f), new Keyframe(10f, 30f));
            density.fodderPackMin = 6;
            density.fodderPackMax = 6;
            density.patterns = new List<SpawnPatternData>();

            var (wm, _, _) = CreateWaveManager(cfg, density);
            wm.PrewarmPools(40);
            var director = new SpawnDirector(wm, density);
            director.Initialize();

            // Warmup to reach targetAlive=30 cleanly using pooled instances
            for (int i = 0; i < 120; i++)
            {
                director.TickWithDeltaTime(1f / 60f);
            }
            Assert.GreaterOrEqual(wm.EnemiesAlive, 24);

            // Warmup once more at exact steady population (including periodic pooled respawns)
            var toDespawn = new List<EnemyBase>(wm.ActiveEnemies);
            for (int i = 0; i < 6; i++) wm.DespawnTrackedEnemy(toDespawn[i]);
            director.TickWithDeltaTime(1f / 60f);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int f = 0; f < 60; f++)
            {
                director.TickWithDeltaTime(1f / 60f);
            }
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted

            Assert.AreEqual(0, allocations,
                $"SpawnDirector.TickWithDeltaTime allocated {allocations} times over 60 steady frames");
        }
    }
}

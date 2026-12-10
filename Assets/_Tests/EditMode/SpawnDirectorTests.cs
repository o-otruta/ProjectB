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
            Physics.SyncTransforms();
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
            cfg.waveDelay = 0f;
            cfg.maxWaveDuration = 0f;
            cfg.eliteChancePerWave = 0f;
            cfg.maxEliteChance = 0f;
            cfg.bosses = new List<BossData>();
            cfg.enemySchedule = new List<EnemyWaveEntry>
            {
                new EnemyWaveEntry
                {
                    enemy = enemy,
                    minWave = 1,
                    maxWave = 0,
                    spawnWeight = 1f,
                    packSize = 1,
                    triggerIntroWave = false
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
            wm.EnsurePoolsInitialized();
            wm.BeginCurrentWavePhase();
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
        public void SpawnFormationMath_AllFiveFormations_StrictlyOffscreen_AcrossAllFourAspectRatios()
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
        public void SpawnDirector_RespectsFtueTarget_WaveFreeze_AndBossWaveFodderShare()
        {
            var fodder = CreateTestEnemy("FtueFodder", EnemyTier.Fodder);
            var heavy = CreateTestEnemy("HeavyGolemite", EnemyTier.Heavy);
            var boss = Track(ScriptableObject.CreateInstance<BossData>());
            boss.name = "TestBoss";
            boss.bossDisplayName = "Test Boss";
            boss.hp = 500;
            boss.tier = EnemyTier.Heavy;
            boss.bypassTierScaling = true;

            var cfg = CreateMinimalWaveConfig(fodder, maxActive: 300);
            cfg.bossInterval = 25;
            cfg.bosses = new List<BossData> { boss };
            cfg.enemySchedule.Add(new EnemyWaveEntry
            {
                enemy = heavy,
                minWave = 1,
                maxWave = 0,
                spawnWeight = 10f,
                packSize = 1,
                triggerIntroWave = false
            });

            var density = Track(ScriptableObject.CreateInstance<DensityCurveConfig>());
            density.targetAliveByMinute = new AnimationCurve(new Keyframe(0f, 100f), new Keyframe(10f, 200f));
            density.ftueWave1TargetAlive = 6;
            density.ftueWave2TargetAlive = 10;
            density.bossWaveFodderShare = 0.5f;
            density.patterns = new List<SpawnPatternData>();

            var (wm, _, _) = CreateWaveManager(cfg, density);
            var director = new SpawnDirector(wm, density);
            director.Initialize();

            // 1. FTUE wave target
            wm.SetFtueRun(true);
            Assert.AreEqual(6f, director.EvaluateTargetAliveForState(0.5f, 1), 1e-4f);
            wm.SetFtueRun(false);

            // 2. Boss wave applies bossWaveFodderShare (~0.5) and spawns Fodder only
            SetPrivate(wm, "currentWave", 25);
            wm.BeginCurrentWavePhase();
            Assert.IsTrue(wm.IsCurrentWaveBoss);
            float bossTarget = director.EvaluateTargetAliveForState(10f, 25);
            Assert.AreEqual(100f, bossTarget, 0.5f, "Boss wave should scale 200 target by bossWaveFodderShare=0.5");

            for (int i = 0; i < 40; i++) director.TickWithDeltaTime(0.1f);
            int nonBossFodder = 0;
            int nonBossHeavy = 0;
            foreach (EnemyBase e in wm.ActiveEnemies)
            {
                if (e.IsBoss || e.EnemyData is BossData) continue;
                if (e.EnemyData.tier == EnemyTier.Fodder) nonBossFodder++;
                else nonBossHeavy++;
            }
            Assert.Greater(nonBossFodder, 0, "Boss wave must spawn Fodder support");
            Assert.AreEqual(0, nonBossHeavy, "Boss wave must restrict support spawns to Fodder even when Heavy has higher weight");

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
        public void AllEnemyDataAssets_HaveValidTier_AndDensityCurveConfigLoadsWithFivePatterns()
        {
            DensityCurveConfig density = Resources.Load<DensityCurveConfig>(DensityCurveConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(density, "Assets/Resources/DensityCurveConfig.asset must exist");
            Assert.IsNotNull(density.patterns);
            Assert.AreEqual(5, density.patterns.Count, "DensityCurveConfig must wire all 5 SpawnPatternData assets");

            HashSet<SpawnFormationType> types = new HashSet<SpawnFormationType>();
            foreach (SpawnPatternData p in density.patterns)
            {
                Assert.IsNotNull(p);
                types.Add(p.formationType);
            }
            Assert.AreEqual(5, types.Count, "All 5 formation types (Ring, ArcWall, Pincer, Stampede, Cluster) must be configured");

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

        [Test]
        public void WaveEventManager_SwarmRushAndCorridorHorde_RouteThroughSpawnDirectorFormations()
        {
            var mob = CreateTestEnemy("FormationEventMob", EnemyTier.Fodder);
            var cfg = CreateMinimalWaveConfig(mob, maxActive: 300);
            cfg.waveEventsEnabled = true;
            cfg.corridorHordeEnabled = true;
            cfg.swarmRushMinCount = 10;
            cfg.swarmRushMaxCount = 10;
            cfg.swarmRushRadius = 10f;
            cfg.swarmRushEnemyData = mob;
            cfg.corridorHordeEnemyData = mob;
            cfg.corridorHordeBatchSize = 6;
            cfg.corridorHordeCorridorHalfWidth = 3.5f;

            var (wm, hh, bus) = CreateWaveManager(cfg);
            var evtGo = Track(new GameObject("EvtMgrFormations", typeof(WaveEventManager)));
            var evtMgr = evtGo.GetComponent<WaveEventManager>();
            SetPrivate(evtMgr, "overrideConfig", cfg);
            evtMgr.Construct(wm, hh, null, null, null, bus, null, wm.RuntimeModifiers);

            int beforeSpawns = wm.Director.TotalFormationSpawns;
            Assert.IsTrue(evtMgr.StartEvent(WaveEventType.SwarmRush));
            Assert.AreEqual(SpawnFormationType.Ring, wm.Director.LastFormationType);
            Assert.AreEqual(10, wm.Director.LastFormationCount);
            Assert.AreEqual(beforeSpawns + 10, wm.Director.TotalFormationSpawns);

            int afterSwarm = wm.Director.TotalFormationSpawns;
            Assert.IsTrue(evtMgr.StartEvent(WaveEventType.CorridorHorde));
            Assert.AreEqual(SpawnFormationType.ArcWall, wm.Director.LastFormationType);
            Assert.AreEqual(6, wm.Director.LastFormationCount);
            Assert.AreEqual(afterSwarm + 6, wm.Director.TotalFormationSpawns);
        }

        private List<string> RunSeededSpawn(int seed, int unityRandomNoiseSeed)
        {
            var a = CreateTestEnemy("SeedSlimeA");
            var b = CreateTestEnemy("SeedSlimeB");
            var c = CreateTestEnemy("SeedSlimeC", EnemyTier.Regular);
            var cfg = CreateMinimalWaveConfig(a, maxActive: 300);
            cfg.enemySchedule.Add(new EnemyWaveEntry { enemy = b, minWave = 1, spawnWeight = 1f, packSize = 1, triggerIntroWave = false });
            cfg.enemySchedule.Add(new EnemyWaveEntry { enemy = c, minWave = 1, spawnWeight = 1f, packSize = 1, triggerIntroWave = false });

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
        public void IntroWave_SpawnsAboutHalfNewEnemy()
        {
            var old = CreateTestEnemy("IntroOldSlime");
            var debut = CreateTestEnemy("IntroDebutSkeleton");
            var cfg = CreateMinimalWaveConfig(old, maxActive: 300);
            cfg.enemySchedule.Add(new EnemyWaveEntry
            {
                enemy = debut,
                minWave = 3,
                // Small regular weight, as one type among many in the real schedule: the share comes from the intro rule.
                spawnWeight = 0.2f,
                packSize = 1,
                triggerIntroWave = true,
                introSpawnShare = 0.5f
            });

            var density = Track(ScriptableObject.CreateInstance<DensityCurveConfig>());
            density.targetAliveByMinute = new AnimationCurve(new Keyframe(0f, 200f), new Keyframe(10f, 200f));
            density.fodderPackMin = 1;
            density.fodderPackMax = 1;
            density.patterns = new List<SpawnPatternData>();

            var (wm, _, _) = CreateWaveManager(cfg, density);
            SetPrivate(wm, "currentWave", 3);
            wm.BeginCurrentWavePhase();
            wm.SpawnRng.Reseed(2110);
            var director = new SpawnDirector(wm, density);
            director.Initialize();

            for (int i = 0; i < 60 && wm.EnemiesAlive < 200; i++) director.TickWithDeltaTime(0.1f);

            int debutCount = 0;
            foreach (EnemyBase e in wm.ActiveEnemies)
            {
                if (e.EnemyData == debut) debutCount++;
            }
            Assert.GreaterOrEqual(wm.EnemiesAlive, 150);
            float share = debutCount / (float)wm.EnemiesAlive;
            Assert.AreEqual(0.5f, share, 0.1f, $"Debut wave must spawn ~50 % of the new enemy, got {share:P0} of {wm.EnemiesAlive}");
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

using NUnit.Framework;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Meta;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    public class MapSelectionTests
    {
        private MapCatalog catalog;
        private MapData forest;
        private MapData swamp;
        private RunScheduleConfig swampSchedule;
        private InMemorySaveStorage storage;
        private SaveManager save;
        private MapSelectionService maps;

        [SetUp]
        public void SetUp()
        {
            storage = new InMemorySaveStorage();
            save = new SaveManager(storage);
            forest = ScriptableObject.CreateInstance<MapData>();
            forest.id = "forest";
            forest.inGame = true;
            forest.runSchedule = RunScheduleProvider.LoadDefault();
            swamp = ScriptableObject.CreateInstance<MapData>();
            swamp.id = "swamp";
            swamp.prerequisite = forest;
            swampSchedule = ScriptableObject.CreateInstance<RunScheduleConfig>();
            catalog = ScriptableObject.CreateInstance<MapCatalog>();
            catalog.maps = new[] { forest, swamp };
            maps = new MapSelectionService(save, catalog);
        }

        [TearDown]
        public void TearDown()
        {
            save.Dispose();
            Object.DestroyImmediate(catalog);
            Object.DestroyImmediate(swampSchedule);
            Object.DestroyImmediate(swamp);
            Object.DestroyImmediate(forest);
        }

        [Test]
        public void PrerequisiteVictoryUnlocksMapAndAvailabilityRequiresSchedule()
        {
            Assert.That(maps.SelectedMap, Is.SameAs(forest));
            Assert.That(maps.GetAvailability(swamp), Is.EqualTo(MapAvailability.Locked));
            maps.RecordRun(forest, 610f, RunOutcome.Death);
            Assert.That(maps.GetAvailability(swamp), Is.EqualTo(MapAvailability.Locked));
            maps.RecordRun(forest, 920f, RunOutcome.Victory);
            Assert.That(maps.GetAvailability(swamp), Is.EqualTo(MapAvailability.ComingSoon));
            swamp.inGame = true;
            Assert.That(maps.GetAvailability(swamp), Is.EqualTo(MapAvailability.ComingSoon));
            swamp.runSchedule = swampSchedule;
            Assert.That(maps.GetAvailability(swamp), Is.EqualTo(MapAvailability.Playable));
        }

        [Test]
        public void SelectionPersistsAndAnUnavailableSavedMapFallsBack()
        {
            MapData changed = null;
            maps.SelectionChanged += map => changed = map;
            Assert.That(maps.Select(swamp), Is.True);
            Assert.That(changed, Is.SameAs(swamp));
            using var reloaded = new SaveManager(storage);
            Assert.That(reloaded.Data.selectedMapId, Is.EqualTo(swamp.id));
            Assert.That(new MapSelectionService(reloaded, catalog).SelectedMap, Is.SameAs(forest));

            swamp.inGame = true;
            swamp.runSchedule = swampSchedule;
            maps.RecordRun(forest, 930f, RunOutcome.Victory);
            reloaded.Load();
            Assert.That(new MapSelectionService(reloaded, catalog).SelectedMap, Is.SameAs(swamp));
        }

        [Test]
        public void RunEndRecordsTheLaunchedMapRatherThanTheBrowsedMap()
        {
            var launch = new RunLaunchContext();
            launch.SetNormal(forest);
            var provider = new RunScheduleProvider(launch, maps);
            maps.Select(swamp);
            using var bus = new GameEventBus();
            var clock = new RunClock();
            using var recorder = new RunMapProgressRecorder(bus, clock, provider, maps);
            recorder.Start();

            clock.JumpTo(921f);
            bus.Publish(new RunEndedEvent(0, RunOutcome.Victory));
            clock.JumpTo(300f);
            bus.Publish(new RunEndedEvent(0, RunOutcome.Death));

            Assert.That(maps.GetWins(forest), Is.EqualTo(1));
            Assert.That(maps.GetBestTime(forest), Is.EqualTo(921f));
            Assert.That(maps.GetBestTime(swamp), Is.Zero);
            Assert.That(save.Data.victories, Is.Zero);
            Assert.That(save.Data.bestRunSeconds, Is.Zero);
        }

        [Test]
        public void DevelopmentLaunchCanUseClosedMapAndNormalOrAttractLaunchRestoresAvailabilityCheck()
        {
            var launch = new RunLaunchContext();
            Assert.IsFalse(launch.TrySetDevelopmentMap(swamp), "A map needs a schedule even in development.");

            swamp.runSchedule = swampSchedule;
            launch.SetNormal(swamp);
            Assert.That(new RunScheduleProvider(launch, maps).Map, Is.SameAs(forest));

            Assert.IsTrue(launch.TrySetDevelopmentMap(swamp));
            var provider = new RunScheduleProvider(launch, maps);
            Assert.That(provider.Map, Is.SameAs(swamp));
            Assert.That(provider.Schedule, Is.SameAs(swampSchedule));
            Assert.That(maps.GetAvailability(swamp), Is.EqualTo(MapAvailability.Locked));
            Assert.That(maps.SelectedMap, Is.SameAs(forest));

            launch.SetAttract(map: swamp);
            Assert.That(new RunScheduleProvider(launch, maps).Map, Is.SameAs(forest));
            launch.TrySetDevelopmentMap(swamp);
            launch.SetNormal(swamp);
            Assert.That(new RunScheduleProvider(launch, maps).Map, Is.SameAs(forest));
        }

        [Test]
        public void ScheduleAndBossFollowTheLaunchMapOrDefaultToForest()
        {
            var boss = ScriptableObject.CreateInstance<BossData>();
            try
            {
                swampSchedule.boss = boss;
                swampSchedule.bossTimeSeconds = 747f;
                swamp.inGame = true;
                swamp.runSchedule = swampSchedule;
                maps.RecordRun(forest, 930f, RunOutcome.Victory);
                maps.Select(swamp);
                var launch = new RunLaunchContext();
                Assert.That(new RunScheduleProvider(launch, maps).Schedule, Is.SameAs(forest.runSchedule));
                launch.SetNormal(swamp);
                var provider = new RunScheduleProvider(launch, maps);
                var director = new ProjectB.Enemies.MapBossDirector(null, provider, new RunClock());
                Assert.That(provider.Map, Is.SameAs(swamp));
                Assert.That(director.Schedule.boss, Is.SameAs(boss));
                Assert.That(director.BossSeconds, Is.EqualTo(747f));
                launch.SetAttract();
                Assert.That(new RunScheduleProvider(launch, maps).Map, Is.SameAs(forest));
            }
            finally
            {
                Object.DestroyImmediate(boss);
            }
        }

        [Test]
        public void MenuBackgroundAllowsLockedInGameMaps_RealRunsStillRequirePlayable()
        {
            var comingSoon = ScriptableObject.CreateInstance<MapData>();
            var swampArena = ScriptableObject.CreateInstance<ArenaConfig>();
            var launch = new RunLaunchContext();
            try
            {
                comingSoon.id = "ice_waste";
                comingSoon.inGame = false;
                comingSoon.runSchedule = null;
                swamp.inGame = true;
                swamp.runSchedule = swampSchedule;

                // Locked without an arena/attractArena: not eligible for menu background.
                Assert.IsTrue(maps.HasMenuBackground(forest));
                Assert.IsFalse(maps.HasMenuBackground(swamp), "Locked map without an arena has no menu background");
                launch.SetAttract(map: swamp);
                Assert.That(new RunScheduleProvider(launch, maps).Map, Is.SameAs(forest));

                // Locked with an arena and schedule (e.g. Poison Swamp): menu background runs it, real runs still refuse.
                swamp.attractArena = swampArena;
                Assert.That(maps.GetAvailability(swamp), Is.EqualTo(MapAvailability.Locked));
                Assert.IsTrue(maps.HasMenuBackground(swamp), "Locked in-game map with an arena and schedule can show in menu");
                launch.SetAttract(map: swamp);
                var attractProvider = new RunScheduleProvider(launch, maps);
                Assert.That(attractProvider.Map, Is.SameAs(swamp));
                Assert.That(attractProvider.Schedule, Is.SameAs(swampSchedule));

                launch.SetNormal(swamp);
                Assert.That(new RunScheduleProvider(launch, maps).Map, Is.SameAs(forest),
                    "Real run must still block a Locked map even when HasMenuBackground is true");

                // ComingSoon (prerequisite won or none, inGame = false): never shown in menu or real run.
                Assert.That(maps.GetAvailability(comingSoon), Is.EqualTo(MapAvailability.ComingSoon));
                Assert.IsFalse(maps.HasMenuBackground(comingSoon));
                launch.SetAttract(map: comingSoon);
                Assert.That(new RunScheduleProvider(launch, maps).Map, Is.SameAs(forest));
            }
            finally
            {
                Object.DestroyImmediate(swampArena);
                Object.DestroyImmediate(comingSoon);
            }
        }

        [Test]
        public void AuthoredPoisonSwamp_IsInGameWithLightAttractArenaAndNonBlockingProps()
        {
            var swampAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<MapData>("Assets/Resources/Maps/Map_PoisonSwamp.asset");
            var attractAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/Resources/Maps/ArenaConfig_Swamp_Attract.asset");
            Assert.IsNotNull(swampAsset);
            Assert.IsNotNull(attractAsset);
            Assert.IsTrue(swampAsset.inGame, "Map_PoisonSwamp must be inGame for the hub card and menu background");
            Assert.IsNotNull(swampAsset.runSchedule);
            Assert.IsNotNull(swampAsset.arena);
            Assert.AreSame(attractAsset, swampAsset.attractArena);
            Assert.IsFalse(attractAsset.PropsBlockMovement, "Swamp attract props must default to non-blocking");
            Assert.IsTrue(attractAsset.Canals.Enabled, "Swamp attract must keep canals & bridges");
            Assert.Less(attractAsset.ArenaSize, swampAsset.arena.ArenaSize);
            Assert.Less(attractAsset.MinObstacles, swampAsset.arena.MinObstacles);
            Assert.Less(attractAsset.MinDecorations, swampAsset.arena.MinDecorations);
            Assert.Less(attractAsset.MinLights, swampAsset.arena.MinLights);
        }

        [Test]
        public void AuthoredIceWaste_PreviewsWhileLocked_AndUnlocksAfterSwampVictory()
        {
            var catalogAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<MapCatalog>("Assets/Resources/Maps/MapCatalog.asset");
            var iceAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<MapData>("Assets/Resources/Maps/Map_IceWaste.asset");
            var swampAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<MapData>("Assets/Resources/Maps/Map_PoisonSwamp.asset");
            var forestAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<MapData>("Assets/Resources/Maps/Map_NightForest.asset");
            var scheduleAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<RunScheduleConfig>("Assets/Resources/RunSchedules/RunSchedule_Ice.asset");
            var arenaAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<ArenaConfig>("Assets/Resources/Maps/ArenaConfig_Ice.asset");
            var attractAsset = Resources.Load<ArenaConfig>("Maps/ArenaConfig_Ice_Attract");
            var lightingAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<ProjectB.Visuals.LightingPreset>("Assets/Resources/Maps/LightingPreset_Ice.asset");
            var floorMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/_Materials/FloorMat_Ice.mat");
            var detailsAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<GroundDetailConfig>("Assets/Resources/Maps/ArenaGroundDetails_Ice.asset");
            var lichAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<BossData>("Assets/_ScriptableObjects/Bosses/FrostLichBossData.asset");

            Assert.IsNotNull(catalogAsset);
            Assert.IsNotNull(iceAsset);
            Assert.IsNotNull(swampAsset);
            Assert.IsNotNull(forestAsset);
            Assert.IsNotNull(scheduleAsset);
            Assert.IsNotNull(arenaAsset);
            Assert.IsNotNull(attractAsset);
            Assert.IsNotNull(lightingAsset);
            Assert.IsNotNull(floorMat);
            Assert.IsNotNull(detailsAsset);
            Assert.IsNotNull(lichAsset);

            CollectionAssert.Contains(catalogAsset.maps, iceAsset);
            Assert.AreEqual("ice_waste", iceAsset.id);
            Assert.IsTrue(iceAsset.inGame);
            Assert.AreSame(swampAsset, iceAsset.prerequisite);
            Assert.AreSame(lichAsset, iceAsset.boss);
            Assert.AreSame(scheduleAsset, iceAsset.runSchedule);
            Assert.AreSame(arenaAsset, iceAsset.arena);
            Assert.AreSame(lightingAsset, iceAsset.lighting);
            Assert.AreSame(attractAsset, iceAsset.attractArena);

            Assert.AreEqual(140f, attractAsset.ArenaSize);
            Assert.Less(attractAsset.MaxObstacles, arenaAsset.MaxObstacles);
            Assert.Less(attractAsset.MaxLights, arenaAsset.MaxLights);
            Assert.Less(attractAsset.MaxDecorations, arenaAsset.MaxDecorations);
            Assert.That(attractAsset.MaxExplosiveBarrels + attractAsset.DynamicRespawnMaxBarrels, Is.Zero);
            Assert.IsNull(attractAsset.ChallengeShrinePrefab);
            Assert.AreEqual(arenaAsset.FrozenLakeSpacing, attractAsset.FrozenLakeSpacing);
            Assert.AreSame(floorMat, attractAsset.FloorMaterial);
            Assert.IsTrue(attractAsset.Geysers.Enabled);
            Assert.AreEqual(arenaAsset.Geysers.DensityPerHectare, attractAsset.Geysers.DensityPerHectare);

            Assert.IsFalse(arenaAsset.Canals.Enabled, "Ice Waste has no poison canals");
            Assert.IsFalse(arenaAsset.PropsBlockMovement, "Ice Waste props must default to non-blocking");
            Assert.AreSame(floorMat, arenaAsset.FloorMaterial);
            Assert.AreSame(detailsAsset, arenaAsset.GroundDetails);

            Assert.AreEqual("ice", lightingAsset.id);
            Assert.IsTrue(lightingAsset.fog);
            Assert.Greater(lightingAsset.fogColor.b, lightingAsset.fogColor.g, "Ice fog must be cool blue");
            Assert.Greater(lightingAsset.groundLawn.b, lightingAsset.groundLawn.r, "Snow lawn must be cool blue-grey");
            Assert.Greater(lightingAsset.groundLawn.b, 0.5f);

            var localStorage = new InMemorySaveStorage();
            using var localSave = new SaveManager(localStorage);
            var service = new MapSelectionService(localSave, catalogAsset);
            var launch = new RunLaunchContext();

            Assert.That(service.GetAvailability(iceAsset), Is.EqualTo(MapAvailability.Locked));
            Assert.IsTrue(service.HasMenuBackground(iceAsset));

            launch.SetNormal(iceAsset);
            Assert.That(new RunScheduleProvider(launch, service).Map, Is.SameAs(forestAsset));

            launch.SetAttract(map: iceAsset);
            Assert.That(new RunScheduleProvider(launch, service).Map, Is.SameAs(iceAsset));

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Assert.IsTrue(launch.TrySetDevelopmentMap(iceAsset));
            var devProvider = new RunScheduleProvider(launch, service);
            Assert.That(devProvider.Map, Is.SameAs(iceAsset));
            Assert.That(devProvider.Schedule, Is.SameAs(scheduleAsset));
            var director = new ProjectB.Enemies.MapBossDirector(null, devProvider, new RunClock());
            Assert.That(director.Schedule.boss, Is.SameAs(lichAsset));
            Assert.That(director.BossSeconds, Is.EqualTo(900f));
#endif

            service.RecordRun(swampAsset, 920f, RunOutcome.Victory);
            Assert.That(service.GetAvailability(iceAsset), Is.EqualTo(MapAvailability.Playable));
            launch.SetNormal(iceAsset);
            Assert.That(new RunScheduleProvider(launch, service).Map, Is.SameAs(iceAsset));
        }
    }
}

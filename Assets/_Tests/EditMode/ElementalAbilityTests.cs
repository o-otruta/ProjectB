using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.Player;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Sprint 21.7d: abilities in the element system (brief "Способности"): the element of every active, imbued
    /// projectiles, totems on puddles, the Elemental Vortex, the two new abilities and their puddles, Glacial Shatter
    /// showing Shatter by itself, ice slips, Skyfall electrifying water, Mini Dragon fire puddles.
    /// </summary>
    public class ElementalAbilityTests
    {
        private const string ABILITIES = "Assets/_ScriptableObjects/Abilities/";

        private ElementConfig cfg;
        private ReactionConfig rc;
        private readonly List<Object> created = new List<Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();
        private readonly HashSet<GameObject> preExistingRoots = new HashSet<GameObject>();

        [SetUp]
        public void SetUp()
        {
            // Field defaults, not the tuned Resources assets.
            cfg = Track(ScriptableObject.CreateInstance<ElementConfig>());
            rc = Track(ScriptableObject.CreateInstance<ReactionConfig>());
            rc.iceSlipChance = 0f;
            rc.enemyPollFrames = 1;

            preExistingRoots.Clear();
            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid() && active.isLoaded)
            {
                foreach (GameObject root in active.GetRootGameObjects()) preExistingRoots.Add(root);
            }
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i]?.Dispose();
            disposables.Clear();
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();

            // Ability pools (clouds, turrets, decoys, tornadoes) live in their own scene roots.
            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid() && active.isLoaded)
            {
                foreach (GameObject root in active.GetRootGameObjects())
                {
                    if (root != null && !preExistingRoots.Contains(root)) Object.DestroyImmediate(root);
                }
            }
            Physics.SyncTransforms();
        }

        // ---------------------------------------------------------------- elements of the abilities

        [Test]
        public void EveryActive_HasTheElementOfTheBriefTable()
        {
            var expected = new Dictionary<string, Element>
            {
                { "orbital_small_sword", Element.None },
                { "Shooter", Element.None },
                { "GuardianShield", Element.None },
                { "Boomerang", Element.None },
                { "BuzzsawChakram", Element.None },
                { "Fireball", Element.Fire },
                { "IceAura", Element.Frost },
                { "ChainLightning", Element.Lightning },
                { "PoisonAlchemist", Element.Poison },
                { "GlacialShatter", Element.Frost },
                { "LaserTurret", Element.Fire },
                { "MiniDragon", Element.Fire },
                { "VoxelTornado", Element.None },
                { "SkyfallSpire", Element.Lightning },
                { "ShadowDecoy", Element.None },
                { "BlackHole", Element.None },
                { "EarthquakeSlam", Element.None },
                { "RainCloud", Element.Water },
                { "TarFlask", Element.Tar },
                { "EarthSpikes", Element.None },
            };

            var catalog = LoadAsset<AbilityCatalog>(ABILITIES + "AbilityCatalog.asset");
            var seen = new HashSet<string>();
            foreach (AbilityData data in catalog.abilities)
            {
                Assert.IsNotNull(data, "Empty catalog entry");
                if (data.type != AbilityType.Active)
                {
                    Assert.AreEqual(Element.None, data.element, $"{data.id}: passives carry no element");
                    continue;
                }
                Assert.IsTrue(expected.TryGetValue(data.id, out Element element), $"Active {data.id} is not in the brief table");
                Assert.AreEqual(element, data.element, data.id);
                Assert.IsTrue(seen.Add(data.id), $"{data.id} twice in the catalog");
            }
            Assert.AreEqual(expected.Count, seen.Count, "Every active of the table is in the catalog");
        }

        [Test]
        public void NewAbilities_AreCommon_UnlockedFromTheStart_WithIconsAndCards()
        {
            foreach (string id in new[] { "RainCloud", "TarFlask" })
            {
                var data = LoadAsset<AbilityData>($"{ABILITIES}{id}Data.asset");
                Assert.AreEqual(id, data.id);
                Assert.AreEqual(AbilityType.Active, data.type);
                Assert.AreEqual(ProjectB.LevelUp.CardRarity.Common, data.rarity, id);
                Assert.IsTrue(data.unlockedByDefault, $"{id} is open from the first run");
                Assert.IsNotNull(data.icon, $"{id} icon");
                Assert.IsFalse(string.IsNullOrEmpty(data.nameKey), $"{id} name key");
            }

            var cards = Resources.Load<ProjectB.LevelUp.CardCatalog>("CardCatalog");
            Assert.IsNotNull(cards, "CardCatalog");
            int rain = 0, tar = 0;
            foreach (ProjectB.LevelUp.CardData card in cards.cards)
            {
                if (card == null) continue;
                if (card.name.StartsWith("RainCloud", StringComparison.Ordinal)) rain++;
                if (card.name.StartsWith("TarFlask", StringComparison.Ordinal)) tar++;
            }
            Assert.AreEqual(5, rain, "Rain Cloud: the ability card, the three modifiers of the brief and unlimited damage");
            Assert.AreEqual(4, tar, "Tar Flask: the ability card and three modifiers");
        }

        // ---------------------------------------------------------------- imbue

        [TestCase("Boomerang")]
        [TestCase("Chakram")]
        public void PhysicalPrefab_TakesPuddleElementOnTheFrameItHits(string projectile)
        {
            ElementalSystem system = NewSystem();
            Vector3 origin = X(0f);
            Vector3 impact = X(2f);
            system.Surfaces.Create(SurfaceType.Fire, impact, 0.6f, 10f, ElementOwner.Hero);
            Assert.AreEqual(Element.None, ElementImbue.ElementAt(system, origin));
            Assert.AreEqual(Element.Fire, ElementImbue.ElementAt(system, impact));
            EnemyBase enemy = SpawnEnemy(1000, impact, system);
            Physics.SyncTransforms();

            if (projectile == "Boomerang")
            {
                var data = LoadAsset<BoomerangAbilityData>(ABILITIES + "BoomerangData.asset");
                var shot = Track(Object.Instantiate(data.boomerangPrefab)).GetComponent<BoomerangProjectile>();
                shot.InitializeBoomerang(5f, 10f, 5f, 1, Vector3.right, null, 1 << 8, null);
                shot.AttachElements(system);
                shot.StepSimulation(0.2f);
                Assert.AreEqual(impact, shot.transform.position);
                Assert.AreEqual(Element.Fire, shot.CurrentElement);
            }
            else
            {
                var data = LoadAsset<BuzzsawChakramAbilityData>(ABILITIES + "BuzzsawChakramData.asset");
                HeroAbilities hero = CreateHero(system);
                Assert.IsTrue(hero.AddAbility(data));
                var shot = Track(Object.Instantiate(data.discPrefab)).GetComponent<ChakramDisc>();
                shot.Launch(hero.GetActiveAbility<BuzzsawChakramAbility>(), null, origin, enemy.transform, 5f, 10f, 0, 1f);
                shot.AttachElements(system);
                shot.StepSimulation(0.2f);
                Assert.IsFalse(shot.IsActive, "The disc hit and returned to the pool in one frame");
                Assert.AreEqual(Element.Fire, shot.Element);
            }
            Assert.IsTrue(enemy.HasStatus(StatusFlags.Burning), "The impact applies the element in the same frame");
        }

        [Test]
        public void PhysicalProjectile_TakesThePuddleElement_AndKeepsAnElementItWouldReactWith()
        {
            ElementalSystem system = NewSystem();
            system.Surfaces.Create(SurfaceType.Fire, X(0f), 1.5f, 10f, ElementOwner.Hero);
            system.Surfaces.Create(SurfaceType.Poison, X(10f), 1.5f, 10f, ElementOwner.Hero);
            system.Surfaces.Create(SurfaceType.Water, X(20f), 1.5f, 10f, ElementOwner.Hero);

            AbilityProjectile arrow = NewProjectile(system, Element.None);
            Assert.AreEqual(Element.None, arrow.CurrentElement);

            arrow.transform.position = X(0f);
            arrow.UpdateImbue();
            Assert.AreEqual(Element.Fire, arrow.CurrentElement, "Through fire: a fire arrow");

            arrow.transform.position = X(10f);
            arrow.UpdateImbue();
            Assert.AreEqual(Element.Fire, arrow.CurrentElement,
                "Fire crossing poison stays fire and explodes the poison where it lands");

            AbilityProjectile shot = NewProjectile(system, Element.None);
            shot.transform.position = X(20f);
            shot.UpdateImbue();
            Assert.AreEqual(Element.Water, shot.CurrentElement);

            AbilityProjectile fireball = NewProjectile(system, Element.Fire);
            fireball.transform.position = X(20f);
            fireball.UpdateImbue();
            Assert.AreEqual(Element.Fire, fireball.CurrentElement, "An elemental projectile is never imbued");
        }

        [Test]
        public void ImbueLookUp_ReadsTheNewestPuddle_ThenClouds()
        {
            ElementalSystem system = NewSystem();
            system.Surfaces.Create(SurfaceType.Water, X(0f), 2f, 10f, ElementOwner.Hero);
            system.Surfaces.Touch(Element.Fire, X(0f), 0.5f, ElementOwner.Hero);
            Assert.AreEqual(1, system.Clouds.CountOf(CloudType.Steam), "Fire boiled the water into steam");
            Assert.AreEqual(Element.Water, ElementImbue.ElementAt(system, X(0f)), "Steam imbues water");

            system.Surfaces.Create(SurfaceType.Tar, X(0.5f), 1f, 10f, ElementOwner.Hero);
            Assert.AreEqual(Element.Tar, ElementImbue.ElementAt(system, X(0.5f)), "A puddle wins over a cloud");
            Assert.AreEqual(Element.None, ElementImbue.ElementAt(system, X(30f)));
        }

        // ---------------------------------------------------------------- totems

        [Test]
        public void LaserTurret_UsesEnemyPuddleBetweenFiveAndEightMetres_AndOwnsTheBeamReaction()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "LaserTurretData.asset")));
            var ability = hero.GetActiveAbility<LaserTurretAbility>();

            system.Surfaces.Create(SurfaceType.ElectrifiedWater, X(9f), 0.5f, 10f, ElementOwner.Enemy);
            Assert.AreEqual(X(0f), ability.TotemSpot(X(0f)), "A puddle beyond 8 m is ignored");
            system.Surfaces.Create(SurfaceType.ElectrifiedWater, X(7f), 0.8f, 10f, ElementOwner.Enemy);
            Vector3 spot = ability.TotemSpot(X(0f));
            Assert.IsTrue(system.Surfaces.TryGetNewestAt(spot, out _, out ElementOwner owner));
            Assert.AreEqual(ElementOwner.Enemy, owner);

            LaserTurret turret = ability.SpawnTurretAt(spot);
            Assert.AreEqual(Element.Lightning, turret.BeamElement);
            Vector3 beamEnd = X(12f);
            system.Surfaces.Create(SurfaceType.Water, beamEnd, 0.8f, 10f, ElementOwner.Enemy);
            typeof(LaserTurret).GetMethod("TouchAtBeamEnd", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(turret, new object[] { beamEnd });
            system.TickEnvironment(0.02f);
            Assert.IsTrue(system.Surfaces.TryGetNewestAt(beamEnd, out SurfaceType type, out owner));
            Assert.AreEqual(SurfaceType.ElectrifiedWater, type);
            Assert.AreEqual(ElementOwner.Hero, owner);
        }

        [Test]
        public void ShadowDecoy_DeploysOnEnemyPuddleBetweenFiveAndEightMetres()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            var data = Track(Object.Instantiate(LoadAsset<ShadowDecoyAbilityData>(ABILITIES + "ShadowDecoyData.asset")));
            data.deployDistance = 0f;
            Assert.IsTrue(hero.AddAbility(data));
            var ability = hero.GetActiveAbility<ShadowDecoyAbility>();

            system.Surfaces.Create(SurfaceType.Ice, X(7f), 0.8f, 10f, ElementOwner.Enemy);
            Assert.AreEqual(1, ability.Deploy());
            var decoy = Object.FindAnyObjectByType<ShadowDecoyEntity>();
            Assert.IsNotNull(decoy);
            Assert.IsTrue(system.Surfaces.TryGetNewestAt(decoy.transform.position, out _, out ElementOwner owner));
            Assert.AreEqual(ElementOwner.Enemy, owner);
            Assert.AreEqual(Element.Frost, decoy.ShownElement);
            decoy.Detonate();
            Assert.AreEqual(Element.Frost, ability.LastBlastElement);
        }

        [Test]
        public void LaserTurret_StepsOntoANearPuddle_AndItsBeamTakesThePuddleElement()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "LaserTurretData.asset")));
            var turret = hero.GetActiveAbility<LaserTurretAbility>();

            Assert.AreEqual(X(-2f), turret.TotemSpot(X(-2f)), "No puddle near: the usual spot");

            system.Surfaces.Create(SurfaceType.Water, X(3f), 2f, 10f, ElementOwner.Hero);
            Vector3 spot = turret.TotemSpot(X(-1f));
            Assert.IsTrue(system.Surfaces.HasSurfaceAt(spot, SurfaceType.Water), "Steps onto the puddle");
            float inset = system.ReactionConfig.totemPuddleInset;
            Assert.LessOrEqual(Vector3.Distance(spot, X(-1f)), 2f + inset + 0.5f + 1e-3f,
                "...a little inside its near edge (2 m away), not into its middle");
            Assert.GreaterOrEqual(Vector3.Distance(spot, X(-1f)), 2f + inset - 0.5f,
                "...past the edge cells, which dry and change first");

            LaserTurret onPuddle = turret.SpawnTurretAt(spot);
            Assert.IsNotNull(onPuddle);
            Assert.AreEqual(Element.Water, onPuddle.BeamElement, "A water beam on water");

            LaserTurret dry = turret.SpawnTurretAt(X(-20f));
            Assert.IsNotNull(dry);
            Assert.AreEqual(Element.Fire, dry.BeamElement, "Off a puddle the beam is fire");
        }

        [Test]
        public void ShadowDecoy_ExplodesWithThePuddleElement_SpreadsIt_AndIceFreezes()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "ShadowDecoyData.asset")));
            var decoy = hero.GetActiveAbility<ShadowDecoyAbility>();

            Assert.AreEqual(Element.None, decoy.TotemBlast(X(0f), out HitTraits traits, out SurfaceType spread));
            Assert.AreEqual(HitTraits.None, traits);
            Assert.AreEqual(SurfaceType.None, spread);

            system.Surfaces.Create(SurfaceType.Fire, X(5f), 1.5f, 10f, ElementOwner.Hero);
            Assert.AreEqual(Element.Fire, decoy.TotemBlast(X(5f), out traits, out spread));
            Assert.AreEqual(SurfaceType.Fire, spread, "Fire spreads as a fire puddle");

            system.Surfaces.Create(SurfaceType.Tar, X(15f), 1.5f, 10f, ElementOwner.Hero);
            Assert.AreEqual(Element.Tar, decoy.TotemBlast(X(15f), out traits, out spread));
            Assert.AreEqual(SurfaceType.Tar, spread);

            system.Surfaces.Create(SurfaceType.Ice, X(25f), 1.5f, 10f, ElementOwner.Hero);
            Assert.AreEqual(Element.Frost, decoy.TotemBlast(X(25f), out traits, out spread));
            Assert.AreEqual(HitTraits.DoubleFrost, traits, "Ice: the blast freezes at once");
            Assert.AreEqual(SurfaceType.None, spread);

            system.Surfaces.Create(SurfaceType.Water, X(35f), 1.5f, 10f, ElementOwner.Hero);
            system.Surfaces.Touch(Element.Lightning, X(35f), 0.5f, ElementOwner.Hero);
            system.TickEnvironment(0.02f);
            Assert.AreEqual(Element.Lightning, decoy.TotemBlast(X(35f), out traits, out spread));
            Assert.AreEqual(SurfaceType.None, spread, "Current stuns, it does not spread a puddle");
        }

        // ---------------------------------------------------------------- vortex

        [Test]
        public void VoxelTornado_DrawsInThePuddleUnderIt_AndCarriesItsElement()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "VoxelTornadoData.asset")));
            var ability = hero.GetActiveAbility<VoxelTornadoAbility>();
            SpawnEnemy(5000, X(6f), system);
            system.Surfaces.Create(SurfaceType.Poison, X(0f), 1.5f, 10f, ElementOwner.Hero);
            Physics.SyncTransforms();

            Assert.AreEqual(1, ability.SpawnTornadoes());
            TornadoProjectile tornado = ability.LastSpawnedTornado;
            Assert.IsNotNull(tornado);
            Assert.IsTrue(tornado.HasAbsorbed);
            Assert.AreEqual(Element.Poison, tornado.CurrentElement);
            Assert.AreEqual(0, system.Surfaces.CountOf(SurfaceType.Poison), "The puddle is drawn in");
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Vortex));
            Assert.IsFalse(tornado.TryAbsorb(), "Absorbs once");
        }

        // ---------------------------------------------------------------- new abilities

        [Test]
        public void RainCloud_SoaksTheEnemiesUnderIt_AndLeavesAWaterPuddle()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "RainCloudData.asset")));
            var rain = hero.GetActiveAbility<RainCloudAbility>();
            EnemyBase under = SpawnEnemy(5000, X(3f), system);
            EnemyBase far = SpawnEnemy(5000, X(12f), system);
            Physics.SyncTransforms();

            RainCloudEntity cloud = rain.SummonAt(X(3f));
            Assert.IsNotNull(cloud);
            Assert.IsTrue(cloud.IsActive);
            Assert.AreEqual(1, rain.ActiveCloudCount);
            Assert.AreEqual(1, rain.LastSoakedCount);
            Assert.IsTrue(under.HasStatus(StatusFlags.Wet), "Rain makes enemies Wet");
            Assert.Less(under.CurrentHp, 5000, "A little water damage");
            Assert.IsFalse(far.HasStatus(StatusFlags.Wet));
            Assert.AreEqual(5000, far.CurrentHp);

            Assert.IsTrue(system.Surfaces.TryGetNewestAt(X(3f), out SurfaceType type, out ElementOwner owner));
            Assert.AreEqual(SurfaceType.Water, type);
            Assert.AreEqual(ElementOwner.Hero, owner);

            // Ticks refresh the same puddle instead of piling new ones.
            rain.RainTick(cloud);
            rain.RainTick(cloud);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Water));
        }

        [Test]
        public void RainCloud_PutsOutAFirePuddle_IntoSteam()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "RainCloudData.asset")));
            var rain = hero.GetActiveAbility<RainCloudAbility>();
            system.Surfaces.Create(SurfaceType.Fire, X(20f), 1.5f, 10f, ElementOwner.Hero);

            Assert.IsNotNull(rain.SummonAt(X(20f)));
            Assert.AreEqual(0, system.Surfaces.CountOf(SurfaceType.Fire));
            Assert.AreEqual(1, system.Clouds.CountOf(CloudType.Steam));
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Steam));
        }

        [Test]
        public void RainCloud_Cards_GrowTheRain_WithoutHiddenCountCap()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            var data = LoadAsset<RainCloudAbilityData>(ABILITIES + "RainCloudData.asset");
            Assert.AreEqual(0, data.maxCloudCount, "RainCloudData has no hidden count cap");
            Assert.IsTrue(hero.AddAbility(data));
            var rain = hero.GetActiveAbility<RainCloudAbility>();

            float radius = rain.EffectiveRadius;
            float duration = rain.CurrentRainDuration;
            rain.ApplyModifier(ModifierType.Radius, 0.5f);
            rain.ApplyModifier(ModifierType.Duration, 1f);
            Assert.AreEqual(radius + 0.5f, rain.EffectiveRadius, 1e-4f);
            Assert.AreEqual(duration + 1f, rain.CurrentRainDuration, 1e-4f);

            for (int i = 0; i < 5; i++) rain.ApplyModifier(ModifierType.Count, 1f);
            Assert.AreEqual(6, rain.CurrentCloudCount);
        }

        [Test]
        public void RainCloud_CountUpgrade_ReservesTwoOverlappingCasts()
        {
            var data = LoadAsset<RainCloudAbilityData>(ABILITIES + "RainCloudData.asset");
            var rain = Track(new GameObject("Rain Cloud test hero")).AddComponent<RainCloudAbility>();
            rain.Initialize(data);
            Assert.That(rain.SummonAt(Vector3.zero), Is.Not.Null);
            rain.ApplyModifier(ModifierType.Count, 19f);

            int overlappingClouds = rain.CurrentCloudCount * 2;
            Assert.That(GcAllocs.CanCount(), Is.True);

            GcAllocs.Begin();
            for (int i = 1; i < overlappingClouds; i++) rain.SummonAt(Vector3.zero);
            int allocations = GcAllocs.End();

            Assert.That(allocations, Is.Zero);
            Assert.That(rain.ActiveCloudCount, Is.EqualTo(overlappingClouds));
        }

        [Test]
        public void RainCloud_TranslucentBody_DrawsOnlyItsOuterShell_AfterTheOtherEffects()
        {
            // 21.7g: without a depth pass, every lump of the translucent voxel cloud showed through the ones in front:
            // stacked translucent cubes that read as a glitch from the top-down camera.
            var prefab = LoadAsset<GameObject>("Assets/_Prefabs/Abilities/RainCloud.prefab");
            Transform visuals = prefab.transform.Find("Visuals");
            Assert.IsNotNull(visuals, "Visuals");
            Material body = visuals.GetComponent<MeshRenderer>().sharedMaterials[0];
            Assert.AreEqual(1f, body.GetFloat("_Surface"), "The body stays translucent: the hero shows through it");

            Transform depth = visuals.Find("Depth");
            Assert.IsNotNull(depth, "A depth-only copy of the body under Visuals (it bobs and turns with it)");
            Assert.AreSame(visuals.GetComponent<MeshFilter>().sharedMesh, depth.GetComponent<MeshFilter>().sharedMesh);
            var depthRenderer = depth.GetComponent<MeshRenderer>();
            Assert.AreEqual(1, depthRenderer.sharedMaterials.Length, "Only the body submesh, not the glow");
            Material depthOnly = depthRenderer.sharedMaterial;
            Assert.AreEqual("ProjectB/DepthPrepass", depthOnly.shader.name);
            Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, depthRenderer.shadowCastingMode);

            Assert.Less(depthOnly.renderQueue, body.renderQueue, "Depth first, then the body");
            Assert.Greater(depthOnly.renderQueue, (int)UnityEngine.Rendering.RenderQueue.Transparent,
                "After rain, steam and sparks, so they show through the cloud");
        }

        [Test]
        public void RainTick_AllocatesNothing()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "RainCloudData.asset")));
            var rain = hero.GetActiveAbility<RainCloudAbility>();
            for (int i = 0; i < 6; i++) SpawnEnemy(100000, X(2f + i * 0.4f, 0.3f * i), system);
            Physics.SyncTransforms();

            RainCloudEntity cloud = rain.SummonAt(X(3f));
            for (int i = 0; i < 3; i++) rain.RainTick(cloud);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 20; i++) rain.RainTick(cloud);
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, "Rain ticks allocate nothing");
        }

        [Test]
        public void TarFlask_SplashesAndLeavesATarPuddle_ThatFireTurnsIntoAWildfire()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "TarFlaskData.asset")));
            var tar = hero.GetActiveAbilityById("TarFlask") as PoisonFlaskAbility;
            Assert.IsNotNull(tar);
            EnemyBase enemy = SpawnEnemy(5000, X(4f), system);
            Physics.SyncTransforms();

            Assert.AreNotEqual(0, tar.SpawnPuddleAt(X(4f)));
            Assert.Less(enemy.CurrentHp, 5000, "The landing splash hurts");
            Assert.IsTrue(enemy.HasStatus(StatusFlags.Tarred), "The splash tars");
            Assert.IsTrue(system.Surfaces.TryGetNewestAt(X(4f), out SurfaceType type, out _));
            Assert.AreEqual(SurfaceType.Tar, type);

            system.Surfaces.Touch(Element.Fire, X(4f), 0.5f, ElementOwner.Hero);
            system.TickEnvironment(0.02f);
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Wildfire), "The fire front starts on the next tick");
            Assert.IsTrue(system.Surfaces.TryGetNewestAt(X(4f), out type, out _));
            Assert.AreEqual(SurfaceType.Fire, type, "The tar burns");
        }

        [TestCase("PoisonFlaskData.asset", "PoisonAlchemist", SurfaceType.Poison)]
        [TestCase("TarFlaskData.asset", "TarFlask", SurfaceType.Tar)]
        public void FlaskDurationCard_KeepsItsPuddleOneSecondLonger(string asset, string id, SurfaceType surface)
        {
            // 22.4b: the power of a puddle comes from the element table, so the flask's card grows the puddle's life
            // instead of a damage the puddle no longer reads.
            ProjectB.LevelUp.AbilityModifierCardData card = null;
            var catalog = Resources.Load<ProjectB.LevelUp.CardCatalog>(ProjectB.LevelUp.CardCatalog.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(catalog);
            foreach (ProjectB.LevelUp.CardData c in catalog.cards)
            {
                if (c is ProjectB.LevelUp.AbilityModifierCardData mod && mod.targetAbilityId == id)
                {
                    Assert.AreNotEqual(ModifierType.Damage, mod.modifierType, $"{mod.name}: no damage card for the flask");
                    if (mod.modifierType == ModifierType.Duration) card = mod;
                }
            }
            Assert.IsNotNull(card, $"{id}: a puddle duration card");
            Assert.AreEqual(1f, card.value, 1e-4f, "+1 s");
            Assert.AreEqual(0, card.maxPicks, "The flask's unlimited card");

            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + asset)));
            var flask = hero.GetActiveAbilityById(id) as PoisonFlaskAbility;
            Assert.IsNotNull(flask);

            float before = PuddleLife(system, flask, X(0f), surface);
            flask.ApplyModifier(card.modifierType, card.value);
            float after = PuddleLife(system, flask, X(40f), surface);
            Assert.AreEqual(before + card.value, after, 0.11f, "The centre of the puddle lasts one second longer");
        }

        /// <summary>Seconds the centre of a flask's puddle at <paramref name="point"/> lasts.</summary>
        private static float PuddleLife(ElementalSystem system, PoisonFlaskAbility flask, Vector3 point, SurfaceType surface)
        {
            Assert.AreNotEqual(0, flask.SpawnPuddleAt(point));
            Assert.IsTrue(system.Surfaces.HasSurfaceAt(point, surface), "The puddle lies under the landing point");
            const float step = 0.05f;
            float life = 0f;
            while (system.Surfaces.HasSurfaceAt(point, surface) && life < 60f)
            {
                system.TickEnvironment(step);
                life += step;
            }
            return life;
        }

        // ---------------------------------------------------------------- reactions shown by abilities

        [Test]
        public void GlacialShatter_FreezesLeavesIce_ThenItsSecondWaveIsTheShatterReaction()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "GlacialShatterData.asset")));
            var glacial = hero.GetActiveAbility<GlacialShatterAbility>();
            EnemyBase a = SpawnEnemy(100000, X(2f), system);
            EnemyBase b = SpawnEnemy(100000, X(2.8f), system);
            Physics.SyncTransforms();

            Assert.AreEqual(2, glacial.TriggerFreezeWave());
            Assert.IsTrue(a.IsFrozen && b.IsFrozen, "Double frost freezes at once");
            Assert.AreEqual(2, system.GetReactionCount(ReactionId.Freeze));
            Assert.IsFalse(system.Surfaces.HasSurfaceAt(X(0f), SurfaceType.Ice), "22.4f: no ice under the hero");
            Assert.Greater(system.Surfaces.CountOf(SurfaceType.Ice), 0, "...but a ring of it round him");

            int hp = a.CurrentHp;
            Assert.AreEqual(2, glacial.ShatterFrozen());
            Assert.AreEqual(2, system.GetReactionCount(ReactionId.Shatter), "The second wave is the general Shatter");
            Assert.IsFalse(a.IsFrozen);
            Assert.Less(a.CurrentHp, hp);
        }

        [Test]
        public void SeismicHammer_KnocksEnemiesOnIceOffTheirFeet()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "SeismicHammerData.asset")));
            var hammer = hero.GetActiveAbility<SeismicHammerAbility>();
            EnemyBase onIce = SpawnEnemy(100000, X(2f), system);
            EnemyBase dry = SpawnEnemy(100000, X(-2f), system);
            system.Surfaces.Create(SurfaceType.Ice, X(2f), 1.2f, 10f, ElementOwner.Hero);
            Physics.SyncTransforms();

            Assert.AreEqual(2, hammer.TriggerSlam());
            Assert.AreEqual(1, hammer.LastSlippedCount);
            Assert.IsTrue(onIce.HasStatus(StatusFlags.Stunned), "Slipped on ice");
            Assert.IsFalse(dry.HasStatus(StatusFlags.Stunned));
        }

        [Test]
        public void SkyfallSpire_StunsTheWet_Blinds_AndElectrifiesTheWater()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "SkyfallSpireData.asset")));
            var spire = hero.GetActiveAbility<SkyfallSpireAbility>();
            EnemyBase wet = SpawnEnemy(100000, X(4f), system);
            wet.ApplyEnvironmentElement(Element.Water, ElementOwner.Hero);
            Assert.IsTrue(wet.HasStatus(StatusFlags.Wet));
            system.Surfaces.Create(SurfaceType.Water, X(4f), 2f, 10f, ElementOwner.Hero);
            Physics.SyncTransforms();

            Assert.AreEqual(1, spire.ResolveImpact(X(4f)));
            Assert.IsTrue(wet.HasStatus(StatusFlags.Stunned), "Lightning stuns the wet");
            Assert.IsTrue(wet.IsBlinded);
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Stun));
            system.TickEnvironment(0.02f);
            Assert.IsTrue(system.Surfaces.TryGetNewestAt(X(4f), out SurfaceType type, out _));
            Assert.AreEqual(SurfaceType.ElectrifiedWater, type);
            Assert.GreaterOrEqual(system.GetReactionCount(ReactionId.Electrify), 1);
        }

        [Test]
        public void MiniDragon_FireDropsLeaveFirePuddles_AndExplodePoison()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "MiniDragonData.asset")));
            var dragon = hero.GetActiveAbility<MiniDragonAbility>();

            Assert.IsTrue(dragon.HandleFlameHit(X(3f)));
            Assert.IsTrue(system.Surfaces.HasSurfaceAt(X(3f), SurfaceType.Fire));
            Assert.IsTrue(dragon.HandleFlameHit(X(8f)), "Each drop can leave a puddle");

            system.Surfaces.Create(SurfaceType.Poison, X(20f), 1.5f, 10f, ElementOwner.Hero);
            dragon.HandleFlameHit(X(20f));
            Assert.Greater(system.Surfaces.QueuedSteps, 0, "The explosion waits for the next tick");
            Assert.AreEqual(0, system.GetReactionCount(ReactionId.Explosion));
            system.TickEnvironment(0.02f);
            Assert.GreaterOrEqual(system.GetReactionCount(ReactionId.Explosion), 1, "The flame explodes the poison");
        }

        [Test]
        public void MiniDragon_DropsFromAbove_AndOnlyDealsDirectDamageAfterAnUpgrade()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            var data = LoadAsset<MiniDragonAbilityData>(ABILITIES + "MiniDragonData.asset");
            Assert.IsTrue(hero.AddAbility(data));
            var dragon = hero.GetActiveAbility<MiniDragonAbility>();
            EnemyBase enemy = SpawnEnemy(5000, X(6f), system);
            Physics.SyncTransforms();
            int initialHp = enemy.CurrentHp;

            Assert.AreEqual(1, dragon.FireAllDragons());
            var drop = Object.FindAnyObjectByType<DragonFlameProjectile>();
            Assert.That(drop.transform.position.y, Is.GreaterThan(2f));
            drop.StepSimulation(data.minDropDuration * 0.25f);
            Assert.AreEqual(initialHp, enemy.CurrentHp, "Flight does not deal contact damage");
            drop.StepSimulation(data.maxDropDuration);
            Assert.AreEqual(initialHp, enemy.CurrentHp, "Base impact has zero direct damage");
            Assert.IsTrue(system.Surfaces.HasSurfaceAt(enemy.transform.position, SurfaceType.Fire));

            Assert.IsTrue(hero.UpgradeAbility(data.id, ModifierType.Damage, 5f));
            Assert.AreEqual(1, dragon.FireAllDragons());
            Object.FindAnyObjectByType<DragonFlameProjectile>().StepSimulation(data.maxDropDuration);
            Assert.That(enemy.CurrentHp, Is.LessThan(initialHp), "The damage card adds impact damage");
        }

        // ---------------------------------------------------------------- aim away from the hero (22.4f)

        [Test]
        public void Fireball_FliesAtAnEnemyPastTheThreshold_AndAtTheNearOneWhenItIsAlone()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            var data = LoadAsset<FireballAbilityData>(ABILITIES + "FireballData.asset");
            Assert.AreEqual(3f, data.preferredMinTargetDistance, 1e-4f, "The threshold lives in the data");
            Assert.IsTrue(hero.AddAbility(data));
            var fireball = hero.GetActiveAbility<FireballAbility>();
            EnemyBase near = SpawnEnemy(5000, X(2f), system);
            EnemyBase far = SpawnEnemy(5000, X(-6f), system);
            Physics.SyncTransforms();

            Assert.AreEqual(1, fireball.ChooseTargets());
            Assert.AreSame(far.transform, fireball.ChosenTarget(0), "Fire lands past 3 m, not at the hero's feet");

            Object.DestroyImmediate(far.gameObject);
            Physics.SyncTransforms();
            Assert.AreEqual(1, fireball.ChooseTargets());
            Assert.AreSame(near.transform, fireball.ChosenTarget(0), "Alone, the near enemy is still hit");
        }

        [Test]
        public void MiniDragon_And_PoisonFlask_AimPastTheThreshold_ElseAtTheNearest()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "MiniDragonData.asset")));
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "PoisonFlaskData.asset")));
            var dragon = hero.GetActiveAbility<MiniDragonAbility>();
            var flask = hero.GetActiveAbilityById("PoisonAlchemist") as PoisonFlaskAbility;
            Assert.IsNotNull(flask);
            EnemyBase near = SpawnEnemy(5000, X(1.5f, 1f), system);
            EnemyBase far = SpawnEnemy(5000, X(5f, 2f), system);
            Physics.SyncTransforms();

            Vector3 dragonSpot = X(1.4f, 1.4f); // the dragon flies 2 m off the hero: the near enemy is nearer to it
            Assert.AreSame(far.transform, dragon.ChooseTarget(dragonSpot));
            Assert.AreEqual(1, flask.ChooseLandingPoints());
            Assert.AreEqual(far.transform.position, flask.LandingPoint(0));

            Object.DestroyImmediate(far.gameObject);
            Physics.SyncTransforms();
            Assert.AreSame(near.transform, dragon.ChooseTarget(dragonSpot));
            Assert.AreEqual(1, flask.ChooseLandingPoints());
            Assert.AreEqual(near.transform.position, flask.LandingPoint(0));
        }

        [Test]
        public void TarFlask_ThrowsAtAGroupPastTheThreshold_EvenWhenTheGroupAtTheHeroIsDenser()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "TarFlaskData.asset")));
            var tar = hero.GetActiveAbilityById("TarFlask") as PoisonFlaskAbility;
            for (int i = 0; i < 4; i++) SpawnEnemy(5000, X(1.2f + i * 0.3f, 0.4f * i), system);
            EnemyBase far = SpawnEnemy(5000, X(-6f), system);
            Physics.SyncTransforms();

            Assert.AreEqual(1, tar.ChooseLandingPoints());
            Assert.AreEqual(far.transform.position, tar.LandingPoint(0));

            Object.DestroyImmediate(far.gameObject);
            Physics.SyncTransforms();
            Assert.AreEqual(1, tar.ChooseLandingPoints());
            Assert.Less(tar.LandingPoint(0).magnitude, 3f, "No group past 3 m: the dense one at the hero");
        }

        [Test]
        public void RainCloud_RainsOnAGroupPastItsRadius_AndOnTheNearGroupWhenThereIsNoOther()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "RainCloudData.asset")));
            var rain = hero.GetActiveAbility<RainCloudAbility>();
            for (int i = 0; i < 4; i++) SpawnEnemy(100000, X(1f + i * 0.3f, 0.3f * i), system);
            EnemyBase far = SpawnEnemy(100000, X(0f, 7f), system);
            Physics.SyncTransforms();

            Assert.AreEqual(1, rain.Summon());
            RainCloudEntity cloud = ActiveCloud();
            Assert.GreaterOrEqual(Flat(cloud.GroundPosition).magnitude, rain.EffectiveRadius,
                "The rain does not reach the hero while a group stands farther off");

            cloud.Deactivate();
            Object.DestroyImmediate(far.gameObject);
            Physics.SyncTransforms();
            Assert.AreEqual(1, rain.Summon());
            Assert.Less(Flat(ActiveCloud().GroundPosition).magnitude, rain.EffectiveRadius,
                "No group farther off: over the near one, as before");
        }

        [Test]
        public void AimAwayFromTheHero_AllocatesNothing()
        {
            ElementalSystem system = NewSystem();
            HeroAbilities hero = CreateHero(system);
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "FireballData.asset")));
            Assert.IsTrue(hero.AddAbility(LoadAsset<AbilityData>(ABILITIES + "MiniDragonData.asset")));
            var fireball = hero.GetActiveAbility<FireballAbility>();
            var dragon = hero.GetActiveAbility<MiniDragonAbility>();
            var flask = Track(new GameObject("Flasks")).AddComponent<HeroAbilities>();
            flask.Construct(new HeroRuntimeStats(), new GameEventBus(), elemental: system);
            Assert.IsTrue(flask.AddAbility(LoadAsset<AbilityData>(ABILITIES + "TarFlaskData.asset")));
            Assert.IsTrue(flask.AddAbility(LoadAsset<AbilityData>(ABILITIES + "PoisonFlaskData.asset")));
            var tar = flask.GetActiveAbilityById("TarFlask") as PoisonFlaskAbility;
            var poison = flask.GetActiveAbilityById("PoisonAlchemist") as PoisonFlaskAbility;
            for (int i = 0; i < 12; i++) SpawnEnemy(5000, X(1f + i * 0.6f, (i % 3) * 0.8f), system);
            Physics.SyncTransforms();

            void Aim()
            {
                fireball.ChooseTargets();
                dragon.ChooseTarget(X(1.4f, 1.4f));
                tar.ChooseLandingPoints();
                poison.ChooseLandingPoints();
            }
            for (int i = 0; i < 3; i++) Aim();

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 50; i++) Aim();
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, "Choosing targets away from the hero allocates nothing");
        }

        [Test]
        public void GlacialShatter_LeavesIceInARing_WithNoIceCloserToTheHeroThanTheInnerRadius()
        {
            var data = LoadAsset<GlacialShatterAbilityData>(ABILITIES + "GlacialShatterData.asset");
            float inner = data.iceShape.innerRadius;
            Assert.AreEqual(1.5f, inner, 1e-4f, "The bare circle round the hero lives in the shape data");

            foreach (int radiusCards in new[] { 0, 3 })
            {
                ElementalSystem system = NewSystem();
                HeroAbilities hero = CreateHero(system);
                Assert.IsTrue(hero.AddAbility(data));
                var glacial = hero.GetActiveAbility<GlacialShatterAbility>();
                for (int c = 0; c < radiusCards; c++) glacial.ApplyModifier(ModifierType.Radius, 1f);

                for (int cast = 0; cast < 6; cast++)
                {
                    system.Surfaces.Clear();
                    glacial.TriggerFreezeWave();
                    int ring = 0;
                    int n = Mathf.CeilToInt(glacial.EffectiveRadius * 2f) + 2;
                    for (int ix = -n; ix <= n; ix++)
                    for (int iz = -n; iz <= n; iz++)
                    {
                        // Cell centres of the 0.5 m map lie on the odd quarter metres.
                        Vector3 p = X(ix * 0.5f + 0.25f, iz * 0.5f + 0.25f);
                        if (!system.Surfaces.HasSurfaceAt(p, SurfaceType.Ice)) continue;
                        Assert.GreaterOrEqual(Flat(p).magnitude, inner,
                            $"+{radiusCards} radius, cast {cast}: ice at {p}, inside the bare circle");
                        ring++;
                    }
                    Assert.Greater(ring, 8, $"+{radiusCards} radius, cast {cast}: the ring has ice");
                }
            }
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private static RainCloudEntity ActiveCloud()
        {
            foreach (RainCloudEntity cloud in Object.FindObjectsByType<RainCloudEntity>(FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
            {
                if (cloud.IsActive) return cloud;
            }
            Assert.Fail("No cloud is raining");
            return null;
        }

        // ---------------------------------------------------------------- plumbing

        private static Vector3 X(float x, float z = 0f) => new Vector3(x, 0f, z);

        private ElementalSystem NewSystem(GameEventBus bus = null)
        {
            var system = new ElementalSystem(cfg, rc, bus);
            disposables.Insert(0, system);
            return system;
        }

        /// <summary>A hero at the origin with abilities wired to <paramref name="system"/>; no save, default slots.</summary>
        private HeroAbilities CreateHero(ElementalSystem system)
        {
            var go = Track(new GameObject("ElementalHero"));
            var abilities = go.AddComponent<HeroAbilities>();
            abilities.Construct(new HeroRuntimeStats(), new GameEventBus(), elemental: system);
            return abilities;
        }

        private AbilityProjectile NewProjectile(ElementalSystem system, Element element)
        {
            var go = Track(new GameObject("ElementalProjectile"));
            var projectile = go.AddComponent<AbilityProjectile>();
            projectile.Initialize(5f, 10f, null, 1 << 8, null);
            projectile.ConfigureCombatContext(null, "Shooter", 1f, element);
            projectile.AttachElements(system);
            return projectile;
        }

        private EnemyBase SpawnEnemy(int hp, Vector3 position, ElementalSystem system)
        {
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = hp;
            data.speed = 3f;
            data.contactDamage = 5;
            var go = Track(new GameObject("ElementalEnemy"));
            go.layer = 8;
            go.transform.position = position;
            go.AddComponent<BoxCollider>();
            var enemy = go.AddComponent<EnemyBase>();
            enemy.Initialize(data, null, null, new GameEventBus(), 1f);
            enemy.SetElementalSystem(system);
            return enemy;
        }

        private static T LoadAsset<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, $"Missing asset {path}");
            return asset;
        }

        private T Track<T>(T obj) where T : Object
        {
            if (obj != null) created.Add(obj);
            return obj;
        }
    }
}

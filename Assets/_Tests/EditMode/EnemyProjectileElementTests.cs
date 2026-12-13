using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Combat;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.Player;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Plan 22.4i: enemy shots with an element (<see cref="EnemyWeaponData.element"/>, or one element per shot). On the
    /// hero the shot puts its element's status by the shared rules (<see cref="HeroElementStatus.ApplyElementHit"/>:
    /// elemental protection cuts the status, the hit itself goes through armour), then touches the puddles where it
    /// lands as the enemy's — on the hero, in a wall, at the end of its flight. It never spills a puddle. A stone and the
    /// other physical shots go the old way. Elemental shots wear shared element-coloured material copies made when the
    /// pool creates them: no property block, nothing written or allocated per shot.
    /// </summary>
    public class EnemyProjectileElementTests
    {
        private const string ShotPrefabPath = "Assets/_Prefabs/Projectiles/EnemyProjectile.prefab";
        private const string StoneWeaponPath = "Assets/_ScriptableObjects/Weapons/EnemyGoblinWeaponData.asset";
        private const string ShooterPrefabPath = "Assets/_Prefabs/Enemies/GoblinShooter.prefab";
        private const string Shooter = "ShamanTestData";
        private const int MaxHp = 200;
        private const float HeroSpeed = 6f;
        private const float Step = 0.125f;
        private const float FlightStep = 0.02f;
        private static readonly Vector3 Muzzle = new Vector3(0f, 0f, -3f);

        private static readonly Element[] SixElements =
            { Element.Fire, Element.Water, Element.Frost, Element.Lightning, Element.Poison, Element.Tar };

        private ElementConfig cfg;
        private ReactionConfig rc;
        private ElementPowerConfig powerTable;
        private HeroStatusConfig heroCfg;
        private readonly List<Object> created = new List<Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();
        private readonly List<EnemyProjectilePool> pools = new List<EnemyProjectilePool>();

        private sealed class Rig
        {
            public HeroHealth Hero;
            public HeroMovement Movement;
            public HeroRuntimeStats Stats;
            public GameEventBus Bus;
            public ElementalSystem System;
            public HeroElementStatus Status;
            public EnemyProjectilePool Pool;
            public readonly List<HeroDamagedEvent> Damage = new List<HeroDamagedEvent>();

            public int DamageFrom(string source)
            {
                int total = 0;
                for (int i = 0; i < Damage.Count; i++)
                {
                    if (Damage[i].SourceId == source) total += Damage[i].Damage;
                }
                return total;
            }

            public int DamageOfKind(HeroDamageKind kind)
            {
                int total = 0;
                for (int i = 0; i < Damage.Count; i++)
                {
                    if (Damage[i].Kind == kind) total += Damage[i].Damage;
                }
                return total;
            }
        }

        [SetUp]
        public void SetUp()
        {
            // Field defaults, not the tuned Resources assets, as in HeroElementStatusTests.
            cfg = Track(ScriptableObject.CreateInstance<ElementConfig>());
            rc = Track(ScriptableObject.CreateInstance<ReactionConfig>());
            powerTable = Track(ScriptableObject.CreateInstance<ElementPowerConfig>());
            heroCfg = Track(ScriptableObject.CreateInstance<HeroStatusConfig>());
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < pools.Count; i++) pools[i].Dispose();
            pools.Clear();
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i].Dispose();
            disposables.Clear();
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        // ---------------------------------------------------------------- statuses on the hero

        [Test]
        public void NecromancersVolleyWeapon_PoisonsTheHero()
        {
            var boss = AssetDatabase.LoadAssetAtPath<BossData>("Assets/_ScriptableObjects/Bosses/NecromancerBossData.asset");
            var r = NewRig();
            var shot = r.Pool.Spawn(boss.volleyWeaponData, Muzzle, Vector3.forward, boss.volleyWeaponData.damage,
                r.Hero.transform, r.Hero, "Necromancer_Volley");
            Assert.AreEqual(Element.Poison, shot.Element);
            Fly(shot);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Poisoned));
            Assert.AreEqual(0, r.System.Surfaces.ActiveCount);
        }

        [Test]
        public void SixElements_PutTheirStatusOnTheHero_AndTheHitGoesThroughArmour()
        {
            var expected = new (Element element, StatusFlags status)[]
            {
                (Element.Fire, StatusFlags.Burning), (Element.Water, StatusFlags.Wet), (Element.Frost, StatusFlags.Chilled),
                (Element.Lightning, StatusFlags.Shocked), (Element.Poison, StatusFlags.Poisoned), (Element.Tar, StatusFlags.Tarred)
            };
            foreach (var (element, status) in expected)
            {
                Rig r = NewRig();
                r.Stats.AddArmor(100f);
                EnemyProjectile shot = Shoot(r, element, damage: 10);
                Assert.AreEqual(element, shot.Element);
                Fly(shot);

                Assert.IsFalse(shot.IsActive, $"{element}: the shot hit and went back to the pool");
                Assert.IsTrue(r.Status.Flags.HasFlag(status), $"{element} → {status}");
                Assert.AreEqual(r.Stats.CalculateMitigatedDamage(10), r.DamageFrom(Shooter), $"{element}: the hit, through armour");
                Assert.AreEqual(1, r.Damage.Count, $"{element}: one hit, no status damage yet");
                Assert.AreEqual(HeroDamageKind.Hit, r.Damage[0].Kind);
                Assert.AreEqual(0, r.System.Surfaces.ActiveCount, $"{element}: a shot spills no puddle");
            }
        }

        [Test]
        public void ElementalProtection_CutsTheStatus_NotTheHit()
        {
            Rig bare = NewRig();
            Fly(Shoot(bare, Element.Fire, damage: 10));
            Advance(bare, 2f);

            Rig shielded = NewRig();
            shielded.Stats.SetElementalProtection(0.5f);
            Fly(Shoot(shielded, Element.Fire, damage: 10));
            Advance(shielded, 2f);

            Assert.AreEqual(10, bare.DamageOfKind(HeroDamageKind.Hit));
            Assert.AreEqual(10, shielded.DamageOfKind(HeroDamageKind.Hit), "Protection is no armour: the hit is whole");
            Assert.AreEqual(6, bare.DamageOfKind(HeroDamageKind.Status), 1, "Burning 3 a second");
            Assert.AreEqual(3, shielded.DamageOfKind(HeroDamageKind.Status), 1, "Half the burning, as in a puddle");
        }

        [Test]
        public void LightningOnAWetHeroInWater_Stuns_HitsHarder_AndElectrifiesTheWaterAsTheEnemys()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.Water, Vector3.zero, 2f, 10f, ElementOwner.Enemy);
            Advance(r, 0.25f);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Wet), "The hero stands in the enemy water");

            Fly(Shoot(r, Element.Lightning, damage: 20));
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Stunned), "Wet + lightning: Stun");
            Assert.AreEqual(heroCfg.stunnedSpeed, r.Status.SpeedFactor, 1e-4f, "Stun is a strong slow");
            Assert.AreEqual(Mathf.RoundToInt(20 * (1f + cfg.wetDamageBonus)), r.DamageFrom(Shooter), "Wet: the hit +25 %");

            Advance(r, 0.5f);
            AssertSurfaceAt(r, new Vector3(1.5f, 0f, 0f), SurfaceType.ElectrifiedWater, ElementOwner.Enemy,
                "The current runs through the whole puddle");
            Assert.Greater(r.DamageFrom(HeroElementStatus.CurrentSourceId), 0, "The electrified water jolts the hero");
        }

        [Test]
        public void LightningOnTheHerosOwnWater_TheMixBelongsToTheHero()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.Water, Vector3.zero, 2f, 10f, ElementOwner.Hero);
            Advance(r, 0.25f);
            Fly(Shoot(r, Element.Lightning, damage: 20));
            Advance(r, 0.5f);
            AssertSurfaceAt(r, new Vector3(1.5f, 0f, 0f), SurfaceType.ElectrifiedWater, ElementOwner.Hero,
                "Anything of the hero in the mix makes it the hero's");
        }

        [Test]
        public void FireOnAHeroInTar_IsWildfire_OnTheHeroAndInTheTar()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.Tar, Vector3.zero, 2f, 10f, ElementOwner.Enemy);
            Advance(r, 0.25f);
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Tarred));

            Fly(Shoot(r, Element.Fire, damage: 10));
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Burning));
            Assert.IsTrue(r.Status.State.BurnFromWildfire, "Fire on a tarred hero burns as Wildfire");

            Advance(r, 1f);
            var contact = new EnvironmentContact[1];
            Assert.AreEqual(1, r.System.Surfaces.Query(new Vector3(1.5f, 0f, 0f), contact, 0));
            Assert.AreEqual(SurfaceType.Fire, contact[0].Surface, "The fire ran through the tar");
            Assert.IsTrue(contact[0].Wildfire, "Burning tar");
            Assert.AreEqual(ElementOwner.Enemy, contact[0].Owner);
        }

        [Test]
        public void FrostOnAWetHero_FreezesHimToAStrongSlow()
        {
            Rig r = NewRig();
            Fly(Shoot(r, Element.Water, damage: 5));
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Wet));
            Fly(Shoot(r, Element.Frost, damage: 5));
            Assert.IsTrue(r.Status.Flags.HasFlag(StatusFlags.Frozen), "Frost on a wet hero: Freeze");
            Assert.AreEqual(heroCfg.frozenSpeed, r.Status.SpeedFactor, 1e-4f, "×0.3, not a stop");
            Assert.AreEqual(heroCfg.frozenSpeed, r.Movement.StatusSpeedFactor, 1e-4f);
        }

        // ---------------------------------------------------------------- puddles where the shot lands

        [Test]
        public void FireOnAHeroInPoison_SetsThePoisonOff_AsAnEnemyExplosion()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.Poison, Vector3.zero, 2f, 10f, ElementOwner.Enemy);
            Advance(r, 0.25f);
            Fly(Shoot(r, Element.Fire, damage: 10));
            Advance(r, 1f);

            Assert.AreEqual(1, r.System.Surfaces.ExplosionsTotal, "The poison under the hero blew up");
            Assert.Greater(r.DamageFrom(ReactionIds.DamageSourceId(ReactionId.Explosion)), 0, "An enemy Explosion");
            Assert.AreEqual(0, r.DamageFrom(HeroElementStatus.ExplosionSelfSourceId), "Not the hero's own");
        }

        [Test]
        public void FrostAtTheEndOfItsFlight_FreezesTheWaterThere_AndTouchesNoHero()
        {
            Rig r = NewRig();
            r.Hero.transform.position = new Vector3(40f, 0f, 0f); // off the line
            r.System.Surfaces.Create(SurfaceType.Water, new Vector3(0f, 0f, 3f), 2f, 20f, ElementOwner.Enemy);

            EnemyProjectile shot = Shoot(r, Element.Frost, damage: 10, speed: 1f);
            Fly(shot, 7f);
            Assert.IsFalse(shot.IsActive, "The shot ran out of time");
            Assert.AreEqual(3f, shot.transform.position.z, 0.2f, "6 s at 1 m/s from z = -3");

            Advance(r, 1f);
            AssertSurfaceAt(r, new Vector3(1.5f, 0f, 3f), SurfaceType.Ice, ElementOwner.Enemy, "The water froze through");
            Assert.AreEqual(0, r.Damage.Count, "Nothing on the hero");
            Assert.AreEqual(StatusFlags.None, r.Status.Flags);
        }

        [Test]
        public void FireInAWall_SetsThePoisonByTheWallOff()
        {
            int obstacles = LayerMask.NameToLayer("Obstacles");
            Assert.AreNotEqual(-1, obstacles, "The Obstacles layer");
            Rig r = NewRig();
            r.Hero.transform.position = new Vector3(0f, 0f, 10f); // behind the wall

            var wall = Track(new GameObject("ShotTestWall"));
            wall.layer = obstacles;
            wall.transform.position = new Vector3(0f, 0f, 2f);
            wall.AddComponent<BoxCollider>().size = new Vector3(6f, 4f, 0.5f);
            Physics.SyncTransforms();
            r.System.Surfaces.Create(SurfaceType.Poison, new Vector3(0f, 0f, 1f), 1.5f, 20f, ElementOwner.Enemy);

            EnemyProjectile shot = Shoot(r, Element.Fire, damage: 10);
            Fly(shot);
            Assert.IsFalse(shot.IsActive);
            Assert.Less(shot.transform.position.z, 2f, "Stopped at the wall");

            Advance(r, 1f);
            Assert.AreEqual(1, r.System.Surfaces.ExplosionsTotal, "The poison by the wall blew up");
            Assert.AreEqual(0, r.Damage.Count, "The hero behind the wall is out of it");
        }

        [Test]
        public void Stone_GoesTheOldWay_NoStatus_NoTouch_NoMaterialCopies()
        {
            var stoneWeapon = AssetDatabase.LoadAssetAtPath<WeaponData>(StoneWeaponPath);
            Assert.IsNotNull(stoneWeapon, StoneWeaponPath);
            Assert.AreEqual(Element.None, EnemyWeaponData.ElementOf(stoneWeapon), "A plain WeaponData shoots physical shots");

            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.Water, Vector3.zero, 2f, 10f, ElementOwner.Enemy);
            Advance(r, 0.25f);
            StatusFlags before = r.Status.Flags;

            EnemyProjectile stone = r.Pool.Spawn(stoneWeapon, Muzzle, Vector3.forward, 8, r.Hero.transform, r.Hero, Shooter);
            Assert.AreEqual(Element.None, stone.Element);
            Fly(stone);
            Assert.AreEqual(8, r.DamageFrom(Shooter), "The stone's 8, as before");
            Assert.AreEqual(before, r.Status.Flags, "No status from a stone");
            AssertSurfaceAt(r, Vector3.zero, SurfaceType.Water, ElementOwner.Enemy, "The water is untouched");
            Assert.AreEqual(0, r.Pool.ElementMaterialCount, "Physical shots keep the prefab's materials");
        }

        [Test]
        public void WithoutHeroStatuses_TheAttractFight_AnElementalShotIsAPlainHit()
        {
            var launch = new RunLaunchContext();
            launch.SetAttract();
            Rig r = NewRig(launch);
            Assert.IsNull(r.System.HeroStatus, "No hero statuses in the attract fight");

            Fly(Shoot(r, Element.Fire, damage: 10));
            Assert.AreEqual(10, r.DamageFrom(Shooter), "The hit lands");
            Assert.AreEqual(StatusFlags.None, r.Status.Flags);
        }

        [Test]
        public void TheKillingShotAndItsBurning_NameTheShooter()
        {
            Rig r = NewRig();
            r.Hero.TakeDamage(MaxHp - 12, "setup");
            Fly(Shoot(r, Element.Fire, damage: 10));
            Assert.AreEqual(2, r.Hero.CurrentHp);
            Assert.AreEqual(Shooter, r.Hero.LastDamageSourceId, "The hit names the shooter");

            Advance(r, 2f);
            Assert.IsTrue(r.Hero.IsDead, "The burning finished the hero");
            Assert.AreEqual(Shooter, r.Hero.LastDamageSourceId,
                "The burning of an enemy shot names the shooter, as an enemy puddle names its maker (22.4e)");
        }

        // ---------------------------------------------------------------- look and pools

        [Test]
        public void ElementalShots_WearSharedElementCopies_WithoutPropertyBlocks()
        {
            Rig r = NewRig();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ShotPrefabPath);
            Material prefabMaterial = prefab.GetComponentInChildren<MeshRenderer>().sharedMaterials[0];
            int prefabMaterials = prefab.GetComponentInChildren<MeshRenderer>().sharedMaterials.Length;
            Assert.AreEqual(2, prefabMaterials, "The shot model has a body and a glow material");

            EnemyProjectile a = Shoot(r, Element.Fire);
            EnemyProjectile b = Shoot(r, Element.Fire);
            EnemyProjectile poison = Shoot(r, Element.Poison);
            EnemyProjectile plain = Shoot(r, Element.None);
            MeshRenderer ra = a.GetComponentInChildren<MeshRenderer>();
            MeshRenderer rb = b.GetComponentInChildren<MeshRenderer>();
            MeshRenderer rp = poison.GetComponentInChildren<MeshRenderer>();
            MeshRenderer rn = plain.GetComponentInChildren<MeshRenderer>();

            Assert.AreNotSame(a, b);
            Assert.AreSame(ra.sharedMaterials[0], rb.sharedMaterials[0], "One copy for every fire shot: they batch");
            Assert.AreNotSame(prefabMaterial, ra.sharedMaterials[0]);
            Assert.AreNotSame(ra.sharedMaterials[0], rp.sharedMaterials[0], "A copy per element");
            Assert.AreSame(prefabMaterial, rn.sharedMaterials[0], "A physical shot keeps the prefab's material");

            Color fire = cfg.GetElementColor(Element.Fire);
            Color tint = ra.sharedMaterials[0].GetColor("_StatusTint");
            Assert.AreEqual(fire.r, tint.r, 1e-4f);
            Assert.AreEqual(fire.g, tint.g, 1e-4f);
            Assert.AreEqual(fire.b, tint.b, 1e-4f);
            Assert.AreEqual(cfg.imbueTintStrength, tint.a, 1e-4f);

            Assert.IsFalse(ra.HasPropertyBlock(), "No property block: the shot stays on the SRP Batcher path");
            Assert.IsFalse(rp.HasPropertyBlock());
            Assert.AreEqual(2 * prefabMaterials, r.Pool.ElementMaterialCount, "Two materials × two elements");

            r.Pool.Dispose();
            Assert.AreEqual(0, r.Pool.ElementMaterialCount, "The pool destroys its copies");
        }

        [Test]
        public void ShootingEnemy_ShootsItsWeaponsElement()
        {
            var bus = new GameEventBus();
            Transform hero = Track(new GameObject("ShooterTestHero")).transform;
            hero.position = new Vector3(0f, 0f, 8f);

            var data = Track(ScriptableObject.CreateInstance<ShootingEnemyData>());
            data.hp = 70;
            data.weaponData = Weapon(Element.Poison);
            data.stopDistance = 10f;
            data.attackTimingJitter = 0f;
            data.windupSeconds = 0f;

            var projectiles = new EnemyProjectilePool();
            pools.Add(projectiles);
            var shooter = Track(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ShooterPrefabPath)))
                .GetComponent<ShootingEnemy>();
            shooter.transform.position = Vector3.zero;
            shooter.SetProjectilePool(projectiles);
            shooter.Initialize(data, hero, null, bus, 1f);

            const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(ShootingEnemy).GetField("nextFireTime", priv).SetValue(shooter, Time.time - 5f);
            typeof(ShootingEnemy).GetField("wasInRange", priv).SetValue(shooter, true);
            typeof(ShootingEnemy).GetMethod("UpdateAttack", priv).Invoke(shooter, null);

            Assert.AreEqual(1, projectiles.ActiveProjectiles.Count, "The shot is out");
            Assert.AreEqual(Element.Poison, projectiles.ActiveProjectiles[0].Element, "The weapon's element");
        }

        // ---------------------------------------------------------------- frame cost

        [Test]
        public void Shots_OfEveryElement_IntoPuddles_AllocateNothingAfterWarmup()
        {
            Rig r = NewRig();
            r.Damage.Capacity = 8192; // the test's own list must not grow while measured
            EnemyWeaponData weapon = Weapon(Element.None);
            for (int i = 0; i < SixElements.Length; i++) r.Pool.Prewarm(weapon, SixElements[i], 4);

            void Frame(int frame)
            {
                switch (frame % 96)
                {
                    case 0: r.System.Surfaces.Create(SurfaceType.Water, Vector3.zero, 2f, 1.6f, ElementOwner.Enemy); break;
                    case 48: r.System.Surfaces.Create(SurfaceType.Poison, Vector3.zero, 2f, 1.6f, ElementOwner.Enemy); break;
                    case 72: r.System.Surfaces.Create(SurfaceType.Tar, Vector3.zero, 2f, 1f, ElementOwner.Enemy); break;
                }
                if (frame % 8 == 0)
                {
                    r.Pool.Spawn(weapon, Muzzle, Vector3.forward, 2, r.Hero.transform, r.Hero, Shooter,
                        SixElements[(frame / 8) % SixElements.Length]);
                }
                IReadOnlyList<EnemyProjectile> active = r.Pool.ActiveProjectiles;
                for (int i = active.Count - 1; i >= 0; i--)
                {
                    if (i < active.Count) active[i].Advance(0.05f);
                }
                r.System.TickEnvironment(0.05f);
                r.Status.Tick(0.05f);
                if (r.Hero.CurrentHp < MaxHp / 2) r.Hero.Heal(MaxHp);
            }

            for (int frame = 0; frame < 192; frame++) Frame(frame);
            Assert.Greater(r.DamageFrom(Shooter), 0, "The warmup must reach the hit paths");
            Assert.Greater(r.System.Surfaces.ExplosionsTotal, 0, "…and the reactions where the shots land");
            int copies = r.Pool.ElementMaterialCount;

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int frame = 192; frame < 576; frame++) Frame(frame);
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted

            Assert.AreEqual(0, allocations, $"48 elemental shots into puddles allocated {allocations} times");
            Assert.AreEqual(copies, r.Pool.ElementMaterialCount, "No new material copies after the pools are warm");
        }

        // ---------------------------------------------------------------- plumbing

        private EnemyProjectile Shoot(Rig r, Element element, int damage = 10, float speed = 12f)
        {
            return r.Pool.Spawn(Weapon(element, speed), Muzzle, Vector3.forward, damage, r.Hero.transform, r.Hero,
                Shooter, element);
        }

        private readonly Dictionary<(Element, float), EnemyWeaponData> weapons = new Dictionary<(Element, float), EnemyWeaponData>();

        /// <summary>One weapon per element and speed, so the pool reuses its shots across a test.</summary>
        private EnemyWeaponData Weapon(Element element, float speed = 12f)
        {
            if (weapons.TryGetValue((element, speed), out EnemyWeaponData existing) && existing != null) return existing;
            var weapon = Track(ScriptableObject.CreateInstance<EnemyWeaponData>());
            weapon.element = element;
            weapon.projectilePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ShotPrefabPath);
            Assert.IsNotNull(weapon.projectilePrefab, ShotPrefabPath);
            weapon.projectileSpeed = speed;
            weapon.damage = 10;
            weapon.range = 14f;
            weapons[(element, speed)] = weapon;
            return weapon;
        }

        private static void Fly(EnemyProjectile shot, float maxSeconds = 4f)
        {
            Assert.IsNotNull(shot, "The pool gave a shot");
            for (float t = 0f; t < maxSeconds && shot.IsActive; t += FlightStep) shot.Advance(FlightStep);
        }

        private static void AssertSurfaceAt(Rig r, Vector3 point, SurfaceType type, ElementOwner owner, string message)
        {
            Assert.IsTrue(r.System.Surfaces.TryGetNewestAt(point, out SurfaceType found, out ElementOwner foundOwner),
                $"{message}: a surface at {point}");
            Assert.AreEqual(type, found, message);
            Assert.AreEqual(owner, foundOwner, $"{message}: owner");
        }

        private Rig NewRig(RunLaunchContext launch = null)
        {
            weapons.Clear();
            var r = new Rig { Bus = new GameEventBus(), Stats = new HeroRuntimeStats() };
            r.Bus.Subscribe<HeroDamagedEvent>(r.Damage.Add);

            var heroData = Track(ScriptableObject.CreateInstance<HeroData>());
            heroData.maxHp = MaxHp;
            heroData.moveSpeed = HeroSpeed;
            heroData.passiveValue = 0f; // the default passive is +100% max HP

            var go = Track(new GameObject("ShotTestHero"));
            r.Hero = go.AddComponent<HeroHealth>();
            r.Movement = go.AddComponent<HeroMovement>();
            SetPrivateField(r.Hero, "heroData", heroData);
            var rules = Track(ScriptableObject.CreateInstance<RunRulesConfig>());
            rules.postHitInvulnerabilityDuration = 0f;
            r.Hero.SetRunRulesConfig(rules);
            r.Hero.Construct(r.Stats, r.Bus, null);
            typeof(HeroHealth).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(r.Hero, null);
            SetPrivateField(r.Movement, "heroData", heroData);
            r.Movement.Construct(null, r.Stats, null);
            typeof(HeroMovement).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(r.Movement, null);

            var scaling = new EnemyScaling(new RunScheduleProvider(), new RunClock());
            scaling.PinSeconds(0f);
            var power = new ElementPower(powerTable, rc, r.Stats, null, scaling);
            r.System = new ElementalSystem(cfg, rc, r.Bus, null, r.Stats, null, r.Hero, null, null, power);
            disposables.Insert(0, r.System);
            r.Status = new HeroElementStatus(r.System, r.Hero, r.Movement, r.Stats, heroCfg, launch);
            r.Pool = new EnemyProjectilePool(r.System);
            pools.Add(r.Pool);
            return r;
        }

        /// <summary>Surfaces, the hero's statuses and invulnerability timers, in steps of 1/8 s.</summary>
        private static void Advance(Rig r, float seconds)
        {
            float left = seconds;
            while (left > 0.0001f)
            {
                float dt = Mathf.Min(Step, left);
                r.System.TickEnvironment(dt);
                r.Status.Tick(dt);
                r.Hero.TickInvulnerability(dt);
                left -= dt;
            }
        }

        private static void SetPrivateField(object target, string name, object value)
        {
            FieldInfo field = null;
            for (Type type = target.GetType(); type != null && field == null; type = type.BaseType)
                field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(field, $"Field {name}");
            field.SetValue(target, value);
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }
    }
}

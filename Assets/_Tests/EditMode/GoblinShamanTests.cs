using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Data.Combat;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Goblin Shaman (22.3a4): walks to the nearest puddle, stands in it and casts bolts of the puddle's element; with no
    /// puddle it throws the same bolt without an element from range (author, 12.12.2026), and never bites. A dried puddle sends it looking again, a hero out of range for a while sends it to a puddle near
    /// the hero, a puddle it cannot reach in time is given up. The orb glows in the element's colour in its own material
    /// copies, and the bolts of all six elements are pooled before the fight.
    /// </summary>
    public class GoblinShamanTests
    {
        private const string PrefabPath = "Assets/_Prefabs/Enemies/GoblinShaman.prefab";
        private const string DataPath = "Assets/_ScriptableObjects/Enemies/GoblinShamanData.asset";
        private const string WeaponPath = "Assets/_ScriptableObjects/Weapons/EnemyShamanWeaponData.asset";
        private const float Frame = 1f / 30f;

        private ElementConfig cfg;
        private ReactionConfig rc;
        private readonly List<Object> created = new List<Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();

        private sealed class FakeHero : MonoBehaviour, IDamageable
        {
            public int DamageTaken;
            public bool IsDead => false;
            public void TakeDamage(int amount) => DamageTaken += amount;
        }

        private sealed class Rig
        {
            public ElementalSystem System;
            public EnemyProjectilePool Pool;
            public FakeHero Hero;
            public GoblinShamanEnemyData Data;
        }

        [SetUp]
        public void SetUp()
        {
            cfg = Track(ScriptableObject.CreateInstance<ElementConfig>());
            rc = Track(ScriptableObject.CreateInstance<ReactionConfig>());
            rc.iceSlipChance = 0f;
            rc.enemyPollFrames = 1;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i].Dispose();
            disposables.Clear();
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        // ---------------------------------------------------------------- data

        [Test]
        public void DataAndPrefab_AreTheBriefsStartingNumbers()
        {
            var data = AssetDatabase.LoadAssetAtPath<GoblinShamanEnemyData>(DataPath);
            Assert.IsNotNull(data, DataPath);
            Assert.AreEqual(EnemyTier.Regular, data.tier);
            Assert.AreEqual(60, data.hp);
            Assert.AreEqual(2.8f, data.speed, 0.001f);
            Assert.AreEqual(8, data.contactDamage);
            Assert.AreEqual(6, data.xpDrop);
            Assert.AreEqual(0.32f, data.coinDropChance, 0.001f);
            Assert.AreEqual(15f, data.searchRadius, 0.001f);
            Assert.AreEqual(0.75f, data.searchInterval, 0.001f);
            Assert.AreEqual(6f, data.maxSeekSeconds, 0.001f);
            Assert.AreEqual(0.4f, data.windupSeconds, 0.001f);
            Assert.IsFalse(data.preferEnemyPuddles, "The nearest puddle of anyone");
            Assert.IsNotNull(data.icon);

            var weapon = AssetDatabase.LoadAssetAtPath<EnemyWeaponData>(WeaponPath);
            Assert.AreSame(weapon, data.weaponData);
            Assert.AreEqual(Element.None, weapon.element, "The element comes from the puddle, not the weapon");
            Assert.AreEqual(12f, weapon.range, 0.001f, "Cast range");
            Assert.AreEqual(2.5f, weapon.attackCooldown, 0.001f, "Cast cooldown");
            Assert.AreEqual(8, weapon.damage);
            Assert.IsNotNull(weapon.projectilePrefab);
            Assert.AreEqual(Vector3.one * 1.5f, weapon.projectilePrefab.transform.Find("Visuals").localScale,
                "The bolt model is 1.5x (author, 12.12.2026: small at the far zoom); the hit radius is the projectile's own");

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.AreSame(prefab, data.modelPrefab);
            Assert.AreEqual(typeof(GoblinShamanEnemy), prefab.GetComponent<EnemyBase>().GetType());
            Transform visuals = prefab.transform.Find("Visuals");
            Assert.IsNotNull(visuals, "The model is the Visuals child");
            StringAssert.Contains("GoblinShaman", AssetDatabase.GetAssetPath(visuals.GetComponent<MeshFilter>().sharedMesh));
        }

        // ---------------------------------------------------------------- states

        [Test]
        public void NoPuddles_ThrowsPlainBoltsFromRange()
        {
            Rig r = NewRig();
            GoblinShamanEnemy shaman = Spawn(r, new Vector3(0f, 0f, 8f));
            Assert.AreEqual(ShamanState.Ranged, shaman.State);

            Think(shaman, 2f);
            Assert.AreEqual(ShamanState.Ranged, shaman.State, "Nothing to stand in");
            Assert.IsFalse(shaman.IsSearching, "Searches are answered");
            Assert.AreEqual(Element.None, shaman.CastElement);

            EnemyProjectile bolt = CastOnce(shaman, r);
            Assert.AreEqual(Element.None, bolt.Element, "The same bolt with no element: plain physical damage");
            Assert.AreEqual(0, r.Hero.DamageTaken, "Thrown from 8 m, not bitten");
        }

        [Test]
        public void ItNeverBites_NotEvenWhenTheHeroIsRightThere()
        {
            Rig r = NewRig();
            const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
            MethodInfo attack = typeof(GoblinShamanEnemy).GetMethod("UpdateAttack", priv);
            FieldInfo lastBite = typeof(EnemyBase).GetField("lastDamageTime", priv);

            GoblinShamanEnemy shaman = Spawn(r, new Vector3(0f, 0f, 0.8f));
            lastBite.SetValue(shaman, Time.time - 10f);
            attack.Invoke(shaman, null);
            Assert.AreEqual(0, r.Hero.DamageTaken, "Away from puddles it throws, it does not bite");

            // On its way to a puddle it neither bites nor throws.
            r.System.Surfaces.Create(SurfaceType.Water, new Vector3(5f, 0f, 0f), 1f, 60f, ElementOwner.Hero);
            GoblinShamanEnemy walker = Spawn(r, new Vector3(0f, 0f, 0.8f));
            Think(walker, 1f);
            Assert.AreEqual(ShamanState.Seek, walker.State);
            lastBite.SetValue(walker, Time.time - 10f);
            typeof(ShootingEnemy).GetField("nextFireTime", priv).SetValue(walker, Time.time - 5f);
            int bolts = r.Pool.ActiveProjectiles.Count;
            attack.Invoke(walker, null);
            Assert.AreEqual(0, r.Hero.DamageTaken, "No bite on the way");
            Assert.IsFalse(walker.IsWindingUp, "No throw on the way");
            Assert.AreEqual(bolts, r.Pool.ActiveProjectiles.Count);
        }

        [Test]
        public void APlainThrowInProgress_IsDroppedWhenAPuddleIsFound()
        {
            Rig r = NewRig();
            GoblinShamanEnemy shaman = Spawn(r, new Vector3(0f, 0f, 8f));
            Think(shaman, 1f);
            Assert.AreEqual(ShamanState.Ranged, shaman.State);

            const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(ShootingEnemy).GetField("nextFireTime", priv).SetValue(shaman, Time.time - 5f);
            typeof(ShootingEnemy).GetField("wasInRange", priv).SetValue(shaman, true);
            typeof(GoblinShamanEnemy).GetMethod("UpdateAttack", priv).Invoke(shaman, null);
            Assert.IsTrue(shaman.IsWindingUp, "Winding up a plain bolt");

            r.System.Surfaces.Create(SurfaceType.Fire, new Vector3(3f, 0f, 8f), 1f, 60f, ElementOwner.Hero);
            Think(shaman, 1f);
            Assert.AreEqual(ShamanState.Seek, shaman.State, "Off to the fire");
            Assert.IsFalse(shaman.IsWindingUp, "A plain bolt is not worth standing for");
        }

        [TestCase(SurfaceType.Fire, Element.Fire)]
        [TestCase(SurfaceType.Water, Element.Water)]
        [TestCase(SurfaceType.Ice, Element.Frost)]
        [TestCase(SurfaceType.ElectrifiedWater, Element.Lightning)]
        [TestCase(SurfaceType.Poison, Element.Poison)]
        [TestCase(SurfaceType.Tar, Element.Tar)]
        public void FindsAPuddle_WalksToIt_AndCastsItsElement(SurfaceType kind, Element element)
        {
            Rig r = NewRig();
            Vector3 puddle = new Vector3(4f, 0f, 2f);
            Spill(r, kind, puddle, 1.2f);
            GoblinShamanEnemy shaman = Spawn(r, new Vector3(0f, 0f, 2f));

            Think(shaman, 1f);
            Assert.AreEqual(ShamanState.Seek, shaman.State, "It found the puddle");
            Assert.IsTrue(shaman.HasSeekPoint);
            Assert.Less(Vector3.Distance(Flat(shaman.SeekPoint), Flat(puddle)), 1.5f, $"Walks to the puddle: {shaman.SeekPoint}");

            shaman.PlaceAt(puddle);
            Think(shaman, Frame);
            Assert.AreEqual(ShamanState.Cast, shaman.State, "Stands in it");
            Assert.AreEqual(element, shaman.CastElement);

            EnemyProjectile bolt = CastOnce(shaman, r);
            Assert.AreEqual(element, bolt.Element, $"A {element} bolt from {kind}");
        }

        [Test]
        public void LiveWater_DoesNotStunTheShamanThatCastsLightningFromIt()
        {
            // Water under current is Wet + Shocked = Stun every tick: a shaman in it would never throw a lightning bolt.
            Rig r = NewRig();
            Vector3 puddle = new Vector3(3f, 0f, 0f);
            Spill(r, SurfaceType.ElectrifiedWater, puddle, 1.2f);
            GoblinShamanEnemy shaman = Spawn(r, puddle);
            Think(shaman, 0.3f);
            Assert.AreEqual(Element.Lightning, shaman.CastElement);

            for (int i = 0; i < 4; i++)
            {
                r.System.TickEnvironment(0.1f);
                shaman.Tick(0.1f);
            }
            Assert.IsTrue(shaman.HasStatus(StatusFlags.Wet), "Still wet from the water");
            Assert.IsFalse(shaman.HasStatus(StatusFlags.Shocked), "The current leaves it alone");
            Assert.IsFalse(shaman.IsActionLocked, "Not stunned");
            Assert.AreEqual(Element.Lightning, CastOnce(shaman, r).Element);

            // A shaman away from puddles is an enemy like any other: the current stuns it.
            Assert.IsTrue(shaman.IgnoresGroundElement(Element.Lightning));
            Assert.IsFalse(shaman.IgnoresGroundElement(Element.Fire), "Fire under it still burns");
            GoblinShamanEnemy thrower = Spawn(r, new Vector3(-20f, 0f, 0f));
            Assert.AreEqual(ShamanState.Ranged, thrower.State);
            Assert.IsFalse(thrower.IgnoresGroundElement(Element.Lightning));
        }

        [Test]
        public void EnemyOilAndFire_CountToo()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.Tar, new Vector3(-3f, 0f, 0f), 1f, 60f, ElementOwner.Enemy);
            GoblinShamanEnemy shaman = Spawn(r, new Vector3(-3f, 0f, 0f));
            Think(shaman, 0.5f);
            Assert.AreEqual(ShamanState.Cast, shaman.State, "Enemy oil is a puddle like any other");
            Assert.AreEqual(Element.Tar, shaman.CastElement);
        }

        [Test]
        public void ThePuddleDries_SendsItLookingAgain_ThenThrowingPlainBolts()
        {
            Rig r = NewRig();
            Vector3 puddle = new Vector3(3f, 0f, 0f);
            r.System.Surfaces.Create(SurfaceType.Poison, puddle, 1f, 1.5f, ElementOwner.Hero);
            GoblinShamanEnemy shaman = Spawn(r, puddle);
            Think(shaman, 0.3f);
            Assert.AreEqual(ShamanState.Cast, shaman.State);

            for (int i = 0; i < 30; i++) r.System.TickEnvironment(0.1f);
            Assert.IsFalse(r.System.Surfaces.TryGetNewestAt(puddle, out _, out _), "The poison dried");

            Think(shaman, Frame * 9f);
            Assert.AreNotEqual(ShamanState.Cast, shaman.State, "No puddle under its feet: it stops casting");
            Assert.AreEqual(Element.None, shaman.CastElement);
            Think(shaman, 0.5f);
            Assert.AreEqual(ShamanState.Ranged, shaman.State, "No other puddle: plain bolts from range");
        }

        [Test]
        public void APuddleOutOfReach_IsGivenUpAfterMaxSeekSeconds()
        {
            Rig r = NewRig();
            r.System.Surfaces.Create(SurfaceType.Water, new Vector3(6f, 0f, 0f), 1f, 60f, ElementOwner.Hero);
            GoblinShamanEnemy shaman = Spawn(r, new Vector3(-4f, 0f, 0f));
            float seeking = 0f;
            while (shaman.State != ShamanState.Seek && seeking < 1f)
            {
                shaman.TickBrain(Frame);
                seeking += Frame;
            }
            Assert.AreEqual(ShamanState.Seek, shaman.State);

            // It never gets there (a wall, a crowd): the brain runs without the walk.
            float walked = 0f;
            while (shaman.State == ShamanState.Seek && walked < 10f)
            {
                shaman.TickBrain(Frame);
                walked += Frame;
            }
            Assert.AreEqual(ShamanState.Ranged, shaman.State, "Gave up");
            Assert.AreEqual(r.Data.maxSeekSeconds, walked, 2f * Frame, "After maxSeekSeconds");
            Think(shaman, r.Data.maxSeekSeconds * 0.5f - 0.2f);
            Assert.AreEqual(ShamanState.Ranged, shaman.State, "Throws plain bolts a while before it tries again");
            Think(shaman, 1f);
            Assert.AreEqual(ShamanState.Seek, shaman.State, "Then looks again");
        }

        [Test]
        public void HeroOutOfRange_SendsItToAPuddleNearTheHero()
        {
            Rig r = NewRig();
            Vector3 first = new Vector3(0f, 0f, -4f);
            Vector3 second = new Vector3(30f, 0f, 2f);
            r.System.Surfaces.Create(SurfaceType.Fire, first, 1f, 60f, ElementOwner.Hero);
            r.System.Surfaces.Create(SurfaceType.Ice, second, 1f, 60f, ElementOwner.Hero);
            GoblinShamanEnemy shaman = Spawn(r, first);
            Think(shaman, 0.3f);
            Assert.AreEqual(ShamanState.Cast, shaman.State);
            Assert.AreEqual(Element.Fire, shaman.CastElement);

            r.Hero.transform.position = new Vector3(30f, 0f, 0f);
            Think(shaman, r.Data.heroLostSeconds - 0.3f);
            Assert.AreEqual(ShamanState.Cast, shaman.State, "Waits for the hero a while");
            Think(shaman, 0.6f);
            Assert.AreEqual(ShamanState.Seek, shaman.State, "The hero is gone: a puddle near the hero");
            Assert.IsTrue(shaman.HasSeekPoint);
            Assert.Less(Vector3.Distance(Flat(shaman.SeekPoint), Flat(second)), 1.5f,
                "The ice by the hero, not the fire it stood in (35 m from the old puddle, out of the 15 m search)");
        }

        [Test]
        public void APuddleTheHeroIsFarFrom_IsNotWorthWalkingTo()
        {
            Rig r = NewRig();
            r.Hero.transform.position = new Vector3(0f, 0f, 20f);
            r.System.Surfaces.Create(SurfaceType.Water, new Vector3(0f, 0f, -3f), 1f, 60f, ElementOwner.Hero);
            GoblinShamanEnemy shaman = Spawn(r, Vector3.zero);
            Think(shaman, 2f);
            Assert.AreEqual(ShamanState.Ranged, shaman.State, "The hero is 23 m from that water, out of the 12 m cast range");
        }

        [Test]
        public void ThroughThePuddleFinder_TheAnswerComesOnALaterFrame()
        {
            Rig r = NewRig();
            var finder = new PuddleFinder(r.System);
            r.System.Surfaces.Create(SurfaceType.Water, new Vector3(4f, 0f, 0f), 1f, 60f, ElementOwner.Hero);
            GoblinShamanEnemy shaman = Spawn(r, Vector3.zero);

            Think(shaman, 1f);
            Assert.IsTrue(shaman.IsSearching, "Queued, not answered on the spot");
            Assert.AreEqual(ShamanState.Ranged, shaman.State);
            finder.Tick();
            Think(shaman, Frame);
            Assert.AreEqual(ShamanState.Seek, shaman.State);
            Assert.AreEqual(1, finder.TotalAnswered);
        }

        // ---------------------------------------------------------------- look and pools

        [Test]
        public void Orb_GlowsInTheElementsColour_InItsOwnMaterials_WithoutAPropertyBlock()
        {
            Rig r = NewRig();
            Vector3 puddle = new Vector3(2f, 0f, 0f);
            r.System.Surfaces.Create(SurfaceType.Ice, puddle, 1f, 60f, ElementOwner.Hero);
            GoblinShamanEnemy shaman = Spawn(r, new Vector3(-6f, 0f, 0f));
            Renderer renderer = shaman.transform.Find("Visuals").GetComponent<Renderer>();
            // Body and glow are one material (backlog 59): its masked emission lights only the orb.
            Assert.AreEqual(1, renderer.sharedMaterials.Length);
            Material glow = renderer.sharedMaterial;
            Color restingEmission = glow.GetColor("_EmissionColor");

            shaman.PlaceAt(puddle);
            Think(shaman, 0.3f);
            Assert.AreEqual(ShamanState.Cast, shaman.State);
            Color expected = cfg.GetElementColor(Element.Frost) * r.Data.orbGlowIntensity;
            Color lit = glow.GetColor("_EmissionColor");
            Assert.AreEqual(expected.r, lit.r, 0.01f);
            Assert.AreEqual(expected.g, lit.g, 0.01f);
            Assert.AreEqual(expected.b, lit.b, 0.01f);
            Assert.IsFalse(renderer.HasPropertyBlock(), "Its own material copies, the SRP Batcher path");

            r.System.Surfaces.Clear();
            Think(shaman, 0.5f);
            Assert.AreNotEqual(ShamanState.Cast, shaman.State);
            Assert.AreEqual(restingEmission, glow.GetColor("_EmissionColor"), "The orb goes back to its own glow");
        }

        [Test]
        public void Warmup_ReadiesBoltsOfAllSixElements_AndPlainOnes()
        {
            Rig r = NewRig();
            EnemyShotWarmup.Warm(r.Pool, r.Data);
            Assert.AreEqual(6 * 2, r.Pool.ElementMaterialCount, "Six elements × two materials, made before the fight");
            var container = (Transform)typeof(EnemyProjectilePool)
                .GetField("_rootContainer", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(r.Pool);
            var warmed = new HashSet<EnemyProjectile>(container.GetComponentsInChildren<EnemyProjectile>(true));
            Assert.AreEqual(7 * r.Data.prewarmShotsPerElement, warmed.Count, "Six elements and plain bolts");

            int before = r.Pool.ElementMaterialCount;
            EnemyShotWarmup.Warm(r.Pool, r.Data);
            Assert.AreEqual(before, r.Pool.ElementMaterialCount, "Warming twice makes nothing new");

            // A plain bolt and a cast after the warm-up take ready bolts.
            GoblinShamanEnemy thrower = Spawn(r, new Vector3(0f, 0f, 8f));
            EnemyProjectile plain = CastOnce(thrower, r);
            Assert.AreEqual(Element.None, plain.Element);
            Assert.IsTrue(warmed.Contains(plain), "The plain bolt came from the warm-up, not an Instantiate mid-fight");

            Vector3 puddle = new Vector3(3f, 0f, 0f);
            r.System.Surfaces.Create(SurfaceType.Poison, puddle, 1f, 60f, ElementOwner.Hero);
            GoblinShamanEnemy shaman = Spawn(r, puddle);
            Think(shaman, 0.3f);
            EnemyProjectile poison = CastOnce(shaman, r);
            Assert.IsTrue(warmed.Contains(poison));
            Assert.AreEqual(before, r.Pool.ElementMaterialCount);
        }

        [Test]
        public void IceMage_PrefersEnemyIcePuddle_TintsOrb_AndCastsFrostBolt()
        {
            Rig r = NewRig();
            var iceData = AssetDatabase.LoadAssetAtPath<GoblinShamanEnemyData>("Assets/_ScriptableObjects/Enemies/IceMageData.asset");
            var icePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Enemies/IceMage.prefab");
            Assert.IsNotNull(iceData);
            Assert.IsNotNull(icePrefab);
            Assert.IsTrue(iceData.preferEnemyPuddles);
            Assert.AreSame(icePrefab, iceData.modelPrefab);

            Vector3 puddle = new Vector3(2f, 0f, 0f);
            r.System.Surfaces.Create(SurfaceType.Ice, puddle, 1.2f, 60f, ElementOwner.Enemy);

            var go = Track(Object.Instantiate(icePrefab));
            var mage = go.GetComponent<GoblinShamanEnemy>();
            Assert.IsNotNull(mage);
            mage.SetElementalSystem(r.System);
            mage.SetProjectilePool(r.Pool);
            go.SetActive(true);
            mage.PlaceAt(puddle);
            mage.Initialize(iceData, r.Hero.transform, null, new GameEventBus(), 1f);

            Renderer renderer = mage.transform.Find("Visuals").GetComponentInChildren<Renderer>(true);
            Assert.IsNotNull(renderer);
            Assert.AreEqual(1, renderer.sharedMaterials.Length, "Ice Mage uses a single merged material");
            Material mat = renderer.sharedMaterial;

            Think(mage, 0.3f);
            Assert.AreEqual(ShamanState.Cast, mage.State);
            Assert.AreEqual(Element.Frost, mage.CastElement);
            Color expected = cfg.GetElementColor(Element.Frost) * iceData.orbGlowIntensity;
            Color lit = mat.GetColor("_EmissionColor");
            Assert.AreEqual(expected.r, lit.r, 0.01f);
            Assert.AreEqual(expected.g, lit.g, 0.01f);
            Assert.AreEqual(expected.b, lit.b, 0.01f);
            Assert.IsFalse(renderer.HasPropertyBlock());

            EnemyProjectile bolt = CastOnce(mage, r);
            Assert.AreEqual(Element.Frost, bolt.Element);
        }

        // ---------------------------------------------------------------- plumbing

        private Rig NewRig()
        {
            var r = new Rig { System = new ElementalSystem(cfg, rc, new GameEventBus()) };
            disposables.Insert(0, r.System);
            r.Pool = new EnemyProjectilePool(r.System);
            disposables.Insert(0, r.Pool);
            r.Hero = Track(new GameObject("ShamanTestHero")).AddComponent<FakeHero>();
            r.Data = AssetDatabase.LoadAssetAtPath<GoblinShamanEnemyData>(DataPath);
            Assert.IsNotNull(r.Data, DataPath);
            return r;
        }

        private GoblinShamanEnemy Spawn(Rig r, Vector3 position)
        {
            var go = Track(Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath)));
            var shaman = go.GetComponent<GoblinShamanEnemy>();
            Assert.IsNotNull(shaman);
            shaman.SetElementalSystem(r.System);
            shaman.SetProjectilePool(r.Pool);
            go.SetActive(true);
            shaman.PlaceAt(position);
            shaman.Initialize(r.Data, r.Hero.transform, null, new GameEventBus(), 1f);
            return shaman;
        }

        /// <summary>A puddle of <paramref name="kind"/>; electrified water is water struck by lightning.</summary>
        private static void Spill(Rig r, SurfaceType kind, Vector3 at, float radius)
        {
            SurfaceSystem s = r.System.Surfaces;
            if (kind != SurfaceType.ElectrifiedWater)
            {
                s.Create(kind, at, radius, 60f, ElementOwner.Hero);
                return;
            }
            s.Create(SurfaceType.Water, at, radius, 60f, ElementOwner.Hero);
            s.Touch(Element.Lightning, at, 0.5f, ElementOwner.Hero);
            for (int i = 0; i < 4; i++) r.System.TickEnvironment(0.1f);
            Assert.IsTrue(s.TryGetNewestAt(at, out SurfaceType found, out _));
            Assert.AreEqual(SurfaceType.ElectrifiedWater, found, "The water is under current");
        }

        private static void Think(GoblinShamanEnemy shaman, float seconds)
        {
            for (float t = 0f; t < seconds - 1e-4f; t += Frame) shaman.TickBrain(Frame);
        }

        /// <summary>Starts a cast now and runs its windup; returns the bolt.</summary>
        private static EnemyProjectile CastOnce(GoblinShamanEnemy shaman, Rig r)
        {
            const BindingFlags priv = BindingFlags.Instance | BindingFlags.NonPublic;
            int before = r.Pool.ActiveProjectiles.Count;
            typeof(ShootingEnemy).GetField("nextFireTime", priv).SetValue(shaman, Time.time - 5f);
            typeof(ShootingEnemy).GetField("wasInRange", priv).SetValue(shaman, true);
            typeof(GoblinShamanEnemy).GetMethod("UpdateAttack", priv).Invoke(shaman, null);
            Assert.IsTrue(shaman.IsWindingUp, "A windup before the bolt");
            shaman.TickWindup(r.Data.windupSeconds + 0.05f);
            Assert.AreEqual(before + 1, r.Pool.ActiveProjectiles.Count, "The bolt is out");
            return r.Pool.ActiveProjectiles[r.Pool.ActiveProjectiles.Count - 1];
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }
    }
}

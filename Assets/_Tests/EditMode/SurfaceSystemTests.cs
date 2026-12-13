using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.Player;
using ProjectB.Visuals;
using UnityEditor;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Sprint 21.7c, cell map since 21.18: surfaces and clouds. Transformations on the cells they touch, reaction fronts
    /// running through whole connected puddles (no depth or puddle limit), merging by adjacency, the owner rule, the
    /// hero side, enemies standing in surfaces, the cell-map look, how spill shapes grow, and zero allocations in the tick.
    /// 22.4e: own surfaces hurt the hero and enemy surfaces act on enemies, each with its switch in ReactionConfig.
    /// </summary>
    public class SurfaceSystemTests
    {
        private ElementConfig cfg;
        private ReactionConfig rc;
        private ElementPowerConfig power;
        private readonly List<Object> created = new List<Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();

        [SetUp]
        public void SetUp()
        {
            // Field defaults, not the tuned Resources assets: the numbers below follow the brief.
            cfg = Track(ScriptableObject.CreateInstance<ElementConfig>());
            rc = Track(ScriptableObject.CreateInstance<ReactionConfig>());
            power = Track(ScriptableObject.CreateInstance<ElementPowerConfig>());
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

        // ---------------------------------------------------------------- rules and geometry

        [Test]
        public void Rules_FollowTheDos2Table()
        {
            Assert.AreEqual(SurfaceChange.Steam, SurfaceRules.Resolve(SurfaceType.Water, Element.Fire));
            Assert.AreEqual(SurfaceChange.Freeze, SurfaceRules.Resolve(SurfaceType.Water, Element.Frost));
            Assert.AreEqual(SurfaceChange.Electrify, SurfaceRules.Resolve(SurfaceType.Water, Element.Lightning));
            Assert.AreEqual(SurfaceChange.Steam, SurfaceRules.Resolve(SurfaceType.ElectrifiedWater, Element.Fire));
            Assert.AreEqual(SurfaceChange.Steam, SurfaceRules.Resolve(SurfaceType.Fire, Element.Water));
            Assert.AreEqual(SurfaceChange.Steam, SurfaceRules.Resolve(SurfaceType.Fire, Element.Frost));
            Assert.AreEqual(SurfaceChange.Thaw, SurfaceRules.Resolve(SurfaceType.Ice, Element.Fire));
            Assert.AreEqual(SurfaceChange.Explode, SurfaceRules.Resolve(SurfaceType.Poison, Element.Fire));
            Assert.AreEqual(SurfaceChange.Wildfire, SurfaceRules.Resolve(SurfaceType.Tar, Element.Fire));

            Assert.AreEqual(SurfaceChange.None, SurfaceRules.Resolve(SurfaceType.Fire, Element.Lightning));
            Assert.AreEqual(SurfaceChange.None, SurfaceRules.Resolve(SurfaceType.Poison, Element.Water));
            Assert.AreEqual(SurfaceChange.None, SurfaceRules.Resolve(SurfaceType.Tar, Element.Frost));
            Assert.AreEqual(SurfaceChange.None, SurfaceRules.Resolve(SurfaceType.Ice, Element.Frost));

            Assert.AreEqual(SurfaceChange.Electrify, SurfaceRules.ResolveCloud(CloudType.Steam, Element.Lightning));
            Assert.AreEqual(SurfaceChange.None, SurfaceRules.ResolveCloud(CloudType.Steam, Element.Fire));
            Assert.IsTrue(SurfaceRules.ConsumesNewSurface(SurfaceChange.Steam));
            Assert.IsTrue(SurfaceRules.ConsumesNewSurface(SurfaceChange.Thaw));
            Assert.IsFalse(SurfaceRules.ConsumesNewSurface(SurfaceChange.Freeze));

            Assert.AreEqual(ElementOwner.Hero, SurfaceRules.Combine(ElementOwner.Enemy, ElementOwner.Hero));
            Assert.AreEqual(ElementOwner.Enemy, SurfaceRules.Combine(ElementOwner.Enemy, ElementOwner.Enemy));
            Assert.AreEqual(Element.Frost, SurfaceRules.ElementOf(SurfaceType.Ice));
            Assert.AreEqual(Element.Lightning, SurfaceRules.ElementOf(SurfaceType.ElectrifiedWater));
            Assert.AreEqual(Element.Water, SurfaceRules.ElementOf(CloudType.Steam));
            Assert.AreEqual(ReactionId.Ice, SurfaceRules.ReactionOf(SurfaceChange.Freeze));
        }

        [Test]
        public void Geometry_MergedRadiusIsTheUnionArea_AndARefreshInPlaceDoesNotGrow()
        {
            Vector2 o = Vector2.zero;
            Assert.AreEqual(0f, SurfaceRules.OverlapArea(o, 1f, new Vector2(3f, 0f), 1f));
            Assert.AreEqual(Mathf.PI, SurfaceRules.OverlapArea(o, 1f, new Vector2(0.5f, 0f), 2f), 1e-4f,
                "A disc inside another overlaps with all of its area");
            Assert.AreEqual(2f, SurfaceRules.MergedRadius(2f, 2f, SurfaceRules.OverlapArea(o, 2f, o, 2f), 1.5f), 1e-4f,
                "The same puddle again keeps its size");
            Assert.AreEqual(Mathf.Sqrt(8f), SurfaceRules.MergedRadius(2f, 2f, 0f, 1.5f), 1e-4f,
                "Two puddles side by side: the area of both");
            Assert.AreEqual(2.4f, SurfaceRules.MergedRadius(2f, 2f, 0f, 1.2f), 1e-4f, "Growth is capped");
            Assert.AreEqual(0.6f, SurfaceRules.MergedCenter(o, 2f, new Vector2(3f, 0f), 1f).x, 1e-4f,
                "The centre is weighted by area");
        }

        // ---------------------------------------------------------------- transformations

        [Test]
        public void ConeDiscs_FaceAlongTheAim_WidenAndVary_WithoutAllocating()
        {
            SurfaceShape shape = Track(ScriptableObject.CreateInstance<PoisonSpitterEnemyData>()).puddleShape;
            var pieces = new Vector3[SurfaceShapes.MaxPieces];
            var other = new Vector3[pieces.Length];
            Vector2 origin = new Vector2(4f, -3f);
            Vector2 aim = new Vector2(2f, 1f).normalized;
            const float length = 5f;
            uint seed = 823u;
            uint alternate = 932u;

            int count = SurfaceShapes.Build(in shape, origin, length, ref seed, pieces, aim);
            SurfaceShapes.Build(in shape, origin, length, ref alternate, other, aim);
            Assert.That(count, Is.InRange(shape.pieces.x, shape.pieces.y));
            Assert.AreNotEqual(pieces[0], other[0], "Each spit gets its own geometry");
            Assert.Greater(pieces[count - 1].z, pieces[0].z);
            Vector2 side = new Vector2(-aim.y, aim.x);
            float halfAngle = shape.coneAngle * 0.5f * Mathf.Deg2Rad;
            for (int i = 0; i < count; i++)
            {
                Vector3 disc = pieces[i];
                Vector2 offset = new Vector2(disc.x, disc.y) - origin;
                float clearance = Vector2.Dot(aim, offset) * Mathf.Sin(halfAngle) -
                    Mathf.Abs(Vector2.Dot(side, offset)) * Mathf.Cos(halfAngle);
                Assert.That(disc.z, Is.LessThanOrEqualTo(clearance + 0.00001f), "The disc fits within the sector");
                Assert.That(offset.magnitude + disc.z, Is.LessThanOrEqualTo(length + 0.00001f));
            }

            Assert.IsTrue(GcAllocs.CanCount());
            GcAllocs.Begin();
            for (int i = 0; i < 100; i++) SurfaceShapes.Build(in shape, origin, length, ref seed, pieces, aim);
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations);
        }

        [Test]
        public void ConeSpreads_LeavesEnemyPoisonTowardTheTarget_AndClearsPendingDrops()
        {
            var data = Track(ScriptableObject.CreateInstance<PoisonSpitterEnemyData>());
            SurfaceSystem surfaces = NewSystem().Surfaces;
            const string source = "BloatedCorpse_Spit";
            var contacts = new EnvironmentContact[1];

            surfaces.CreateGrowingCone(SurfaceType.Poison, Vector3.zero, Vector3.right, data.puddleLength,
                in data.puddleShape, data.puddleGrowthSeconds, data.puddleDuration, ElementOwner.Enemy, source);
            int initial = surfaces.CellsOf(SurfaceType.Poison);
            Assert.Greater(initial, 0);
            Assert.IsFalse(surfaces.HasSurfaceAt(X(4f), SurfaceType.Poison));
            surfaces.Tick(0.15f);
            Assert.Greater(surfaces.CellsOf(SurfaceType.Poison), initial);
            Assert.IsFalse(surfaces.HasSurfaceAt(X(4f), SurfaceType.Poison));
            surfaces.Tick(0.16f);
            Assert.AreEqual(1, surfaces.Query(X(4f), contacts, 0));
            Assert.AreEqual(SurfaceType.Poison, contacts[0].Surface);
            Assert.AreEqual(ElementOwner.Enemy, contacts[0].Owner);
            Assert.AreEqual(source, contacts[0].SourceId);
            Assert.IsFalse(surfaces.HasSurfaceAt(X(-1f), SurfaceType.Poison));
            surfaces.Tick(data.puddleDuration);
            Assert.IsFalse(surfaces.HasAny(SurfaceType.Poison));

            surfaces.CreateGrowingCone(SurfaceType.Poison, Vector3.zero, Vector3.right, data.puddleLength,
                in data.puddleShape, data.puddleGrowthSeconds, data.puddleDuration, ElementOwner.Enemy, source);
            surfaces.ClearOwner(ElementOwner.Enemy);
            surfaces.Tick(data.puddleGrowthSeconds);
            Assert.IsFalse(surfaces.HasAny(SurfaceType.Poison));
        }

        [TestCase("freeze")]
        [TestCase("stun")]
        [TestCase("death")]
        public void InterruptingTheCorpseWindup_RemovesItsTelegraphAndPreventsTheSpit(string interruption)
        {
            var (hero, _, bus) = CreateHero();
            hero.transform.position = X(4f);
            ElementalSystem elements = NewSystem(bus: bus, hero: hero);
            var data = AssetDatabase.LoadAssetAtPath<PoisonSpitterEnemyData>("Assets/_ScriptableObjects/Enemies/BloatedCorpseData.asset");
            PoisonSpitterEnemy corpse = ReadyCorpse(data, hero, bus, elements);
            var fx = new GroundFxSystem(Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH));
            disposables.Add(fx);
            corpse.SetGroundFx(fx);

            Assert.IsTrue(BeginSpit(corpse));
            Assert.AreEqual(1, fx.ActiveCount);
            StepSpit(corpse, data.windupSeconds * 0.5f);
            Assert.IsFalse(elements.Surfaces.HasAny(SurfaceType.Poison));
            if (interruption == "freeze") corpse.ApplyFreeze(2f);
            else if (interruption == "stun") Assert.IsTrue(corpse.TrySlip(2f));
            else corpse.TakeDamage(corpse.MaxHp * 10);

            Assert.IsFalse(corpse.IsWindingUp);
            Assert.AreEqual(0, fx.ActiveCount);
            StepSpit(corpse, data.windupSeconds);
            elements.Surfaces.Tick(data.puddleGrowthSeconds);
            Assert.IsFalse(elements.Surfaces.HasAny(SurfaceType.Poison));
        }

        [Test]
        public void CorpseSpitsWithoutImpactDamage_ThenUsesItsMeleeDuringCooldown()
        {
            var (hero, _, bus) = CreateHero();
            hero.transform.position = X(4f);
            ElementalSystem elements = NewSystem(bus: bus, hero: hero);
            var data = AssetDatabase.LoadAssetAtPath<PoisonSpitterEnemyData>("Assets/_ScriptableObjects/Enemies/BloatedCorpseData.asset");
            PoisonSpitterEnemy corpse = ReadyCorpse(data, hero, bus, elements);
            int hp = hero.CurrentHp;

            Assert.IsTrue(BeginSpit(corpse));
            StepSpit(corpse, data.windupSeconds);
            elements.Surfaces.Tick(data.puddleGrowthSeconds);
            Assert.IsTrue(elements.Surfaces.HasAny(SurfaceType.Poison));
            Assert.AreEqual(hp, hero.CurrentHp, "The spit itself deals no damage");
            Assert.IsFalse(BeginSpit(corpse));

            hero.transform.position = X(0.9f);
            SetPrivateField(corpse, "lastDamageTime", -100f);
            corpse.Tick(0.02f);
            Assert.AreEqual(hp - data.contactDamage, hero.CurrentHp);
            elements.Surfaces.Clear();
            corpse.TakeDamage(corpse.MaxHp * 10);
            Assert.AreEqual(0, elements.Surfaces.ActiveCount, "Death adds no puddle");
        }

        private PoisonSpitterEnemy ReadyCorpse(PoisonSpitterEnemyData data, HeroHealth hero, GameEventBus bus, ElementalSystem elements)
        {
            var corpse = Track(Object.Instantiate(data.modelPrefab)).GetComponent<PoisonSpitterEnemy>();
            corpse.PlaceAt(Vector3.zero);
            corpse.Initialize(data, hero.transform, null, bus);
            corpse.SetElementalSystem(elements);
            SetPrivateField(corpse, "nextSpitTime", Time.time);
            return corpse;
        }

        private static bool BeginSpit(PoisonSpitterEnemy corpse) =>
            (bool)typeof(PoisonSpitterEnemy).GetMethod("TryBeginSpit", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(corpse, null);

        private static void StepSpit(PoisonSpitterEnemy corpse, float seconds) =>
            typeof(PoisonSpitterEnemy).GetMethod("TickWindup", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(corpse, new object[] { seconds });

        [Test]
        public void FireOnWater_BoilsTheCellsItLandsOn_IntoSteam_AndTheFireIsNotPlacedThere()
        {
            var bus = new GameEventBus();
            var events = new List<ReactionTriggeredEvent>();
            bus.Subscribe<ReactionTriggeredEvent>(events.Add);
            ElementalSystem system = NewSystem(bus: bus);

            system.Surfaces.Create(SurfaceType.Water, X(0f), 2f, 10f, ElementOwner.Hero);
            float water = system.Surfaces.AreaOf(SurfaceType.Water);
            Assert.AreEqual(0, system.Surfaces.Create(SurfaceType.Fire, X(0f), 1f, 6f, ElementOwner.Hero),
                "Fire landing inside water is not placed");
            Assert.IsFalse(system.Surfaces.HasAny(SurfaceType.Fire));
            Assert.Less(system.Surfaces.AreaOf(SurfaceType.Water), water * 0.85f, "The cells under the fire boiled away");
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Water), "The rest of the water stays, as a ring");
            Assert.AreEqual(1, system.Clouds.CountOf(CloudType.Steam));
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Steam));
            Assert.AreEqual(1, events.Count);
            Assert.IsTrue(events[0].IsSurfaceReaction);
            Assert.That(events[0].Radius, Is.InRange(0.9f, 1.7f), "The cloud takes the size of what boiled");

            // Water landing on fire puts out the cells it lands on the same way.
            system.Surfaces.Create(SurfaceType.Fire, X(20f), 2f, 6f, ElementOwner.Hero);
            Assert.AreEqual(0, system.Surfaces.Create(SurfaceType.Water, X(20f), 1f, 6f, ElementOwner.Hero));
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Fire), "A ring of fire is left");
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Water), "No new water: it all boiled");
            Assert.AreEqual(2, system.Clouds.CountOf(CloudType.Steam));

            // Frost on fire too, only where it touches.
            system.Surfaces.Create(SurfaceType.Fire, X(40f), 1.5f, 6f, ElementOwner.Hero);
            system.Surfaces.Touch(Element.Frost, X(40f), 0.5f, ElementOwner.Hero);
            Assert.AreEqual(3, system.Clouds.CountOf(CloudType.Steam));
            Assert.AreEqual(3, system.GetReactionCount(ReactionId.Steam));
            Assert.IsTrue(system.Surfaces.HasSurfaceAt(X(41.2f), SurfaceType.Fire), "Fire away from the touch burns on");
            Assert.IsFalse(system.Surfaces.HasSurfaceAt(X(40f), SurfaceType.Fire), "...but not where the frost touched");
        }

        [Test]
        public void FrostFreezesTheWholeWater_FireThawsWhereItTouches_AndAHeroElementMakesTheResultTheHeros()
        {
            ElementalSystem system = NewSystem();
            system.Surfaces.Create(SurfaceType.Water, X(0f), 2f, 10f, ElementOwner.Enemy);

            system.Surfaces.Touch(Element.Frost, X(0f), 0.5f, ElementOwner.Enemy);
            Assert.IsFalse(system.Surfaces.HasAny(SurfaceType.Ice), "A touch only starts the front");
            system.TickEnvironment(0.02f);
            Assert.IsTrue(system.Surfaces.HasSurfaceAt(X(0f), SurfaceType.Ice), "The touched cells freeze on the next tick");
            Advance(system, 0.5f);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Ice, ElementOwner.Enemy), "Enemy frost on enemy water: enemy ice");
            Assert.IsFalse(system.Surfaces.HasAny(SurfaceType.Water), "The front froze the whole puddle");

            system.Surfaces.Touch(Element.Fire, X(1f), 0.5f, ElementOwner.Hero);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Water, ElementOwner.Hero), "Hero fire melts it into hero water");
            Assert.IsTrue(system.Surfaces.HasSurfaceAt(X(-1.2f), SurfaceType.Ice), "Ice away from the touch stays");
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Ice), "One front, one reaction");
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Thaw));

            // Fire landing on ice melts the cells it lands on and is not placed.
            system.Surfaces.Create(SurfaceType.Ice, X(20f), 2f, 10f, ElementOwner.Hero);
            Assert.AreEqual(0, system.Surfaces.Create(SurfaceType.Fire, X(20f), 1f, 5f, ElementOwner.Hero));
            Assert.IsFalse(system.Surfaces.HasAny(SurfaceType.Fire));
            Assert.AreEqual(2, system.Surfaces.CountOf(SurfaceType.Water));
        }

        [Test]
        public void Lightning_ElectrifiesTheWholeConnectedWater_AndTheCurrentRunsOut()
        {
            ElementalSystem system = NewSystem();
            // Six overlapping discs are one long puddle; the seventh does not touch it.
            for (int i = 0; i < 6; i++) system.Surfaces.Create(SurfaceType.Water, X(i * 1.8f), 1f, 20f, ElementOwner.Hero);
            system.Surfaces.Create(SurfaceType.Water, X(30f), 1f, 20f, ElementOwner.Hero);
            Assert.AreEqual(2, system.Surfaces.CountOf(SurfaceType.Water));

            system.Surfaces.Touch(Element.Lightning, X(0f), 0.5f, ElementOwner.Hero);
            Assert.IsFalse(system.Surfaces.HasAny(SurfaceType.ElectrifiedWater), "A touch only starts the front");
            system.TickEnvironment(0.02f);
            Assert.IsTrue(system.Surfaces.HasSurfaceAt(X(0f), SurfaceType.ElectrifiedWater), "The touched cells at once");
            Assert.IsTrue(system.Surfaces.HasSurfaceAt(X(9f), SurfaceType.Water), "The far end waits for the front");

            Advance(system, 1f);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.ElectrifiedWater), "The whole puddle, no step limit");
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Water), "Water that does not touch stays plain");
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Electrify), "One front, one reaction");

            Advance(system, rc.electrifyDuration + 0.5f);
            Assert.IsFalse(system.Surfaces.HasAny(SurfaceType.ElectrifiedWater), "The current runs out");
            Assert.AreEqual(2, system.Surfaces.CountOf(SurfaceType.Water));
        }

        [Test]
        public void NewSurfaces_ReactWithWhatIsUnderThem()
        {
            ElementalSystem system = NewSystem();
            system.Surfaces.Create(SurfaceType.Fire, X(0f), 2f, 10f, ElementOwner.Hero);
            system.Surfaces.Create(SurfaceType.Poison, X(1f), 1.5f, 10f, ElementOwner.Hero);
            Assert.Greater(system.Surfaces.QueuedSteps, 0, "Poison landing in fire explodes on the next tick");
            Assert.AreEqual(0, system.Surfaces.ExplosionsTotal);
            system.TickEnvironment(0.02f);
            Assert.AreEqual(1, system.Surfaces.ExplosionsTotal);
            Advance(system, 1f);
            Assert.IsFalse(system.Surfaces.HasAny(SurfaceType.Poison), "All of it went up");

            system.Surfaces.Create(SurfaceType.Fire, X(20f), 2f, 10f, ElementOwner.Hero);
            system.Surfaces.Create(SurfaceType.Tar, X(21f), 1.5f, 10f, ElementOwner.Hero);
            system.TickEnvironment(0.02f);
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Wildfire), "Tar landing in fire catches fire on the next tick");
            Advance(system, 1f);
            Assert.IsFalse(system.Surfaces.HasAny(SurfaceType.Tar));

            system.Surfaces.Create(SurfaceType.Water, X(40f), 1.5f, 10f, ElementOwner.Hero);
            system.Surfaces.Touch(Element.Lightning, X(40f), 0.5f, ElementOwner.Hero);
            Advance(system, 0.3f);
            system.Surfaces.Create(SurfaceType.Water, X(42.5f), 1.5f, 10f, ElementOwner.Hero);
            Advance(system, 0.3f);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.ElectrifiedWater), "New water touching current picks it up");
            Assert.IsFalse(system.Surfaces.HasAny(SurfaceType.Water));
        }

        [Test]
        public void FireOnPoison_Explodes_HurtsEnemiesAroundOncePerFront_AndBurnsOnAsFire()
        {
            var bus = new GameEventBus();
            var stats = new RunStatistics();
            ElementalSystem system = NewSystem(bus: bus, stats: stats);
            EnemyBase near = SpawnEnemy(1000, bus, X(0.5f));
            EnemyBase edge = SpawnEnemy(1000, bus, X(2.5f));
            EnemyBase far = SpawnEnemy(1000, bus, X(10f));
            Physics.SyncTransforms();

            system.Surfaces.Create(SurfaceType.Poison, X(0f), 2f, 6f, ElementOwner.Hero);
            system.Surfaces.Touch(Element.Fire, X(0f), 0.5f, ElementOwner.Hero);
            Assert.Greater(system.Surfaces.QueuedSteps, 0, "The explosion waits for the next tick");
            Assert.AreEqual(1000, near.CurrentHp);
            system.TickEnvironment(0.02f);

            Assert.AreEqual(1, system.Surfaces.ExplosionsTotal);
            int blast = Mathf.RoundToInt(power.explosionDamage);
            Assert.AreEqual(1000 - blast, near.CurrentHp, "The table's Explosion at hero level 1, whatever the hits (22.4a)");
            Assert.IsTrue(near.HasStatus(StatusFlags.Burning));

            Advance(system, 1f);
            Assert.AreEqual(1, system.Surfaces.ExplosionsTotal, "One front however many cells it ran through");
            Assert.AreEqual(1000 - blast, near.CurrentHp, "Each enemy is hit once per front");
            Assert.AreEqual(1000 - blast, edge.CurrentHp, "The front reached the edge of the puddle");
            Assert.AreEqual(1000, far.CurrentHp);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Fire, ElementOwner.Hero), "The puddle burns on");
            Assert.IsFalse(system.Surfaces.HasAny(SurfaceType.Poison));
            Assert.AreEqual(2 * blast, stats.GetDamageBySource(ReactionIds.DamageSourceId(ReactionId.Explosion)));
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Explosion));
        }

        [Test]
        public void Lightning_StrikingALiveSheetAgainAndAgain_RenewsItWithoutWalkingItEveryTime()
        {
            // 21.18 device gate: rain + chain lightning made every hit walk the whole electrified sheet, the fronts
            // re-queued each other's cells, and phones spent 20–45 ms per frame and grew a 2 GB heap.
            ElementalSystem system = NewSystem();
            for (int gx = 0; gx < 6; gx++)
            for (int gz = 0; gz < 6; gz++)
                system.Surfaces.Create(SurfaceType.Water, X(gx * 2f, gz * 2f), 1.5f, 60f, ElementOwner.Hero);
            int cells = system.Surfaces.ActiveCount;
            Assert.Greater(cells, 400, "One big connected sheet");
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Water));

            var random = new System.Random(2118);
            const float frame = 1f / 60f;
            const int strikesPerFrame = 10;
            int frames = Mathf.RoundToInt(4f / frame);
            int maxQueued = 0;
            int reactionsOnceLive = -1;
            for (int f = 0; f < frames; f++)
            {
                // Strikes landing on still plain water start their own fronts; once the sheet is live nothing is new.
                if (f == 60) reactionsOnceLive = system.GetReactionCount(ReactionId.Electrify);
                for (int s = 0; s < strikesPerFrame; s++)
                {
                    var at = X((float)random.NextDouble() * 10f, (float)random.NextDouble() * 10f);
                    system.Surfaces.Touch(Element.Lightning, at, 0.6f, ElementOwner.Hero);
                }
                system.TickEnvironment(frame);
                maxQueued = Mathf.Max(maxQueued, system.Surfaces.QueuedSteps);
            }

            int strikes = frames * strikesPerFrame;
            Assert.IsFalse(system.Surfaces.HasAny(SurfaceType.Water), "Lightning keeps the whole sheet under current");
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.ElectrifiedWater));
            // The first front and a renewal walk roughly every electrifyDuration × electrifyRenewBelow seconds, plus the
            // few cells each strike touches. Without the rule this was millions of steps.
            Assert.Less(system.Surfaces.StepsProcessed, cells * 8L + strikes * 8L,
                $"{system.Surfaces.StepsProcessed} steps for {cells} cells and {strikes} strikes");
            Assert.Less(maxQueued, cells * 4, "The queue stays the size of the sheet");
            Assert.AreEqual(reactionsOnceLive, system.GetReactionCount(ReactionId.Electrify),
                "Renewing the current is not a new reaction");
        }

        [Test]
        public void Explosion_RunsThroughTheWholeConnectedPoison_WithoutADepthLimit_AsOneFront()
        {
            ElementalSystem system = NewSystem();
            // Nine overlapping discs: one connected puddle, longer than the old chain limit of six.
            for (int i = 0; i < 9; i++) system.Surfaces.Create(SurfaceType.Poison, X(i * 1.8f), 1f, 30f, ElementOwner.Hero);
            system.Surfaces.Create(SurfaceType.Poison, X(40f), 1f, 30f, ElementOwner.Hero);
            Assert.AreEqual(2, system.Surfaces.CountOf(SurfaceType.Poison));

            system.Surfaces.Touch(Element.Fire, X(0f), 0.5f, ElementOwner.Hero);
            system.TickEnvironment(0.02f);
            Assert.AreEqual(1, system.Surfaces.ExplosionsTotal, "One front per touch, however many cells it runs through");
            Assert.Greater(system.Surfaces.QueuedSteps, 0, "The front moves on over the next frames");

            Advance(system, 3f);
            Assert.AreEqual(1, system.Surfaces.ExplosionsTotal);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Poison), "Only the poison that does not touch stays");
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Fire), "The whole puddle is fire now");
            Assert.AreEqual(0, system.Surfaces.QueuedSteps);
            Assert.AreEqual(0, system.Surfaces.ActiveFronts);
        }

        [Test]
        public void Wildfire_SpreadsThroughTouchingTar_BurningAsWildfire_WithoutCompounding()
        {
            var bus = new GameEventBus();
            ElementalSystem system = NewSystem(bus: bus);
            system.Surfaces.Create(SurfaceType.Tar, X(0f), 1f, 10f, ElementOwner.Hero);
            system.Surfaces.Create(SurfaceType.Tar, X(1.8f), 1f, 10f, ElementOwner.Hero);
            system.Surfaces.Create(SurfaceType.Tar, X(3.6f), 1f, 10f, ElementOwner.Hero);
            system.Surfaces.Create(SurfaceType.Tar, X(12f), 1f, 10f, ElementOwner.Hero);

            system.Surfaces.Touch(Element.Fire, X(0f), 0.5f, ElementOwner.Hero);
            Assert.AreEqual(SurfaceType.Tar, SurfaceAt(system, X(0f)).Type, "A touch only starts the front");
            system.TickEnvironment(0.02f);
            SurfaceInfo first = SurfaceAt(system, X(0f));
            Assert.AreEqual(SurfaceType.Fire, first.Type);
            Assert.IsTrue(WildfireAt(system, X(0f)), "Burning tar is Wildfire fire");

            Advance(system, 2f);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Fire), "The touching tar burns as one puddle");
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Tar), "Tar that does not touch stays");
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Wildfire), "One front, one reaction");
            Assert.IsTrue(WildfireAt(system, X(3.6f)), "Every cell of the front burns as Wildfire");

            // An enemy in it burns at the table's fire times the one Wildfire multiplier (x3), not x2.5 on top.
            EnemyBase burning = SpawnEnemy(1000, bus, X(3.6f), system);
            burning.Tick(0.01f);
            Assert.IsTrue(burning.ElementStateSnapshot.BurnFromWildfire);
            Assert.AreEqual(power.burningPerSecond, burning.ElementStateSnapshot.BurningBaseDps, 1e-4f);

            system.Surfaces.Create(SurfaceType.Fire, X(30f), 1f, 10f, ElementOwner.Hero);
            Assert.IsFalse(WildfireAt(system, X(30f)), "Plain fire is not Wildfire");
        }

        // ---------------------------------------------------------------- merging and limits

        [Test]
        public void Merging_TouchingCellsOfOneKindAreOnePuddle_AndRainOnAPuddleDoesNotGrowIt()
        {
            ElementalSystem system = NewSystem();
            system.Surfaces.Create(SurfaceType.Water, X(0f), 2f, 10f, ElementOwner.Hero);
            system.Surfaces.Create(SurfaceType.Water, X(1f), 2f, 12f, ElementOwner.Hero);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Water), "Overlapping water is one puddle");
            float area = system.Surfaces.AreaOf(SurfaceType.Water);
            Assert.AreEqual(14.4f, area, 2.5f, "The area of the union of the two discs");

            system.Surfaces.Create(SurfaceType.Water, X(0.5f), 1.5f, 5f, ElementOwner.Hero);
            Assert.AreEqual(area, system.Surfaces.AreaOf(SurfaceType.Water), 1e-4f, "Rain on the same puddle does not grow it");

            system.Surfaces.Create(SurfaceType.Water, X(20f), 1f, 10f, ElementOwner.Hero);
            system.Surfaces.Create(SurfaceType.Water, X(21.8f), 1f, 10f, ElementOwner.Hero);
            system.Surfaces.Create(SurfaceType.Water, X(40f), 1f, 10f, ElementOwner.Hero);
            Assert.AreEqual(3, system.Surfaces.CountOf(SurfaceType.Water), "Touching discs merge, a far one stays apart");
        }

        [Test]
        public void CreateSeeded_TheSameSeedRepeatsOneBlot_AnotherSeedSpillsElsewhere()
        {
            // A rain cloud ticks in one place: with its own seed the ticks keep one uneven blot.
            SurfaceShape splat = SurfaceShape.Make(SurfaceShapeKind.Splat, 3, 4, 0.4f, 0.6f, 1.6f);
            ElementalSystem system = NewSystem();
            Assert.Greater(system.Surfaces.CreateSeeded(SurfaceType.Water, X(0f), 3f, in splat, 1234u, 10f,
                ElementOwner.Hero), 0);
            float once = system.Surfaces.ActiveArea;
            for (int i = 0; i < 8; i++)
            {
                system.Surfaces.CreateSeeded(SurfaceType.Water, X(0f), 3f, in splat, 1234u, 10f, ElementOwner.Hero);
            }
            Assert.AreEqual(once, system.Surfaces.ActiveArea, 1e-3f, "The same seed refreshes the same cells");

            for (uint seed = 1; seed <= 8; seed++)
            {
                system.Surfaces.CreateSeeded(SurfaceType.Water, X(0f), 3f, in splat, seed * 7777u, 10f, ElementOwner.Hero);
            }
            Assert.Greater(system.Surfaces.ActiveArea, once * 1.2f, "Other seeds spill other blots");
        }

        // ---------------------------------------------------------------- shapes growing with the ability

        /// <summary>Growth of a fire scatter: Lv 1, then the fireball's blast at Lv 6 / 10 / 20 with and without the area star.</summary>
        private static readonly float[] ScatterGrowths = { 1f, 1.05f, 1.2f, 4f / 3f, 1.6f, 2.4f, 2.88f, 3.4f, 4.08f };

        private const string FireballAsset = "Assets/_ScriptableObjects/Abilities/FireballData.asset";
        private const string DragonAsset = "Assets/_ScriptableObjects/Abilities/MiniDragonData.asset";
        private const string MageAsset = "Assets/_ScriptableObjects/Heroes/MageData.asset";

        [Test]
        public void FireScatters_GrowFromTheCentre_TheSpotWhereItHitNeverShrinks_AndSmallFiresLandRoundIt()
        {
            // Sprint 21.18, the author's rule: the fire where it hit grows with the level and small fires are added
            // round it; that spot is never smaller than at Lv 1. The same for every fire scatter.
            var fireball = UnityEditor.AssetDatabase.LoadAssetAtPath<ProjectB.Abilities.FireballAbilityData>(FireballAsset);
            var dragon = UnityEditor.AssetDatabase.LoadAssetAtPath<ProjectB.Abilities.MiniDragonAbilityData>(DragonAsset);
            var mage = UnityEditor.AssetDatabase.LoadAssetAtPath<HeroData>(MageAsset);
            Assert.IsNotNull(fireball, FireballAsset);
            Assert.IsNotNull(dragon, DragonAsset);
            Assert.IsNotNull(mage, MageAsset);

            AssertGrowsFromCentre("Fireball", fireball.firePuddleShape, fireball.firePuddleRadius);
            AssertGrowsFromCentre("Dragon", dragon.burnPuddleShape, dragon.burnPuddleRadius);
            AssertGrowsFromCentre("Meteor", mage.meteorFirePuddleShape, mage.meteorFirePuddleRadius);
        }

        private void AssertGrowsFromCentre(string name, SurfaceShape shape, float levelOneRadius)
        {
            Assert.IsTrue(shape.GrowsFromCore, $"{name}: a scatter growing from its centre");
            const int seeds = 24;
            var discs = new Vector3[SurfaceShapes.MaxPieces];
            var levelOne = new Vector3[seeds, SurfaceShapes.MaxPieces];
            var levelOneCount = new int[seeds];
            var levelOneSpot = new float[seeds];
            float levelOneMean = 0f, lastCentre = 0f;
            ElementalSystem system = NewSystem();
            Vector3 at = X(0.13f, 0.13f);

            for (int gi = 0; gi < ScatterGrowths.Length; gi++)
            {
                float g = ScatterGrowths[gi];
                SurfaceShape grown = shape.GrownFor(levelOneRadius * g, g, out float reach);
                float scale = Mathf.Pow(g, shape.coreGrowth);
                float spotSum = 0f;
                int mostPieces = 0;
                for (int s = 0; s < seeds; s++)
                {
                    uint seed = (uint)(s + 1) * 2654435761u;
                    uint rng = seed;
                    int count = SurfaceShapes.Build(in grown, Vector2.zero, reach, ref rng, discs);
                    mostPieces = Mathf.Max(mostPieces, count);
                    if (gi == 0)
                    {
                        levelOneCount[s] = count;
                        for (int i = 0; i < count; i++) levelOne[s, i] = discs[i];
                    }
                    else
                    {
                        Assert.GreaterOrEqual(count, levelOneCount[s], $"{name} x{g}: pieces are added, never taken away");
                        for (int i = 0; i < levelOneCount[s]; i++)
                        {
                            // The spot where it hit is the Lv 1 spot of the same seed, scaled up.
                            Assert.AreEqual(levelOne[s, i].x * scale, discs[i].x, 1e-3f, $"{name} x{g}: piece {i} x");
                            Assert.AreEqual(levelOne[s, i].y * scale, discs[i].y, 1e-3f, $"{name} x{g}: piece {i} z");
                            Assert.AreEqual(levelOne[s, i].z * scale, discs[i].z, 1e-3f, $"{name} x{g}: piece {i} radius");
                        }
                        float edge = 0f; // where the spot's pieces end
                        for (int i = 0; i < levelOneCount[s]; i++)
                            edge = Mathf.Max(edge, new Vector2(discs[i].x, discs[i].y).magnitude + discs[i].z);
                        for (int i = levelOneCount[s]; i < count; i++)
                        {
                            Assert.Less(discs[i].z, discs[0].z, $"{name} x{g}: the added fires are smaller than the centre");
                            Assert.GreaterOrEqual(new Vector2(discs[i].x, discs[i].y).magnitude,
                                Mathf.Min(edge, reach - discs[i].z) - 1e-3f, $"{name} x{g}: the added fires land round the spot");
                        }
                    }

                    system.Surfaces.Clear();
                    Assert.Greater(system.Surfaces.CreateSeeded(SurfaceType.Fire, at, reach, in grown, seed, 10f,
                        ElementOwner.Hero), 0);
                    float spot = ConnectedArea(system, at, SurfaceType.Fire);
                    if (gi == 0)
                    {
                        levelOneSpot[s] = spot;
                        Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Fire), $"{name}: the Lv 1 fires merge into one spot");
                    }
                    else
                    {
                        Assert.GreaterOrEqual(spot, levelOneSpot[s] - 1e-3f, $"{name} x{g} seed {s}: the spot where it hit shrank");
                    }
                    spotSum += spot;
                }

                Assert.GreaterOrEqual(discs[0].z, lastCentre - 1e-4f, $"{name} x{g}: the centre fire does not shrink");
                lastCentre = discs[0].z;
                float mean = spotSum / seeds;
                if (gi == 0) levelOneMean = mean;
                if (g >= 2.4f)
                {
                    Assert.Greater(mean, levelOneMean * 1.3f, $"{name} x{g}: the spot where it hit grows");
                    Assert.Greater(mostPieces, shape.pieces.y, $"{name} x{g}: small fires are added round it");
                }
            }
        }

        [Test]
        public void CoreGrowth_IsTheSameForTheSameSeed_AndOtherShapesKeepSpreading()
        {
            var fireball = UnityEditor.AssetDatabase.LoadAssetAtPath<ProjectB.Abilities.FireballAbilityData>(FireballAsset);
            SurfaceShape grown = fireball.firePuddleShape.GrownFor(fireball.firePuddleRadius * 2.88f, 2.88f, out float reach);
            var a = new Vector3[SurfaceShapes.MaxPieces];
            var b = new Vector3[SurfaceShapes.MaxPieces];
            uint rngA = 4242u, rngB = 4242u;
            int countA = SurfaceShapes.Build(in grown, Vector2.zero, reach, ref rngA, a);
            int countB = SurfaceShapes.Build(in grown, Vector2.zero, reach, ref rngB, b);
            Assert.AreEqual(countA, countB);
            Assert.AreEqual(rngA, rngB);
            for (int i = 0; i < countA; i++) Assert.AreEqual(a[i], b[i], $"Piece {i}: one seed, one spill");

            // The other spills keep the 21.18 growth: more pieces over a wider reach (Glacial Shatter is a scatter too).
            var glacial = UnityEditor.AssetDatabase.LoadAssetAtPath<ProjectB.Abilities.GlacialShatterAbilityData>(
                "Assets/_ScriptableObjects/Abilities/GlacialShatterData.asset");
            Assert.AreEqual(SurfaceGrowthMode.Spread, glacial.iceShape.growthMode);
            SurfaceShape ice = glacial.iceShape.GrownFor(6f, 2f, out float iceReach);
            Assert.AreEqual(0f, ice.coreShare);
            Assert.AreEqual(0, ice.smallPieces.y);
            Assert.AreEqual(3f * 2f, iceReach, 1e-4f, "reachGrowth 1: the whole radius of the ability");

            // A spill growing from its centre allocates nothing once the system is warm.
            ElementalSystem system = NewSystem();
            void Spill(int i)
            {
                float g = ScatterGrowths[i % ScatterGrowths.Length];
                SurfaceShape shape = fireball.firePuddleShape.GrownFor(fireball.firePuddleRadius * g, g, out float r);
                system.Surfaces.Create(SurfaceType.Fire, X(i % 8 * 9f, i / 8 % 8 * 9f), r, in shape, 0.3f, ElementOwner.Hero);
                system.TickEnvironment(0.05f);
            }
            for (int i = 0; i < 200; i++) Spill(i);
            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 200; i < 400; i++) Spill(i);
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, "Growing and spilling a scatter must not allocate");
        }

        // ---------------------------------------------------------------- ring shapes (22.4f)

        [Test]
        public void RingShapes_LeaveTheirMiddleBare_ForEveryKindOfPiece()
        {
            // 22.4f: a shape with an inner radius lays its pieces in the ring outside it and paints no cell inside it,
            // whatever kind of pieces it has (Glacial Shatter: no ice under the hero).
            const float inner = 1.5f;
            const float radius = 3.5f;
            var fireball = UnityEditor.AssetDatabase.LoadAssetAtPath<ProjectB.Abilities.FireballAbilityData>(FireballAsset);
            SurfaceShape[] shapes =
            {
                SurfaceShape.Blob,
                SurfaceShape.Make(SurfaceShapeKind.Scatter, 4, 6, 0.32f, 0.5f, countGrowth: 0.7f, sizeGrowth: 0.3f),
                SurfaceShape.Make(SurfaceShapeKind.Splat, 3, 4, 0.4f, 0.6f, 1.6f),
                SurfaceShape.Make(SurfaceShapeKind.Splash, 3, 5, 0.35f, 0.8f),
                fireball.firePuddleShape.GrownFor(fireball.firePuddleRadius * 2.4f, 2.4f, out _)
            };
            var discs = new Vector3[SurfaceShapes.MaxPieces];
            ElementalSystem system = NewSystem();
            int n = Mathf.CeilToInt(radius * 2f) + 2;

            for (int k = 0; k < shapes.Length; k++)
            {
                SurfaceShape shape = shapes[k];
                shape.innerRadius = inner;
                for (int s = 0; s < 16; s++)
                {
                    uint seed = (uint)(s + 1) * 2654435761u;
                    uint rng = seed;
                    int count = SurfaceShapes.Build(in shape, Vector2.zero, radius, ref rng, discs);
                    Assert.Greater(count, 0, $"{shape.kind} seed {s}");
                    if (shape.kind != SurfaceShapeKind.Blob) // a blob stays one disc; the painting cuts its middle
                    {
                        for (int i = 0; i < count; i++)
                        {
                            float d = new Vector2(discs[i].x, discs[i].y).magnitude;
                            Assert.GreaterOrEqual(d - discs[i].z, inner - 1e-3f, $"{shape.kind} seed {s}: piece {i} reaches into the middle");
                            Assert.LessOrEqual(d + discs[i].z, radius + 1e-3f, $"{shape.kind} seed {s}: piece {i} leaves the radius");
                        }
                    }

                    system.Surfaces.Clear();
                    Assert.Greater(system.Surfaces.CreateSeeded(SurfaceType.Ice, Vector3.zero, radius, in shape, seed, 10f,
                        ElementOwner.Hero), 0, $"{shape.kind} seed {s}: something was placed");
                    int ring = 0;
                    for (int ix = -n; ix <= n; ix++)
                    for (int iz = -n; iz <= n; iz++)
                    {
                        Vector3 p = X(ix * 0.5f + 0.25f, iz * 0.5f + 0.25f); // cell centres
                        if (!system.Surfaces.HasSurfaceAt(p, SurfaceType.Ice)) continue;
                        Assert.GreaterOrEqual(new Vector2(p.x, p.z).magnitude, inner,
                            $"{shape.kind} seed {s}: a cell at {p} inside the bare middle");
                        ring++;
                    }
                    Assert.Greater(ring, 4, $"{shape.kind} seed {s}: the ring is painted");
                }
            }

            // No room for a ring: nothing is placed.
            SurfaceShape tight = SurfaceShape.Make(SurfaceShapeKind.Scatter, 3, 4, 0.3f, 0.5f);
            tight.innerRadius = 2f;
            system.Surfaces.Clear();
            Assert.AreEqual(0, system.Surfaces.Create(SurfaceType.Ice, Vector3.zero, 1.8f, in tight, 10f, ElementOwner.Hero));
        }

        /// <summary>Area of the puddle of <paramref name="type"/> connected to the cell of <paramref name="at"/>, m² (8 neighbours, 0.5 m cells).</summary>
        private static float ConnectedArea(ElementalSystem system, Vector3 at, SurfaceType type)
        {
            if (!system.Surfaces.HasSurfaceAt(at, type)) return 0f;
            const float cell = 0.5f;
            var seen = new HashSet<Vector2Int> { Vector2Int.zero };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(Vector2Int.zero);
            int cells = 0;
            while (queue.Count > 0)
            {
                Vector2Int c = queue.Dequeue();
                cells++;
                for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    var next = new Vector2Int(c.x + dx, c.y + dz);
                    if (seen.Contains(next) || !system.Surfaces.HasSurfaceAt(at + new Vector3(next.x * cell, 0f, next.y * cell), type))
                        continue;
                    seen.Add(next);
                    queue.Enqueue(next);
                }
            }
            return cells * cell * cell;
        }

        [Test]
        public void NoPuddleLimit_HundredsOfPuddlesStay()
        {
            ElementalSystem system = NewSystem();
            system.Surfaces.Create(SurfaceType.Ice, X(-100f), 1f, 100f, ElementOwner.Enemy);
            for (int i = 0; i < 120; i++)
            {
                system.Surfaces.Create(SurfaceType.Water, new Vector3(i % 12 * 6f, 0f, i / 12 * 6f), 1f, 100f,
                    ElementOwner.Hero);
            }
            system.TickEnvironment(0.01f);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Ice, ElementOwner.Enemy));
            Assert.AreEqual(120, system.Surfaces.CountOf(SurfaceType.Water, ElementOwner.Hero));
        }

        [Test]
        public void Clouds_LightningElectrifiesSteam_ItRevertsLater_AndTheOldestCloudGoesOverTheLimit()
        {
            ElementalSystem system = NewSystem();
            system.Clouds.Create(CloudType.Steam, X(0f), 2f, 10f, ElementOwner.Hero);
            system.Surfaces.Touch(Element.Lightning, X(1f), 0.5f, ElementOwner.Enemy);
            Assert.AreEqual(1, system.Clouds.CountOf(CloudType.ElectrifiedSteam));
            Assert.AreEqual(1, system.GetReactionCount(ReactionId.Electrify));
            Advance(system, rc.electrifyDuration + 0.1f);
            Assert.AreEqual(1, system.Clouds.CountOf(CloudType.Steam));

            for (int i = 1; i <= rc.maxClouds; i++) system.Clouds.Create(CloudType.Steam, X(i * 10f), 2f, 10f, ElementOwner.Hero);
            Assert.AreEqual(rc.maxClouds, system.Clouds.ActiveCount);
        }

        [Test]
        public void GridQuery_FindsSurfacesAcrossCells_AndNewestElementWins()
        {
            ElementalSystem system = NewSystem();
            system.Surfaces.Create(SurfaceType.Tar, new Vector3(3.9f, 0f, 3.9f), 6f, 10f, ElementOwner.Hero);
            var buffer = new EnvironmentContact[4];
            Assert.AreEqual(1, system.Surfaces.Query(new Vector3(-1.5f, 0f, 3.9f), buffer, 0));
            Assert.AreEqual(1, system.Surfaces.Query(new Vector3(9.5f, 0f, 3.9f), buffer, 0));
            Assert.AreEqual(1, system.Surfaces.Query(new Vector3(3.9f, 0f, -1.9f), buffer, 0));
            Assert.AreEqual(0, system.Surfaces.Query(new Vector3(9f, 0f, 9f), buffer, 0), "Inside a covered cell, outside the disc");
            Assert.AreEqual(0, system.Surfaces.Query(new Vector3(30f, 0f, 3.9f), buffer, 0));
            Assert.AreEqual(SurfaceType.Tar, buffer[0].Surface);

            system.TickEnvironment(0.1f);
            system.Surfaces.Create(SurfaceType.Water, new Vector3(5f, 0f, 5f), 1.5f, 10f, ElementOwner.Hero);
            Assert.IsTrue(system.Surfaces.TryGetElementAt(new Vector3(5f, 0f, 5f), out Element element, out _));
            Assert.AreEqual(Element.Water, element, "The newest surface lends its element");

            system.Surfaces.Create(SurfaceType.Water, new Vector3(268f, 0f, -268f), 3f, 10f, ElementOwner.Hero);
            Assert.AreEqual(1, system.Surfaces.Query(new Vector3(270f, 0f, -270f), buffer, 0), "The arena edge");
        }

        // ---------------------------------------------------------------- hero side

        [TestCase(true)]
        [TestCase(false)]
        public void HeroSurfacesAndHeroExplosions_HurtTheHero_UnlessSwitchedOff(bool ownSurfacesHurtHero)
        {
            // 22.4e: a puddle does not care whose it is, as in DOS2; ownSurfacesHurtHero brings back the old rule.
            rc.ownSurfacesHurtHero = ownSurfacesHurtHero;
            var (hero, movement, bus) = CreateHero();
            var damage = new List<HeroDamagedEvent>();
            bus.Subscribe<HeroDamagedEvent>(damage.Add);
            ElementalSystem system = NewSystem(bus: bus, hero: hero);
            var heroCfg = Track(ScriptableObject.CreateInstance<HeroStatusConfig>());
            var status = new HeroElementStatus(system, hero, movement, null, heroCfg, null);
            status.Tick(0.01f); // the first look-up: nothing under the hero, the next one is 0.15 s away

            system.Surfaces.Create(SurfaceType.Fire, X(0f), 2f, 10f, ElementOwner.Hero, "fireball");
            status.Tick(0.01f);
            Assert.AreEqual(ownSurfacesHurtHero, status.Flags.HasFlag(StatusFlags.Burning),
                "A new own puddle under the hero asks for a look-up at once (RequestPoll)");

            system.Surfaces.Create(SurfaceType.Poison, X(1.5f), 1.5f, 10f, ElementOwner.Hero); // right next to the hero
            for (int i = 0; i < 40; i++)
            {
                system.TickEnvironment(0.05f);
                status.Tick(0.05f);
            }

            Assert.AreEqual(1, system.Surfaces.ExplosionsTotal, "Poison next to the hero's fire exploded");
            int explosion = 0;
            for (int i = 0; i < damage.Count; i++)
            {
                if (damage[i].SourceId == HeroElementStatus.ExplosionSelfSourceId) explosion += damage[i].Damage;
            }
            if (ownSurfacesHurtHero)
            {
                Assert.Less(hero.CurrentHp, 200, "Own fire burns the hero");
                Assert.AreEqual(status.ExplosionDamage, explosion, "Own Explosion once per front");
            }
            else
            {
                Assert.AreEqual(200, hero.CurrentHp, "Switched off: own surfaces and own explosions never hurt the hero");
                Assert.AreEqual(StatusFlags.None, status.Flags);
            }
        }

        [Test]
        public void EnemySurfacesAndExplosions_ActOnEnemies_ByTheEnemyTable_OutOfTheHerosBreakdown()
        {
            var bus = new GameEventBus();
            var stats = new RunStatistics();
            var scaling = new EnemyScaling(new RunScheduleProvider(), new RunClock());
            scaling.PinSeconds(900f);
            ElementalSystem system = NewSystem(bus: bus, stats: stats, scaling: scaling);
            float factor = system.Power.Factor(ElementOwner.Enemy);
            Assert.AreEqual(2.2f, factor, 0.01f, "Enemy damage at 15:00");
            Assert.IsTrue(system.EnemySurfacesHurtEnemies, "On by default (22.4e)");

            EnemyBase burning = SpawnEnemy(1000, bus, X(0f), system);
            system.Surfaces.Create(SurfaceType.Fire, X(0f), 1.5f, 10f, ElementOwner.Enemy, "DemonLord_FireCharge");
            burning.Tick(0.01f);
            Assert.IsTrue(burning.HasStatus(StatusFlags.Burning), "Enemy fire sets enemies alight");
            Assert.AreEqual(power.burningPerSecond * factor, burning.ElementStateSnapshot.BurningBaseDps, 1e-3f,
                "The enemy side of the table, not the hero's");
            Assert.IsTrue(burning.ElementStateSnapshot.BurningFromEnemy);
            Advance(system, 2f, burning);
            Assert.Less(burning.CurrentHp, 1000, "and it burns");

            EnemyBase tarred = SpawnEnemy(1000, bus, X(10f), system);
            system.Surfaces.Create(SurfaceType.Tar, X(10f), 1.5f, 10f, ElementOwner.Enemy, "OilSlimeData");
            tarred.Tick(0.01f);
            Assert.IsTrue(tarred.HasStatus(StatusFlags.Tarred), "Oil of an oil slime slows enemies too");

            EnemyBase shocked = SpawnEnemy(1000, bus, X(20f), system);
            system.Surfaces.Create(SurfaceType.ElectrifiedWater, X(20f), 1.5f, 10f, ElementOwner.Enemy);
            shocked.Tick(0.01f);
            Assert.IsTrue(shocked.HasStatus(StatusFlags.Stunned), "Enemy current stuns enemies");
            Assert.AreEqual(1000 - system.Power.CurrentPerTick(ElementOwner.Enemy), shocked.CurrentHp);

            EnemyBase blasted = SpawnEnemy(1000, bus, X(30f), system);
            Physics.SyncTransforms();
            system.Surfaces.Create(SurfaceType.Poison, X(30f), 1.5f, 10f, ElementOwner.Enemy);
            system.Surfaces.Touch(Element.Fire, X(30f), 0.5f, ElementOwner.Enemy);
            system.TickEnvironment(0.02f);
            Assert.AreEqual(1, system.Surfaces.ExplosionsTotal);
            Assert.AreEqual(1000 - system.Power.ExplosionDamage(ElementOwner.Enemy), blasted.CurrentHp,
                "An enemy Explosion hits enemies by the enemy table");

            Assert.AreEqual(0, stats.GetDamageBySource(StatusDamageIds.Burning), "Not the hero's damage");
            Assert.AreEqual(0, stats.GetDamageBySource(StatusDamageIds.Poisoned));
            Assert.AreEqual(0, stats.GetDamageBySource(ReactionIds.DamageSourceId(ReactionId.Electrify)));
            Assert.AreEqual(0, stats.GetDamageBySource(ReactionIds.DamageSourceId(ReactionId.Explosion)));
        }

        [Test]
        public void EnemySurfaces_LeaveTheHeroToHisStatuses_AndHeroFireMeltsEnemyIceIntoHeroWater()
        {
            var (hero, movement, bus) = CreateHero();
            ElementalSystem system = NewSystem(bus: bus, hero: hero);

            // Since 22.4c the surface system no longer hurts or slows the hero itself: HeroElementStatus does
            // (HeroElementStatusTests). Without it an enemy surface under the hero does nothing to him.
            system.Surfaces.Create(SurfaceType.Poison, X(0f), 2f, 10f, ElementOwner.Enemy, "enemy_poison_test");
            system.Surfaces.Create(SurfaceType.Ice, X(4f), 2f, 5f, ElementOwner.Enemy);
            Advance(system, 1f);
            Assert.AreEqual(200, hero.CurrentHp);
            Assert.IsFalse(movement.IsSlowed);

            system.Surfaces.Touch(Element.Fire, X(4f), 2.5f, ElementOwner.Hero);
            Assert.AreEqual(1, system.Surfaces.CountOf(SurfaceType.Water, ElementOwner.Hero), "Hero fire melts enemy ice into hero water");
        }

        // ---------------------------------------------------------------- enemies standing in surfaces

        [Test]
        public void Enemies_TakeTheStatusOfHeroSurfaces_OnEntryAndEveryHalfSecond_AndIgnoreEnemySurfacesWhenSwitchedOff()
        {
            var bus = new GameEventBus();
            ElementalSystem system = NewSystem(bus: bus);
            EnemyBase poisoned = SpawnEnemy(1000, bus, X(0f), system);
            system.Surfaces.Create(SurfaceType.Poison, X(0f), 2f, 10f, ElementOwner.Hero);

            poisoned.Tick(0.01f);
            Assert.IsTrue(poisoned.HasStatus(StatusFlags.Poisoned), "Stepping in applies at once");
            Assert.AreEqual(1000, poisoned.CurrentHp, "A surface tick is not a hit");
            Assert.AreEqual(power.poisonedPerSecond, poisoned.ElementStateSnapshot.PoisonedDps, 1e-3f,
                "The table's poison at hero level 1, not the puddle's maker");

            system.TickEnvironment(0.3f);
            poisoned.Tick(0.3f);
            Assert.AreEqual(cfg.poisonedDuration - 0.3f, poisoned.ElementStateSnapshot.PoisonedTime, 1e-3f);
            system.TickEnvironment(0.3f);
            poisoned.Tick(0.3f);
            Assert.AreEqual(cfg.poisonedDuration, poisoned.ElementStateSnapshot.PoisonedTime, 1e-3f, "Refreshed every surfaceTickInterval");
            Assert.Less(poisoned.CurrentHp, 1000);

            EnemyBase frozen = SpawnEnemy(1000, bus, X(10f), system);
            system.Surfaces.Create(SurfaceType.Water, X(10f), 1.5f, 10f, ElementOwner.Hero);
            frozen.Tick(0.01f);
            Assert.IsTrue(frozen.HasStatus(StatusFlags.Wet));
            system.Surfaces.Touch(Element.Frost, X(10f), 0.5f, ElementOwner.Hero);
            system.TickEnvironment(0.02f);
            frozen.Tick(0.01f);
            Assert.IsTrue(frozen.IsFrozen, "The puddle froze under a wet enemy");

            EnemyBase shocked = SpawnEnemy(1000, bus, X(20f), system);
            system.Surfaces.Create(SurfaceType.Water, X(20f), 1.5f, 10f, ElementOwner.Hero);
            system.Surfaces.Touch(Element.Lightning, X(20f), 0.5f, ElementOwner.Hero);
            system.TickEnvironment(0.02f);
            shocked.Tick(0.01f);
            Assert.IsTrue(shocked.HasStatus(StatusFlags.Stunned), "Current on a wet enemy stuns");
            Assert.AreEqual(1000 - Mathf.RoundToInt(power.currentPerSecond * rc.surfaceTickInterval), shocked.CurrentHp,
                "The table's current per tick");

            EnemyBase steamed = SpawnEnemy(1000, bus, X(30f), system);
            system.Clouds.Create(CloudType.Steam, X(30f), 2f, 5f, ElementOwner.Hero);
            steamed.Tick(0.01f);
            Assert.IsTrue(steamed.HasStatus(StatusFlags.Wet));
            Assert.IsTrue(steamed.HasStatus(StatusFlags.Blinded));

            // 22.4e: enemy surfaces act on enemies by default; the switch brings back the old rule.
            system.EnemySurfacesHurtEnemies = false;
            EnemyBase untouched = SpawnEnemy(1000, bus, X(40f), system);
            system.Surfaces.Create(SurfaceType.Fire, X(40f), 1.5f, 10f, ElementOwner.Enemy);
            untouched.Tick(0.01f);
            Assert.AreEqual(StatusFlags.None, untouched.Statuses, "Switched off: enemy surfaces do not act on enemies");
        }

        [Test]
        public void IceUnderfoot_CanMakeAnEnemySlip_OncePerPatch()
        {
            rc.iceSlipChance = 1f;
            var bus = new GameEventBus();
            ElementalSystem system = NewSystem(bus: bus);
            EnemyBase enemy = SpawnEnemy(1000, bus, X(0f), system);
            system.Surfaces.Create(SurfaceType.Ice, X(0f), 2f, 10f, ElementOwner.Hero);

            enemy.Tick(0.01f);
            Assert.IsTrue(enemy.HasStatus(StatusFlags.Stunned), "Stepping onto ice slips");
            Advance(system, 1f, enemy);
            Assert.IsFalse(enemy.HasStatus(StatusFlags.Stunned), "No second slip on the same ice");
        }

        // ---------------------------------------------------------------- visuals and budget

        [Test]
        public void Surfaces_AreDrawnFromTheCellMap_AndCrossFadeWhenTheyTransform()
        {
            var visuals = Resources.Load<SurfaceVisualConfig>(SurfaceVisualConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(visuals, "Resources/SurfaceVisualConfig");
            var fx = new GroundFxSystem(Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH));
            disposables.Add(fx);
            ElementalSystem system = NewSystem(fx: fx, visuals: visuals);
            SurfaceVisuals look = system.SurfaceVisuals;
            Assert.IsNotNull(look, "A run with a look draws its puddles");
            look.SetFocus(null);

            system.Surfaces.Create(SurfaceType.Water, X(0f), 2f, 10f, ElementOwner.Hero);
            system.TickEnvironment(0.05f);
            Assert.AreEqual(system.Surfaces.ActiveCount, look.AliveCount, "The look shows the cells");
            Assert.AreEqual(1, look.CountAlive(SurfaceType.Water, ElementOwner.Hero));
            Assert.Greater(look.QuadsOf(SurfaceType.Water), 0);
            Assert.AreEqual(0, fx.ActiveCount, "Puddles are no GroundFX quads since 21.7g");

            system.Surfaces.Touch(Element.Lightning, X(0f), 0.5f, ElementOwner.Hero);
            Advance(system, 0.15f);
            Assert.AreEqual(1, look.CountAlive(SurfaceType.ElectrifiedWater, ElementOwner.Hero), "Transformed in place");
            Assert.Greater(look.QuadsOf(SurfaceType.ElectrifiedWater), 0);
            Assert.Greater(look.QuadsOf(SurfaceType.Water), 0, "The water look fades out under the current");
            Advance(system, visuals.restyleSeconds + 0.2f);
            Assert.AreEqual(0, look.QuadsOf(SurfaceType.Water), "The old look is gone after the cross-fade");

            system.Surfaces.Touch(Element.Fire, X(0f), 3f, ElementOwner.Hero);
            Assert.AreEqual(1, system.Clouds.CountOf(CloudType.ElectrifiedSteam));
            Assert.AreEqual(1, fx.ActiveCount, "The steam cloud still uses GroundFX");
            Assert.AreEqual(0, look.AliveCount, "The puddle boiled away");
            Advance(system, visuals.fadeSeconds + 0.1f);
            Assert.AreEqual(0, look.ActiveCount, "Nothing left to draw");

            system.Clouds.Clear();
            Assert.AreEqual(0, fx.ActiveCount);
        }

        [Test]
        public void Clouds_PuffSoftBillboards_AndOnlyElectrifiedSteamFlashesLightning()
        {
            UseCloudLook();
            UnityEngine.Random.InitState(2117);
            ElementalSystem system = NewSystem();
            CloudSystem clouds = system.Clouds;

            clouds.Create(CloudType.Steam, X(0f), 3f, 10f, ElementOwner.Hero);
            Advance(system, 1f);
            Assert.Greater(clouds.PuffCount, 0, "Steam puffs");
            Assert.AreEqual(0, clouds.BoltCount, "Plain steam has no lightning");
            Assert.AreEqual(0, clouds.SparkCount, "Plain steam has no sparks");

            clouds.Create(CloudType.ElectrifiedSteam, X(20f), 4f, 10f, ElementOwner.Hero);
            int maxBolts = 0;
            int maxSparks = 0;
            for (int i = 0; i < 40; i++)
            {
                system.TickEnvironment(0.05f);
                maxBolts = Mathf.Max(maxBolts, clouds.BoltCount);
                maxSparks = Mathf.Max(maxSparks, clouds.SparkCount);
            }
            Assert.Greater(maxBolts, 0, "Electrified steam flashes lightning");
            Assert.Greater(maxSparks, 0, "...and crackles with sparks");

            // 21.7g: camera-facing soft sprites, not voxel cubes, which read as square cells from the top-down camera.
            ParticleSystemRenderer puffs = CloudRenderer("Steam Puffs");
            Assert.AreEqual(ParticleSystemRenderMode.Billboard, puffs.renderMode);
            Assert.IsNotNull(puffs.sharedMaterial.mainTexture, "A soft puff sprite");
            Assert.AreEqual(ParticleSystemRenderMode.Billboard, CloudRenderer("Steam Lightning").renderMode);
        }

        [Test]
        public void SurfacesCloudsAndPolling_AllocateNothingAfterWarmup()
        {
            // The cloud look too: puffs, sparks and lightning are emitted while measured.
            UseCloudLook();
            var bus = new GameEventBus();
            int reactions = 0;
            bus.Subscribe<ReactionTriggeredEvent>(_ => reactions++);
            var fx = new GroundFxSystem(Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH));
            disposables.Add(fx);
            // With the look (21.7g): puddle quads, splashes, cross-fades, neighbours, particles and lights included.
            var lights = new EffectLightBuffer();
            ElementalSystem system = NewSystem(bus: bus, stats: new RunStatistics(), fx: fx,
                visuals: Resources.Load<SurfaceVisualConfig>(SurfaceVisualConfig.DEFAULT_RESOURCE_PATH), lights: lights);
            Assert.IsNotNull(system.SurfaceVisuals);
            var enemies = new EnemyBase[24];
            for (int i = 0; i < enemies.Length; i++) enemies[i] = SpawnEnemy(1_000_000, bus, X(i % 6 * 1.5f, i / 6 * 1.5f), system);
            Physics.SyncTransforms();

            void Frame(int frame)
            {
                switch (frame % 40)
                {
                    case 0: system.Surfaces.Create(SurfaceType.Water, X(1f, 1f), 2.5f, 3f, ElementOwner.Hero); break;
                    case 5: system.Surfaces.Touch(Element.Lightning, X(1f, 1f), 0.5f, ElementOwner.Hero); break;
                    case 10: system.Surfaces.Create(SurfaceType.Poison, X(5f, 3f), 2f, 3f, ElementOwner.Hero); break;
                    case 12: system.Surfaces.Create(SurfaceType.Tar, X(7f, 3f), 1.5f, 3f, ElementOwner.Hero); break;
                    case 15: system.Surfaces.Touch(Element.Fire, X(5f, 3f), 0.5f, ElementOwner.Hero); break;
                    case 20: system.Surfaces.Create(SurfaceType.Fire, X(1f, 1f), 2f, 2f, ElementOwner.Hero); break;
                    case 25: system.Surfaces.Touch(Element.Lightning, X(1f, 1f), 1f, ElementOwner.Hero); break;
                    case 30: system.Surfaces.Create(SurfaceType.Ice, X(3f, 4f), 2f, 2f, ElementOwner.Enemy); break;
                }
                system.TickEnvironment(0.05f);
                fx.Tick(0.05f);
                for (int i = 0; i < enemies.Length; i++) enemies[i].Tick(0.05f);
            }

            for (int frame = 0; frame < 120; frame++) Frame(frame);
            Assert.Greater(reactions, 0, "The warmup must reach the reaction paths");
            int warm = reactions;

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int frame = 120; frame < 360; frame++) Frame(frame);
            int allocations = GcAllocs.End();

            Assert.Greater(reactions, warm, "Reactions keep happening while measured");
            Assert.Greater(system.Surfaces.ExplosionsTotal, 0);
            Assert.Greater(system.SurfaceVisuals.ActiveCount, 0, "Puddles were drawn while measured");
            Assert.Greater(system.Clouds.PuffCount, 0, "Steam puffs were emitted while measured");
            Assert.AreEqual(0, allocations, "Surfaces, clouds, chains and enemy polling must not allocate");
        }

        // ---------------------------------------------------------------- plumbing

        private static Vector3 X(float x, float z = 0f) => new Vector3(x, 0f, z);

        /// <summary>The cloud materials of the tuned asset on the test's field-default config.</summary>
        private void UseCloudLook()
        {
            var look = Resources.Load<ReactionConfig>(ReactionConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(look, "Resources/ReactionConfig");
            Assert.IsNotNull(look.cloudParticleMaterial, "Steam puff material");
            Assert.IsNotNull(look.cloudBoltMaterial, "Lightning material");
            rc.cloudParticleMaterial = look.cloudParticleMaterial;
            rc.cloudSparkMaterial = look.cloudSparkMaterial;
            rc.cloudBoltMaterial = look.cloudBoltMaterial;
            rc.cloudBoltSheetFrames = look.cloudBoltSheetFrames;
        }

        private static ParticleSystemRenderer CloudRenderer(string name)
        {
            // The cloud particles are scene objects (DontSave); prefab assets have no valid scene.
            foreach (ParticleSystemRenderer r in Resources.FindObjectsOfTypeAll<ParticleSystemRenderer>())
            {
                Transform parent = r.transform.parent;
                if (r.gameObject.scene.IsValid() && r.name == name && parent != null && parent.name == "Steam Cloud Particles")
                    return r;
            }
            Assert.Fail($"No cloud particle system '{name}'");
            return null;
        }

        private ElementalSystem NewSystem(GameEventBus bus = null, RunStatistics stats = null, HeroHealth hero = null,
            GroundFxSystem fx = null, SurfaceVisualConfig visuals = null, EffectLightBuffer lights = null,
            EnemyScaling scaling = null)
        {
            var system = new ElementalSystem(cfg, rc, bus, stats, null, fx, hero, visuals, lights,
                new ElementPower(power, rc, null, null, scaling));
            disposables.Insert(0, system);
            return system;
        }

        private static void Advance(ElementalSystem system, float seconds, EnemyBase enemy = null)
        {
            const float step = 0.05f;
            for (float t = 0f; t < seconds - 0.0001f; t += step)
            {
                system.TickEnvironment(step);
                if (enemy != null) enemy.Tick(step);
            }
        }

        private static bool WildfireAt(ElementalSystem system, Vector3 point)
        {
            var buffer = new EnvironmentContact[4];
            int count = system.Surfaces.Query(point, buffer, 0);
            for (int i = 0; i < count; i++)
            {
                if (buffer[i].Surface == SurfaceType.Fire) return buffer[i].Wildfire;
            }
            Assert.Fail($"No fire at {point}");
            return false;
        }

        private static SurfaceInfo SurfaceAt(ElementalSystem system, Vector3 center)
        {
            if (system.Surfaces.TryGetSurfaceAt(center, out SurfaceInfo info)) return info;
            Assert.Fail($"No surface at {center}");
            return default;
        }

        private EnemyBase SpawnEnemy(int hp, GameEventBus bus, Vector3 position, ElementalSystem system = null)
        {
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = hp;
            data.speed = 3f;
            data.contactDamage = 5;
            var go = Track(new GameObject("SurfaceEnemy"));
            go.layer = 8;
            go.transform.position = position;
            go.AddComponent<BoxCollider>();
            var enemy = go.AddComponent<EnemyBase>();
            enemy.Initialize(data, null, null, bus, 1f);
            if (system != null) enemy.SetElementalSystem(system);
            return enemy;
        }

        private (HeroHealth hero, HeroMovement movement, GameEventBus bus) CreateHero()
        {
            var bus = new GameEventBus();
            var stats = new HeroRuntimeStats();
            var heroData = Track(ScriptableObject.CreateInstance<HeroData>());
            heroData.maxHp = 200;
            heroData.moveSpeed = 6f;
            heroData.passiveValue = 0f; // the default passive is +100% max HP

            var go = Track(new GameObject("SurfaceHero"));
            var health = go.AddComponent<HeroHealth>();
            var movement = go.AddComponent<HeroMovement>();
            SetPrivateField(health, "heroData", heroData);
            var rules = Track(ScriptableObject.CreateInstance<RunRulesConfig>());
            rules.postHitInvulnerabilityDuration = 0f;
            health.SetRunRulesConfig(rules);
            health.Construct(stats, bus, null);
            typeof(HeroHealth).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(health, null);

            SetPrivateField(movement, "heroData", heroData);
            movement.Construct(null, stats, null);
            typeof(HeroMovement).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(movement, null);
            return (health, movement, bus);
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

using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Elements;
using ProjectB.Meta;
using ProjectB.UI;
using ProjectB.Visuals;

namespace ProjectB.Tests.EditMode
{
    /// <summary>Sprint 19.1b / 19.3: aggregation, display model, TMP-free renderer, modes and zero-GC damage-number flow.</summary>
    public class DamageNumberTests
    {
        private readonly List<UnityEngine.Object> tracked = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = tracked.Count - 1; i >= 0; i--)
            {
                if (tracked[i] != null) UnityEngine.Object.DestroyImmediate(tracked[i]);
            }
            tracked.Clear();
            DamageNumberSettings.SetCurrent(null);
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null) tracked.Add(obj);
            return obj;
        }

        private sealed class CaptureSink : IAggregatedDamageSink
        {
            public readonly List<AggregatedDamage> Items = new List<AggregatedDamage>();
            public void OnAggregated(in AggregatedDamage damage) => Items.Add(damage);
        }

        private DamageNumberConfig NewConfig()
        {
            var c = Track(ScriptableObject.CreateInstance<DamageNumberConfig>());
            c.maxActive = 30;
            return c;
        }

        private static DamageHit Hit(int target, int damage, int maxHp = 100, bool crit = false, bool kill = false, bool boss = false, bool blocked = false) =>
            new DamageHit
            {
                TargetId = target,
                Damage = damage,
                TargetMaxHp = maxHp,
                IsCrit = crit,
                IsKillingBlow = kill,
                IsBoss = boss,
                IsBlocked = blocked,
                Position = new Vector3(target, 0f, 0f)
            };

        private static AggregatedDamage Agg(int total, int maxHp = 100, bool crit = false, bool kill = false, bool boss = false, float radius = 0f, Vector3 pos = default) =>
            new AggregatedDamage
            {
                TargetId = 1,
                Total = total,
                TargetMaxHp = maxHp,
                HitCount = 1,
                IsCrit = crit,
                IsKillingBlow = kill,
                IsBoss = boss,
                TargetRadius = radius,
                Position = pos
            };

        // ------------------------------------------------------------------ aggregator

        [Test]
        public void Aggregator_SumsHitsPerTargetWithinWindow_AndFlushesWhenWindowCloses()
        {
            var sink = new CaptureSink();
            var agg = new DamageNumberAggregator { Sink = sink, NormalWindow = 0.25f, BossWindow = 0.4f };

            agg.AddHit(Hit(1, 10));
            agg.AddHit(Hit(1, 15));
            agg.AddHit(Hit(2, 7));
            agg.Tick(0.1f);
            agg.AddHit(Hit(1, 5));
            Assert.AreEqual(0, sink.Items.Count, "Nothing is emitted before the window closes");
            Assert.AreEqual(2, agg.OpenCount);

            agg.Tick(0.2f);
            Assert.AreEqual(2, sink.Items.Count);
            AggregatedDamage first = sink.Items.Find(d => d.TargetId == 1);
            Assert.AreEqual(30, first.Total);
            Assert.AreEqual(3, first.HitCount);
            Assert.AreEqual(7, sink.Items.Find(d => d.TargetId == 2).Total);
            Assert.AreEqual(0, agg.OpenCount);
        }

        [Test]
        public void Aggregator_CritSticksForTheWindow_AndBlockedOnlyWhenEveryHitBlocked()
        {
            var sink = new CaptureSink();
            var agg = new DamageNumberAggregator { Sink = sink };

            agg.AddHit(Hit(1, 10));
            agg.AddHit(Hit(1, 30, crit: true));
            agg.AddHit(Hit(1, 10));
            agg.AddHit(Hit(2, 3, blocked: true));
            agg.AddHit(Hit(2, 3, blocked: true));
            agg.AddHit(Hit(3, 3, blocked: true));
            agg.AddHit(Hit(3, 9));
            agg.Tick(1f);

            Assert.IsTrue(sink.Items.Find(d => d.TargetId == 1).IsCrit, "A crit anywhere in the window marks the sum as crit");
            Assert.IsTrue(sink.Items.Find(d => d.TargetId == 2).IsBlocked);
            Assert.IsFalse(sink.Items.Find(d => d.TargetId == 3).IsBlocked);
        }

        [Test]
        public void Aggregator_TakesTheElementOfTheLargestHitInTheWindow()
        {
            var sink = new CaptureSink();
            var agg = new DamageNumberAggregator { Sink = sink };

            DamageHit fire = Hit(1, 12); fire.Element = Element.Fire;
            DamageHit frost = Hit(1, 40); frost.Element = Element.Frost;
            DamageHit physical = Hit(1, 20);
            agg.AddHit(fire);
            agg.AddHit(frost);
            agg.AddHit(physical);
            agg.Tick(1f);
            Assert.AreEqual(Element.Frost, sink.Items[0].Element);

            agg.AddHit(fire);
            agg.Tick(1f);
            Assert.AreEqual(Element.Fire, sink.Items[1].Element, "A fresh window forgets the last one");
        }

        [Test]
        public void Display_ColourStyles_ElementColoursTheNumber_PhysicalStaysWhite_CritStylesStandOut()
        {
            DamageNumberConfig c = NewConfig();
            var palette = Track(ScriptableObject.CreateInstance<ElementConfig>());
            var model = new DamageNumberDisplayModel(c) { ElementPalette = palette };
            AggregatedDamage fireHit = Agg(10); fireHit.Element = Element.Fire;
            AggregatedDamage fireCrit = Agg(10, crit: true); fireCrit.Element = Element.Fire;
            AggregatedDamage physicalCrit = Agg(10, crit: true);
            Color fireFace = DamageNumberDisplayModel.NumberColor(palette.fireColor, c);

            // Neutral + Orange: the look before 21.11.
            c.colorStyle = DamageNumberColorStyle.Neutral;
            c.critStyle = DamageNumberCritStyle.Orange;
            model.ResolveColors(in fireHit, c, out Color face, out Color32 outline);
            Assert.AreEqual(c.normalColor, face);
            Assert.AreEqual(0, outline.a, "Alpha 0 keeps the material outline");
            model.ResolveColors(in fireCrit, c, out face, out _);
            Assert.AreEqual(c.critColor, face);

            c.colorStyle = DamageNumberColorStyle.Element;
            c.critStyle = DamageNumberCritStyle.Size;
            model.ResolveColors(in fireHit, c, out face, out _);
            Assert.AreEqual(fireFace, face);
            model.ResolveColors(in fireCrit, c, out face, out outline);
            Assert.AreEqual(fireFace, face, "Size: a crit keeps the element colour");
            Assert.AreEqual(0, outline.a);
            model.ResolveColors(in physicalCrit, c, out face, out _);
            Assert.AreEqual(c.normalColor, face, "Physical stays white");

            c.critStyle = DamageNumberCritStyle.LightOutline;
            model.ResolveColors(in fireCrit, c, out face, out outline);
            Assert.AreEqual(fireFace, face);
            Assert.AreEqual((Color32)c.critOutlineColor, outline);

            c.critStyle = DamageNumberCritStyle.WhiteFace;
            model.ResolveColors(in fireCrit, c, out face, out outline);
            Assert.AreEqual(Color.white, face);
            Color32 fireOutline = palette.fireColor;
            Assert.AreEqual(fireOutline.r, outline.r);
            Assert.AreEqual(255, outline.a);

            AggregatedDamage blocked = fireCrit; blocked.IsBlocked = true;
            model.ResolveColors(in blocked, c, out face, out _);
            Assert.AreEqual(c.blockedColor, face, "Blocked keeps its own colour");
        }

        [Test]
        public void Display_Restyle_RecoloursNumbersOnScreen_AndPhysicalKillsTurnWhiteWithElementColours()
        {
            DamageNumberConfig c = NewConfig();
            var palette = Track(ScriptableObject.CreateInstance<ElementConfig>());
            var model = new DamageNumberDisplayModel(c) { Mode = DamageNumberMode.Full, ElementPalette = palette };
            model.SetSeed(3);
            c.colorStyle = DamageNumberColorStyle.Neutral;
            c.critStyle = DamageNumberCritStyle.Orange;

            AggregatedDamage fireCrit = Agg(10, crit: true); fireCrit.Element = Element.Poison;
            AggregatedDamage physicalKill = Agg(10, kill: true); physicalKill.TargetId = 2;
            model.OnAggregated(fireCrit);
            model.OnAggregated(physicalKill);
            model.AddHeroDamage(Vector3.zero, 5);
            Assert.AreEqual(c.critColor, model.Get(0).Color);
            Assert.AreEqual(c.killColor, model.Get(1).Color);
            float critScale = model.Get(0).BaseScale;

            c.colorStyle = DamageNumberColorStyle.Element;
            c.critStyle = DamageNumberCritStyle.Size;
            model.Restyle();
            Assert.AreEqual(DamageNumberDisplayModel.NumberColor(palette.poisonColor, c), model.Get(0).Color);
            Assert.AreEqual(critScale * c.critSizeStyleScale, model.Get(0).BaseScale, 1e-4f);
            Assert.AreEqual(c.normalColor, model.Get(1).Color, "A cream physical kill would read as fire next to element colours");
            Assert.AreEqual(c.heroColor, model.Get(2).Color, "Hero damage keeps its own colour");

            c.colorStyle = DamageNumberColorStyle.Neutral;
            c.critStyle = DamageNumberCritStyle.Orange;
            model.Restyle();
            Assert.AreEqual(c.critColor, model.Get(0).Color);
            Assert.AreEqual(critScale, model.Get(0).BaseScale, 1e-4f, "Restyle back restores the original size");
            Assert.AreEqual(c.killColor, model.Get(1).Color);
        }

        [Test]
        public void Display_SizeCritStyle_MakesCritsLarger()
        {
            DamageNumberConfig c = NewConfig();
            c.colorStyle = DamageNumberColorStyle.Element;
            var model = new DamageNumberDisplayModel(c) { Mode = DamageNumberMode.Full };
            model.SetSeed(7);

            c.critStyle = DamageNumberCritStyle.LightOutline;
            model.OnAggregated(Agg(10, crit: true));
            float plainCrit = model.Get(0).BaseScale;
            model.Clear();
            c.critStyle = DamageNumberCritStyle.Size;
            model.OnAggregated(Agg(10, crit: true));
            Assert.AreEqual(plainCrit * c.critSizeStyleScale, model.Get(0).BaseScale, 1e-4f);
        }

        [Test]
        public void Aggregator_KillingBlowFlushesImmediately_AndNewHitsOpenAFreshWindow()
        {
            var sink = new CaptureSink();
            var agg = new DamageNumberAggregator { Sink = sink };

            agg.AddHit(Hit(1, 40));
            agg.AddHit(Hit(1, 60, kill: true));
            Assert.AreEqual(1, sink.Items.Count, "Killing blow closes the window at once");
            Assert.AreEqual(100, sink.Items[0].Total);
            Assert.IsTrue(sink.Items[0].IsKillingBlow);
            Assert.AreEqual(0, agg.OpenCount);

            agg.AddHit(Hit(1, 5));
            agg.Tick(1f);
            Assert.AreEqual(2, sink.Items.Count);
            Assert.AreEqual(5, sink.Items[1].Total);
        }

        [Test]
        public void Aggregator_BossWindowIsLongerThanRegular()
        {
            var sink = new CaptureSink();
            var agg = new DamageNumberAggregator { Sink = sink, NormalWindow = 0.25f, BossWindow = 0.4f };

            agg.AddHit(Hit(1, 10));
            agg.AddHit(Hit(2, 10, maxHp: 10000, boss: true));
            agg.Tick(0.3f);
            Assert.AreEqual(1, sink.Items.Count);
            Assert.AreEqual(1, sink.Items[0].TargetId, "Regular window (0.25 s) closed first");
            agg.Tick(0.15f);
            Assert.AreEqual(2, sink.Items.Count, "Boss window (0.4 s) closes later");
        }

        [Test]
        public void Aggregator_ManyTargets_RemovalKeepsLookupsCorrect_AndOverflowFlushesOldest()
        {
            var sink = new CaptureSink();
            var agg = new DamageNumberAggregator(8) { Sink = sink };

            for (int t = 1; t <= 8; t++) agg.AddHit(Hit(t * 977, t));
            Assert.AreEqual(8, agg.OpenCount);

            agg.AddHit(Hit(3 * 977, 100, kill: true)); // remove a middle entry
            agg.AddHit(Hit(5 * 977, 10));               // still found after backward-shift delete
            agg.AddHit(Hit(99999, 1));                   // fills the freed slot
            agg.AddHit(Hit(123457, 1));                  // overflow → oldest flushed
            Assert.AreEqual(8, agg.OpenCount);

            agg.Tick(1f);
            int sumFive = 0;
            foreach (var d in sink.Items) if (d.TargetId == 5 * 977) sumFive += d.Total;
            Assert.AreEqual(15, sumFive, "Hits on target 5 stayed in one window");
        }

        // ------------------------------------------------------------------ display model

        [Test]
        public void Display_Modes_FilterRegularBossAndHeroNumbers()
        {
            var model = new DamageNumberDisplayModel(NewConfig());

            model.Mode = DamageNumberMode.Full;
            model.OnAggregated(Agg(5));
            model.OnAggregated(Agg(50, crit: true));
            model.OnAggregated(Agg(80, kill: true));
            Assert.AreEqual(3, model.Count, "Full shows every aggregated number");

            model.Clear();
            model.Mode = DamageNumberMode.Compact;
            model.OnAggregated(Agg(5));
            Assert.AreEqual(0, model.Count, "Compact drops plain hits");
            model.OnAggregated(Agg(50, crit: true));
            model.OnAggregated(Agg(80, kill: true));
            model.AddHeroDamage(Vector3.zero, 12);
            Assert.AreEqual(3, model.Count, "Compact keeps crits, killing blows and hero damage");

            model.Clear();
            model.Mode = DamageNumberMode.Off;
            model.OnAggregated(Agg(50, crit: true));
            model.OnAggregated(Agg(80, kill: true));
            model.AddHeroDamage(Vector3.zero, 12);
            Assert.AreEqual(0, model.Count, "Off shows nothing");
        }

        [Test]
        public void Display_Boss_NoNumbersOverBody_LargeCritsGoBesideTheSilhouette()
        {
            DamageNumberConfig c = NewConfig();
            c.horizontalJitter = 0f;
            c.bossSideOffset = 0.8f;
            var model = new DamageNumberDisplayModel(c) { Mode = DamageNumberMode.Full, CameraRight = Vector3.right };

            model.OnAggregated(Agg(500, maxHp: 10000, boss: true, radius: 2f));
            Assert.AreEqual(0, model.Count, "Plain boss hits go to the HP-bar summary, not over the body");

            model.OnAggregated(Agg(1, maxHp: 10000, crit: true, boss: true, radius: 2f));
            Assert.AreEqual(0, model.Count, "Tiny boss crit below bossSideCritMinFraction is dropped");

            model.OnAggregated(Agg(500, maxHp: 10000, crit: true, boss: true, radius: 2f));
            Assert.AreEqual(1, model.Count);
            float dx = Mathf.Abs(model.Get(0).Position.x);
            Assert.That(dx, Is.EqualTo(2.8f).Within(0.01f), "Side crit sits at body radius + offset");
        }

        [Test]
        public void Display_BossSideCrit_GoesToTheSideAwayFromTheHero()
        {
            DamageNumberConfig c = NewConfig();
            c.horizontalJitter = 0f;
            var model = new DamageNumberDisplayModel(c)
            {
                Mode = DamageNumberMode.Full,
                CameraRight = Vector3.right,
                HasHero = true,
                HeroPosition = new Vector3(-3f, 0f, 0f)
            };

            for (int i = 0; i < 3; i++)
            {
                model.OnAggregated(Agg(500, maxHp: 10000, crit: true, boss: true, radius: 2f, pos: Vector3.zero));
            }
            for (int i = 0; i < model.Count; i++)
            {
                Assert.Greater(model.Get(i).Position.x, 0f, "Hero is on the left, so side crits go right every time");
            }
        }

        [Test]
        public void Display_CompactUsesItsOwnLowerLimit_AndKillsAreCappedInSize()
        {
            DamageNumberConfig c = NewConfig();
            c.maxActive = 30;
            c.compactMaxActive = 20;
            var model = new DamageNumberDisplayModel(c) { Mode = DamageNumberMode.Compact };
            Assert.AreEqual(20, model.MaxActive);
            for (int i = 0; i < 40; i++) model.OnAggregated(Agg(50, crit: true));
            Assert.AreEqual(20, model.Count);

            model.Mode = DamageNumberMode.Full;
            Assert.AreEqual(30, model.MaxActive);

            model.Clear();
            model.OnAggregated(Agg(100, maxHp: 100, kill: true));
            model.OnAggregated(Agg(100, maxHp: 100));
            Assert.Less(model.Get(0).BaseScale, model.Get(1).BaseScale, "A one-shot kill is sized by killShareCap, not as 100% HP");
        }

        [Test]
        public void Display_Importance_ScalesWithShareOfMaxHp_AndCritBoostsIt()
        {
            DamageNumberConfig c = NewConfig();
            var model = new DamageNumberDisplayModel(c) { Mode = DamageNumberMode.Full };

            model.OnAggregated(Agg(1, maxHp: 1000));
            model.OnAggregated(Agg(500, maxHp: 1000));
            model.OnAggregated(Agg(1, maxHp: 1000, crit: true));
            Assert.Less(model.Get(0).BaseScale, model.Get(1).BaseScale, "Bigger share of max HP → bigger number");
            Assert.Less(model.Get(0).Importance, model.Get(2).Importance, "Crit adds importance");
            Assert.Less(model.Get(0).Lifetime, model.Get(1).Lifetime, "Small numbers live shorter");
            Assert.Less(model.Get(0).AlphaMultiplier, model.Get(1).AlphaMultiplier, "Small numbers are more transparent");
            Assert.AreEqual(0f, DamageNumberDisplayModel.ShareToImportance(0.001f, c));
            Assert.AreEqual(1f, DamageNumberDisplayModel.ShareToImportance(2f, c));
        }

        [Test]
        public void Display_Limit_ReplacesLeastImportant_NotOldest()
        {
            DamageNumberConfig c = NewConfig();
            c.maxActive = 30;
            var model = new DamageNumberDisplayModel(c) { Mode = DamageNumberMode.Full };

            model.OnAggregated(Agg(900, maxHp: 1000, crit: true)); // oldest, very important
            for (int i = 0; i < 29; i++) model.OnAggregated(Agg(20, maxHp: 1000));
            Assert.AreEqual(30, model.Count);

            model.OnAggregated(Agg(1, maxHp: 100000));
            Assert.AreEqual(30, model.Count, "Limit holds");
            int bigCount = 0;
            for (int i = 0; i < model.Count; i++) if (model.Get(i).Value == 900) bigCount++;
            Assert.AreEqual(1, bigCount, "Less important newcomer does not evict anything important");

            model.OnAggregated(Agg(800, maxHp: 1000, kill: true));
            bool hasNew = false;
            bigCount = 0;
            for (int i = 0; i < model.Count; i++)
            {
                if (model.Get(i).Value == 800) hasNew = true;
                if (model.Get(i).Value == 900) bigCount++;
            }
            Assert.IsTrue(hasNew, "Important newcomer replaced a small number");
            Assert.AreEqual(1, bigCount, "The oldest (but important) number survived");
            Assert.AreEqual(30, model.Count);
        }

        [Test]
        public void Display_HeroZone_PushesNumbersOutside()
        {
            DamageNumberConfig c = NewConfig();
            c.heroExclusionRadius = 1.2f;
            c.horizontalJitter = 0f;
            c.stackStep = 0f;
            var model = new DamageNumberDisplayModel(c)
            {
                Mode = DamageNumberMode.Full,
                HasHero = true,
                HeroPosition = new Vector3(10f, 0f, 10f),
                CameraForward = Vector3.down // pure top-down: the ground test equals the XZ distance
            };

            model.OnAggregated(Agg(50, crit: true, pos: new Vector3(10.3f, 0f, 10f)));
            model.OnAggregated(Agg(50, crit: true, pos: new Vector3(10f, 0f, 10f)));
            model.OnAggregated(Agg(50, crit: true, pos: new Vector3(15f, 0f, 10f)));

            for (int i = 0; i < 2; i++)
            {
                Vector3 p = model.Get(i).Position;
                float d = new Vector2(p.x - 10f, p.z - 10f).magnitude;
                Assert.That(d, Is.GreaterThanOrEqualTo(1.2f - 1e-4f), $"Number {i} must be outside the hero zone (d = {d})");
            }
            Assert.AreEqual(15f, model.Get(2).Position.x, 1e-4f, "Numbers outside the zone are untouched");

            model.AddHeroDamage(new Vector3(10f, 0f, 10f), 9);
            Vector3 hp = model.Get(3).Position;
            Assert.Less(new Vector2(hp.x - 10f, hp.z - 10f).magnitude, 1.2f, "Hero damage itself is shown at the hero");
        }

        [Test]
        public void Display_HeroZone_UsesCameraViewRay_ForTiltedCamera()
        {
            DamageNumberConfig c = NewConfig();
            c.heroExclusionRadius = 1.2f;
            c.heroZoneCenterHeight = 0.6f;
            var model = new DamageNumberDisplayModel(c)
            {
                HasHero = true,
                HeroPosition = Vector3.zero,
                CameraForward = new Vector3(0f, -0.7071f, 0.7071f) // 45°, looking along +Z
            };

            // 1.2 m in front of the hero (towards the camera) at 1.2 m height: outside on XZ, but on screen it lands on the hero.
            Vector3 p = model.PushOutOfHeroZone(new Vector3(0f, 1.2f, -1.2f), Vector3.right);
            float groundZ = p.z + p.y; // k = 1 for 45°
            float centreZ = 0.6f;
            float d = new Vector2(p.x, groundZ - centreZ).magnitude;
            Assert.That(d, Is.GreaterThanOrEqualTo(1.2f - 1e-3f), "Projected point is pushed out of the hero zone");
            Assert.AreEqual(1.2f, p.y, 1e-5f, "Height is kept");

            Vector3 far = new Vector3(4f, 1.2f, 0f);
            Assert.AreEqual(far, model.PushOutOfHeroZone(far, Vector3.right), "Far numbers are untouched");
        }

        [Test]
        public void Display_HeroScreenBox_KeepsNumbersOffTheHeroAndItsHpBar_InPixels()
        {
            DamageNumberConfig c = NewConfig();
            c.heroExclusionRadius = 0f; // isolate the screen box
            c.heroScreenHalfWidth = 140f;
            c.heroScreenBelow = 95f;
            c.heroScreenAboveMargin = 30f;
            c.referenceShortSide = 1080f;

            var camGo = Track(new GameObject("Cam"));
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 50f;
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 21f, -13f), Quaternion.Euler(59f, 0f, 0f));

            var model = new DamageNumberDisplayModel(c)
            {
                HasHero = true,
                HeroPosition = new Vector3(0f, 1f, 0f),
                CameraRight = camGo.transform.right,
                CameraForward = camGo.transform.forward
            };
            Matrix4x4 proj = Matrix4x4.Perspective(50f, 1920f / 1080f, 0.3f, 1000f);
            model.SetScreen(proj, cam.worldToCameraMatrix, 1920f, 1080f);

            // A number 1.5 m to the side and slightly in front: outside a 1.2 m world radius, but on the HP bar on screen.
            Matrix4x4 vp = proj * cam.worldToCameraMatrix;
            Vector2 ToScreen(Vector3 w)
            {
                Vector4 clip = vp * new Vector4(w.x, w.y, w.z, 1f);
                return new Vector2((clip.x / clip.w * 0.5f + 0.5f) * 1920f, (clip.y / clip.w * 0.5f + 0.5f) * 1080f);
            }

            Vector3 before = new Vector3(1.5f, 2.1f, -0.6f);
            Assert.Less(Mathf.Abs(ToScreen(before).x - ToScreen(new Vector3(0f, 1f, 0f)).x), 140f, "Precondition: starts inside the box");
            Vector3 p = model.PushOutOfHeroScreenBox(before);
            Vector2 hero = ToScreen(new Vector3(0f, 1f, 0f));
            Vector2 num = ToScreen(p);
            Assert.That(Mathf.Abs(num.x - hero.x), Is.GreaterThanOrEqualTo(139f), $"Pushed to the box edge (dx = {num.x - hero.x})");
            Assert.Greater(num.x, hero.x, "Pushed to its own side");

            Vector3 far = new Vector3(8f, 2.1f, 0f);
            Assert.AreEqual(far, model.PushOutOfHeroScreenBox(far), "Numbers outside the box are untouched");
        }

        [Test]
        public void Display_HeroZone_RisingNumberInFrontOfHeroDoesNotDriftOntoIt()
        {
            DamageNumberConfig c = NewConfig();
            c.heroExclusionRadius = 1.2f;
            c.heroZoneCenterHeight = 0.6f;
            c.horizontalJitter = 0f;
            c.sideDrift = 0f;
            c.stackStep = 0f;
            c.spawnHeight = new Vector2(1f, 1f);
            c.minLifetime = 2f;
            c.maxLifetime = 2f;
            var model = new DamageNumberDisplayModel(c)
            {
                Mode = DamageNumberMode.Full,
                HasHero = true,
                HeroPosition = Vector3.zero,
                CameraForward = new Vector3(0f, -0.7071f, 0.7071f),
                CameraRight = Vector3.right
            };

            // Spawns just outside the zone in front of the hero; rising alone would carry it onto the hero on screen.
            model.OnAggregated(Agg(50, crit: true, pos: new Vector3(0f, 0f, -1.5f)));
            for (int i = 0; i < 60; i++)
            {
                model.Tick(1f / 60f);
                Vector3 p = model.Get(0).Position;
                float d = new Vector2(p.x, p.z + p.y - 0.6f).magnitude;
                Assert.That(d, Is.GreaterThanOrEqualTo(1.2f - 1e-3f), $"Frame {i}: projected distance {d}");
            }
        }

        [Test]
        public void Display_TickExpiresNumbers_AndEvaluatePopsThenFades()
        {
            var model = new DamageNumberDisplayModel(NewConfig()) { Mode = DamageNumberMode.Full };
            model.OnAggregated(Agg(50, crit: true));
            ref readonly DamageNumberEntry e = ref model.Get(0);
            float life = e.Lifetime;

            model.Evaluate(in model.Get(0), out float scaleStart, out float alphaStart);
            model.Tick(life * 0.2f);
            model.Evaluate(in model.Get(0), out float scalePeak, out _);
            model.Tick(life * 0.7f);
            model.Evaluate(in model.Get(0), out _, out float alphaLate);
            Assert.Greater(scalePeak, scaleStart, "Pop-in");
            Assert.Less(alphaLate, alphaStart, "Fade-out near the end");

            model.Tick(life);
            Assert.AreEqual(0, model.Count, "Expired numbers are removed");
        }

        // ------------------------------------------------------------------ renderer

        [Test]
        public void Renderer_FormatsDigitsWithKAndMAndCritMark_WithoutStrings()
        {
            var config = Resources.Load<DamageNumberConfig>(DamageNumberConfig.DEFAULT_RESOURCE_PATH);
            using var renderer = new DamageNumberRenderer(config);
            var buf = new int[DamageNumberRenderer.MAX_GLYPHS_PER_NUMBER];

            Assert.AreEqual(1, renderer.FormatGlyphs(0, false, buf));
            Assert.AreEqual(0, buf[0]);
            Assert.AreEqual(4, renderer.FormatGlyphs(1203, false, buf));
            CollectionAssert.AreEqual(new[] { 1, 2, 0, 3 }, new[] { buf[0], buf[1], buf[2], buf[3] });
            Assert.AreEqual(3, renderer.FormatGlyphs(42, true, buf));
            Assert.AreEqual(10, buf[2], "'!' after a crit");
            Assert.AreEqual(4, renderer.FormatGlyphs(123456, false, buf));
            Assert.AreEqual(11, buf[3], "123456 → 123k");
            Assert.AreEqual(3, renderer.FormatGlyphs(45_000_000, false, buf));
            Assert.AreEqual(12, buf[2], "45 000 000 → 45M");
        }

        [Test]
        public void ConfigAsset_HasFontWithAllGlyphs_MaterialWithSdfShader_AndRendererIsReady()
        {
            var config = Resources.Load<DamageNumberConfig>(DamageNumberConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(config, "Resources/DamageNumberConfig.asset");
            Assert.IsNotNull(config.font);
            Assert.IsNotNull(config.material);
            Assert.AreEqual("ProjectB/DamageNumberSDF", config.material.shader.name);
            Assert.AreEqual(DamageNumberMode.Compact, config.defaultMode, "D5: Compact by default");
            Assert.LessOrEqual(config.MaxActiveClamped, 30);
            foreach (char ch in "0123456789!kM")
            {
                Assert.IsTrue(config.font.characterLookupTable.ContainsKey(ch), $"Glyph '{ch}' missing in {config.font.name}");
            }

            using var renderer = new DamageNumberRenderer(config);
            Assert.IsTrue(renderer.IsReady);

            var model = new DamageNumberDisplayModel(config) { Mode = DamageNumberMode.Full };
            model.OnAggregated(Agg(1234, crit: true, pos: new Vector3(0f, 0f, 10f)));
            renderer.Build(model, Vector3.zero, Quaternion.identity, 50f, false, 5f, 1080f, 1080f);
            Assert.AreEqual(5, renderer.QuadCount, "'1234!' = 5 glyph quads");
        }

        [Test]
        public void DamageNumbers_ZeroGc_1000HitsOn100Targets_Plus600Ticks()
        {
            var config = Resources.Load<DamageNumberConfig>(DamageNumberConfig.DEFAULT_RESOURCE_PATH);
            var model = new DamageNumberDisplayModel(config) { Mode = DamageNumberMode.Full, HasHero = true, HeroPosition = Vector3.zero };
            var agg = new DamageNumberAggregator { Sink = model };
            agg.Configure(config);
            using var renderer = new DamageNumberRenderer(config);
            Quaternion camRot = Quaternion.Euler(45f, 0f, 0f);
            var camPos = new Vector3(0f, 14f, -14f);

            void Frame(int frame, int hitsPerFrame)
            {
                for (int h = 0; h < hitsPerFrame; h++)
                {
                    int target = (frame * 7 + h) % 100 + 1;
                    var hit = new DamageHit
                    {
                        TargetId = target,
                        Damage = 10 + (h % 50),
                        TargetMaxHp = 400,
                        IsCrit = h % 9 == 0,
                        IsKillingBlow = h % 23 == 0,
                        IsBoss = target == 100,
                        TargetRadius = target == 100 ? 2f : 0f,
                        Position = new Vector3(target % 10, 0f, target / 10)
                    };
                    agg.AddHit(in hit);
                }
                agg.Tick(1f / 60f);
                model.Tick(1f / 60f);
                renderer.Build(model, camPos, camRot, 50f, false, 5f, 1080f, 1080f);
            }

            for (int f = 0; f < 60; f++) Frame(f, 2); // warm-up (JIT, first-use paths)

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            int hits = 0;
            for (int f = 0; f < 600; f++)
            {
                int perFrame = f < 500 ? 2 : 0; // 1 000 hits, then the windows drain
                hits += perFrame;
                Frame(f, perFrame);
            }
            int allocated = GcAllocs.End(); // read before Assert: boxing its arguments would be counted

            Assert.AreEqual(1000, hits);
            Assert.AreEqual(0, allocated, $"Damage-number flow allocated {allocated} times");
            Assert.LessOrEqual(model.Count, 30);
        }

        // ------------------------------------------------------------------ manager, settings, boss bar

        [Test]
        public void VfxFeedbackManager_RoutesEnemyDamageThroughAggregator_AndRespectsModeSwitch()
        {
            var settings = new DamageNumberSettings();
            DamageNumberSettings.SetCurrent(settings);
            var go = Track(new GameObject("Vfx"));
            var vfx = go.AddComponent<VfxFeedbackManager>();
            vfx.Construct(new GameEventBus(), damageNumberSettings: settings);
            vfx.EnsureInitialized();
            Assert.AreEqual(DamageNumberMode.Compact, vfx.DamageNumberMode);

            var bus = typeof(VfxFeedbackManager).GetField("eventBus", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(vfx) as GameEventBus;
            bus.Publish(new EnemyDamagedEvent(Vector3.zero, 10, false, false, false, 1, 100, false, 0f));
            bus.Publish(new EnemyDamagedEvent(Vector3.zero, 30, false, true, false, 2, 100, false, 0f));
            vfx.TickDamageNumbers(0.3f);
            Assert.AreEqual(1, vfx.ActiveDamageNumberCount, "Compact: plain hit hidden, crit shown");

            settings.SetMode(DamageNumberMode.Off, persist: false);
            Assert.AreEqual(0, vfx.ActiveDamageNumberCount, "Off clears the screen at once");
            bus.Publish(new EnemyDamagedEvent(Vector3.zero, 30, false, true, false, 3, 100, true, 0f));
            vfx.TickDamageNumbers(0.3f);
            Assert.AreEqual(0, vfx.ActiveDamageNumberCount);

            settings.SetMode(DamageNumberMode.Full, persist: false);
            bus.Publish(new EnemyDamagedEvent(Vector3.zero, 10, false, false, false, 4, 100, false, 0f));
            vfx.TickDamageNumbers(0.3f);
            Assert.AreEqual(1, vfx.ActiveDamageNumberCount, "Full shows plain hits");
            Assert.LessOrEqual(vfx.ActiveDamageNumberCount, VfxFeedbackManager.MAX_ACTIVE_DAMAGE_NUMBERS);
        }

        [Test]
        public void Settings_PersistModeInSaveData_CycleAndSanitize()
        {
            var save = new SaveManager(new InMemorySaveStorage());
            save.Load();
            Assert.AreEqual(1, save.Data.damageNumberMode, "Compact is the default saved value");

            var settings = new DamageNumberSettings(save);
            DamageNumberMode notified = DamageNumberMode.Compact;
            settings.ModeChanged += m => notified = m;

            settings.SetMode(DamageNumberMode.Off);
            Assert.AreEqual(2, save.Data.damageNumberMode);
            Assert.AreEqual(DamageNumberMode.Off, notified);

            Assert.AreEqual(DamageNumberMode.Full, settings.Cycle());
            Assert.AreEqual(DamageNumberMode.Compact, settings.Cycle());
            Assert.AreEqual(1, save.Data.damageNumberMode);

            Assert.AreEqual(DamageNumberMode.Compact, DamageNumberSettings.Sanitize(42));
            save.Data.damageNumberMode = 0;
            Assert.AreEqual(DamageNumberMode.Full, new DamageNumberSettings(save).Mode, "Restores the saved mode");
        }

        [Test]
        public void BossHealthBar_WritesGroupedDamageSummary_WithoutAllocations()
        {
            var buf = new char[24];
            int len = BossHealthBarUI.WriteDamageSummary(buf, 12345);
            Assert.AreEqual("-12 345", new string(buf, 0, len));
            len = BossHealthBarUI.WriteDamageSummary(buf, 7);
            Assert.AreEqual("-7", new string(buf, 0, len));
            len = BossHealthBarUI.WriteDamageSummary(buf, 1000000);
            Assert.AreEqual("-1 000 000", new string(buf, 0, len));

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 1000; i++) BossHealthBarUI.WriteDamageSummary(buf, i * 997L);
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted
            Assert.AreEqual(0, allocations, $"Boss damage summary allocated {allocations} times");
        }

        [Test]
        public void LocalizationTables_HaveDamageNumberSettingKeys()
        {
            foreach (string lang in new[] { "en", "uk", "ru" })
            {
                var json = Resources.Load<TextAsset>($"Localization/{lang}");
                Assert.IsNotNull(json, lang);
                foreach (string key in new[] { "ui.settings.damage_numbers", "ui.settings.damage_numbers_full", "ui.settings.damage_numbers_compact", "ui.settings.damage_numbers_off" })
                {
                    StringAssert.Contains($"\"{key}\"", json.text, $"{lang}: {key}");
                }
            }
        }
    }
}

using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Combat;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Enemies;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Враги не вдавливаются в тело героя (иначе физика его толкает) и при укусе слегка замедляют.
    /// </summary>
    public class HeroContactTests
    {
        private readonly List<Object> spawned = new List<Object>();

        private sealed class TestEnemy : EnemyBase
        {
            public float ClampStep(Vector3 from, Vector3 dir, float step) => ClampStepToHeroBody(from, dir, step);
            public void TickAttack() => UpdateAttack();
        }

        private sealed class FakeHero : MonoBehaviour, IDamageable, ISlowable
        {
            public int DamageTaken;
            public float SlowFactor = 1f;
            public float SlowDuration;
            public bool IsDead => false;
            public bool IsSlowed => SlowDuration > 0f;
            public void TakeDamage(int amount) => DamageTaken += amount;

            public void ApplySlow(float factor, float duration)
            {
                SlowFactor = factor;
                SlowDuration = duration;
            }
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = spawned.Count - 1; i >= 0; i--)
            {
                if (spawned[i] != null) Object.DestroyImmediate(spawned[i]);
            }
            spawned.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            spawned.Add(obj);
            return obj;
        }

        private EnemyData CreateData()
        {
            var data = Track(ScriptableObject.CreateInstance<EnemyData>());
            data.hp = 50;
            data.speed = 3f;
            data.contactDamage = 4;
            data.contactRadius = 1f;
            data.damageCooldown = 0f;
            return data;
        }

        private FakeHero CreateHero()
        {
            var go = Track(new GameObject("Hero"));
            go.AddComponent<CapsuleCollider>().radius = 0.5f;
            return go.AddComponent<FakeHero>();
        }

        private TestEnemy CreateEnemy(EnemyData data, Transform hero, Vector3 position, float radius = 0.55f)
        {
            var go = Track(new GameObject("Enemy"));
            go.transform.position = position;
            go.AddComponent<CapsuleCollider>().radius = radius;
            var enemy = go.AddComponent<TestEnemy>();
            enemy.Initialize(data, hero, null, new GameEventBus(), 1f);
            return enemy;
        }

        [Test]
        public void ContactDistance_IsSumOfBodyRadii_AndScalesWithEnemy()
        {
            FakeHero hero = CreateHero();
            TestEnemy enemy = CreateEnemy(CreateData(), hero.transform, new Vector3(5f, 0f, 0f));

            Assert.AreEqual(0.55f, enemy.BodyRadius, 0.001f);
            Assert.AreEqual(0.5f, enemy.HeroBodyRadius, 0.001f);
            Assert.AreEqual(1.1f, enemy.HeroContactDistance, 0.001f);

            enemy.transform.localScale = Vector3.one * 2f;
            Assert.AreEqual(1.1f, enemy.BodyRadius, 0.001f, "Elite / mini-boss scale grows the body");
        }

        [Test]
        public void BodyRadii_AreMeasuredAgainWhenTheScaleOrTheHeroChanges()
        {
            FakeHero hero = CreateHero();
            TestEnemy enemy = CreateEnemy(CreateData(), hero.transform, new Vector3(5f, 0f, 0f));
            Assert.AreEqual(0.55f, enemy.BodyRadius, 0.001f);
            Assert.AreEqual(0.5f, enemy.HeroBodyRadius, 0.001f);

            // The Bomb Slime fuse swells the root by small steps every frame.
            enemy.transform.localScale = new Vector3(1.01f, 1f, 1f);
            Assert.AreEqual(0.5555f, enemy.BodyRadius, 0.0001f);
            enemy.transform.localScale = Vector3.one;
            Assert.AreEqual(0.55f, enemy.BodyRadius, 0.0001f);

            hero.transform.localScale = Vector3.one * 1.5f;
            Assert.AreEqual(0.75f, enemy.HeroBodyRadius, 0.001f);

            // A pooled enemy initialised for another hero measures the new one.
            FakeHero bigHero = CreateHero();
            bigHero.GetComponent<CapsuleCollider>().radius = 0.8f;
            enemy.Initialize(CreateData(), bigHero.transform, null, new GameEventBus(), 1f);
            Assert.AreEqual(0.8f, enemy.HeroBodyRadius, 0.001f);
            Assert.AreEqual(1.4f, enemy.HeroContactDistance, 0.001f);
        }

        [Test]
        public void Steering_StopsAtHeroBody_InsteadOfPushingIntoIt()
        {
            FakeHero hero = CreateHero();
            TestEnemy enemy = CreateEnemy(CreateData(), hero.transform, new Vector3(3f, 0f, 0f));
            float contact = enemy.HeroContactDistance;

            Assert.AreEqual(3f - contact, enemy.ClampStep(enemy.transform.position, Vector3.left, 10f), 0.001f,
                "Head-on approach stops exactly at body contact");
            Assert.AreEqual(0.2f, enemy.ClampStep(enemy.transform.position, Vector3.left, 0.2f), 0.001f,
                "Far from the hero the step is untouched");
            Assert.AreEqual(1f, enemy.ClampStep(enemy.transform.position, Vector3.right, 1f), 0.001f,
                "Moving away is never clamped");
            Assert.AreEqual(1f, enemy.ClampStep(enemy.transform.position, Vector3.forward, 1f), 0.001f,
                "Sliding past the hero is not clamped");

            enemy.transform.position = new Vector3(contact * 0.9f, 0f, 0f);
            Assert.AreEqual(0f, enemy.ClampStep(enemy.transform.position, Vector3.left, 1f), 0.001f,
                "Already touching — no further approach");
        }

        [Test]
        public void Separation_DoesNotPushEnemyIntoHeroBody()
        {
            FakeHero hero = CreateHero();
            EnemyData data = CreateData();
            TestEnemy front = CreateEnemy(data, hero.transform, Vector3.zero);
            float contact = front.HeroContactDistance;
            front.transform.position = new Vector3(contact + 0.01f, 0f, 0f);
            // Задний враг вплотную снаружи — separation толкает переднего к герою.
            TestEnemy back = CreateEnemy(data, hero.transform, new Vector3(contact + 0.3f, 0f, 0f));

            var separation = new EnemySeparationSystem();
            separation.SetHeroBody(hero.transform.position);
            var list = new List<EnemyBase> { front, back };
            for (int i = 0; i < 10; i++)
            {
                separation.Step(list, 0);
            }

            Assert.GreaterOrEqual(front.transform.position.x, contact + 0.0099f, "Front enemy must not be pushed into the hero");
            Assert.Greater(back.transform.position.x, contact + 0.3f, "Back enemy still spreads out");
        }

        [Test]
        public void Bite_DealsDamage_AndSlightlySlowsHero_FromEnemyData()
        {
            FakeHero hero = CreateHero();
            EnemyData data = CreateData();
            data.biteSlowFactor = 0.8f;
            data.biteSlowDuration = 0.5f;
            TestEnemy enemy = CreateEnemy(data, hero.transform, new Vector3(1.15f, 0f, 0f));

            enemy.TickAttack();

            Assert.AreEqual(4, hero.DamageTaken, "Enemy resting at body contact (beyond contactRadius 1.0) still bites");
            Assert.AreEqual(0.8f, hero.SlowFactor, 0.0001f);
            Assert.AreEqual(0.5f, hero.SlowDuration, 0.0001f);
        }

        [Test]
        public void Bite_WithoutSlowConfigured_DoesNotSlow()
        {
            FakeHero hero = CreateHero();
            EnemyData data = CreateData();
            data.biteSlowFactor = 1f;
            TestEnemy enemy = CreateEnemy(data, hero.transform, new Vector3(1f, 0f, 0f));

            enemy.TickAttack();

            Assert.AreEqual(4, hero.DamageTaken);
            Assert.AreEqual(0f, hero.SlowDuration, 0.0001f);
        }

        [Test]
        public void EnemyDataDefaults_GiveALightBiteSlow()
        {
            EnemyData data = CreateData();
            Assert.That(data.biteSlowFactor, Is.InRange(0.75f, 0.95f), "Slow must stay light");
            Assert.That(data.biteSlowDuration, Is.InRange(0.1f, 1f));
        }
    }
}

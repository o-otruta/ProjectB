#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Combat;
using ProjectB.Core;
using ProjectB.Core.BalanceBot;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectB.Tests.PlayMode
{
    /// <summary>
    /// Enemy hits in the real Gameplay scene, with every listener attached (damage numbers, hit sounds, statistics,
    /// achievements, element statuses and reactions), allocate nothing once each kind has happened once. The first
    /// rounds are warmup: the first reaction of a save unlocks an achievement, the first shatter warms its effects.
    /// </summary>
    public class CombatHitAllocationTests
    {
        private const int Seed = 1900;
        private const int EnemyCount = 120;
        private const int WarmupRounds = 2;
        private const int Rounds = 6;
        private static readonly int SourceA = ElementSource.FromId("hit_alloc_element_a");
        private static readonly int SourceB = ElementSource.FromId("hit_alloc_element_b");
        private static readonly Element[] Cycle =
        {
            Element.Water, Element.Frost, Element.Fire, Element.Lightning, Element.Poison, Element.Tar
        };

        [UnityTest]
        public IEnumerator PlainWorldAndElementalHits_AllocateNothingAfterWarmup()
        {
            if (!RootServices.TryResolve<SaveManager>(out var save))
            {
                yield return SceneManager.LoadSceneAsync("MainMenu");
                Assert.That(RootServices.TryResolve(out save), Is.True);
            }

            using var saveIsolation = new BalanceBotSaveIsolationScope(save);
            RootServices.TryResolve<AudioManager>(out var audio);
            audio?.SetRequiresUserGestureForTesting(true);
            var profile = ScriptableObject.CreateInstance<BalanceBotMetaProfile>();
            var randomState = Random.state;
            try
            {
                save.ReplaceDataInMemory(profile.BuildSaveData("knight"), saveToActiveStorage: true);
                Random.InitState(Seed);
                ArenaGenerator.SetNextRunSeedOverride(Seed);

                yield return SceneManager.LoadSceneAsync("Gameplay");
                var game = Object.FindAnyObjectByType<GameManager>();
                for (int frame = 0; frame < 180 && game.CurrentState != GameState.Playing; frame++) yield return null;
                Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));

                var hero = Object.FindAnyObjectByType<HeroHealth>();
                hero.SetGodMode(true);
                Object.FindAnyObjectByType<HeroExperience>().enabled = false;
                Object.FindAnyObjectByType<HeroCombat>().enabled = false;
                foreach (var ability in hero.GetComponentsInChildren<ActiveAbility>(true)) ability.enabled = false;

                var waves = Object.FindAnyObjectByType<WaveManager>();
                waves.SetWavesFrozen(true);
                waves.DespawnAllActiveEnemies();
                var mix = new List<EnemyData>();
                foreach (string name in new[] { "SkeletonData", "SlimeData", "OrcChargerData", "GoblinData", "ShieldBearerData" })
                {
                    var entry = waves.Config.enemySchedule.Find(e => e.enemy != null && e.enemy.name == name);
                    if (entry != null && entry.enemy != null) mix.Add(entry.enemy);
                }
                Assert.That(mix.Count, Is.GreaterThanOrEqualTo(3));
                for (int i = 0; i < EnemyCount; i++)
                    Assert.That(waves.DebugSpawnEnemyNearHero(mix[i % mix.Count], 9f, hpScale: 1000f), Is.Not.Null);
                for (int frame = 0; frame < 30; frame++) yield return null;
                Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");

                var targets = new List<EnemyBase>(EnemyCount + 8);
                int plain = 0, world = 0, elemental = 0;
                var table = new StringBuilder();
                for (int round = 0; round < Rounds; round++)
                {
                    targets.Clear();
                    targets.AddRange(waves.ActiveEnemies);
                    Assert.That(targets.Count, Is.EqualTo(EnemyCount), "Enemies must survive the probe hits");
                    Vector3 from = hero.transform.position;
                    bool measured = round >= WarmupRounds;

                    // Plain damage: the pipeline every hit goes through (numbers, sounds, statistics, hit feel).
                    GcAllocs.Begin();
                    for (int i = 0; i < targets.Count; i++)
                        targets[i].TakeDamageFrom(1, false, from, isAoE: true, knockbackScale: 0f);
                    int plainRound = GcAllocs.End();
                    yield return null;

                    // World damage (barrels): physical, but an elemental source — shatters frozen enemies.
                    GcAllocs.Begin();
                    for (int i = 0; i < targets.Count; i++)
                        targets[i].TakeDamageFrom(1, false, from, isAoE: true, knockbackScale: 0f,
                            element: Element.None, elementSource: ElementSource.World);
                    int worldRound = GcAllocs.End();
                    yield return null;

                    table.Append("round ").Append(round).Append(": plain ").Append(plainRound)
                        .Append(", world ").Append(worldRound).Append(", element waves ");
                    for (int e = 0; e < Cycle.Length; e++)
                    {
                        // Each enemy gets the next element of the cycle from alternating sources: statuses,
                        // escalation, Freeze, Stun, Thermal Shock and Wildfire all happen.
                        GcAllocs.Begin();
                        for (int i = 0; i < targets.Count; i++)
                        {
                            int slot = i + round + e;
                            targets[i].TakeDamageFrom(1, false, from, isAoE: true, knockbackScale: 0f,
                                element: Cycle[slot % Cycle.Length], elementSource: slot % 2 == 0 ? SourceA : SourceB);
                        }
                        int count = GcAllocs.End();
                        if (measured) elemental += count;
                        table.Append(count).Append(e == Cycle.Length - 1 ? "\n" : ", ");
                        for (int frame = 0; frame < 8; frame++) yield return null;
                    }

                    if (measured)
                    {
                        plain += plainRound;
                        world += worldRound;
                    }
                }

                Debug.Log($"[CombatHitAlloc] enemies={EnemyCount}, warmup rounds={WarmupRounds}\n{table}");
                Assert.That(plain, Is.Zero, "Plain hits allocated after warmup");
                Assert.That(world, Is.Zero, "World hits allocated after warmup");
                Assert.That(elemental, Is.Zero, "Elemental hits, statuses and reactions allocated after warmup");
            }
            finally
            {
                ArenaGenerator.SetNextRunSeedOverride(null);
                audio?.SetRequiresUserGestureForTesting(false);
                Random.state = randomState;
                Object.Destroy(profile);
            }
        }
    }
}
#endif

#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.IO;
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
    /// Sprint 21.7b acceptance: one frame per enemy status (tint and particles), plus one frame with all of them.
    /// Explicit: it writes PNGs to <c>Screenshots/Sprint21/21_7b/</c> at the current Game view size.
    /// </summary>
    public class ElementStatusFramesTests
    {
        private const string OutputDirectory = "Screenshots/Sprint21/21_7b";
        private const int Seed = 1900;
        private const float RowDistance = 3.4f;
        private static readonly int SourceA = ElementSource.FromId("frames_element_a");
        private static readonly int SourceB = ElementSource.FromId("frames_element_b");

        private static readonly (string name, Element first, Element second, StatusFlags status)[] Shots =
        {
            ("burning", Element.Fire, Element.None, StatusFlags.Burning),
            ("wet", Element.Water, Element.None, StatusFlags.Wet),
            ("chilled", Element.Frost, Element.None, StatusFlags.Chilled),
            ("frozen", Element.Water, Element.Frost, StatusFlags.Frozen),
            ("shocked", Element.Lightning, Element.None, StatusFlags.Shocked),
            ("stunned", Element.Water, Element.Lightning, StatusFlags.Stunned),
            ("poisoned", Element.Poison, Element.None, StatusFlags.Poisoned),
            ("tarred", Element.Tar, Element.None, StatusFlags.Tarred),
        };

        [UnityTest, Explicit("Writes screenshots; run by hand")]
        public IEnumerator CaptureOneFramePerStatus()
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
                // Nothing of the hero's may hit the posed enemies: the weapon would shatter the frozen ones.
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
                Directory.CreateDirectory(OutputDirectory);
                yield return WaitSeconds(1f);

                var posed = new List<EnemyBase>();
                foreach (var shot in Shots)
                {
                    SpawnRow(waves, hero.transform.position, mix, 5, posed);
                    foreach (var enemy in posed) Apply(enemy, shot.first, shot.second);
                    yield return WaitSeconds(0.35f);
                    foreach (var enemy in posed) Assert.That(enemy.HasStatus(shot.status), Is.True, $"{shot.name}: {enemy.name}");
                    yield return Capture(Path.Combine(OutputDirectory, $"status_{shot.name}.png"));
                    waves.DespawnAllActiveEnemies();
                    posed.Clear();
                    yield return null;
                }

                // Every status at once, in the priority order of the tint (left to right).
                SpawnRow(waves, hero.transform.position, mix, Shots.Length, posed);
                for (int i = 0; i < posed.Count; i++) Apply(posed[i], Shots[i].first, Shots[i].second);
                yield return WaitSeconds(0.35f);
                yield return Capture(Path.Combine(OutputDirectory, "status_all.png"));
                waves.DespawnAllActiveEnemies();
            }
            finally
            {
                ArenaGenerator.SetNextRunSeedOverride(null);
                audio?.SetRequiresUserGestureForTesting(false);
                Random.state = randomState;
                Object.Destroy(profile);
            }
        }

        private static void SpawnRow(WaveManager waves, Vector3 heroPosition, List<EnemyData> mix, int count, List<EnemyBase> output)
        {
            float spacing = count > 5 ? 1.25f : 1.6f;
            for (int i = 0; i < count; i++)
            {
                EnemyBase enemy = waves.DebugSpawnEnemyNearHero(mix[i % mix.Count], 6f, hpScale: 1000f);
                Assert.That(enemy, Is.Not.Null);
                float x = (i - (count - 1) * 0.5f) * spacing;
                enemy.transform.position = heroPosition + new Vector3(x, 0f, RowDistance);
                output.Add(enemy);
            }
            Physics.SyncTransforms();
        }

        private static void Apply(EnemyBase enemy, Element first, Element second)
        {
            Vector3 from = enemy.transform.position + Vector3.back;
            enemy.TakeDamageFrom(1, false, from, isAoE: true, knockbackScale: 0f, element: first, elementSource: SourceA);
            if (second != Element.None)
                enemy.TakeDamageFrom(1, false, from, isAoE: true, knockbackScale: 0f, element: second, elementSource: SourceB);
        }

        private static IEnumerator WaitSeconds(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        private static IEnumerator Capture(string path)
        {
            yield return new WaitForEndOfFrame();
            Texture2D texture = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Debug.Log($"[ElementFrames] {path} {texture.width}x{texture.height}");
            Object.Destroy(texture);
        }
    }
}
#endif

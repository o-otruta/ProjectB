#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using ProjectB.Abilities;
using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Core.BalanceBot;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Meta;
using ProjectB.Player;
using ProjectB.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using VContainer;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.PlayMode
{
    /// <summary>
    /// Acceptance screenshots for 21.20d in landscape (1920x1080) and portrait (1080x1920):
    /// LevelUp with IronSkinMod, IronSkinMod_BossResist, TitanHeartMod_FireResist; and Pause Reaction Codex
    /// scrolled to "On you" with 150% fire resistance and 50% shared elemental protection.
    /// </summary>
    public class LevelUpCardFramesTests
    {
        private const string OutputDirectory = "Screenshots/Sprint21/21_20";
        private const string Abilities = "Assets/_ScriptableObjects/Abilities/";
        private const string Cards = "Assets/_ScriptableObjects/Cards/";
        private const int Seed = 1900;

        private static readonly Vector2Int[] Sizes =
        {
            new Vector2Int(1920, 1080),
            new Vector2Int(1080, 1920)
        };

        [UnityTest, Explicit("Switches the Game view size and writes screenshots; run by hand")]
        public IEnumerator Capture2120dFrames()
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
            profile.tier = BalanceBotMetaTier.Full;
            profile.profileId = "Full";
            var randomState = UnityEngine.Random.state;
            Directory.CreateDirectory(OutputDirectory);
            try
            {
                foreach (Vector2Int size in Sizes)
                {
                    Assert.That(SelectGameViewSize(size.x, size.y), Is.True, $"Game view {size.x}x{size.y}");
                    yield return WaitFrames(8);
                    string suffix = $"{size.x}x{size.y}";

                    PrepareSave(save, profile);
                    UnityEngine.Random.InitState(Seed);
                    ArenaGenerator.SetNextRunSeedOverride(Seed);
                    if (RootServices.TryResolve<RunLaunchContext>(out var launch)) launch.SetNormal();
                    yield return SceneManager.LoadSceneAsync("Gameplay");
                    var game = Object.FindAnyObjectByType<GameManager>();
                    for (int frame = 0; frame < 240 && game.CurrentState != GameState.Playing; frame++) yield return null;
                    Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));
                    Assert.That(Screen.width, Is.EqualTo(size.x));

                    yield return CaptureRun(game, suffix);
                }
            }
            finally
            {
                ArenaGenerator.SetNextRunSeedOverride(null);
                audio?.SetRequiresUserGestureForTesting(false);
                UnityEngine.Random.state = randomState;
                Object.Destroy(profile);
                SelectGameViewSize(1080, 1920);
            }
        }

        [UnityTest, Explicit("Switches the Game view size and writes screenshots; run by hand")]
        public IEnumerator Capture2120eFrames()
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
            profile.tier = BalanceBotMetaTier.Fresh;
            profile.profileId = "Fresh";
            var randomState = UnityEngine.Random.state;
            Directory.CreateDirectory(OutputDirectory);
            try
            {
                foreach (Vector2Int size in Sizes)
                {
                    Assert.That(SelectGameViewSize(size.x, size.y), Is.True, $"Game view {size.x}x{size.y}");
                    yield return WaitFrames(8);
                    string suffix = $"{size.x}x{size.y}";

                    SaveData fresh = profile.BuildSaveData("knight");
                    fresh.bonusActiveSlots = 1; // Fireball, GlacialShatter, RainCloud
                    foreach (AchievementData achievement in Resources.LoadAll<AchievementData>("Achievements"))
                        if (!string.IsNullOrEmpty(achievement.id) && !fresh.completedAchievements.Contains(achievement.id))
                            fresh.completedAchievements.Add(achievement.id);
                    save.ReplaceDataInMemory(fresh, saveToActiveStorage: true);

                    UnityEngine.Random.InitState(Seed);
                    ArenaGenerator.SetNextRunSeedOverride(Seed);
                    if (RootServices.TryResolve<RunLaunchContext>(out var launch)) launch.SetNormal();
                    yield return SceneManager.LoadSceneAsync("Gameplay");
                    var game = Object.FindAnyObjectByType<GameManager>();
                    for (int frame = 0; frame < 240 && game.CurrentState != GameState.Playing; frame++) yield return null;
                    Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));
                    Assert.That(Screen.width, Is.EqualTo(size.x));

                    yield return Capture2120eRun(game, suffix);
                }
            }
            finally
            {
                ArenaGenerator.SetNextRunSeedOverride(null);
                audio?.SetRequiresUserGestureForTesting(false);
                UnityEngine.Random.state = randomState;
                Object.Destroy(profile);
                SelectGameViewSize(1080, 1920);
            }
        }

        private static IEnumerator Capture2120eRun(GameManager game, string suffix)
        {
            var hero = Object.FindAnyObjectByType<HeroHealth>();
            hero.SetGodMode(true);
            Object.FindAnyObjectByType<HeroExperience>().enabled = false;
            var waves = Object.FindAnyObjectByType<EnemySpawner>();
            waves.SetSpawnFrozen(true);
            waves.DespawnAllActiveEnemies();

            var heroAbilities = Object.FindAnyObjectByType<HeroAbilities>();
            Assert.That(heroAbilities, Is.Not.Null);
            Assert.That(heroAbilities.MaxAbilityLevel, Is.EqualTo(5), "Base ability cap Lv 5");
            Assert.That(heroAbilities.AddAbility(Load<AbilityData>(Abilities + "FireballData.asset")), Is.True);
            Assert.That(heroAbilities.AddAbility(Load<AbilityData>(Abilities + "GlacialShatterData.asset")), Is.True);
            Assert.That(heroAbilities.AddAbility(Load<AbilityData>(Abilities + "RainCloudData.asset")), Is.True);
            for (int i = 0; i < 3; i++)
            {
                Assert.That(heroAbilities.UpgradeAbility("Fireball", ModifierType.Count, 1f), Is.True);
            }
            yield return WaitFrames(4);

            var cardUI = Object.FindAnyObjectByType<CardSelectionUI>(FindObjectsInactive.Include);
            Assert.That(game.PauseForLevelUp(), Is.True);
            var offer = new List<CardData>
            {
                Load<CardData>(Cards + "FireballMod_Count.asset"),
                Load<CardData>(Cards + "GlacialShatterMod_Cooldown.asset"),
                Load<CardData>(Cards + "RainCloudMod_Count.asset")
            };
            cardUI.ShowCards(offer, _ => { });
            yield return WaitRealtime(0.8f);
            AssertTextsAboveMinSize(cardUI.transform, $"LevelUp2120e {suffix}");

            CardUI firstSlot = null;
            foreach (CardUI slot in cardUI.GetComponentsInChildren<CardUI>(includeInactive: false))
            {
                if (slot.CurrentData == null) continue;
                foreach (TMP_Text tmp in slot.GetComponentsInChildren<TMP_Text>(includeInactive: false))
                {
                    if (tmp.name.IndexOf("Desc", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        StringAssert.DoesNotContain("1/", tmp.text);
                        StringAssert.DoesNotContain("max ", tmp.text);
                        StringAssert.DoesNotContain("макс", tmp.text);
                    }
                }
                if (slot.CurrentData == offer[0]) firstSlot = slot;
            }
            Assert.That(firstSlot, Is.Not.Null);
            StringAssert.Contains(Loc.Get("ui.card.max", "MAX"), firstSlot.LevelBadgeLabel);
            StringAssert.Contains("5", firstSlot.LevelBadgeLabel);

            yield return Capture($"21_20e_levelup_{suffix}.png");
            cardUI.Hide();
            game.ResumeFromLevelUp();
        }

        [UnityTest, Explicit("Switches the Game view size and writes screenshots; run by hand")]
        public IEnumerator Capture2120hFrames()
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
            profile.tier = BalanceBotMetaTier.Fresh;
            profile.profileId = "Fresh";
            var randomState = UnityEngine.Random.state;
            Directory.CreateDirectory(OutputDirectory);
            try
            {
                foreach (Vector2Int size in Sizes)
                {
                    Assert.That(SelectGameViewSize(size.x, size.y), Is.True, $"Game view {size.x}x{size.y}");
                    yield return WaitFrames(8);
                    string suffix = $"{size.x}x{size.y}";

                    SaveData fresh = profile.BuildSaveData("knight");
                    fresh.totalRuns = 1;
                    foreach (AchievementData achievement in Resources.LoadAll<AchievementData>("Achievements"))
                        if (!string.IsNullOrEmpty(achievement.id) && !fresh.completedAchievements.Contains(achievement.id))
                            fresh.completedAchievements.Add(achievement.id);
                    save.ReplaceDataInMemory(fresh, saveToActiveStorage: true);

                    UnityEngine.Random.InitState(Seed);
                    ArenaGenerator.SetNextRunSeedOverride(Seed);
                    if (RootServices.TryResolve<RunLaunchContext>(out var launch)) launch.SetNormal();
                    yield return SceneManager.LoadSceneAsync("Gameplay");
                    var game = Object.FindAnyObjectByType<GameManager>();
                    for (int frame = 0; frame < 240 && game.CurrentState != GameState.Playing; frame++) yield return null;
                    Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));
                    Assert.That(Screen.width, Is.EqualTo(size.x));

                    yield return Capture2120hRun(game, suffix);
                }
            }
            finally
            {
                ArenaGenerator.SetNextRunSeedOverride(null);
                audio?.SetRequiresUserGestureForTesting(false);
                UnityEngine.Random.state = randomState;
                Object.Destroy(profile);
                SelectGameViewSize(1080, 1920);
            }
        }

        private static IEnumerator Capture2120hRun(GameManager game, string suffix)
        {
            var scope = Object.FindAnyObjectByType<GameLifetimeScope>();
            var clock = scope.Container.Resolve<RunClock>();
            var applier = scope.Container.Resolve<UpgradeApplier>();
            var startGate = scope.Container.Resolve<RunStartGate>();
            startGate.Release();
            clock.JumpTo(600f); // 10:00 -> Bag of Coins gives +80

            var hero = Object.FindAnyObjectByType<HeroHealth>();
            hero.SetGodMode(true);
            Object.FindAnyObjectByType<HeroExperience>().enabled = false;
            var waves = Object.FindAnyObjectByType<EnemySpawner>();
            waves.SetSpawnFrozen(true);
            waves.DespawnAllActiveEnemies();

            var heroAbilities = Object.FindAnyObjectByType<HeroAbilities>();
            Assert.That(heroAbilities, Is.Not.Null);
            Assert.That(heroAbilities.AddAbility(Load<AbilityData>(Abilities + "FireballData.asset")), Is.True);
            Assert.That(heroAbilities.AddAbility(Load<AbilityData>(Abilities + "IronSkinData.asset")), Is.True);
            applier.ApplyCard(Load<CardData>(Cards + "WeaponMod_Power.asset"), null);
            applier.ApplyCard(Load<CardData>(Cards + "WeaponMod_FireRate.asset"), null);
            Assert.That(heroAbilities.GetAbilityLevel(WeaponPassiveAbilityData.ABILITY_ID), Is.EqualTo(2));
            yield return WaitFrames(6);

            // 1. HUD showing the Weapon passive slot with Lv 2 in the passive row
            var hud = Object.FindAnyObjectByType<AbilityHudUI>(FindObjectsInactive.Include);
            Assert.That(hud, Is.Not.Null);
            bool foundWeaponInHud = false;
            for (int i = 0; i < hud.PassiveSlots.Count; i++)
            {
                AbilityHudSlotUI slot = hud.PassiveSlots[i];
                if (slot != null && slot.CurrentData != null && slot.CurrentData.id == WeaponPassiveAbilityData.ABILITY_ID)
                {
                    foundWeaponInHud = true;
                    Assert.That(slot.OverdriveTier, Is.EqualTo(0));
                }
            }
            Assert.That(foundWeaponInHud, Is.True, "Weapon passive socket must appear in HUD passive row");
            AssertTextsAboveMinSize(hud.transform, $"Hud2120h {suffix}");
            yield return Capture($"21_20h_hud_{suffix}.png");

            // 2. LevelUp showing XP +10%, Bag of Coins (+80 at 10:00), and WeaponMod_Radius (Lv 2 -> Lv 3)
            var cardUI = Object.FindAnyObjectByType<CardSelectionUI>(FindObjectsInactive.Include);
            Assert.That(game.PauseForLevelUp(), Is.True);
            var xpCard = Load<CardData>(Cards + "Stat_XpBonus.asset");
            var coinCard = Load<CardData>(Cards + "Stat_CoinBag.asset");
            var weaponCard = Load<CardData>(Cards + "WeaponMod_Radius.asset");
            var offer = new List<CardData> { xpCard, coinCard, weaponCard };
            cardUI.ShowCards(offer, _ => { });
            yield return WaitRealtime(0.8f);
            AssertTextsAboveMinSize(cardUI.transform, $"LevelUp2120h {suffix}");

            CardUI coinSlot = null;
            CardUI weaponSlot = null;
            foreach (CardUI slot in cardUI.GetComponentsInChildren<CardUI>(includeInactive: false))
            {
                if (slot.CurrentData == coinCard) coinSlot = slot;
                if (slot.CurrentData == weaponCard) weaponSlot = slot;
            }
            Assert.That(coinSlot, Is.Not.Null);
            Assert.That(weaponSlot, Is.Not.Null);
            StringAssert.DoesNotContain("OVERDRIVE", weaponSlot.LevelBadgeLabel);
            StringAssert.Contains("2", weaponSlot.LevelBadgeLabel);
            StringAssert.Contains("3", weaponSlot.LevelBadgeLabel);
            foreach (TMP_Text tmp in coinSlot.GetComponentsInChildren<TMP_Text>(includeInactive: false))
            {
                if (tmp.name.IndexOf("Desc", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    StringAssert.Contains("+80", tmp.text);
                }
            }

            yield return Capture($"21_20h_levelup_{suffix}.png");
            cardUI.Hide();
            game.ResumeFromLevelUp();
        }

        [UnityTest, Explicit("Switches the Game view size and writes screenshots; run by hand")]
        public IEnumerator Capture2120fReviewFrames()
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
            profile.tier = BalanceBotMetaTier.Fresh;
            profile.profileId = "Fresh";
            var randomState = UnityEngine.Random.state;
            Directory.CreateDirectory(OutputDirectory);
            try
            {
                foreach (Vector2Int size in Sizes)
                {
                    Assert.That(SelectGameViewSize(size.x, size.y), Is.True, $"Game view {size.x}x{size.y}");
                    yield return WaitFrames(8);
                    string suffix = $"{size.x}x{size.y}";
                    SaveData fresh = profile.BuildSaveData("knight");
                    fresh.totalRuns = 1;
                    foreach (AchievementData achievement in Resources.LoadAll<AchievementData>("Achievements"))
                        if (!string.IsNullOrEmpty(achievement.id) && !fresh.completedAchievements.Contains(achievement.id))
                            fresh.completedAchievements.Add(achievement.id);
                    save.ReplaceDataInMemory(fresh, saveToActiveStorage: true);

                    UnityEngine.Random.InitState(Seed);
                    ArenaGenerator.SetNextRunSeedOverride(Seed);
                    if (RootServices.TryResolve<RunLaunchContext>(out var launch)) launch.SetNormal();
                    yield return SceneManager.LoadSceneAsync("Gameplay");
                    var game = Object.FindAnyObjectByType<GameManager>();
                    for (int frame = 0; frame < 240 && game.CurrentState != GameState.Playing; frame++) yield return null;
                    Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));
                    yield return Capture2120fReviewRun(game, suffix);
                }
            }
            finally
            {
                ArenaGenerator.SetNextRunSeedOverride(null);
                audio?.SetRequiresUserGestureForTesting(false);
                UnityEngine.Random.state = randomState;
                Object.Destroy(profile);
                SelectGameViewSize(1080, 1920);
            }
        }

        private static IEnumerator Capture2120fReviewRun(GameManager game, string suffix)
        {
            var scope = Object.FindAnyObjectByType<GameLifetimeScope>();
            scope.Container.Resolve<RunStartGate>().Release();
            Object.FindAnyObjectByType<HeroHealth>().SetGodMode(true);
            Object.FindAnyObjectByType<HeroExperience>().enabled = false;
            var waves = Object.FindAnyObjectByType<EnemySpawner>();
            waves.SetSpawnFrozen(true);
            waves.DespawnAllActiveEnemies();
            var heroAbilities = Object.FindAnyObjectByType<HeroAbilities>();
            yield return WaitFrames(4);

            // 1. LevelUp: the wave card and its cooldown card, the dragon card.
            var cardUI = Object.FindAnyObjectByType<CardSelectionUI>(FindObjectsInactive.Include);
            Assert.That(game.PauseForLevelUp(), Is.True);
            cardUI.ShowCards(new List<CardData>
            {
                Load<CardData>(Cards + "GuardianShieldCard.asset"),
                Load<CardData>(Cards + "RepulseWaveMod_Cooldown.asset"),
                Load<CardData>(Cards + "MiniDragonCard.asset")
            }, _ => { });
            yield return WaitRealtime(0.8f);
            AssertTextsAboveMinSize(cardUI.transform, $"LevelUp2120f {suffix}");
            yield return Capture($"21_20f_review_cards_{suffix}.png");
            cardUI.Hide();
            game.ResumeFromLevelUp();
            yield return WaitFrames(4);

            EnemyData slime = Load<EnemyData>("Assets/_ScriptableObjects/Enemies/SlimeData.asset");

            // 2. Repulse Wave: a crowd close to the hero, the dome mid-way, then the cleared circle.
            var waveData = Load<RepulseWaveAbilityData>(Abilities + "GuardianShieldData.asset");
            Assert.That(heroAbilities.AddAbility(waveData), Is.True);
            var wave = heroAbilities.GetActiveAbility<RepulseWaveAbility>();
            wave.enabled = false;
            for (int i = 0; i < 14; i++) waves.DebugSpawnEnemyNearHero(slime, 1.4f + (i % 4) * 0.8f, hpScale: 50f);
            yield return WaitFrames(3);
            Physics.SyncTransforms();
            Assert.That(wave.Cast(), Is.GreaterThan(0));
            yield return new WaitForSeconds(waveData.waveDuration * 0.5f);
            yield return Capture($"21_20f_review_wave_mid_{suffix}.png");
            yield return new WaitForSeconds(waveData.waveDuration * 0.6f);
            yield return Capture($"21_20f_review_wave_after_{suffix}.png");
            heroAbilities.ClearAllForAttract();
            waves.DespawnAllActiveEnemies();
            yield return WaitFrames(4);

            // 3. Skyfall Spire: the lightning colours mid-fall.
            var spireData = Load<SkyfallSpireAbilityData>(Abilities + "SkyfallSpireData.asset");
            Assert.That(heroAbilities.AddAbility(spireData), Is.True);
            var spire = heroAbilities.GetActiveAbility<SkyfallSpireAbility>();
            spire.enabled = false;
            for (int i = 0; i < 8; i++) waves.DebugSpawnEnemyNearHero(slime, 5f + (i % 2) * 0.5f, hpScale: 50f);
            yield return WaitFrames(3);
            Physics.SyncTransforms();
            Assert.That(spire.Fire(), Is.GreaterThan(0));
            float telegraph = 0f;
            while (spire.GetSpireHeight(0) < 0f && telegraph < 2f)
            {
                telegraph += Time.deltaTime;
                spire.StepStrikes(Time.deltaTime);
                yield return null;
            }
            Assert.That(telegraph, Is.GreaterThan(spireData.telegraphDelay - spireData.fallDuration - 0.1f), "Hidden until the fall");
            while (spire.GetSpireHeight(0) > 2.5f)
            {
                spire.StepStrikes(0.01f);
                yield return null;
            }
            yield return Capture($"21_20f_review_spire_{suffix}.png");
            spire.StepStrikes(1f);
            heroAbilities.ClearAllForAttract();
            waves.DespawnAllActiveEnemies();
            yield return WaitFrames(4);

            // 4. Dragon Whelp: three dragons over a few enemies, after a couple of drops.
            var dragonData = Load<MiniDragonAbilityData>(Abilities + "MiniDragonData.asset");
            Assert.That(heroAbilities.AddAbility(dragonData), Is.True);
            Assert.That(heroAbilities.UpgradeAbility(dragonData.id, ModifierType.Count, 1f), Is.True);
            Assert.That(heroAbilities.UpgradeAbility(dragonData.id, ModifierType.Count, 1f), Is.True);
            for (int i = 0; i < 10; i++) waves.DebugSpawnEnemyNearHero(slime, 4f + (i % 3), hpScale: 50f);
            yield return new WaitForSeconds(2.2f);
            yield return Capture($"21_20f_review_dragon_{suffix}.png");
        }

        [UnityTest, Explicit("Switches the Game view size and writes screenshots; run by hand")]
        public IEnumerator Capture2120gFrames()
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
            profile.tier = BalanceBotMetaTier.Fresh;
            profile.profileId = "Fresh";
            var randomState = UnityEngine.Random.state;
            Directory.CreateDirectory(OutputDirectory);
            try
            {
                foreach (Vector2Int size in Sizes)
                {
                    Assert.That(SelectGameViewSize(size.x, size.y), Is.True, $"Game view {size.x}x{size.y}");
                    yield return WaitFrames(8);
                    string suffix = $"{size.x}x{size.y}";

                    SaveData fresh = profile.BuildSaveData("knight");
                    fresh.totalRuns = 1;
                    foreach (AchievementData achievement in Resources.LoadAll<AchievementData>("Achievements"))
                        if (!string.IsNullOrEmpty(achievement.id) && !fresh.completedAchievements.Contains(achievement.id))
                            fresh.completedAchievements.Add(achievement.id);
                    save.ReplaceDataInMemory(fresh, saveToActiveStorage: true);

                    UnityEngine.Random.InitState(Seed);
                    ArenaGenerator.SetNextRunSeedOverride(Seed);
                    if (RootServices.TryResolve<RunLaunchContext>(out var launch)) launch.SetNormal();
                    yield return SceneManager.LoadSceneAsync("Gameplay");
                    var game = Object.FindAnyObjectByType<GameManager>();
                    for (int frame = 0; frame < 240 && game.CurrentState != GameState.Playing; frame++) yield return null;
                    Assert.That(game.CurrentState, Is.EqualTo(GameState.Playing));
                    Assert.That(Screen.width, Is.EqualTo(size.x));

                    yield return Capture2120gRun(game, suffix);
                }
            }
            finally
            {
                ArenaGenerator.SetNextRunSeedOverride(null);
                audio?.SetRequiresUserGestureForTesting(false);
                UnityEngine.Random.state = randomState;
                Object.Destroy(profile);
                SelectGameViewSize(1080, 1920);
            }
        }

        private static IEnumerator Capture2120gRun(GameManager game, string suffix)
        {
            var scope = Object.FindAnyObjectByType<GameLifetimeScope>();
            var startGate = scope.Container.Resolve<RunStartGate>();
            startGate.Release();

            var hero = Object.FindAnyObjectByType<HeroHealth>();
            hero.SetGodMode(true);
            Object.FindAnyObjectByType<HeroExperience>().enabled = false;
            var waves = Object.FindAnyObjectByType<EnemySpawner>();
            waves.SetSpawnFrozen(true);
            waves.DespawnAllActiveEnemies();

            var heroAbilities = Object.FindAnyObjectByType<HeroAbilities>();
            Assert.That(heroAbilities, Is.Not.Null);
            yield return WaitFrames(4);

            // 1. LevelUp showing EarthSpikesCard (NEW ACTIVE + physical Shatter) + Count + Damage modifiers
            var cardUI = Object.FindAnyObjectByType<CardSelectionUI>(FindObjectsInactive.Include);
            Assert.That(game.PauseForLevelUp(), Is.True);
            var spikesCard = Load<CardData>(Cards + "EarthSpikesCard.asset");
            var countCard = Load<CardData>(Cards + "EarthSpikesMod_Count.asset");
            var dmgCard = Load<CardData>(Cards + "EarthSpikesMod_Damage.asset");
            var offer = new List<CardData> { spikesCard, countCard, dmgCard };
            cardUI.ShowCards(offer, _ => { });
            yield return WaitRealtime(0.8f);
            AssertTextsAboveMinSize(cardUI.transform, $"LevelUp2120g {suffix}");
            yield return Capture($"21_20g_levelup_{suffix}.png");
            cardUI.Hide();
            game.ResumeFromLevelUp();
            yield return WaitFrames(4);

            // 2. Combat frame: equip Earth Spikes (5 spikes), spawn enemies around hero, trigger eruption
            var spikesData = Load<EarthSpikesAbilityData>(Abilities + "EarthSpikesData.asset");
            Assert.That(heroAbilities.AddAbility(spikesData), Is.True);
            Assert.That(heroAbilities.UpgradeAbility("EarthSpikes", ModifierType.Count, 1f), Is.True);
            Assert.That(heroAbilities.UpgradeAbility("EarthSpikes", ModifierType.Count, 1f), Is.True);
            Assert.That(heroAbilities.UpgradeAbility("EarthSpikes", ModifierType.Radius, 0.4f), Is.True);
            var spikes = heroAbilities.GetActiveAbility<EarthSpikesAbility>();
            Assert.That(spikes, Is.Not.Null);

            EnemyData slimeData = AssetDatabase.LoadAssetAtPath<EnemyData>("Assets/_ScriptableObjects/Enemies/SlimeData.asset")
                ?? AssetDatabase.LoadAssetAtPath<EnemyData>("Assets/_ScriptableObjects/Enemies/GoblinRaiderData.asset");
            Assert.That(slimeData, Is.Not.Null, "Need an enemy asset to show Earth Spikes erupting under enemies");
            for (int i = 0; i < 8; i++)
            {
                waves.DebugSpawnEnemyNearHero(slimeData, 3.2f + (i % 3) * 0.9f, hpScale: 5f);
            }
            yield return null;
            Physics.SyncTransforms();

            // Wait for EarthSpikes.Update() to erupt naturally on ready cooldown, then capture mid-hold.
            float waited = 0f;
            while (spikes.ActiveSpikeCount == 0 && waited < 1f)
            {
                waited += Time.deltaTime;
                yield return null;
            }
            Assert.That(spikes.ActiveSpikeCount, Is.EqualTo(5), "Should erupt 5 Earth Spikes under enemies");
            yield return new WaitForSeconds(0.10f);
            Assert.That(spikes.ActiveSpikeCount, Is.EqualTo(5));
            yield return Capture($"21_20g_combat_{suffix}.png");
        }

        private static void PrepareSave(SaveManager save, BalanceBotMetaProfile profile)
        {
            save.ReplaceDataInMemory(profile.BuildSaveData("knight"), saveToActiveStorage: true);
            save.SetTalentLevel("loot_start_level", 0, saveImmediately: false);
            foreach (AchievementData achievement in Resources.LoadAll<AchievementData>("Achievements"))
                if (!string.IsNullOrEmpty(achievement.id) && !save.Data.completedAchievements.Contains(achievement.id))
                    save.Data.completedAchievements.Add(achievement.id);
        }

        private static IEnumerator CaptureRun(GameManager game, string suffix)
        {
            var scope = Object.FindAnyObjectByType<GameLifetimeScope>();
            var stats = scope.Container.Resolve<HeroRuntimeStats>();

            var hero = Object.FindAnyObjectByType<HeroHealth>();
            hero.SetGodMode(true);
            Object.FindAnyObjectByType<HeroExperience>().enabled = false;
            var waves = Object.FindAnyObjectByType<EnemySpawner>();
            waves.SetSpawnFrozen(true);
            waves.DespawnAllActiveEnemies();

            var heroAbilities = Object.FindAnyObjectByType<HeroAbilities>();
            Assert.That(heroAbilities, Is.Not.Null);
            heroAbilities.AddAbility(Load<AbilityData>(Abilities + "IronSkinData.asset"));
            heroAbilities.AddAbility(Load<AbilityData>(Abilities + "TitanHeartData.asset"));
            yield return WaitFrames(4);

            // 1. LevelUp showing the 21.20d passive modifier cards
            var cardUI = Object.FindAnyObjectByType<CardSelectionUI>(FindObjectsInactive.Include);
            Assert.That(game.PauseForLevelUp(), Is.True);
            var offer = new List<CardData>
            {
                Load<CardData>(Cards + "IronSkinMod.asset"),
                Load<CardData>(Cards + "IronSkinMod_BossResist.asset"),
                Load<CardData>(Cards + "TitanHeartMod_FireResist.asset")
            };
            cardUI.ShowCards(offer, _ => { });
            yield return WaitRealtime(0.8f);
            AssertTextsAboveMinSize(cardUI.transform, $"LevelUp {suffix}");
            yield return Capture($"21_20d_levelup_{suffix}.png");
            cardUI.Hide();
            game.ResumeFromLevelUp();
            yield return WaitFrames(4);

            // 2. Pause Reaction Codex scrolled to "On you" with 150% fire / 50% poison & lightning
            stats.SetElementalProtection(0.5f);
            stats.AddElementResistancePercent(Element.Fire, 100f);
            var pause = Object.FindAnyObjectByType<PauseMenuUI>(FindObjectsInactive.Include);
            pause.OnPauseClicked();
            yield return WaitRealtime(0.5f);
            pause.OnReactionsClicked();
            yield return WaitRealtime(0.4f);
            Assert.That(pause.IsReactionCodexOpen, Is.True);
            var scroll = pause.ReactionCodex.Card.GetComponent<ScrollRect>();
            scroll.verticalNormalizedPosition = 0f;
            yield return WaitFrames(4);
            AssertTextsAboveMinSize(pause.ReactionCodex.transform, $"Codex {suffix}");
            yield return Capture($"21_20d_codex_{suffix}.png");
        }

        private static void AssertTextsAboveMinSize(Transform root, string context)
        {
            float minSize = UiTheme.Current != null ? UiTheme.Current.minTextSize : 24f;
            foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(includeInactive: false))
            {
                if (!text.isActiveAndEnabled || string.IsNullOrWhiteSpace(text.text)) continue;
                Assert.That(text.fontSize, Is.GreaterThanOrEqualTo(minSize - 0.01f),
                    $"{context}: {text.name} fontSize={text.fontSize} < minTextSize={minSize} ('{text.text}')");
            }
        }

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(asset, Is.Not.Null, path);
            return asset;
        }

        private static bool SelectGameViewSize(int width, int height)
        {
            Type presets = Type.GetType("ProjectB.EditorScripts.GameViewPresets, ProjectB.Editor");
            MethodInfo select = presets?.GetMethod("SelectSize", BindingFlags.Public | BindingFlags.Static);
            return select != null && (bool)select.Invoke(null, new object[] { width, height });
        }

        private static IEnumerator WaitFrames(int frames)
        {
            for (int i = 0; i < frames; i++) yield return null;
        }

        private static IEnumerator WaitRealtime(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        private static IEnumerator Capture(string fileName)
        {
            yield return new WaitForEndOfFrame();
            Texture2D texture = ScreenCapture.CaptureScreenshotAsTexture();
            string path = Path.Combine(OutputDirectory, fileName);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Debug.Log($"[LevelUpCardFrames] {path} {texture.width}x{texture.height}");
            Object.Destroy(texture);
        }
    }
}
#endif

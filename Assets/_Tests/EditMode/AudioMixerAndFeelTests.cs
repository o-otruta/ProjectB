using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Meta;

namespace ProjectB.Tests.EditMode
{
    public class AudioMixerAndFeelTests
    {
        private bool hadOriginalSave;
        private string originalSaveJson;
        private SaveManager saveManager;
        private readonly List<UnityEngine.Object> createdObjects = new List<UnityEngine.Object>();

        [SetUp]
        public void SetUp()
        {
            hadOriginalSave = PlayerPrefs.HasKey(SaveManager.SAVE_KEY);
            originalSaveJson = hadOriginalSave ? PlayerPrefs.GetString(SaveManager.SAVE_KEY) : null;
            PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            saveManager = new SaveManager(new InMemorySaveStorage());
            saveManager.Data.sfxVolume = 1f;
            saveManager.Data.musicVolume = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            saveManager?.Dispose();
            for (int i = createdObjects.Count - 1; i >= 0; i--)
            {
                if (createdObjects[i] != null) UnityEngine.Object.DestroyImmediate(createdObjects[i]);
            }
            createdObjects.Clear();

            if (hadOriginalSave) PlayerPrefs.SetString(SaveManager.SAVE_KEY, originalSaveJson);
            else PlayerPrefs.DeleteKey(SaveManager.SAVE_KEY);
            PlayerPrefs.Save();
        }

        private AudioClip MakeClip(string name, float seconds = 0.25f)
        {
            int samples = Mathf.Max(441, Mathf.RoundToInt(44100 * seconds));
            var clip = AudioClip.Create(name, samples, 1, 44100, false);
            createdObjects.Add(clip);
            return clip;
        }

        private AudioCatalog MakeTestCatalog(Action<AudioCatalog> configure = null)
        {
            var cat = ScriptableObject.CreateInstance<AudioCatalog>();
            cat.sfxBaseVolume = 1f;
            cat.musicBaseVolume = 1f;
            cat.voicePoolSize = 24;
            cat.densityWindowSeconds = 0.25f;
            cat.densityMinGain = 0.25f;
            cat.pitchLadderMaxSemitones = 12;
            cat.pitchLadderResetSeconds = 0.6f;
            cat.musicCrossfadeDuration = 0.75f;
            cat.attractModeSfxMultiplier = 0.2f;
            cat.onsetGainBudget = 0f; // Off unless a test covers it: other tests check single-voice gains.
            cat.categories = new[]
            {
                new SfxCategoryConfig { category = SfxCategory.Ui, volume = 1f, maxVoices = 3 },
                new SfxCategoryConfig { category = SfxCategory.Hit, volume = 1f, maxVoices = 3 },
                new SfxCategoryConfig { category = SfxCategory.Death, volume = 1f, maxVoices = 3 },
                new SfxCategoryConfig { category = SfxCategory.Pickup, volume = 1f, maxVoices = 4 },
                new SfxCategoryConfig { category = SfxCategory.Big, volume = 1f, maxVoices = 4 },
                new SfxCategoryConfig { category = SfxCategory.Hero, volume = 1f, maxVoices = 4 },
            };
            configure?.Invoke(cat);
            cat.RebuildLookup();
            createdObjects.Add(cat);
            return cat;
        }

        [Test]
        public void AudioCatalog_AssetHasAll25SfxEntries_MultiVariants_AndCategoryConfigs()
        {
            var catalog = Resources.Load<AudioCatalog>(AudioManager.CATALOG_RESOURCE_PATH);
            Assert.IsNotNull(catalog, "AudioCatalog.asset missing in Resources.");

            foreach (SfxType sfx in Enum.GetValues(typeof(SfxType)))
            {
                SfxEntry entry = catalog.GetEntry(sfx);
                Assert.IsNotNull(entry, $"Missing SfxEntry for {sfx}");
                Assert.IsNotNull(entry.clips, $"Null clips array for {sfx}");
                Assert.GreaterOrEqual(entry.clips.Length, 1, $"Empty clips array for {sfx}");
                for (int i = 0; i < entry.clips.Length; i++)
                {
                    Assert.IsNotNull(entry.clips[i], $"Null clip at index {i} for {sfx}");
                    Assert.AreEqual(AudioDataLoadState.Loaded, entry.clips[i].loadState, $"SFX clip {entry.clips[i].name} for {sfx} failed to load");
                }
            }

            foreach (MusicType m in new[] { MusicType.Menu, MusicType.Gameplay, MusicType.Boss })
            {
                AudioClip musicClip = catalog.GetMusicClip(m);
                Assert.IsNotNull(musicClip, $"Missing music clip for {m}");
                Assert.AreEqual(AudioDataLoadState.Loaded, musicClip.loadState, $"Music clip {musicClip.name} failed to load");
            }

            Assert.GreaterOrEqual(catalog.GetEntry(SfxType.Hit).clips.Length, 5, "Hit should have 5-6 variants");
            Assert.GreaterOrEqual(catalog.GetEntry(SfxType.CritHit).clips.Length, 3, "CritHit should have multiple variants");
            Assert.GreaterOrEqual(catalog.GetEntry(SfxType.EnemyDeath).clips.Length, 4, "EnemyDeath should have 4 variants");
            Assert.GreaterOrEqual(catalog.GetEntry(SfxType.EnemyDeathHeavy).clips.Length, 4, "EnemyDeathHeavy should have 4 variants");
            Assert.IsTrue(catalog.GetEntry(SfxType.XpPickup).usePitchLadder, "XpPickup should enable pitch ladder");
            Assert.AreEqual(0f, catalog.attractModeSfxMultiplier, 0.0001f, "Attract mode combat SFX must be muted (0) per author choice");

            foreach (SfxCategory cat in Enum.GetValues(typeof(SfxCategory)))
            {
                SfxCategoryConfig cfg = catalog.GetCategoryConfig(cat);
                Assert.IsNotNull(cfg, $"Missing category config for {cat}");
                Assert.Greater(cfg.maxVoices, 0);
            }
        }

        [Test]
        public void AudioManager_EnforcesPerTypeAndPerCategoryVoiceLimits_AndStealsByPriority()
        {
            AudioClip hitClip = MakeClip("hit", 0.5f);
            AudioClip critClip = MakeClip("crit", 0.5f);

            AudioCatalog cat = MakeTestCatalog(c =>
            {
                c.categories = new[]
                {
                    new SfxCategoryConfig { category = SfxCategory.Hit, volume = 1f, maxVoices = 3 }
                };
                c.sfxEntries = new[]
                {
                    new SfxEntry
                    {
                        type = SfxType.Hit,
                        clips = new[] { hitClip },
                        category = SfxCategory.Hit,
                        volume = 1f,
                        minInterval = 0f,
                        maxVoices = 2,
                        priority = 20,
                        useDensityAttenuation = false
                    },
                    new SfxEntry
                    {
                        type = SfxType.CritHit,
                        clips = new[] { critClip },
                        category = SfxCategory.Hit,
                        volume = 1f,
                        minInterval = 0f,
                        maxVoices = 2,
                        priority = 60,
                        useDensityAttenuation = false
                    }
                };
            });

            using var audio = new AudioManager(saveManager, cat);
            audio.SetManualTimeForTesting(0f);

            // Hit cap = 2: 1st and 2nd play, 3rd (same priority, recent) drops due to per-type cap
            Assert.AreEqual(SfxPlayOutcome.Played, audio.PlaySfxDetailed(SfxType.Hit).Outcome);
            audio.AdvanceManualTimeForTesting(0.01f);
            Assert.AreEqual(SfxPlayOutcome.Played, audio.PlaySfxDetailed(SfxType.Hit).Outcome);
            audio.AdvanceManualTimeForTesting(0.01f);
            Assert.AreEqual(SfxPlayOutcome.DroppedVoiceLimit, audio.PlaySfxDetailed(SfxType.Hit).Outcome);
            Assert.AreEqual(2, audio.GetActiveVoiceCount(SfxType.Hit));

            // Hit category cap = 3: 1 Crit fits cleanly, 2nd Crit (higher priority=60) steals from Hit (priority=20)
            audio.AdvanceManualTimeForTesting(0.01f);
            Assert.AreEqual(SfxPlayOutcome.Played, audio.PlaySfxDetailed(SfxType.CritHit).Outcome);
            Assert.AreEqual(3, audio.GetActiveVoiceCount(SfxCategory.Hit));

            audio.AdvanceManualTimeForTesting(0.01f);
            SfxPlayResult stealRes = audio.PlaySfxDetailed(SfxType.CritHit);
            Assert.AreEqual(SfxPlayOutcome.Stolen, stealRes.Outcome);
            Assert.AreEqual(3, audio.GetActiveVoiceCount(SfxCategory.Hit));
            Assert.AreEqual(1, audio.GetActiveVoiceCount(SfxType.Hit));
            Assert.AreEqual(2, audio.GetActiveVoiceCount(SfxType.CritHit));
        }

        [Test]
        public void AudioManager_DensityAttenuation_ReducesVolumeBySqrtN_AndRecoversAfterWindow()
        {
            AudioClip clip = MakeClip("hit", 0.03f);
            AudioCatalog cat = MakeTestCatalog(c =>
            {
                c.densityWindowSeconds = 0.25f;
                c.densityMinGain = 0.25f;
                c.sfxEntries = new[]
                {
                    new SfxEntry
                    {
                        type = SfxType.Hit,
                        clips = new[] { clip },
                        category = SfxCategory.Hit,
                        volume = 1f,
                        minInterval = 0f,
                        maxVoices = 8,
                        priority = 20,
                        useDensityAttenuation = true
                    }
                };
            });

            using var audio = new AudioManager(saveManager, cat);
            audio.SetManualTimeForTesting(0f);

            SfxPlayResult r1 = audio.PlaySfxDetailed(SfxType.Hit, 1f, false);
            audio.AdvanceManualTimeForTesting(0.04f);
            SfxPlayResult r2 = audio.PlaySfxDetailed(SfxType.Hit, 1f, false);
            audio.AdvanceManualTimeForTesting(0.04f);
            SfxPlayResult r3 = audio.PlaySfxDetailed(SfxType.Hit, 1f, false);
            audio.AdvanceManualTimeForTesting(0.04f);
            SfxPlayResult r4 = audio.PlaySfxDetailed(SfxType.Hit, 1f, false);

            Assert.AreEqual(1.0f, r1.Volume, 0.001f);
            Assert.AreEqual(1f / Mathf.Sqrt(2f), r2.Volume, 0.001f);
            Assert.AreEqual(1f / Mathf.Sqrt(3f), r3.Volume, 0.001f);
            Assert.AreEqual(0.5f, r4.Volume, 0.001f);

            // Advance past 0.25s density window -> recovers to 1.0
            audio.AdvanceManualTimeForTesting(0.30f);
            SfxPlayResult recovered = audio.PlaySfxDetailed(SfxType.Hit, 1f, false);
            Assert.AreEqual(1.0f, recovered.Volume, 0.001f);
        }

        [Test]
        public void AudioManager_VariantSelection_NeverRepeatsConsecutiveClip()
        {
            AudioClip c0 = MakeClip("h0", 0.02f);
            AudioClip c1 = MakeClip("h1", 0.02f);
            AudioClip c2 = MakeClip("h2", 0.02f);

            AudioCatalog cat = MakeTestCatalog(c =>
            {
                c.sfxEntries = new[]
                {
                    new SfxEntry
                    {
                        type = SfxType.Hit,
                        clips = new[] { c0, c1, c2 },
                        category = SfxCategory.Hit,
                        volume = 1f,
                        minInterval = 0f,
                        maxVoices = 8,
                        priority = 20,
                        useDensityAttenuation = false
                    }
                };
            });

            using var audio = new AudioManager(saveManager, cat);
            audio.SetManualTimeForTesting(0f);
            audio.SetRandomSeedForTesting(12345u);

            int prevIndex = -1;
            for (int i = 0; i < 40; i++)
            {
                SfxPlayResult res = audio.PlaySfxDetailed(SfxType.Hit, 1f, false);
                Assert.AreEqual(SfxPlayOutcome.Played, res.Outcome);
                Assert.AreNotEqual(prevIndex, res.VariantIndex, $"Repeated variant {res.VariantIndex} on iteration {i}");
                prevIndex = res.VariantIndex;
                audio.AdvanceManualTimeForTesting(0.05f);
            }
        }

        [Test]
        public void AudioManager_XpPickupPitchLadder_RisesBySemitoneUpTo12_AndResetsAfterPause()
        {
            AudioClip xpClip = MakeClip("xp", 0.04f);
            AudioCatalog cat = MakeTestCatalog(c =>
            {
                c.pitchLadderMaxSemitones = 12;
                c.pitchLadderResetSeconds = 0.6f;
                c.sfxEntries = new[]
                {
                    new SfxEntry
                    {
                        type = SfxType.XpPickup,
                        clips = new[] { xpClip },
                        category = SfxCategory.Pickup,
                        volume = 1f,
                        pitchMin = 1f,
                        pitchMax = 1f,
                        minInterval = 0f,
                        maxVoices = 8,
                        priority = 25,
                        useDensityAttenuation = false,
                        usePitchLadder = true
                    }
                };
            });

            using var audio = new AudioManager(saveManager, cat);
            audio.SetManualTimeForTesting(0f);

            for (int step = 0; step <= 14; step++)
            {
                SfxPlayResult res = audio.PlaySfxDetailed(SfxType.XpPickup, 1f, randomizePitch: false);
                int expectedSemitones = Mathf.Min(12, step);
                float expectedPitch = Mathf.Pow(2f, expectedSemitones / 12f);
                Assert.AreEqual(expectedSemitones, res.LadderStep);
                Assert.AreEqual(expectedPitch, res.Pitch, 0.001f);
                audio.AdvanceManualTimeForTesting(0.1f);
            }

            // Pause > 0.6s resets ladder back to step 0 (pitch 1.0)
            audio.AdvanceManualTimeForTesting(0.65f);
            SfxPlayResult afterPause = audio.PlaySfxDetailed(SfxType.XpPickup, 1f, randomizePitch: false);
            Assert.AreEqual(0, afterPause.LadderStep);
            Assert.AreEqual(1.0f, afterPause.Pitch, 0.001f);
        }

        [Test]
        public void AudioManager_MusicCrossfade_BlendsOverConfiguredDuration()
        {
            AudioClip menuClip = MakeClip("menu", 5f);
            AudioClip gameClip = MakeClip("game", 5f);
            AudioCatalog cat = MakeTestCatalog(c =>
            {
                c.menuMusicClip = menuClip;
                c.gameplayMusicClip = gameClip;
                c.musicBaseVolume = 0.8f;
                c.musicCrossfadeDuration = 0.8f;
            });

            using var audio = new AudioManager(saveManager, cat);
            audio.SetRequiresUserGestureForTesting(false);
            audio.InitializePreviewHostForEditor(ensureListener: false);

            audio.PlayMusic(MusicType.Menu);
            Assert.IsFalse(audio.IsCrossfading);
            Assert.AreEqual(0.8f, audio.ActiveMusicSourceVolume, 0.001f);

            audio.PlayMusic(MusicType.Gameplay);
            Assert.IsTrue(audio.IsCrossfading);
            Assert.AreEqual(0f, audio.ActiveMusicSourceVolume, 0.001f);
            Assert.AreEqual(0.8f, audio.OutgoingMusicSourceVolume, 0.001f);

            audio.Tick(0.4f);
            Assert.IsTrue(audio.IsCrossfading);
            Assert.AreEqual(0.5f, audio.MusicCrossfadeProgress, 0.001f);
            Assert.AreEqual(0.4f, audio.ActiveMusicSourceVolume, 0.001f);
            Assert.AreEqual(0.4f, audio.OutgoingMusicSourceVolume, 0.001f);

            audio.Tick(0.5f);
            Assert.IsFalse(audio.IsCrossfading);
            Assert.AreEqual(0.8f, audio.ActiveMusicSourceVolume, 0.001f);
            Assert.AreEqual(0f, audio.OutgoingMusicSourceVolume, 0.001f);
        }

        [Test]
        public void AudioManager_MusicTrackVolume_ScalesEachTrackThroughCrossfade()
        {
            AudioClip gameClip = MakeClip("game", 5f);
            AudioClip bossClip = MakeClip("boss", 5f);
            AudioCatalog cat = MakeTestCatalog(c =>
            {
                c.gameplayMusicClip = gameClip;
                c.bossMusicClip = bossClip;
                c.musicBaseVolume = 0.8f;
                c.musicCrossfadeDuration = 0.8f;
                c.bossMusicVolume = 0.5f;
            });

            using var audio = new AudioManager(saveManager, cat);
            audio.SetRequiresUserGestureForTesting(false);
            audio.InitializePreviewHostForEditor(ensureListener: false);

            audio.PlayMusic(MusicType.Gameplay);
            Assert.AreEqual(0.8f, audio.ActiveMusicSourceVolume, 0.001f);

            audio.PlayMusic(MusicType.Boss);
            audio.Tick(0.4f);
            Assert.AreEqual(0.2f, audio.ActiveMusicSourceVolume, 0.001f, "Incoming boss track keeps its own gain mid-fade.");
            Assert.AreEqual(0.4f, audio.OutgoingMusicSourceVolume, 0.001f, "Outgoing gameplay track keeps its own gain mid-fade.");

            audio.Tick(0.5f);
            Assert.AreEqual(0.4f, audio.ActiveMusicSourceVolume, 0.001f);

            audio.SetMusicDucked(true);
            Assert.AreEqual(0.2f, audio.ActiveMusicSourceVolume, 0.001f, "Ducking multiplies the track gain.");

            audio.SetMusicDucked(false);
            audio.PlayMusic(MusicType.Gameplay);
            audio.Tick(1f);
            Assert.AreEqual(0.8f, audio.ActiveMusicSourceVolume, 0.001f, "Returning to gameplay music restores its gain.");
        }

        [Test]
        public void AudioManager_MapGameplayMusic_ReplacesCatalogTrackAndRestartKeepsIt()
        {
            AudioClip forest = MakeClip("forest", 5f);
            AudioClip swamp = MakeClip("swamp", 5f);
            AudioClip boss = MakeClip("boss", 5f);
            AudioCatalog cat = MakeTestCatalog(c =>
            {
                c.gameplayMusicClip = forest;
                c.bossMusicClip = boss;
                c.musicBaseVolume = 0.8f;
                c.musicCrossfadeDuration = 0.8f;
            });

            using var audio = new AudioManager(saveManager, cat);
            audio.SetRequiresUserGestureForTesting(false);
            audio.InitializePreviewHostForEditor(ensureListener: false);

            audio.SetGameplayMusic(swamp, 0.5f);
            audio.PlayMusic(MusicType.Gameplay);
            Assert.AreSame(swamp, audio.ActiveMusicClip, "A map with its own music plays it as the gameplay track.");
            Assert.AreEqual(0.4f, audio.ActiveMusicSourceVolume, 0.001f, "The map's gain replaces the catalog's.");

            audio.PlayMusic(MusicType.Boss);
            audio.Tick(1f);
            Assert.AreSame(boss, audio.ActiveMusicClip, "The boss track stays shared.");
            audio.PlayMusic(MusicType.Gameplay);
            audio.Tick(1f);
            Assert.AreSame(swamp, audio.ActiveMusicClip, "After the boss the map's track comes back.");

            // Restart on the same map: the old scope clears quietly, the new one sets the same track.
            audio.SetGameplayMusic(null, switchNow: false);
            Assert.AreSame(swamp, audio.ActiveMusicClip, "Clearing without switching leaves the playing track.");
            audio.SetGameplayMusic(swamp, 0.5f);
            Assert.IsFalse(audio.IsCrossfading, "The same track is not crossfaded into itself.");

            // A run on a map without its own music.
            audio.SetGameplayMusic(null);
            audio.Tick(1f);
            Assert.AreSame(forest, audio.ActiveMusicClip, "Without a map track the catalog's gameplay track plays.");
        }

        [Test]
        public void MapData_OwnMusic_SwampAndIceHaveIt_ForestUsesCatalog()
        {
            var forest = Resources.Load<ProjectB.Data.MapData>("Maps/Map_NightForest");
            var swamp = Resources.Load<ProjectB.Data.MapData>("Maps/Map_PoisonSwamp");
            var ice = Resources.Load<ProjectB.Data.MapData>("Maps/Map_IceWaste");
            Assert.IsNull(forest.gameplayMusic, "The forest keeps AudioCatalog.gameplayMusicClip.");
            Assert.IsNotNull(swamp.gameplayMusic);
            Assert.IsNotNull(ice.gameplayMusic);
            Assert.Greater(swamp.gameplayMusic.length, 40f, "Map loops are 40–60 s, not the 8 s forest loop.");
            Assert.Greater(ice.gameplayMusic.length, 40f);
        }

        [Test]
        public void AudioManager_OnsetBudget_ScalesVoicesThatStartTogether()
        {
            SfxType[] types = { SfxType.Explosion, SfxType.LevelUp, SfxType.BossSpawn, SfxType.Fanfare };
            AudioCatalog cat = MakeTestCatalog(c =>
            {
                c.onsetGainBudget = 2f;
                c.onsetWindowSeconds = 0.035f;
                c.categories[4].maxVoices = 8;
                c.sfxEntries = new SfxEntry[types.Length];
                for (int i = 0; i < types.Length; i++)
                {
                    c.sfxEntries[i] = new SfxEntry
                    {
                        type = types[i], clips = new[] { MakeClip("big" + i, 0.5f) }, category = SfxCategory.Big,
                        volume = 1f, minInterval = 0f, maxVoices = 2, useDensityAttenuation = false
                    };
                }
            });

            using var audio = new AudioManager(saveManager, cat);
            audio.SetRequiresUserGestureForTesting(false);
            audio.InitializePreviewHostForEditor(ensureListener: false);
            audio.SetManualTimeForTesting(0f);

            Assert.AreEqual(1f, audio.PlaySfxDetailed(types[0], 1f, randomizePitch: false).Volume, 0.001f);
            Assert.AreEqual(1f, audio.PlaySfxDetailed(types[1], 1f, randomizePitch: false).Volume, 0.001f, "Two voices fit the budget.");
            Assert.AreEqual(2f / 3f, audio.PlaySfxDetailed(types[2], 1f, randomizePitch: false).Volume, 0.001f,
                "The third onset scales the group of three to the budget.");
            Assert.AreEqual(2f / 3f, audio.PlaySfxDetailed(types[3], 1f, randomizePitch: false).Volume, 0.001f);

            audio.AdvanceManualTimeForTesting(0.05f);
            Assert.AreEqual(1f, audio.PlaySfxDetailed(types[0], 1f, randomizePitch: false).Volume, 0.001f,
                "A voice after the onset window plays at full gain.");
        }

        [Test]
        public void AudioManager_AttractModeSfxMultiplier_ScalesGameplayWithoutAffectingUi()
        {
            AudioClip hitClip = MakeClip("hit", 0.05f);
            AudioClip uiClip = MakeClip("ui", 0.05f);
            AudioCatalog cat = MakeTestCatalog(c =>
            {
                c.sfxEntries = new[]
                {
                    new SfxEntry { type = SfxType.Hit, clips = new[] { hitClip }, category = SfxCategory.Hit, volume = 1f, minInterval = 0f, useDensityAttenuation = false },
                    new SfxEntry { type = SfxType.UiClick, clips = new[] { uiClip }, category = SfxCategory.Ui, volume = 1f, minInterval = 0f, useDensityAttenuation = false }
                };
            });

            using var audio = new AudioManager(saveManager, cat);
            audio.SetManualTimeForTesting(0f);
            audio.SetGameplaySfxMultiplier(0.2f);

            SfxPlayResult hitRes = audio.PlaySfxDetailed(SfxType.Hit, 1f, false);
            SfxPlayResult uiRes = audio.PlaySfxDetailed(SfxType.UiClick, 1f, false);

            Assert.AreEqual(0.2f, hitRes.Volume, 0.001f);
            Assert.AreEqual(1.0f, uiRes.Volume, 0.001f);

            audio.SetGameplaySfxMultiplier(0f);
            SfxPlayResult mutedHitRes = audio.PlaySfxDetailed(SfxType.Hit, 1f, false);
            SfxPlayResult activeUiRes = audio.PlaySfxDetailed(SfxType.UiClick, 1f, false);

            Assert.AreEqual(SfxPlayOutcome.DroppedSilent, mutedHitRes.Outcome);
            Assert.AreEqual(SfxPlayOutcome.Played, activeUiRes.Outcome);
            Assert.AreEqual(1.0f, activeUiRes.Volume, 0.001f);
        }

        [Test]
        public void AudioManager_OffscreenViewportAttenuation_ReducesAndCullsOutsideFrustum()
        {
            Assert.AreEqual(1.0f, AudioManager.ComputeViewportAttenuation(new Vector3(0.5f, 0.5f, 10f), 0.04f, 0.20f, 0.20f), 0.001f);
            Assert.AreEqual(1.0f, AudioManager.ComputeViewportAttenuation(new Vector3(1.03f, 0.5f, 10f), 0.04f, 0.20f, 0.20f), 0.001f);
            Assert.AreEqual(0.6f, AudioManager.ComputeViewportAttenuation(new Vector3(1.12f, 0.5f, 10f), 0.04f, 0.20f, 0.20f), 0.001f);
            Assert.AreEqual(0.0f, AudioManager.ComputeViewportAttenuation(new Vector3(1.22f, 0.5f, 10f), 0.04f, 0.20f, 0.20f), 0.001f);
            Assert.AreEqual(0.0f, AudioManager.ComputeViewportAttenuation(new Vector3(0.5f, 0.5f, -1f), 0.04f, 0.20f, 0.20f), 0.001f);
        }

        [Test]
        public void AudioManager_CombatBurst_AllocatesZeroGcBytes()
        {
            var catalog = Resources.Load<AudioCatalog>(AudioManager.CATALOG_RESOURCE_PATH);
            Assert.IsNotNull(catalog);

            using var audio = new AudioManager(saveManager, catalog);
            audio.SetManualTimeForTesting(0f);

            // Warm up all branches once
            audio.PlaySfxDetailed(SfxType.Hit, 1f, true);
            audio.PlaySfxDetailed(SfxType.CritHit, 1f, true);
            audio.PlaySfxDetailed(SfxType.EnemyDeath, 1f, true);
            audio.PlaySfxDetailed(SfxType.EnemyDeathHeavy, 1f, true);
            audio.PlaySfxDetailed(SfxType.XpPickup, 1f, true);
            audio.Tick(0.016f);
            audio.AdvanceManualTimeForTesting(1.0f);

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 60; i++)
            {
                audio.AdvanceManualTimeForTesting(0.05f);
                audio.PlaySfxDetailed(SfxType.Hit, 1f, true);
                if (i % 6 == 0) audio.PlaySfxDetailed(SfxType.CritHit, 1f, true);
                if (i % 3 == 0) audio.PlaySfxDetailed(i % 12 == 0 ? SfxType.EnemyDeathHeavy : SfxType.EnemyDeath, 1f, true);
                if (i % 2 == 0) audio.PlaySfxDetailed(SfxType.XpPickup, 1f, true);
                audio.Tick(0.05f);
            }
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted

            Assert.AreEqual(0, allocations, $"Combat audio mixing must not allocate on the managed heap (allocated {allocations} times).");
        }
    }
}

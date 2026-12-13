using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using ProjectB.Data;

namespace ProjectB.EditorScripts
{
    /// <summary>
    /// Configures AudioImporter settings for all Sprint 21.2 SFX (mono, normalize=false, DecompressOnLoad)
    /// and populates Assets/Resources/AudioCatalog.asset with data-driven category and variant entries.
    /// </summary>
    public static class AudioCatalogSetupTool
    {
        public const string CATALOG_ASSET_PATH = "Assets/Resources/AudioCatalog.asset";
        public const string SFX_ROOT = "Assets/_Audio/SFX";
        public const string LEGACY_ROOT = "Assets/_Audio/SFX/_legacy";

        private static readonly HashSet<string> HighSampleRateFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "sfx_boss_spawn.wav",
            "sfx_boss_death.wav",
            "sfx_hero_death.wav",
            "sfx_level_up.wav",
            "sfx_fanfare.wav",
            "sfx_shrine_start.wav",
            "sfx_combo_milestone.wav",
            "sfx_ult_ready.wav",
            "sfx_secret_pickup.wav"
        };

        [MenuItem("ProjectB/Audio/Rebuild AudioCatalog & Import Settings")]
        public static void RebuildAll()
        {
            ConfigureAllSfxImporters();
            AudioCatalog catalog = LoadOrCreateCatalog();
            PopulateCatalog(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[AudioCatalogSetup] Configured SFX importers and rebuilt AudioCatalog.asset.");
        }

        public static void ConfigureAllSfxImporters()
        {
            ConfigureFolderImporters(SFX_ROOT, recursive: false);
            ConfigureFolderImporters(LEGACY_ROOT, recursive: false);
        }

        private static void ConfigureFolderImporters(string folder, bool recursive)
        {
            if (!Directory.Exists(folder)) return;
            SearchOption opt = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            string[] files = Directory.GetFiles(folder, "*.wav", opt);
            foreach (string fsPath in files)
            {
                string assetPath = fsPath.Replace('\\', '/');

                var importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
                if (importer == null) continue;

                int webRate = 44100;

                bool changed = false;
                if (importer.forceToMono)
                {
                    importer.forceToMono = false;
                    changed = true;
                }

                // Unity AudioImporter 'normalize' is exposed on serialized property m_Normalize
                var so = new SerializedObject(importer);
                var normProp = so.FindProperty("m_Normalize");
                if (normProp != null && normProp.boolValue)
                {
                    normProp.boolValue = false;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    changed = true;
                }

                var def = importer.defaultSampleSettings;
                if (def.loadType != AudioClipLoadType.DecompressOnLoad
                    || def.compressionFormat != AudioCompressionFormat.ADPCM
                    || !def.preloadAudioData)
                {
                    def.loadType = AudioClipLoadType.DecompressOnLoad;
                    def.compressionFormat = AudioCompressionFormat.ADPCM;
                    def.preloadAudioData = true;
                    importer.defaultSampleSettings = def;
                    changed = true;
                }

                var web = importer.GetOverrideSampleSettings("WebGL");
                if (!importer.ContainsSampleSettingsOverride("WebGL")
                    || web.loadType != AudioClipLoadType.DecompressOnLoad
                    || web.compressionFormat != AudioCompressionFormat.Vorbis
                    || Mathf.Abs(web.quality - 1.0f) > 0.01f
                    || web.sampleRateSetting != AudioSampleRateSetting.OverrideSampleRate
                    || web.sampleRateOverride != (uint)webRate
                    || !web.preloadAudioData)
                {
                    web.loadType = AudioClipLoadType.DecompressOnLoad;
                    web.compressionFormat = AudioCompressionFormat.Vorbis;
                    web.quality = 1.0f;
                    web.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
                    web.sampleRateOverride = (uint)webRate;
                    web.preloadAudioData = true;
                    if (!importer.SetOverrideSampleSettings("WebGL", web))
                    {
                        Debug.LogWarning($"[AudioCatalogSetup] Failed to set WebGL override on {assetPath}");
                    }
                    changed = true;
                }

                if (changed)
                {
                    EditorUtility.SetDirty(importer);
                    AssetDatabase.WriteImportSettingsIfDirty(assetPath);
                    importer.SaveAndReimport();
                }
            }
        }

        public static AudioCatalog LoadOrCreateCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<AudioCatalog>(CATALOG_ASSET_PATH);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<AudioCatalog>();
                AssetDatabase.CreateAsset(catalog, CATALOG_ASSET_PATH);
            }
            return catalog;
        }

        public static void PopulateCatalog(AudioCatalog catalog)
        {
            if (catalog == null) return;

            catalog.categories = new[]
            {
                new SfxCategoryConfig { category = SfxCategory.Ui, volume = 0.90f, maxVoices = 3 },
                new SfxCategoryConfig { category = SfxCategory.Hit, volume = 1.15f, maxVoices = 4 },
                new SfxCategoryConfig { category = SfxCategory.Death, volume = 1.05f, maxVoices = 4 },
                new SfxCategoryConfig { category = SfxCategory.Pickup, volume = 1.05f, maxVoices = 4 },
                new SfxCategoryConfig { category = SfxCategory.Big, volume = 1.05f, maxVoices = 5 },
                new SfxCategoryConfig { category = SfxCategory.Hero, volume = 1.10f, maxVoices = 4 }
            };

            string hitBase = SFX_ROOT;
            string deathBase = SFX_ROOT;
            catalog.sfxEntries = new[]
            {
                Entry(SfxType.Hit, SfxCategory.Hit, 1.00f, 0.93f, 1.07f, 0.045f, 3, 20, true, false,
                    LoadSeries(hitBase, "sfx_hit", 6)),
                Entry(SfxType.CritHit, SfxCategory.Hit, 1.00f, 0.95f, 1.05f, 0.060f, 2, 45, true, false,
                    LoadSeries(hitBase, "sfx_crit_hit", 4)),
                Entry(SfxType.ArrowWhoosh, SfxCategory.Hit, 0.90f, 0.94f, 1.06f, 0.080f, 2, 30, true, false,
                    LoadOne(SFX_ROOT, "sfx_arrow_whoosh.wav")),

                Entry(SfxType.EnemyDeath, SfxCategory.Death, 1.00f, 0.92f, 1.08f, 0.050f, 3, 30, true, false,
                    LoadSeries(deathBase, "sfx_enemy_death", 4)),
                Entry(SfxType.EnemyDeathHeavy, SfxCategory.Death, 1.00f, 0.94f, 1.04f, 0.070f, 2, 60, true, false,
                    LoadSeries(deathBase, "sfx_enemy_death_heavy", 4)),

                Entry(SfxType.XpPickup, SfxCategory.Pickup, 0.95f, 0.98f, 1.02f, 0.035f, 3, 25, true, true,
                    LoadSeries(SFX_ROOT, "sfx_xp_pickup", 4)),
                Entry(SfxType.CoinPickup, SfxCategory.Pickup, 0.95f, 0.95f, 1.05f, 0.045f, 3, 35, true, false,
                    LoadSeries(SFX_ROOT, "sfx_coin_pickup", 3)),
                Entry(SfxType.SecretPickup, SfxCategory.Pickup, 1.00f, 1.00f, 1.00f, 0.100f, 2, 80, false, false,
                    LoadOne(SFX_ROOT, "sfx_secret_pickup.wav")),

                Entry(SfxType.HeroHit, SfxCategory.Hero, 1.00f, 0.94f, 1.06f, 0.120f, 2, 85, false, false,
                    LoadSeries(SFX_ROOT, "sfx_hero_hit", 3)),
                Entry(SfxType.HeroDeath, SfxCategory.Hero, 1.00f, 1.00f, 1.00f, 0.200f, 1, 100, false, false,
                    LoadOne(SFX_ROOT, "sfx_hero_death.wav")),
                Entry(SfxType.ShieldUlt, SfxCategory.Hero, 1.00f, 1.00f, 1.00f, 0.150f, 2, 90, false, false,
                    LoadOne(SFX_ROOT, "sfx_shield_ult.wav")),
                Entry(SfxType.UltReady, SfxCategory.Hero, 0.90f, 1.00f, 1.00f, 0.200f, 1, 85, false, false,
                    LoadOne(SFX_ROOT, "sfx_ult_ready.wav")),

                Entry(SfxType.Explosion, SfxCategory.Big, 0.95f, 0.93f, 1.07f, 0.070f, 3, 65, true, false,
                    LoadOne(SFX_ROOT, "sfx_explosion.wav")),
                Entry(SfxType.LightningZap, SfxCategory.Big, 1.00f, 0.94f, 1.06f, 0.070f, 2, 50, true, false,
                    LoadOne(SFX_ROOT, "sfx_lightning_zap.wav")),
                Entry(SfxType.IceShatter, SfxCategory.Big, 1.00f, 0.93f, 1.07f, 0.070f, 2, 50, true, false,
                    LoadOne(SFX_ROOT, "sfx_ice_shatter.wav")),
                Entry(SfxType.PoisonSplash, SfxCategory.Big, 1.00f, 0.93f, 1.07f, 0.080f, 2, 45, true, false,
                    LoadOne(SFX_ROOT, "sfx_poison_splash.wav")),
                Entry(SfxType.LevelUp, SfxCategory.Big, 1.00f, 1.00f, 1.00f, 0.150f, 2, 92, false, false,
                    LoadOne(SFX_ROOT, "sfx_level_up.wav")),
                Entry(SfxType.BossSpawn, SfxCategory.Big, 1.00f, 1.00f, 1.00f, 0.200f, 2, 98, false, false,
                    LoadOne(SFX_ROOT, "sfx_boss_spawn.wav")),
                Entry(SfxType.BossDeath, SfxCategory.Big, 1.00f, 1.00f, 1.00f, 0.200f, 2, 100, false, false,
                    LoadOne(SFX_ROOT, "sfx_boss_death.wav")),
                Entry(SfxType.Fanfare, SfxCategory.Big, 1.00f, 1.00f, 1.00f, 0.150f, 2, 95, false, false,
                    LoadOne(SFX_ROOT, "sfx_fanfare.wav")),
                Entry(SfxType.ShrineStart, SfxCategory.Big, 0.95f, 1.00f, 1.00f, 0.150f, 2, 85, false, false,
                    LoadOne(SFX_ROOT, "sfx_shrine_start.wav")),
                Entry(SfxType.ComboMilestone, SfxCategory.Big, 0.90f, 1.00f, 1.00f, 0.150f, 2, 75, false, false,
                    LoadOne(SFX_ROOT, "sfx_combo_milestone.wav")),

                // Sprint 21.7e: elemental reactions (Shatter reuses IceShatter) and the "new reaction" chime.
                Entry(SfxType.ReactionExplosion, SfxCategory.Big, 0.90f, 0.95f, 1.05f, 0.080f, 3, 62, true, false,
                    LoadOne(SFX_ROOT, "sfx_reaction_explosion.wav")),
                Entry(SfxType.ReactionWildfire, SfxCategory.Big, 0.85f, 0.94f, 1.06f, 0.100f, 2, 48, true, false,
                    LoadOne(SFX_ROOT, "sfx_reaction_wildfire.wav")),
                Entry(SfxType.ReactionSteam, SfxCategory.Big, 0.80f, 0.95f, 1.05f, 0.120f, 2, 40, true, false,
                    LoadOne(SFX_ROOT, "sfx_reaction_steam.wav")),
                Entry(SfxType.ReactionThaw, SfxCategory.Big, 0.80f, 0.94f, 1.06f, 0.120f, 2, 35, true, false,
                    LoadOne(SFX_ROOT, "sfx_reaction_thaw.wav")),
                Entry(SfxType.ReactionFreeze, SfxCategory.Big, 0.90f, 0.94f, 1.06f, 0.090f, 2, 50, true, false,
                    LoadOne(SFX_ROOT, "sfx_reaction_freeze.wav")),
                Entry(SfxType.ReactionShock, SfxCategory.Big, 0.90f, 0.93f, 1.07f, 0.080f, 2, 45, true, false,
                    LoadOne(SFX_ROOT, "sfx_reaction_shock.wav")),
                Entry(SfxType.ReactionThermalShock, SfxCategory.Big, 0.90f, 0.95f, 1.05f, 0.090f, 2, 52, true, false,
                    LoadOne(SFX_ROOT, "sfx_reaction_thermal_shock.wav")),
                Entry(SfxType.ReactionVortex, SfxCategory.Big, 0.85f, 0.96f, 1.04f, 0.250f, 1, 45, false, false,
                    LoadOne(SFX_ROOT, "sfx_reaction_vortex.wav")),
                Entry(SfxType.ReactionDiscovered, SfxCategory.Ui, 0.95f, 1.00f, 1.00f, 0.300f, 1, 95, false, false,
                    LoadOne(SFX_ROOT, "sfx_reaction_discovered.wav")),

                Entry(SfxType.UiClick, SfxCategory.Ui, 0.95f, 0.98f, 1.02f, 0.030f, 2, 90, false, false,
                    LoadOne(SFX_ROOT, "sfx_ui_click.wav")),
                Entry(SfxType.UiConfirm, SfxCategory.Ui, 0.95f, 1.00f, 1.00f, 0.050f, 2, 92, false, false,
                    LoadOne(SFX_ROOT, "sfx_ui_confirm.wav")),
                Entry(SfxType.UiError, SfxCategory.Ui, 0.95f, 1.00f, 1.00f, 0.060f, 2, 92, false, false,
                    LoadOne(SFX_ROOT, "sfx_ui_error.wav")),
            };

            if (catalog.menuMusicClip == null)
                catalog.menuMusicClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Audio/Music/music_menu.wav");
            if (catalog.gameplayMusicClip == null)
                catalog.gameplayMusicClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Audio/Music/music_gameplay.wav");
            if (catalog.bossMusicClip == null)
                catalog.bossMusicClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Audio/Music/music_boss.wav");

            catalog.musicBaseVolume = 0.96f;
            // The boss loop is mastered 4.7 LU hotter than the gameplay loop (21.19); -4 dB keeps it 4-6 LU under the fight.
            catalog.menuMusicVolume = 1f;
            catalog.gameplayMusicVolume = 1f;
            catalog.bossMusicVolume = 0.63f;
            catalog.sfxBaseVolume = 1.00f;
            catalog.musicCrossfadeDuration = 0.75f;
            catalog.attractModeSfxMultiplier = 0f;
            catalog.voicePoolSize = 24;
            catalog.densityWindowSeconds = 0.25f;
            catalog.densityMinGain = 0.38f;
            // 21.19: chains of explosions and reactions start 8-12 voices in one frame and reached 0 dBTP.
            catalog.onsetWindowSeconds = 0.035f;
            catalog.onsetGainBudget = 4f;
            catalog.pitchLadderMaxSemitones = 12;
            catalog.pitchLadderResetSeconds = 0.6f;
            catalog.offscreenInnerPadding = 0.04f;
            catalog.offscreenOuterPadding = 0.20f;
            catalog.offscreenMinVolume = 0.20f;

            catalog.RebuildLookup();
            EditorUtility.SetDirty(catalog);
        }

        private static SfxEntry Entry(
            SfxType type,
            SfxCategory category,
            float volume,
            float pitchMin,
            float pitchMax,
            float minInterval,
            int maxVoices,
            int priority,
            bool useDensity,
            bool useLadder,
            AudioClip[] clips)
        {
            return new SfxEntry
            {
                type = type,
                clips = clips,
                category = category,
                volume = volume,
                pitchMin = pitchMin,
                pitchMax = pitchMax,
                minInterval = minInterval,
                maxVoices = maxVoices,
                priority = priority,
                useDensityAttenuation = useDensity,
                usePitchLadder = useLadder
            };
        }

        private static AudioClip[] LoadSeries(string root, string prefix, int count)
        {
            var list = new List<AudioClip>(count);
            for (int i = 1; i <= count; i++)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{root}/{prefix}_{i:D2}.wav");
                if (clip != null) list.Add(clip);
            }
            return list.ToArray();
        }

        private static AudioClip[] LoadOne(string root, string fileName)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{root}/{fileName}");
            return clip != null ? new[] { clip } : Array.Empty<AudioClip>();
        }
    }
}

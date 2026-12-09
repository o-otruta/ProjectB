using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Meta;

namespace ProjectB.EditorScripts
{
    /// <summary>
    /// Compares legacy and active SFX through AudioManager.
    /// </summary>
    public sealed class SfxAuditionWindow : EditorWindow
    {
        private enum AuditionSet
        {
            Legacy = 0,
            Active = 1
        }

        private struct ScheduledSfxEvent
        {
            public float Time;
            public SfxType Type;
        }

        private static readonly string[] SetLabels =
        {
            "Старые (_legacy)",
            "Новые — Воксельный скол + Хруст-лопание (SFX)"
        };

        private static MethodInfo audioUtilUpdateMethod;

        // Counts managed allocations through the profiler's GC.Alloc marker, as the tests' GcAllocs helper does:
        // the per-thread allocated-bytes counter of System.GC always returns 0 in Unity's Mono.
        private static UnityEngine.Profiling.Recorder gcAllocRecorder;

        private AuditionSet selectedSet = AuditionSet.Active;
        private float sfxVolume = SaveData.DEFAULT_SFX_VOLUME;
        private float musicVolume = SaveData.DEFAULT_MUSIC_VOLUME;
        private bool playBackgroundMusic;
        private bool attractMenuMode;
        private bool includeAbilitiesInBurst = true;

        private SaveManager previewSave;
        private AudioCatalog previewCatalog;
        private AudioManager previewAudio;

        private bool hasCapturedMute;
        private bool originalEditorMute;

        private readonly List<ScheduledSfxEvent> queue = new List<ScheduledSfxEvent>(256);
        private int queueCursor;
        private bool isQueueRunning;
        private double queueStartRealTime;
        private double lastUpdateRealTime;

        private int statRequested;
        private int statPlayed;
        private int statStolen;
        private int statDroppedInterval;
        private int statDroppedVoices;
        private int statPeakVoices;
        private int statLastLadderStep;
        private int statGcAllocs;
        private string lastSingleInfo = "—";
        private Vector2 scrollPos;

        [MenuItem("ProjectB/Audio/SFX Audition")]
        public static void Open()
        {
            var win = GetWindow<SfxAuditionWindow>("SFX Audition");
            win.minSize = new Vector2(680f, 520f);
            win.Show();
        }

        private void OnEnable()
        {
            audioUtilUpdateMethod ??= typeof(AudioImporter).Assembly
                .GetType("UnityEditor.AudioUtil")
                ?.GetMethod("UpdateAudio", BindingFlags.Static | BindingFlags.Public);
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;
        }

        private void OnDisable()
        {
            EditorApplication.update -= OnEditorUpdate;
            StopQueue();
            TeardownPreview();
            RestoreEditorMute();
        }

        private void OnDestroy()
        {
            EditorApplication.update -= OnEditorUpdate;
            StopQueue();
            TeardownPreview();
            RestoreEditorMute();
        }

        private void EnsurePreviewInitialized(bool unmuteEditor = true)
        {
            if (unmuteEditor && !hasCapturedMute)
            {
                originalEditorMute = EditorUtility.audioMasterMute;
                hasCapturedMute = true;
                EditorUtility.audioMasterMute = false;
            }
            else if (unmuteEditor && EditorUtility.audioMasterMute)
            {
                EditorUtility.audioMasterMute = false;
            }

            if (previewAudio != null && previewCatalog != null) return;

            previewSave = new SaveManager(new InMemorySaveStorage());
            previewSave.Data.sfxVolume = sfxVolume;
            previewSave.Data.musicVolume = musicVolume;

            previewCatalog = BuildCatalogForSet(selectedSet);
            previewAudio = new AudioManager(previewSave, previewCatalog)
            {
                LegacyFlatMode = selectedSet == AuditionSet.Legacy
            };
            previewAudio.SetRequiresUserGestureForTesting(false);
            previewAudio.NotifyUserGestureUnlocked();
            previewAudio.SetGameplaySfxMultiplier(attractMenuMode ? previewCatalog.attractModeSfxMultiplier : 1f);
            previewAudio.InitializePreviewHostForEditor(ensureListener: true);

            if (playBackgroundMusic)
            {
                previewAudio.PlayMusic(MusicType.Gameplay);
            }
        }

        private void RebuildPreviewCatalog()
        {
            StopQueue();
            TeardownPreview();
            EnsurePreviewInitialized(unmuteEditor: false);
        }

        private void TeardownPreview()
        {
            if (previewAudio != null)
            {
                previewAudio.Dispose();
                previewAudio = null;
            }
            if (previewCatalog != null)
            {
                DestroyImmediate(previewCatalog);
                previewCatalog = null;
            }
            if (previewSave != null)
            {
                previewSave.Dispose();
                previewSave = null;
            }
        }

        private void RestoreEditorMute()
        {
            if (hasCapturedMute)
            {
                EditorUtility.audioMasterMute = originalEditorMute;
                hasCapturedMute = false;
            }
        }

        private static AudioCatalog BuildCatalogForSet(AuditionSet set)
        {
            var baseCatalog = Resources.Load<AudioCatalog>(AudioManager.CATALOG_RESOURCE_PATH);
            AudioCatalog clone = baseCatalog != null
                ? Instantiate(baseCatalog)
                : CreateInstance<AudioCatalog>();
            clone.hideFlags = HideFlags.HideAndDontSave;

            if (set == AuditionSet.Active)
            {
                clone.SetEntryClips(SfxType.Hit, LoadSeries(AudioCatalogSetupTool.SFX_ROOT, "sfx_hit", 6));
                clone.SetEntryClips(SfxType.CritHit, LoadSeries(AudioCatalogSetupTool.SFX_ROOT, "sfx_crit_hit", 4));
                clone.SetEntryClips(SfxType.EnemyDeath, LoadSeries(AudioCatalogSetupTool.SFX_ROOT, "sfx_enemy_death", 4));
                clone.SetEntryClips(SfxType.EnemyDeathHeavy, LoadSeries(AudioCatalogSetupTool.SFX_ROOT, "sfx_enemy_death_heavy", 4));
            }
            else
            {
                // Legacy single-clip set from _legacy/
                MapLegacy(clone, SfxType.Hit, "sfx_hit.wav");
                MapLegacy(clone, SfxType.CritHit, "sfx_crit_hit.wav");
                MapLegacy(clone, SfxType.EnemyDeath, "sfx_enemy_death.wav");
                MapLegacy(clone, SfxType.EnemyDeathHeavy, "sfx_enemy_death.wav");
                MapLegacy(clone, SfxType.XpPickup, "sfx_xp_pickup.wav");
                MapLegacy(clone, SfxType.CoinPickup, "sfx_coin_pickup.wav");
                MapLegacy(clone, SfxType.HeroHit, "sfx_hero_hit.wav");
                MapLegacy(clone, SfxType.LevelUp, "sfx_level_up.wav");
                MapLegacy(clone, SfxType.ShieldUlt, "sfx_shield_ult.wav");
                MapLegacy(clone, SfxType.BossSpawn, "sfx_boss_spawn.wav");
                MapLegacy(clone, SfxType.SecretPickup, "sfx_secret_pickup.wav");
                MapLegacy(clone, SfxType.UiClick, "sfx_ui_click.wav");
                MapLegacy(clone, SfxType.Explosion, "sfx_explosion.wav");
                MapLegacy(clone, SfxType.LightningZap, "sfx_lightning_zap.wav");
                MapLegacy(clone, SfxType.Fanfare, "sfx_fanfare.wav");
                MapLegacy(clone, SfxType.PoisonSplash, "sfx_poison_splash.wav");
                MapLegacy(clone, SfxType.ArrowWhoosh, "sfx_arrow_whoosh.wav");
                MapLegacy(clone, SfxType.IceShatter, "sfx_ice_shatter.wav");
                MapLegacy(clone, SfxType.BossDeath, "sfx_boss_death.wav");
                MapLegacy(clone, SfxType.ShrineStart, "sfx_shrine_start.wav");
                MapLegacy(clone, SfxType.ComboMilestone, "sfx_combo_milestone.wav");
                MapLegacy(clone, SfxType.UiConfirm, "sfx_ui_confirm.wav");
                MapLegacy(clone, SfxType.UiError, "sfx_ui_error.wav");
                MapLegacy(clone, SfxType.UltReady, "sfx_ult_ready.wav");
                MapLegacy(clone, SfxType.HeroDeath, "sfx_hero_death.wav");
            }

            clone.RebuildLookup();
            return clone;
        }

        private static void MapLegacy(AudioCatalog catalog, SfxType type, string fileName)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{AudioCatalogSetupTool.LEGACY_ROOT}/{fileName}");
            if (clip != null) catalog.SetEntryClips(type, clip);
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

        private void OnGUI()
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("ProjectB — SFX Audition & A/B Mixer", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            var nextSet = (AuditionSet)GUILayout.Toolbar((int)selectedSet, SetLabels, GUILayout.Height(28));
            if (EditorGUI.EndChangeCheck() && nextSet != selectedSet)
            {
                selectedSet = nextSet;
                RebuildPreviewCatalog();
            }

            EditorGUILayout.BeginHorizontal();
            if (selectedSet == AuditionSet.Active)
            {
                if (GUILayout.Button("Пересобрать AudioCatalog.asset", GUILayout.Height(24)))
                {
                    var assetCatalog = AudioCatalogSetupTool.LoadOrCreateCatalog();
                    AudioCatalogSetupTool.PopulateCatalog(assetCatalog);
                    AssetDatabase.SaveAssets();
                    Debug.Log("[SfxAudition] Rebuilt AudioCatalog.asset with active Voxel Crack + Shatter-Pop SFX.");
                }
            }
            else
            {
                EditorGUILayout.HelpBox("Режим A/B сравнения: старые клипы с LegacyFlatMode = true.", MessageType.Info);
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(6);
            EditorGUI.BeginChangeCheck();
            sfxVolume = EditorGUILayout.Slider("Громкость SFX", sfxVolume, 0f, 1f);
            musicVolume = EditorGUILayout.Slider("Громкость музыки", musicVolume, 0f, 1f);
            if (EditorGUI.EndChangeCheck() && previewAudio != null)
            {
                previewAudio.SetSfxVolume(sfxVolume, false);
                previewAudio.SetMusicVolume(musicVolume, false);
            }

            EditorGUILayout.BeginHorizontal();
            bool nextMusic = EditorGUILayout.ToggleLeft("Музыка боя на фоне", playBackgroundMusic, GUILayout.Width(170));
            if (nextMusic != playBackgroundMusic)
            {
                playBackgroundMusic = nextMusic;
                EnsurePreviewInitialized();
                previewAudio?.PlayMusic(playBackgroundMusic ? MusicType.Gameplay : MusicType.None);
            }

            bool nextAttract = EditorGUILayout.ToggleLeft("Фон меню (attract = 0, выкл.)", attractMenuMode, GUILayout.Width(205));
            if (nextAttract != attractMenuMode)
            {
                attractMenuMode = nextAttract;
                if (previewAudio != null && previewCatalog != null)
                {
                    previewAudio.SetGameplaySfxMultiplier(attractMenuMode ? previewCatalog.attractModeSfxMultiplier : 1f);
                }
            }

            includeAbilitiesInBurst = EditorGUILayout.ToggleLeft("+ Способности и взрывы", includeAbilitiesInBurst);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(6);
            EditorGUILayout.BeginHorizontal();
            GUI.enabled = !isQueueRunning;
            if (GUILayout.Button("▶ Боевая очередь (3 с)", GUILayout.Height(32)))
            {
                StartCombatBurst();
            }
            if (GUILayout.Button("▶ 2 удара → смерть", GUILayout.Width(175), GUILayout.Height(32)))
            {
                StartKillPairingPreview();
            }
            GUI.enabled = isQueueRunning;
            if (GUILayout.Button("■ Стоп", GUILayout.Width(80), GUILayout.Height(32)))
            {
                StopQueue();
            }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField(
                $"Очередь: req={statRequested} | played={statPlayed} | stolen={statStolen} | dropInterval={statDroppedInterval} | dropVoices={statDroppedVoices}",
                EditorStyles.miniLabel);
            EditorGUILayout.LabelField(
                $"Пик голосов: {statPeakVoices} | XP лесенка: +{statLastLadderStep} ст | GC.Alloc за прогон: {statGcAllocs} аллокаций | Последний клик: {lastSingleInfo}",
                EditorStyles.miniLabel);
            EditorGUILayout.EndVertical();

            EditorGUILayout.Space(4);
            scrollPos = EditorGUILayout.BeginScrollView(scrollPos);
            var catalog = previewCatalog != null ? previewCatalog : Resources.Load<AudioCatalog>(AudioManager.CATALOG_RESOURCE_PATH);
            foreach (SfxType sfxType in Enum.GetValues(typeof(SfxType)))
            {
                SfxEntry entry = catalog != null ? catalog.GetEntry(sfxType) : null;
                int varCount = entry?.clips != null ? entry.clips.Length : 0;
                string catName = entry != null ? entry.category.ToString() : "—";
                string meta = entry != null
                    ? $"[{catName}] var={varCount} vol={entry.volume:F2} int={entry.minInterval:F3}s maxV={entry.maxVoices}"
                    : "нет записи";

                EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                EditorGUILayout.LabelField(sfxType.ToString(), EditorStyles.boldLabel, GUILayout.Width(145));
                EditorGUILayout.LabelField(meta, EditorStyles.miniLabel);

                if (GUILayout.Button("▶ Вариант", GUILayout.Width(85)))
                {
                    PlaySingle(sfxType);
                }
                if (GUILayout.Button("×5 очередь", GUILayout.Width(85)))
                {
                    StartMiniBurst(sfxType, 5, 0.065f);
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();
        }

        private void PlaySingle(SfxType type, bool randomizePitch = true)
        {
            EnsurePreviewInitialized();
            audioUtilUpdateMethod?.Invoke(null, null);
            SfxPlayResult res = previewAudio.PlaySfxDetailed(type, 1f, randomizePitch);
            lastSingleInfo = $"{type} -> {res.Outcome} (#{res.VariantIndex}, v={res.Volume:F2}, p={res.Pitch:F2}, ladder=+{res.LadderStep})";
            statLastLadderStep = previewAudio.XpPitchLadderStep;
            Repaint();
        }

        private void StartKillPairingPreview()
        {
            EnsurePreviewInitialized();
            queue.Clear();
            queue.Add(new ScheduledSfxEvent { Time = 0.00f, Type = SfxType.Hit });
            queue.Add(new ScheduledSfxEvent { Time = 0.32f, Type = SfxType.Hit });
            queue.Add(new ScheduledSfxEvent { Time = 0.32f, Type = SfxType.EnemyDeath });
            queue.Add(new ScheduledSfxEvent { Time = 0.85f, Type = SfxType.CritHit });
            queue.Add(new ScheduledSfxEvent { Time = 0.85f, Type = SfxType.EnemyDeathHeavy });
            BeginQueueRun();
        }


        private void StartCombatBurst()
        {
            EnsurePreviewInitialized();
            previewAudio.ResetPitchLadder();
            queue.Clear();

            const float dur = 3.0f;
            for (float t = 0f; t < dur; t += 0.05f) queue.Add(new ScheduledSfxEvent { Time = t, Type = SfxType.Hit });
            for (float t = 0.12f; t < dur; t += 0.333f) queue.Add(new ScheduledSfxEvent { Time = t, Type = SfxType.CritHit });
            int deathIdx = 0;
            for (float t = 0.08f; t < dur; t += 1f / 6f)
            {
                bool heavy = (deathIdx % 4 == 3);
                queue.Add(new ScheduledSfxEvent { Time = t, Type = heavy ? SfxType.EnemyDeathHeavy : SfxType.EnemyDeath });
                deathIdx++;
            }
            for (float t = 0.03f; t < dur; t += 1f / 15f) queue.Add(new ScheduledSfxEvent { Time = t, Type = SfxType.XpPickup });

            if (includeAbilitiesInBurst)
            {
                SfxType[] extras = { SfxType.Explosion, SfxType.CoinPickup, SfxType.LightningZap, SfxType.IceShatter, SfxType.HeroHit, SfxType.Explosion };
                for (int i = 0; i < extras.Length; i++)
                {
                    queue.Add(new ScheduledSfxEvent { Time = 0.45f * (i + 1), Type = extras[i] });
                }
            }

            queue.Sort((a, b) => a.Time.CompareTo(b.Time));
            BeginQueueRun();
        }

        private void StartMiniBurst(SfxType type, int count, float spacing)
        {
            EnsurePreviewInitialized();
            queue.Clear();
            for (int i = 0; i < count; i++)
            {
                queue.Add(new ScheduledSfxEvent { Time = i * spacing, Type = type });
            }
            BeginQueueRun();
        }

        private void BeginQueueRun()
        {
            queueCursor = 0;
            isQueueRunning = true;
            queueStartRealTime = EditorApplication.timeSinceStartup;
            lastUpdateRealTime = queueStartRealTime;

            statRequested = 0;
            statPlayed = 0;
            statStolen = 0;
            statDroppedInterval = 0;
            statDroppedVoices = 0;
            statPeakVoices = 0;
            statGcAllocs = 0;
            Repaint();
        }

        private void StopQueue()
        {
            isQueueRunning = false;
            queue.Clear();
            queueCursor = 0;
        }

        private void OnEditorUpdate()
        {
            if (previewAudio == null) return;

            double now = EditorApplication.timeSinceStartup;
            float dt = Mathf.Clamp((float)(now - lastUpdateRealTime), 0f, 0.1f);
            lastUpdateRealTime = now;

            if (playBackgroundMusic || isQueueRunning || previewAudio.ActiveVoiceCount > 0)
            {
                audioUtilUpdateMethod?.Invoke(null, null);
                BeginGcAllocCount();
                previewAudio.Tick(dt);
                int tickAllocs = EndGcAllocCount();
                if (isQueueRunning) statGcAllocs += tickAllocs;
            }

            if (!isQueueRunning) return;

            float elapsed = (float)(now - queueStartRealTime);
            bool anyFired = false;
            while (queueCursor < queue.Count && queue[queueCursor].Time <= elapsed)
            {
                ScheduledSfxEvent scheduled = queue[queueCursor++];
                statRequested++;

                BeginGcAllocCount();
                SfxPlayResult res = previewAudio.PlaySfxDetailed(scheduled.Type, 1f, randomizePitch: true);
                statGcAllocs += EndGcAllocCount();

                switch (res.Outcome)
                {
                    case SfxPlayOutcome.Played: statPlayed++; break;
                    case SfxPlayOutcome.Stolen: statPlayed++; statStolen++; break;
                    case SfxPlayOutcome.DroppedInterval: statDroppedInterval++; break;
                    case SfxPlayOutcome.DroppedVoiceLimit: statDroppedVoices++; break;
                }

                if (res.ActiveTotalVoices > statPeakVoices) statPeakVoices = res.ActiveTotalVoices;
                statLastLadderStep = previewAudio.XpPitchLadderStep;
                anyFired = true;
            }

            if (queueCursor >= queue.Count && previewAudio.ActiveVoiceCount == 0)
            {
                isQueueRunning = false;
                Repaint();
            }
            else if (anyFired)
            {
                Repaint();
            }
        }

        private static void BeginGcAllocCount()
        {
            gcAllocRecorder ??= UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            // Disabling flushes what the recorder saw before, so the count starts from zero.
            gcAllocRecorder.enabled = false;
            gcAllocRecorder.FilterToCurrentThread();
            gcAllocRecorder.enabled = true;
        }

        /// <summary>Number of managed allocations on this thread since <see cref="BeginGcAllocCount"/> (not bytes).</summary>
        private static int EndGcAllocCount()
        {
            gcAllocRecorder.enabled = false;
            int count = gcAllocRecorder.sampleBlockCount;
            gcAllocRecorder.CollectFromAllThreads();
            return count;
        }
    }
}

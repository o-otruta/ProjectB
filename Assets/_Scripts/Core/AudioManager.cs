using System;
using UnityEngine;
using VContainer;
using ProjectB.Data;
using ProjectB.Meta;

namespace ProjectB.Core
{
    public enum SfxPlayOutcome
    {
        Played = 0,
        Stolen = 1,
        DroppedInterval = 2,
        DroppedVoiceLimit = 3,
        DroppedSilent = 4,
        DroppedNoClip = 5
    }

    public struct SfxPlayResult
    {
        public SfxPlayOutcome Outcome;
        public AudioClip Clip;
        public int VariantIndex;
        public float Volume;
        public float Pitch;
        public int ActiveTypeVoices;
        public int ActiveCategoryVoices;
        public int ActiveTotalVoices;
        public int LadderStep;
    }

    /// <summary>
    /// Global persistent audio manager (Singleton in RootLifetimeScope).
    /// Code-driven WebGL-safe mixer with 0 B GC:
    /// - 24-voice AudioSource pool with per-type & per-category voice limits and priority stealing
    /// - Non-repeating random variant selection and 250ms sliding-window density attenuation (base / sqrt(N))
    /// - XP pickup semitone pitch ladder (+1..+12, resets after 0.6s)
    /// - Dual-source music crossfade (0.5-1.0s) and attract-mode gameplay SFX scaling
    /// </summary>
    public class AudioManager : IDisposable
    {
#if UNITY_EDITOR
        public event Action<SfxType, AudioClip, float, float> BenchmarkVoicePlayed;
#endif

        public const string CATALOG_RESOURCE_PATH = "AudioCatalog";
        private const int DEFAULT_VOICE_POOL_SIZE = 24;
        private const int DENSITY_RING_CAPACITY = 16;
        private const float LEGACY_MIN_SFX_INTERVAL = 0.045f;
        private const float LEGACY_SFX_BASE_VOLUME = 0.85f;
        private const float UNSET_TIME = -999f;

        private struct VoiceSlot
        {
            public bool Active;
            public SfxType Type;
            public SfxCategory Category;
            public float StartTime;
            public float EndTime;
            public float EffectiveVolume;
            public int Priority;
            public AudioClip Clip;
            public float Pitch;
        }

        private sealed class AudioHostRunner : MonoBehaviour
        {
            public AudioManager Owner;

            private void Update()
            {
                Owner?.Tick(Time.unscaledDeltaTime);
            }
        }

        private readonly SaveManager saveManager;
        private readonly AudioCatalog catalog;
        private readonly float[] lastSfxPlayTimes;
        private readonly int[] lastClipIndices;
        private readonly float[] recentPlayTimes;
        private readonly int[] recentWriteCursors;
        private readonly VoiceSlot[] voices;
        private readonly int sfxTypeCount;

        private GameObject audioHost;
        private AudioSource musicSourceA;
        private AudioSource musicSourceB;
        private int activeMusicIndex;
        // Per-source gain of the track each source holds (AudioCatalog.GetMusicVolume), so a crossfade keeps both levels.
        private float musicTrackGainA = 1f;
        private float musicTrackGainB = 1f;
        private AudioSource[] sfxSources;
        private int nextLegacySlotIndex;

        private MusicType currentMusic = MusicType.None;
        private AudioClip gameplayMusicOverride;
        private float gameplayMusicOverrideVolume = 1f;
        private float musicDuckMultiplier = 1f;
        private float gameplaySfxMultiplier = 1f;
        private bool requiresUserGesture;
        private bool isAudioUnlocked = true;

        private bool isCrossfading;
        private float crossfadeElapsed;
        private float crossfadeDuration;

        private int xpLadderStep;
        private float lastXpLadderTime = UNSET_TIME;
        private uint prngState = 0x9E3779B9u;

        private bool hasManualTime;
        private float manualTime;

#if UNITY_EDITOR
        private GameObject editorPreviewListener;
#endif

        public bool LegacyFlatMode { get; set; }

        public float MusicVolume => saveManager?.Data != null ? Mathf.Clamp01(saveManager.Data.musicVolume) : SaveData.DEFAULT_MUSIC_VOLUME;
        public float SfxVolume => saveManager?.Data != null ? Mathf.Clamp01(saveManager.Data.sfxVolume) : SaveData.DEFAULT_SFX_VOLUME;
        public bool IsMusicDucked => musicDuckMultiplier < 0.99f;
        public MusicType CurrentMusic => currentMusic;
        public bool RequiresUserGesture => requiresUserGesture;
        public bool IsAudioUnlocked => isAudioUnlocked;
        public float GameplaySfxMultiplier => gameplaySfxMultiplier;
        public float EffectiveMusicVolume => MusicVolume * (catalog != null ? catalog.musicBaseVolume : 0.75f) * musicDuckMultiplier;

        public float OffscreenInnerPadding => catalog != null ? catalog.offscreenInnerPadding : 0.04f;
        public float OffscreenOuterPadding => catalog != null ? catalog.offscreenOuterPadding : 0.20f;
        public float OffscreenMinVolume => catalog != null ? catalog.offscreenMinVolume : 0.20f;

        public int VoicePoolCapacity => voices.Length;
        public int XpPitchLadderStep => xpLadderStep;
        public bool IsCrossfading => isCrossfading;
        public float MusicCrossfadeProgress => isCrossfading && crossfadeDuration > 0.001f ? Mathf.Clamp01(crossfadeElapsed / crossfadeDuration) : (isCrossfading ? 1f : 0f);
        public int ActiveVoiceCount
        {
            get
            {
                ExpireFinishedVoices(CurrentTime);
                int count = 0;
                for (int i = 0; i < voices.Length; i++)
                {
                    if (voices[i].Active) count++;
                }
                return count;
            }
        }

        public float ActiveMusicSourceVolume
        {
            get
            {
                AudioSource src = activeMusicIndex == 0 ? musicSourceA : musicSourceB;
                return src != null ? src.volume : 0f;
            }
        }

        public AudioClip ActiveMusicClip
        {
            get
            {
                AudioSource src = activeMusicIndex == 0 ? musicSourceA : musicSourceB;
                return src != null ? src.clip : null;
            }
        }

        public float OutgoingMusicSourceVolume
        {
            get
            {
                AudioSource src = activeMusicIndex == 0 ? musicSourceB : musicSourceA;
                return src != null ? src.volume : 0f;
            }
        }

        private float CurrentTime
        {
            get
            {
                if (hasManualTime) return manualTime;
                if (Application.isPlaying) return Time.unscaledTime;
#if UNITY_EDITOR
                return (float)UnityEditor.EditorApplication.timeSinceStartup;
#else
                return 0f;
#endif
            }
        }

        [Inject]
        public AudioManager(SaveManager saveManager)
            : this(saveManager, Resources.Load<AudioCatalog>(CATALOG_RESOURCE_PATH))
        {
        }

        public AudioManager(SaveManager saveManager, AudioCatalog catalog)
        {
            this.saveManager = saveManager;
            this.catalog = catalog;

            sfxTypeCount = Enum.GetValues(typeof(SfxType)).Length;
            lastSfxPlayTimes = new float[sfxTypeCount];
            lastClipIndices = new int[sfxTypeCount];
            recentPlayTimes = new float[sfxTypeCount * DENSITY_RING_CAPACITY];
            recentWriteCursors = new int[sfxTypeCount];

            for (int i = 0; i < sfxTypeCount; i++)
            {
                lastSfxPlayTimes[i] = UNSET_TIME;
                lastClipIndices[i] = -1;
            }
            for (int i = 0; i < recentPlayTimes.Length; i++)
            {
                recentPlayTimes[i] = UNSET_TIME;
            }

            int poolSize = catalog != null ? Mathf.Clamp(catalog.voicePoolSize, 8, 48) : DEFAULT_VOICE_POOL_SIZE;
            voices = new VoiceSlot[poolSize];

#if UNITY_WEBGL && !UNITY_EDITOR
            requiresUserGesture = true;
            isAudioUnlocked = false;
#endif

            if (Application.isPlaying)
            {
                InitializeAudioHost(dontDestroyOnLoad: true);
            }
        }

        public void SetRequiresUserGestureForTesting(bool required)
        {
            requiresUserGesture = required;
            isAudioUnlocked = !required;
        }

        public void SetManualTimeForTesting(float time)
        {
            hasManualTime = true;
            manualTime = time;
        }

        public void AdvanceManualTimeForTesting(float deltaSeconds)
        {
            if (!hasManualTime)
            {
                hasManualTime = true;
                manualTime = 0f;
            }
            manualTime += Mathf.Max(0f, deltaSeconds);
        }

        public void SetRandomSeedForTesting(uint seed)
        {
            prngState = seed != 0u ? seed : 0x9E3779B9u;
        }

        public void ResetPitchLadder()
        {
            xpLadderStep = 0;
            lastXpLadderTime = UNSET_TIME;
        }

        public void SetGameplaySfxMultiplier(float multiplier)
        {
            gameplaySfxMultiplier = Mathf.Clamp(multiplier, 0f, 2f);
        }

        public int GetActiveVoiceCount(SfxType type)
        {
            ExpireFinishedVoices(CurrentTime);
            int count = 0;
            for (int i = 0; i < voices.Length; i++)
            {
                if (voices[i].Active && voices[i].Type == type) count++;
            }
            return count;
        }

        public int GetActiveVoiceCount(SfxCategory category)
        {
            ExpireFinishedVoices(CurrentTime);
            int count = 0;
            for (int i = 0; i < voices.Length; i++)
            {
                if (voices[i].Active && voices[i].Category == category) count++;
            }
            return count;
        }

        public void NotifyUserGestureUnlocked()
        {
            if (isAudioUnlocked) return;
            isAudioUnlocked = true;

            AudioSource active = activeMusicIndex == 0 ? musicSourceA : musicSourceB;
            if (currentMusic != MusicType.None && active != null && active.clip != null && !active.isPlaying)
            {
                ApplyVolumes();
                active.Play();
            }
        }

#if UNITY_EDITOR
        public void InitializePreviewHostForEditor(bool ensureListener = true)
        {
            if (audioHost == null)
            {
                InitializeAudioHost(dontDestroyOnLoad: false);
                if (audioHost != null) audioHost.hideFlags = HideFlags.HideAndDontSave;
            }

            if (ensureListener && UnityEngine.Object.FindAnyObjectByType<AudioListener>() == null && editorPreviewListener == null)
            {
                editorPreviewListener = new GameObject("[AudioPreviewListener]") { hideFlags = HideFlags.HideAndDontSave };
                editorPreviewListener.AddComponent<AudioListener>();
            }
        }
#endif

        private void InitializeAudioHost(bool dontDestroyOnLoad)
        {
            if (audioHost != null) return;

            audioHost = new GameObject("[AudioManager]");
            if (dontDestroyOnLoad)
            {
                UnityEngine.Object.DontDestroyOnLoad(audioHost);
            }

            var runner = audioHost.AddComponent<AudioHostRunner>();
            runner.Owner = this;

            musicSourceA = CreateMusicSource(audioHost);
            musicSourceB = CreateMusicSource(audioHost);
            activeMusicIndex = 0;

            sfxSources = new AudioSource[voices.Length];
            for (int i = 0; i < voices.Length; i++)
            {
                var src = audioHost.AddComponent<AudioSource>();
                src.loop = false;
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                sfxSources[i] = src;
            }

            ApplyVolumes();
        }

        private static AudioSource CreateMusicSource(GameObject host)
        {
            var src = host.AddComponent<AudioSource>();
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            return src;
        }

        public void Tick(float unscaledDeltaTime)
        {
            float now = CurrentTime;
            ExpireFinishedVoices(now);

            if (!isCrossfading) return;

            crossfadeElapsed += Mathf.Max(0f, unscaledDeltaTime);
            float t = crossfadeDuration > 0.001f ? Mathf.Clamp01(crossfadeElapsed / crossfadeDuration) : 1f;
            ApplyCrossfadeVolumes(t);

            if (t >= 1f)
            {
                AudioSource outgoing = activeMusicIndex == 0 ? musicSourceB : musicSourceA;
                if (outgoing != null)
                {
                    outgoing.Stop();
                    outgoing.clip = null;
                    outgoing.volume = 0f;
                }
                isCrossfading = false;
                crossfadeElapsed = 0f;
            }
        }

        public void PlaySfx(SfxType type, float volumeScale = 1f, bool randomizePitch = true)
        {
            PlaySfxDetailed(type, volumeScale, randomizePitch);
        }

        public SfxPlayResult PlaySfxDetailed(SfxType type, float volumeScale = 1f, bool randomizePitch = true)
        {
            var result = new SfxPlayResult { Outcome = SfxPlayOutcome.DroppedNoClip, LadderStep = xpLadderStep };
            if (catalog == null) return result;

            int typeIdx = (int)type;
            if (typeIdx < 0 || typeIdx >= sfxTypeCount) return result;

            SfxEntry entry = catalog.GetEntry(type);
            if (entry == null || entry.clips == null || entry.clips.Length == 0) return result;

            float now = CurrentTime;
            ExpireFinishedVoices(now);

            if (LegacyFlatMode)
            {
                return PlaySfxLegacy(type, typeIdx, entry, volumeScale, randomizePitch, now);
            }

            SfxCategory category = entry.category;
            SfxCategoryConfig catCfg = catalog.GetCategoryConfig(category);
            float catVol = catCfg != null ? catCfg.volume : 1f;
            int catMaxVoices = catCfg != null ? Mathf.Max(1, catCfg.maxVoices) : 4;
            int typeMaxVoices = Mathf.Max(1, entry.maxVoices);

            float catScale = category == SfxCategory.Ui ? 1f : gameplaySfxMultiplier;
            float baseVol = SfxVolume * catalog.sfxBaseVolume * catVol * entry.volume * volumeScale * catScale;
            if (baseVol <= 0.001f)
            {
                result.Outcome = SfxPlayOutcome.DroppedSilent;
                return result;
            }

            if (entry.minInterval > 0f && lastSfxPlayTimes[typeIdx] > -100f && (now - lastSfxPlayTimes[typeIdx]) < entry.minInterval)
            {
                result.Outcome = SfxPlayOutcome.DroppedInterval;
                return result;
            }

            int variantIndex = PickVariantIndex(typeIdx, entry.clips, updateHistory: false);
            if (variantIndex < 0)
            {
                result.Outcome = SfxPlayOutcome.DroppedNoClip;
                return result;
            }
            AudioClip clip = entry.clips[variantIndex];

            // Density attenuation over sliding window
            float densityGain = 1f;
            if (entry.useDensityAttenuation)
            {
                int recentCount = CountRecentPlays(typeIdx, now, catalog.densityWindowSeconds);
                if (recentCount > 0)
                {
                    densityGain = Mathf.Max(catalog.densityMinGain, 1f / Mathf.Sqrt(recentCount + 1));
                }
            }

            float finalVolume = Mathf.Clamp01(baseVol * densityGain);
            if (finalVolume <= 0.001f)
            {
                result.Outcome = SfxPlayOutcome.DroppedSilent;
                return result;
            }

            // Allocate or steal voice
            int slotIndex = AcquireOrStealVoiceSlot(
                type,
                category,
                entry.priority,
                finalVolume,
                typeMaxVoices,
                catMaxVoices,
                now,
                out SfxPlayOutcome outcome);

            if (slotIndex < 0)
            {
                result.Outcome = SfxPlayOutcome.DroppedVoiceLimit;
                CountActiveVoices(type, category, out result.ActiveTypeVoices, out result.ActiveCategoryVoices, out result.ActiveTotalVoices);
                return result;
            }

            // Pitch + optional XP pitch ladder (commit state only after voice slot acquired)
            float pitch = randomizePitch
                ? NextPrngRange(Mathf.Min(entry.pitchMin, entry.pitchMax), Mathf.Max(entry.pitchMin, entry.pitchMax))
                : 1f;

            int appliedLadderStep = 0;
            if (entry.usePitchLadder)
            {
                if (lastXpLadderTime < -100f || (now - lastXpLadderTime) > catalog.pitchLadderResetSeconds)
                {
                    xpLadderStep = 0;
                }
                int maxSemitones = Mathf.Max(0, catalog.pitchLadderMaxSemitones);
                appliedLadderStep = Mathf.Clamp(xpLadderStep, 0, maxSemitones);
                pitch *= Mathf.Pow(2f, appliedLadderStep / 12f);
                xpLadderStep = Mathf.Min(maxSemitones, appliedLadderStep + 1);
                lastXpLadderTime = now;
            }

            pitch = Mathf.Clamp(pitch, 0.25f, 3f);

            lastSfxPlayTimes[typeIdx] = now;
            lastClipIndices[typeIdx] = variantIndex;
            RecordRecentPlay(typeIdx, now);

            finalVolume = FitOnsetBudget(slotIndex, finalVolume, now);
            CommitVoicePlay(slotIndex, type, category, clip, finalVolume, pitch, entry.priority, now);

            CountActiveVoices(type, category, out result.ActiveTypeVoices, out result.ActiveCategoryVoices, out result.ActiveTotalVoices);
            result.Outcome = outcome;
            result.Clip = clip;
            result.VariantIndex = variantIndex;
            result.Volume = finalVolume;
            result.Pitch = pitch;
            result.LadderStep = appliedLadderStep;
            return result;
        }

        private SfxPlayResult PlaySfxLegacy(SfxType type, int typeIdx, SfxEntry entry, float volumeScale, bool randomizePitch, float now)
        {
            var result = new SfxPlayResult { Outcome = SfxPlayOutcome.DroppedNoClip };
            float sfxVol = SfxVolume * LEGACY_SFX_BASE_VOLUME * volumeScale;
            if (sfxVol <= 0.001f)
            {
                result.Outcome = SfxPlayOutcome.DroppedSilent;
                return result;
            }

            if (lastSfxPlayTimes[typeIdx] > -100f && (now - lastSfxPlayTimes[typeIdx]) < LEGACY_MIN_SFX_INTERVAL)
            {
                result.Outcome = SfxPlayOutcome.DroppedInterval;
                return result;
            }

            AudioClip clip = null;
            int clipIdx = -1;
            for (int i = 0; i < entry.clips.Length; i++)
            {
                if (entry.clips[i] != null)
                {
                    clip = entry.clips[i];
                    clipIdx = i;
                    break;
                }
            }
            if (clip == null) return result;

            int slotIdx = nextLegacySlotIndex;
            nextLegacySlotIndex = (nextLegacySlotIndex + 1) % voices.Length;
            float pitch = randomizePitch ? NextPrngRange(0.93f, 1.07f) : 1f;
            float finalVol = Mathf.Clamp01(sfxVol);

            lastSfxPlayTimes[typeIdx] = now;
            CommitVoicePlay(slotIdx, type, entry.category, clip, finalVol, pitch, entry.priority, now);

            CountActiveVoices(type, entry.category, out result.ActiveTypeVoices, out result.ActiveCategoryVoices, out result.ActiveTotalVoices);
            result.Outcome = SfxPlayOutcome.Played;
            result.Clip = clip;
            result.VariantIndex = clipIdx;
            result.Volume = finalVol;
            result.Pitch = pitch;
            return result;
        }

        /// <summary>
        /// 21.19: voices that start together add up in phase. When the summed gain of this voice and the voices started
        /// within <see cref="AudioCatalog.onsetWindowSeconds"/> exceeds <see cref="AudioCatalog.onsetGainBudget"/>,
        /// the whole group is scaled down to the budget. Ordinary fights stay under it; explosion chains do not.
        /// </summary>
        private float FitOnsetBudget(int slotIndex, float volume, float now)
        {
            float budget = catalog.onsetGainBudget;
            float window = catalog.onsetWindowSeconds;
            if (budget <= 0f || window <= 0f) return volume;

            float sum = volume;
            for (int i = 0; i < voices.Length; i++)
            {
                if (i == slotIndex || !voices[i].Active || now - voices[i].StartTime >= window) continue;
                sum += voices[i].EffectiveVolume;
            }
            if (sum <= budget) return volume;

            float scale = budget / sum;
            for (int i = 0; i < voices.Length; i++)
            {
                if (i == slotIndex || !voices[i].Active || now - voices[i].StartTime >= window) continue;
                voices[i].EffectiveVolume *= scale;
                if (sfxSources != null && i < sfxSources.Length && sfxSources[i] != null)
                    sfxSources[i].volume = voices[i].EffectiveVolume;
            }
            return volume * scale;
        }

        private void CommitVoicePlay(int slotIndex, SfxType type, SfxCategory category, AudioClip clip, float volume, float pitch, int priority, float now)
        {
            float clipDuration = clip.length > 0.01f ? clip.length / Mathf.Max(0.25f, pitch) : 0.1f;
            voices[slotIndex] = new VoiceSlot
            {
                Active = true,
                Type = type,
                Category = category,
                StartTime = now,
                EndTime = now + clipDuration,
                EffectiveVolume = volume,
                Priority = priority,
                Clip = clip,
                Pitch = pitch
            };

            if (sfxSources != null && slotIndex < sfxSources.Length)
            {
                AudioSource src = sfxSources[slotIndex];
                if (src != null)
                {
                    src.Stop();
                    src.clip = clip;
                    src.pitch = pitch;
                    src.volume = volume;
                    src.Play();
#if UNITY_EDITOR
                    BenchmarkVoicePlayed?.Invoke(type, clip, volume, pitch);
#endif
                }
            }
        }

        private int AcquireOrStealVoiceSlot(
            SfxType type,
            SfxCategory category,
            int priority,
            float newVolume,
            int typeMaxVoices,
            int categoryMaxVoices,
            float now,
            out SfxPlayOutcome outcome)
        {
            int freeSlot = -1;
            int typeCount = 0;
            int catCount = 0;

            for (int i = 0; i < voices.Length; i++)
            {
                if (!voices[i].Active)
                {
                    if (freeSlot < 0) freeSlot = i;
                    continue;
                }

                if (voices[i].Type == type) typeCount++;
                if (voices[i].Category == category) catCount++;
            }

            bool typeFull = typeCount >= typeMaxVoices;
            bool catFull = catCount >= categoryMaxVoices;
            bool poolFull = freeSlot < 0;

            if (!typeFull && !catFull && !poolFull)
            {
                outcome = SfxPlayOutcome.Played;
                return freeSlot;
            }

            // Select stealing pool scope: type cap -> category cap -> global pool
            int victimIdx = -1;
            for (int i = 0; i < voices.Length; i++)
            {
                if (!voices[i].Active) continue;
                if (typeFull)
                {
                    if (voices[i].Type != type) continue;
                }
                else if (catFull)
                {
                    if (voices[i].Category != category) continue;
                }

                if (victimIdx < 0 || IsBetterStealVictim(voices[i], voices[victimIdx]))
                {
                    victimIdx = i;
                }
            }

            if (victimIdx < 0)
            {
                outcome = SfxPlayOutcome.DroppedVoiceLimit;
                return -1;
            }

            VoiceSlot victim = voices[victimIdx];
            float victimDuration = Mathf.Max(0.02f, victim.EndTime - victim.StartTime);
            float victimProgress = Mathf.Clamp01((now - victim.StartTime) / victimDuration);

            bool canSteal = priority > victim.Priority
                || (priority == victim.Priority && (newVolume > victim.EffectiveVolume * 1.15f || victimProgress >= 0.65f));

            if (!canSteal)
            {
                outcome = SfxPlayOutcome.DroppedVoiceLimit;
                return -1;
            }

            outcome = SfxPlayOutcome.Stolen;
            return victimIdx;
        }

        private static bool IsBetterStealVictim(in VoiceSlot candidate, in VoiceSlot currentBest)
        {
            if (candidate.Priority != currentBest.Priority)
            {
                return candidate.Priority < currentBest.Priority;
            }
            if (!Mathf.Approximately(candidate.EffectiveVolume, currentBest.EffectiveVolume))
            {
                return candidate.EffectiveVolume < currentBest.EffectiveVolume;
            }
            return candidate.StartTime < currentBest.StartTime;
        }

        private void ExpireFinishedVoices(float now)
        {
            for (int i = 0; i < voices.Length; i++)
            {
                if (!voices[i].Active) continue;

                bool expired = now >= voices[i].EndTime;
                if (!expired && !hasManualTime && sfxSources != null && i < sfxSources.Length)
                {
                    AudioSource src = sfxSources[i];
                    if (src != null && !src.isPlaying && (now - voices[i].StartTime) > 0.015f)
                    {
                        expired = true;
                    }
                }

                if (expired)
                {
                    voices[i].Active = false;
                    voices[i].Clip = null;
                }
            }
        }

        private void CountActiveVoices(SfxType type, SfxCategory category, out int typeVoices, out int catVoices, out int totalVoices)
        {
            typeVoices = 0;
            catVoices = 0;
            totalVoices = 0;
            for (int i = 0; i < voices.Length; i++)
            {
                if (!voices[i].Active) continue;
                totalVoices++;
                if (voices[i].Type == type) typeVoices++;
                if (voices[i].Category == category) catVoices++;
            }
        }

        private int PickVariantIndex(int typeIdx, AudioClip[] clips, bool updateHistory)
        {
            int validCount = 0;
            int firstValid = -1;
            int lastIdx = lastClipIndices[typeIdx];
            int nonRepeatingCount = 0;

            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null) continue;
                validCount++;
                if (firstValid < 0) firstValid = i;
                if (i != lastIdx) nonRepeatingCount++;
            }

            if (validCount == 0) return -1;
            if (validCount == 1 || nonRepeatingCount == 0)
            {
                if (updateHistory) lastClipIndices[typeIdx] = firstValid;
                return firstValid;
            }

            int pickTarget = NextPrngInt(nonRepeatingCount);
            int seen = 0;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null || i == lastIdx) continue;
                if (seen == pickTarget)
                {
                    if (updateHistory) lastClipIndices[typeIdx] = i;
                    return i;
                }
                seen++;
            }

            return firstValid;
        }

        private int CountRecentPlays(int typeIdx, float now, float windowSeconds)
        {
            int offset = typeIdx * DENSITY_RING_CAPACITY;
            int count = 0;
            for (int i = 0; i < DENSITY_RING_CAPACITY; i++)
            {
                float t = recentPlayTimes[offset + i];
                if (t < -100f) continue;
                float age = now - t;
                if (age >= 0f && age <= windowSeconds)
                {
                    count++;
                }
            }
            return count;
        }

        private void RecordRecentPlay(int typeIdx, float now)
        {
            int cursor = recentWriteCursors[typeIdx];
            recentPlayTimes[typeIdx * DENSITY_RING_CAPACITY + cursor] = now;
            recentWriteCursors[typeIdx] = (cursor + 1) % DENSITY_RING_CAPACITY;
        }

        private uint NextPrngUInt()
        {
            uint x = prngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            prngState = x != 0u ? x : 0x9E3779B9u;
            return prngState;
        }

        private int NextPrngInt(int maxExclusive)
        {
            if (maxExclusive <= 1) return 0;
            return (int)(NextPrngUInt() % (uint)maxExclusive);
        }

        private float NextPrngRange(float min, float max)
        {
            if (max <= min) return min;
            float t = (NextPrngUInt() & 0x00FFFFFFu) / 16777215f;
            return min + (max - min) * t;
        }

        public static float ComputeViewportAttenuation(Vector3 viewportPoint, float innerPadding, float outerPadding, float minVolume)
        {
            if (viewportPoint.z <= 0f) return 0f;

            float dx = viewportPoint.x < 0f
                ? -viewportPoint.x
                : (viewportPoint.x > 1f ? viewportPoint.x - 1f : 0f);
            float dy = viewportPoint.y < 0f
                ? -viewportPoint.y
                : (viewportPoint.y > 1f ? viewportPoint.y - 1f : 0f);
            float dist = dx > dy ? dx : dy;

            if (dist <= innerPadding) return 1f;
            if (dist >= outerPadding) return 0f;

            float span = Mathf.Max(0.0001f, outerPadding - innerPadding);
            float t = Mathf.Clamp01((dist - innerPadding) / span);
            return Mathf.Lerp(1f, Mathf.Clamp01(minVolume), t);
        }

        /// <summary>The map's own run music (MapMusicService). Null restores the catalog's gameplay track.</summary>
        public AudioClip GameplayMusicOverride => gameplayMusicOverride;

        /// <summary>Replaces the gameplay track while a run on a map with its own music is alive. With
        /// <paramref name="switchNow"/>, a gameplay track that is already playing crossfades to the new one; without it
        /// (a run's scope going away) the playing track is left alone until the next <see cref="PlayMusic"/>, so a
        /// restart on the same map does not swap tracks twice.</summary>
        public void SetGameplayMusic(AudioClip clip, float volume = 1f, bool switchNow = true)
        {
            gameplayMusicOverride = clip;
            gameplayMusicOverrideVolume = volume;
            if (switchNow && currentMusic == MusicType.Gameplay) PlayMusic(MusicType.Gameplay);
        }

        private AudioClip ResolveMusicClip(MusicType type) =>
            type == MusicType.Gameplay && gameplayMusicOverride != null ? gameplayMusicOverride : catalog.GetMusicClip(type);

        private float ResolveMusicVolume(MusicType type) =>
            type == MusicType.Gameplay && gameplayMusicOverride != null
                ? gameplayMusicOverrideVolume
                : catalog.GetMusicVolume(type);

        public void PlayMusic(MusicType type)
        {
            AudioSource active = activeMusicIndex == 0 ? musicSourceA : musicSourceB;
            AudioSource inactive = activeMusicIndex == 0 ? musicSourceB : musicSourceA;

            if (type == currentMusic && active != null && active.isPlaying
                && (catalog == null || active.clip == ResolveMusicClip(type))) return;
            currentMusic = type;

            if (active == null) return;

            if (type == MusicType.None || catalog == null)
            {
                StopMusicSources();
                return;
            }

            AudioClip clip = ResolveMusicClip(type);
            if (clip == null)
            {
                StopMusicSources();
                return;
            }

            float fadeDuration = catalog.musicCrossfadeDuration;
            bool shouldCrossfade = isAudioUnlocked
                && fadeDuration > 0.01f
                && active.isPlaying
                && active.clip != null
                && active.clip != clip
                && inactive != null;

            if (shouldCrossfade)
            {
                activeMusicIndex = 1 - activeMusicIndex;
                AudioSource incoming = activeMusicIndex == 0 ? musicSourceA : musicSourceB;
                incoming.clip = clip;
                SetTrackGain(activeMusicIndex, ResolveMusicVolume(type));
                incoming.volume = 0f;
                incoming.Play();

                isCrossfading = true;
                crossfadeElapsed = 0f;
                crossfadeDuration = fadeDuration;
                ApplyVolumes();
                return;
            }

            isCrossfading = false;
            crossfadeElapsed = 0f;
            if (inactive != null)
            {
                inactive.Stop();
                inactive.clip = null;
                inactive.volume = 0f;
            }

            if (active.clip != clip)
            {
                active.clip = clip;
            }
            SetTrackGain(activeMusicIndex, ResolveMusicVolume(type));
            ApplyVolumes();
            if (isAudioUnlocked && !active.isPlaying)
            {
                active.Play();
            }
        }

        private void StopMusicSources()
        {
            isCrossfading = false;
            crossfadeElapsed = 0f;
            if (musicSourceA != null)
            {
                musicSourceA.Stop();
                musicSourceA.clip = null;
                musicSourceA.volume = 0f;
            }
            if (musicSourceB != null)
            {
                musicSourceB.Stop();
                musicSourceB.clip = null;
                musicSourceB.volume = 0f;
            }
        }

        public void SetMusicVolume(float value, bool saveImmediately = false)
        {
            float clamped = Mathf.Clamp01(value);
            if (saveManager?.Data != null)
            {
                saveManager.Data.musicVolume = clamped;
                if (saveImmediately) saveManager.Save();
            }
            ApplyVolumes();
        }

        public void SetSfxVolume(float value, bool saveImmediately = false)
        {
            float clamped = Mathf.Clamp01(value);
            if (saveManager?.Data != null)
            {
                saveManager.Data.sfxVolume = clamped;
                if (saveImmediately) saveManager.Save();
            }
            ApplyVolumes();
        }

        public void SetMusicDucked(bool ducked)
        {
            musicDuckMultiplier = ducked ? 0.5f : 1f;
            ApplyVolumes();
        }

        public void SaveSettings()
        {
            saveManager?.Save();
        }

        private void ApplyVolumes()
        {
            if (isCrossfading)
            {
                ApplyCrossfadeVolumes(MusicCrossfadeProgress);
                return;
            }

            AudioSource active = activeMusicIndex == 0 ? musicSourceA : musicSourceB;
            AudioSource inactive = activeMusicIndex == 0 ? musicSourceB : musicSourceA;
            if (active != null) active.volume = EffectiveMusicVolume * TrackGain(activeMusicIndex);
            if (inactive != null) inactive.volume = 0f;
        }

        private void ApplyCrossfadeVolumes(float t)
        {
            float targetVol = EffectiveMusicVolume;
            AudioSource incoming = activeMusicIndex == 0 ? musicSourceA : musicSourceB;
            AudioSource outgoing = activeMusicIndex == 0 ? musicSourceB : musicSourceA;
            if (incoming != null) incoming.volume = targetVol * TrackGain(activeMusicIndex) * t;
            if (outgoing != null) outgoing.volume = targetVol * TrackGain(1 - activeMusicIndex) * (1f - t);
        }

        private float TrackGain(int sourceIndex) => sourceIndex == 0 ? musicTrackGainA : musicTrackGainB;

        private void SetTrackGain(int sourceIndex, float gain)
        {
            if (sourceIndex == 0) musicTrackGainA = Mathf.Max(0f, gain);
            else musicTrackGainB = Mathf.Max(0f, gain);
        }

        public void Dispose()
        {
            if (audioHost != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(audioHost);
                else UnityEngine.Object.DestroyImmediate(audioHost);
                audioHost = null;
                musicSourceA = null;
                musicSourceB = null;
                sfxSources = null;
            }
#if UNITY_EDITOR
            if (editorPreviewListener != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(editorPreviewListener);
                else UnityEngine.Object.DestroyImmediate(editorPreviewListener);
                editorPreviewListener = null;
            }
#endif
        }
    }
}

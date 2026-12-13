using System;
using UnityEngine;

namespace ProjectB.Data
{
    public enum SfxType
    {
        Hit = 0,
        EnemyDeath = 1,
        XpPickup = 2,
        CoinPickup = 3,
        LevelUp = 4,
        HeroHit = 5,
        ShieldUlt = 6,
        BossSpawn = 7,
        SecretPickup = 8,
        UiClick = 9,
        Explosion = 10,
        LightningZap = 11,
        CritHit = 12,
        Fanfare = 13,
        PoisonSplash = 14,
        ArrowWhoosh = 15,
        IceShatter = 16,
        BossDeath = 17,
        ShrineStart = 18,
        ComboMilestone = 19,
        UiConfirm = 20,
        UiError = 21,
        UltReady = 22,
        HeroDeath = 23,
        EnemyDeathHeavy = 24,
        // Sprint 21.7e: elemental reactions and the "new reaction" chime.
        ReactionExplosion = 25,
        ReactionWildfire = 26,
        ReactionSteam = 27,
        ReactionThaw = 28,
        ReactionFreeze = 29,
        ReactionShock = 30,
        ReactionThermalShock = 31,
        ReactionVortex = 32,
        ReactionDiscovered = 33
    }

    public enum SfxCategory
    {
        Ui = 0,
        Hit = 1,
        Death = 2,
        Pickup = 3,
        Big = 4,
        Hero = 5
    }

    public enum MusicType
    {
        None = 0,
        Menu = 1,
        Gameplay = 2,
        Boss = 3
    }

    [Serializable]
    public class SfxCategoryConfig
    {
        public SfxCategory category;
        [Range(0f, 1.5f)] public float volume = 1f;
        [Range(1, 24)] public int maxVoices = 4;
    }

    [Serializable]
    public class SfxEntry
    {
        public SfxType type;
        public AudioClip[] clips;
        public SfxCategory category = SfxCategory.Hit;
        [Range(0f, 1.5f)] public float volume = 1f;
        [Range(0.5f, 2f)] public float pitchMin = 0.94f;
        [Range(0.5f, 2f)] public float pitchMax = 1.06f;
        [Min(0f)] public float minInterval = 0.045f;
        [Range(1, 24)] public int maxVoices = 4;
        [Range(0, 100)] public int priority = 50;
        public bool useDensityAttenuation = true;
        public bool usePitchLadder = false;
    }

    [CreateAssetMenu(fileName = "AudioCatalog", menuName = "ProjectB/Data/Audio Catalog")]
    public class AudioCatalog : ScriptableObject
    {
        [Header("Sound Effects (Data-Driven)")]
        public SfxCategoryConfig[] categories;
        public SfxEntry[] sfxEntries;

        [Header("Music")]
        public AudioClip menuMusicClip;
        public AudioClip gameplayMusicClip;
        public AudioClip bossMusicClip;
        [Tooltip("Per-track gain that evens out the loudness of the music files (1 = the file as is).")]
        [Range(0f, 1.5f)] public float menuMusicVolume = 1f;
        [Range(0f, 1.5f)] public float gameplayMusicVolume = 1f;
        [Range(0f, 1.5f)] public float bossMusicVolume = 1f;

        [Header("Base Mix Levels")]
        [Range(0f, 1.5f)] public float musicBaseVolume = 0.75f;
        [Range(0f, 1.5f)] public float sfxBaseVolume = 0.75f;
        [Range(0f, 3f)] public float musicCrossfadeDuration = 0.75f;
        [Range(0f, 1f)] public float attractModeSfxMultiplier = 0f;

        [Header("Code Mixer & Limits")]
        [Range(8, 48)] public int voicePoolSize = 24;
        [Range(0.05f, 1f)] public float densityWindowSeconds = 0.25f;
        [Range(0.05f, 1f)] public float densityMinGain = 0.25f;
        [Tooltip("Voices that start within this window add up in phase (a chain of explosions and reactions).")]
        [Range(0f, 0.2f)] public float onsetWindowSeconds = 0.035f;
        [Tooltip("Largest summed gain of the voices that start together; a louder group is scaled down as a whole. 0 = off.")]
        [Range(0f, 10f)] public float onsetGainBudget = 4f;

        [Header("XP Pitch Ladder")]
        [Range(0, 24)] public int pitchLadderMaxSemitones = 12;
        [Range(0.1f, 2f)] public float pitchLadderResetSeconds = 0.6f;

        [Header("Offscreen Viewport Attenuation")]
        [Range(0f, 0.25f)] public float offscreenInnerPadding = 0.04f;
        [Range(0.05f, 0.5f)] public float offscreenOuterPadding = 0.20f;
        [Range(0f, 1f)] public float offscreenMinVolume = 0.20f;

        [NonSerialized] private SfxEntry[] entryByType;
        [NonSerialized] private SfxCategoryConfig[] categoryByIndex;
        [NonSerialized] private bool lookupBuilt;

        private static readonly int SfxTypeCount = Enum.GetValues(typeof(SfxType)).Length;
        private static readonly int SfxCategoryCount = Enum.GetValues(typeof(SfxCategory)).Length;

        private void OnEnable()
        {
            lookupBuilt = false;
        }

        private void OnValidate()
        {
            RebuildLookup();
        }

        public void RebuildLookup()
        {
            if (entryByType == null || entryByType.Length != SfxTypeCount)
            {
                entryByType = new SfxEntry[SfxTypeCount];
            }
            else
            {
                Array.Clear(entryByType, 0, entryByType.Length);
            }

            if (sfxEntries != null)
            {
                for (int i = 0; i < sfxEntries.Length; i++)
                {
                    SfxEntry entry = sfxEntries[i];
                    if (entry == null) continue;
                    int idx = (int)entry.type;
                    if (idx >= 0 && idx < entryByType.Length && entryByType[idx] == null)
                    {
                        entryByType[idx] = entry;
                    }
                }
            }

            if (categoryByIndex == null || categoryByIndex.Length != SfxCategoryCount)
            {
                categoryByIndex = new SfxCategoryConfig[SfxCategoryCount];
            }
            else
            {
                Array.Clear(categoryByIndex, 0, categoryByIndex.Length);
            }

            if (categories != null)
            {
                for (int i = 0; i < categories.Length; i++)
                {
                    SfxCategoryConfig cfg = categories[i];
                    if (cfg == null) continue;
                    int idx = (int)cfg.category;
                    if (idx >= 0 && idx < categoryByIndex.Length && categoryByIndex[idx] == null)
                    {
                        categoryByIndex[idx] = cfg;
                    }
                }
            }

            for (int i = 0; i < categoryByIndex.Length; i++)
            {
                if (categoryByIndex[i] == null)
                {
                    categoryByIndex[i] = GetDefaultCategoryConfig((SfxCategory)i);
                }
            }

            lookupBuilt = true;
        }

        private void EnsureLookup()
        {
            if (!lookupBuilt)
            {
                RebuildLookup();
            }
        }

        public SfxEntry GetEntry(SfxType type)
        {
            EnsureLookup();
            int idx = (int)type;
            if (idx < 0 || idx >= entryByType.Length) return null;
            SfxEntry entry = entryByType[idx];
            if (entry == null && type == SfxType.UiConfirm)
            {
                entry = entryByType[(int)SfxType.UiClick];
            }
            return entry;
        }

        public SfxCategoryConfig GetCategoryConfig(SfxCategory category)
        {
            EnsureLookup();
            int idx = (int)category;
            if (idx < 0 || idx >= categoryByIndex.Length)
            {
                return GetDefaultCategoryConfig(category);
            }
            return categoryByIndex[idx] ?? GetDefaultCategoryConfig(category);
        }

        public AudioClip GetSfxClip(SfxType type)
        {
            SfxEntry entry = GetEntry(type);
            if (entry == null || entry.clips == null) return null;
            for (int i = 0; i < entry.clips.Length; i++)
            {
                if (entry.clips[i] != null) return entry.clips[i];
            }
            return null;
        }

        public void SetEntryClips(SfxType type, params AudioClip[] clips)
        {
            if (sfxEntries == null)
            {
                sfxEntries = Array.Empty<SfxEntry>();
            }

            for (int i = 0; i < sfxEntries.Length; i++)
            {
                if (sfxEntries[i] != null && sfxEntries[i].type == type)
                {
                    sfxEntries[i].clips = clips;
                    RebuildLookup();
                    return;
                }
            }

            var expanded = new SfxEntry[sfxEntries.Length + 1];
            Array.Copy(sfxEntries, expanded, sfxEntries.Length);
            expanded[sfxEntries.Length] = new SfxEntry
            {
                type = type,
                clips = clips,
                category = GetDefaultCategoryForType(type)
            };
            sfxEntries = expanded;
            RebuildLookup();
        }

        public AudioClip GetMusicClip(MusicType type)
        {
            return type switch
            {
                MusicType.Menu => menuMusicClip,
                MusicType.Gameplay => gameplayMusicClip,
                MusicType.Boss => bossMusicClip,
                _ => null
            };
        }

        public float GetMusicVolume(MusicType type)
        {
            return type switch
            {
                MusicType.Menu => menuMusicVolume,
                MusicType.Gameplay => gameplayMusicVolume,
                MusicType.Boss => bossMusicVolume,
                _ => 1f
            };
        }

        public static SfxCategory GetDefaultCategoryForType(SfxType type)
        {
            return type switch
            {
                SfxType.Hit or SfxType.CritHit or SfxType.ArrowWhoosh => SfxCategory.Hit,
                SfxType.EnemyDeath or SfxType.EnemyDeathHeavy => SfxCategory.Death,
                SfxType.XpPickup or SfxType.CoinPickup or SfxType.SecretPickup => SfxCategory.Pickup,
                SfxType.HeroHit or SfxType.HeroDeath or SfxType.ShieldUlt or SfxType.UltReady => SfxCategory.Hero,
                SfxType.UiClick or SfxType.UiConfirm or SfxType.UiError => SfxCategory.Ui,
                _ => SfxCategory.Big
            };
        }

        public static SfxCategoryConfig GetDefaultCategoryConfig(SfxCategory category)
        {
            return category switch
            {
                SfxCategory.Ui => new SfxCategoryConfig { category = category, volume = 0.85f, maxVoices = 3 },
                SfxCategory.Hit => new SfxCategoryConfig { category = category, volume = 0.80f, maxVoices = 4 },
                SfxCategory.Death => new SfxCategoryConfig { category = category, volume = 0.85f, maxVoices = 4 },
                SfxCategory.Pickup => new SfxCategoryConfig { category = category, volume = 0.78f, maxVoices = 4 },
                SfxCategory.Big => new SfxCategoryConfig { category = category, volume = 0.92f, maxVoices = 5 },
                SfxCategory.Hero => new SfxCategoryConfig { category = category, volume = 1.00f, maxVoices = 4 },
                _ => new SfxCategoryConfig { category = category, volume = 1f, maxVoices = 4 }
            };
        }
    }
}

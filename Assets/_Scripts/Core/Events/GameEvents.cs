using UnityEngine;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Abilities;
using ProjectB.LevelUp;
using ProjectB.Enemies;

namespace ProjectB.Core.Events
{
    /// <summary>
    /// Враг получил урон. Публикуется из EnemyBase.TakeDamage()
    /// </summary>
    public struct EnemyDamagedEvent
    {
        public Vector3 Position;
        public int Damage;
        public bool IsBossOrMiniBoss;
        public bool IsCrit;
        public bool IsBlocked;
        /// <summary>Sprint 19.3: stable id of the damaged enemy (instance id) for per-target aggregation.</summary>
        public int TargetId;
        /// <summary>Sprint 19.3: target max HP (number size = share of max HP).</summary>
        public int TargetMaxHp;
        /// <summary>Sprint 19.3: this hit brought HP to 0.</summary>
        public bool IsKillingBlow;
        /// <summary>Sprint 19.3: horizontal body radius, filled for bosses / mini-bosses only (side crits).</summary>
        public float TargetRadius;
        /// <summary>Sprint 21.7: damage over time from Burning / Poisoned — numbers yes, hit sound no.</summary>
        public bool IsStatusDamage;
        /// <summary>Sprint 21.11: element of the hit (None = physical) — damage numbers take its colour.</summary>
        public ProjectB.Elements.Element Element;

        public EnemyDamagedEvent(Vector3 position, int damage, bool isBossOrMiniBoss, bool isCrit = false, bool isBlocked = false)
        {
            Position = position;
            Damage = damage;
            IsBossOrMiniBoss = isBossOrMiniBoss;
            IsCrit = isCrit;
            IsBlocked = isBlocked;
            TargetId = 0;
            TargetMaxHp = 0;
            IsKillingBlow = false;
            TargetRadius = 0f;
            IsStatusDamage = false;
            Element = ProjectB.Elements.Element.None;
        }

        public EnemyDamagedEvent(
            Vector3 position,
            int damage,
            bool isBossOrMiniBoss,
            bool isCrit,
            bool isBlocked,
            int targetId,
            int targetMaxHp,
            bool isKillingBlow,
            float targetRadius)
        {
            Position = position;
            Damage = damage;
            IsBossOrMiniBoss = isBossOrMiniBoss;
            IsCrit = isCrit;
            IsBlocked = isBlocked;
            TargetId = targetId;
            TargetMaxHp = targetMaxHp;
            IsKillingBlow = isKillingBlow;
            TargetRadius = targetRadius;
            IsStatusDamage = false;
            Element = ProjectB.Elements.Element.None;
        }
    }

    /// <summary>
    /// Кристалл XP подобран героем.
    /// </summary>
    public struct XpCollectedEvent
    {
        public int Amount;

        public XpCollectedEvent(int amount)
        {
            Amount = amount;
        }
    }

    /// <summary>
    /// Враг погиб. Публикуется из EnemyBase.Die()
    /// </summary>
    public struct EnemyDiedEvent
    {
        public Vector3 Position;
        public EnemyData EnemyData;
        public bool WasElite;
        public bool WasMiniBoss;
        public bool WasBoss;
        public string BossId;
        public EliteArchetype EliteArchetype;
        public int ShardMultiplier;
        public float BodyRadius;
        public float BodyHeight;
        /// <summary>Миньон, призванный боссом или саммонером: урезанный дроп, не считается убийством (G1).</summary>
        public bool WasSummoned;

        public EnemyDiedEvent(
            Vector3 position,
            EnemyData enemyData,
            bool wasElite,
            bool wasMiniBoss = false,
            bool wasBoss = false,
            string bossId = null,
            EliteArchetype eliteArchetype = EliteArchetype.None,
            int shardMultiplier = 1,
            bool wasSummoned = false,
            float bodyRadius = 0f,
            float bodyHeight = 0f)
        {
            WasSummoned = wasSummoned;
            BodyRadius = bodyRadius;
            BodyHeight = bodyHeight;
            Position = position;
            EnemyData = enemyData;
            WasElite = wasElite;
            WasMiniBoss = wasMiniBoss;
            WasBoss = wasBoss;
            BossId = bossId;
            EliteArchetype = eliteArchetype;
            ShardMultiplier = shardMultiplier > 1 ? shardMultiplier : 1;
        }
    }

    /// <summary>
    /// Появился босс или мини-босс.
    /// </summary>
    public struct BossSpawnedEvent
    {
        public string BossId;
        public string DisplayName;
        public int CurrentHp;
        public int MaxHp;
        public bool IsMiniBoss;
        public BossBase Boss;

        public BossSpawnedEvent(string bossId, string displayName, int currentHp, int maxHp, bool isMiniBoss, BossBase boss = null)
        {
            BossId = bossId;
            DisplayName = displayName;
            CurrentHp = currentHp;
            MaxHp = maxHp;
            IsMiniBoss = isMiniBoss;
            Boss = boss;
        }
    }

    /// <summary>
    /// Изменилось здоровье активного босса или мини-босса.
    /// </summary>
    public struct BossHealthChangedEvent
    {
        public string BossId;
        public int CurrentHp;
        public int MaxHp;

        public BossHealthChangedEvent(string bossId, int currentHp, int maxHp)
        {
            BossId = bossId;
            CurrentHp = currentHp;
            MaxHp = maxHp;
        }
    }

    /// <summary>
    /// Босс или мини-босс побеждён.
    /// </summary>
    public struct BossDefeatedEvent
    {
        public string BossId;
        public bool IsMiniBoss;

        public BossDefeatedEvent(string bossId, bool isMiniBoss)
        {
            BossId = bossId;
            IsMiniBoss = isMiniBoss;
        }
    }

    /// <summary>
    /// The wave number changed (22.1d2: <see cref="ProjectB.Core.LegacyWaveCounter"/>, a function of run time).
    /// Played time publishes one event per wave, in order; a clock jump publishes one event from the old to the new wave.
    /// </summary>
    public struct WaveCompletedEvent
    {
        public int CompletedWave;
        public int NextWave;

        public WaveCompletedEvent(int completedWave, int nextWave)
        {
            CompletedWave = completedWave;
            NextWave = nextWave;
        }
    }

    /// <summary>
    /// Герой получил новый уровень. Публикуется из HeroExperience.LevelUp()
    /// </summary>
    public struct HeroLeveledUpEvent
    {
        public int NewLevel;

        public HeroLeveledUpEvent(int newLevel)
        {
            NewLevel = newLevel;
        }
    }

    /// <summary>
    /// Новая способность добавлена герою. Публикуется из HeroAbilities.AddAbility()
    /// </summary>
    public struct AbilityUnlockedEvent
    {
        public string AbilityId;
        public AbilityType AbilityType;

        public AbilityUnlockedEvent(string abilityId, AbilityType abilityType)
        {
            AbilityId = abilityId;
            AbilityType = abilityType;
        }
    }

    /// <summary>
    /// Герой погиб. Публикуется из HeroHealth.Die()
    /// </summary>
    public struct HeroDiedEvent
    {
    }

    /// <summary>
    /// Монета подобрана. Публикуется при зачислении монет.
    /// </summary>
    public struct CoinCollectedEvent
    {
        public int Amount;

        public CoinCollectedEvent(int amount)
        {
            Amount = amount;
        }
    }

    /// <summary>
    /// The run ended: the hero died or (22.1e) the map's boss was killed — <see cref="Outcome"/>. Published once from
    /// <see cref="GameManager.EndRun"/> at the moment of the end, after the save. <see cref="CoinsEarned"/> includes
    /// the victory reward.
    /// </summary>
    public struct GameOverEvent
    {
        public int WaveReached;
        public int CoinsEarned;
        public RunOutcome Outcome;

        public GameOverEvent(int waveReached, int coinsEarned) : this(waveReached, coinsEarned, RunOutcome.Death)
        {
        }

        public GameOverEvent(int waveReached, int coinsEarned, RunOutcome outcome)
        {
            WaveReached = waveReached;
            CoinsEarned = coinsEarned;
            Outcome = outcome;
        }
    }

    /// <summary>
    /// Секретный предмет на арене подобран героем.
    /// </summary>
    public struct SecretItemCollectedEvent
    {
        public string ItemId;
        public string DisplayName;
        public string RewardSummary;

        public SecretItemCollectedEvent(string itemId, string displayName, string rewardSummary)
        {
            ItemId = itemId;
            DisplayName = displayName;
            RewardSummary = rewardSummary;
        }
    }

    /// <summary>
    /// Огненный шар способности Fireball взорвался в точке попадания.
    /// </summary>
    public struct FireballExplodedEvent
    {
        public Vector3 Position;
        public float Radius;

        public FireballExplodedEvent(Vector3 position, float radius)
        {
            Position = position;
            Radius = radius;
        }
    }

    /// <summary>
    /// Удар метеора ультимейта Мага в указанной точке.
    /// </summary>
    public struct MeteorImpactEvent
    {
        public Vector3 Position;
        public float Radius;

        public bool IsEnemy;

        public MeteorImpactEvent(Vector3 position, float radius, bool isEnemy = false)
        {
            Position = position;
            Radius = radius;
            IsEnemy = isEnemy;
        }
    }

    /// <summary>
    /// Сейсмическая волна способности Seismic Hammer.
    /// </summary>
    public struct SeismicSlamEvent
    {
        public Vector3 Position;
        public float Radius;

        public SeismicSlamEvent(Vector3 position, float radius)
        {
            Position = position;
            Radius = radius;
        }
    }

    /// <summary>
    /// Детонация врага-подрывника (ExploderEnemy).
    /// </summary>
    public struct EnemyExplodedEvent
    {
        public Vector3 Position;
        public float Radius;

        public EnemyExplodedEvent(Vector3 position, float radius)
        {
            Position = position;
            Radius = radius;
        }
    }

    /// <summary>
    /// Всплеск ледяной магии босса Frost Lich (ледяные шипы или старт бури).
    /// </summary>
    public struct FrostLichNovaEvent
    {
        public Vector3 Position;
        public float Radius;
        public bool IsBlizzard;

        public FrostLichNovaEvent(Vector3 position, float radius, bool isBlizzard)
        {
            Position = position;
            Radius = radius;
            IsBlizzard = isBlizzard;
        }
    }

    /// <summary>
    /// Волна стрел ультимейта Рейнджера (Arrow Rain).
    /// </summary>
    public struct ArrowRainWaveEvent
    {
        public Vector3 Position;
        public float Radius;
        public int WaveIndex;

        public ArrowRainWaveEvent(Vector3 position, float radius, int waveIndex)
        {
            Position = position;
            Radius = radius;
            WaveIndex = waveIndex;
        }
    }

    /// <summary>
    /// Выброс кольца спектральных черепов ультимейта Некроманта (Soul Nova).
    /// </summary>
    public struct SoulNovaCastEvent
    {
        public Vector3 Position;
        public float Range;
        public int HealAmount;

        public SoulNovaCastEvent(Vector3 position, float range, int healAmount)
        {
            Position = position;
            Range = range;
            HealAmount = healAmount;
        }
    }

    /// <summary>
    /// Взрыв воксельной бочки на арене (ExplosiveBarrel).
    /// </summary>
    public struct BarrelExplodedEvent
    {
        public Vector3 Position;
        public float Radius;
        public int EnemiesHit;
        /// <summary>0 — бочка, взорванная напрямую; N — N-е звено цепной реакции.</summary>
        public int ChainDepth;

        public BarrelExplodedEvent(Vector3 position, float radius, int enemiesHit, int chainDepth = 0)
        {
            Position = position;
            Radius = radius;
            EnemiesHit = enemiesHit;
            ChainDepth = chainDepth;
        }
    }

    /// <summary>
    /// Герой пнул бочку: подожжён фитиль, бочка откатывается в направлении <see cref="Direction"/>.
    /// </summary>
    public struct BarrelIgnitedEvent
    {
        public Vector3 Position;
        public Vector3 Direction;

        public BarrelIgnitedEvent(Vector3 position, Vector3 direction)
        {
            Position = position;
            Direction = direction;
        }
    }

    /// <summary>
    /// Подбор кристалла-пылесоса (Vacuum Magnet), притянувшего все пикапы на арене.
    /// </summary>
    public struct VacuumMagnetCollectedEvent
    {
        public Vector3 Position;
        public int XpMagnetized;
        public int CoinsMagnetized;

        public VacuumMagnetCollectedEvent(Vector3 position, int xpMagnetized, int coinsMagnetized)
        {
            Position = position;
            XpMagnetized = xpMagnetized;
            CoinsMagnetized = coinsMagnetized;
        }
    }

    public enum ShrineEventType
    {
        Started = 0,
        Progress = 1,
        Completed = 2
    }

    /// <summary>
    /// Событие прогресса или завершения Алтаря Испытания (ChallengeShrine).
    /// </summary>
    public struct ChallengeShrineEvent
    {
        public ShrineEventType EventType;
        public Vector3 Position;
        public int RemainingElites;
        public int TotalElites;
        public int CoinReward;

        public ChallengeShrineEvent(
            ShrineEventType eventType,
            Vector3 position,
            int remainingElites,
            int totalElites,
            int coinReward)
        {
            EventType = eventType;
            Position = position;
            RemainingElites = remainingElites;
            TotalElites = totalElites;
            CoinReward = coinReward;
        }
    }

    /// <summary>
    /// Ударная волна ультимейта Рыцаря (Aegis Shield) при активации.
    /// </summary>
    public struct ShieldShockwaveEvent
    {
        public Vector3 Position;
        public float Radius;

        public ShieldShockwaveEvent(Vector3 position, float radius)
        {
            Position = position;
            Radius = radius;
        }
    }

    /// <summary>
    /// Способность достигла порога Overdrive (каждые 10 уровней: Lv 10, Lv 20, Lv 30...).
    /// </summary>
    public struct AbilityOverdriveEvent
    {
        public string AbilityId;
        public string AbilityName;
        public int Level;
        public int Tier;
        public string TierLabel;

        public AbilityOverdriveEvent(string abilityId, string abilityName, int level, int tier, string tierLabel)
        {
            AbilityId = abilityId;
            AbilityName = abilityName;
            Level = level;
            Tier = tier;
            TierLabel = tierLabel;
        }
    }

    /// <summary>
    /// Достигнут рубеж комбо-убийств (x15, x30, x50, x100).
    /// </summary>
    public struct ComboMilestoneEvent
    {
        public int ComboCount;
        public int MilestoneTier;
        public float RewardBonusPercent;

        public ComboMilestoneEvent(int comboCount, int milestoneTier, float rewardBonusPercent)
        {
            ComboCount = comboCount;
            MilestoneTier = milestoneTier;
            RewardBonusPercent = rewardBonusPercent;
        }
    }

    /// <summary>
    /// Универсальный запрос на проигрывание SFX от способностей и реакций без прямой зависимости от AudioManager.
    /// </summary>
    public struct AbilitySfxEvent
    {
        public SfxType SfxType;
        public float VolumeScale;

        public AbilitySfxEvent(SfxType sfxType, float volumeScale = 1f)
        {
            SfxType = sfxType;
            VolumeScale = volumeScale;
        }
    }

    /// <summary>
    /// Началось динамическое событие волны (Swarm Rush, Gold Goblin, Blood Moon, Elite Ambush).
    /// </summary>
    public struct WaveEventStartedEvent
    {
        public WaveEventType EventType;
        public string Title;
        public string Subtitle;
        public float Duration;

        public WaveEventStartedEvent(WaveEventType eventType, string title, string subtitle, float duration)
        {
            EventType = eventType;
            Title = title;
            Subtitle = subtitle;
            Duration = duration;
        }
    }

    /// <summary>
    /// Динамическое событие волны завершилось (по таймеру или после победы над целью).
    /// </summary>
    public struct WaveEventEndedEvent
    {
        public WaveEventType EventType;
        public bool Completed;
        public Vector3 RewardPosition;

        public WaveEventEndedEvent(WaveEventType eventType, bool completed, Vector3 rewardPosition)
        {
            EventType = eventType;
            Completed = completed;
            RewardPosition = rewardPosition;
        }
    }

    /// <summary>
    /// Призыватель (SummonerEnemy) призвал миньонов и исцелил ближайших союзников.
    /// </summary>
    public struct EnemySummonHealEvent
    {
        public Vector3 Position;
        public float Radius;
        public int HealedCount;

        public EnemySummonHealEvent(Vector3 position, float radius, int healedCount)
        {
            Position = position;
            Radius = radius;
            HealedCount = healedCount;
        }
    }

    /// <summary>
    /// Fired for every ally an enemy healer restored HP to (source → target), used for heal beams and "+HP" text.
    /// </summary>
    public struct EnemyHealedEvent
    {
        public Vector3 SourcePosition;
        public Vector3 TargetPosition;
        public int Amount;
        public bool TargetIsBoss;

        public EnemyHealedEvent(Vector3 sourcePosition, Vector3 targetPosition, int amount, bool targetIsBoss)
        {
            SourcePosition = sourcePosition;
            TargetPosition = targetPosition;
            Amount = amount;
            TargetIsBoss = targetIsBoss;
        }
    }

    /// <summary>
    /// Босс Demon Lord перешёл во 2-ю фазу ярости (< 50% HP).
    /// </summary>
    public struct DemonLordEnragedEvent
    {
        public Vector3 Position;

        public DemonLordEnragedEvent(Vector3 position)
        {
            Position = position;
        }
    }

    /// <summary>
    /// Sprint 19.6.4: a heavy boss footstep. <see cref="Trauma"/> already fades with the hero's distance from the body.
    /// </summary>
    public struct BossFootstepEvent
    {
        public Vector3 Position;
        public float Trauma;

        public BossFootstepEvent(Vector3 position, float trauma)
        {
            Position = position;
            Trauma = trauma;
        }
    }

    /// <summary>
    /// Sprint 11: Boss Shards awarded during a run (mini-boss +1, boss +5, shrine +2).
    /// </summary>
    public struct BossShardsGainedEvent
    {
        public Vector3 Position;
        public int Amount;
        public int RunTotal;

        public BossShardsGainedEvent(Vector3 position, int amount, int runTotal)
        {
            Position = position;
            Amount = amount;
            RunTotal = runTotal;
        }
    }

    /// <summary>
    /// Sprint 11: Keystone "Second Wind" saved the hero from a lethal hit.
    /// </summary>
    public struct SecondWindTriggeredEvent
    {
        public Vector3 Position;
        public float Radius;
        public int PushedEnemies;

        public SecondWindTriggeredEvent(Vector3 position, float radius, int pushedEnemies)
        {
            Position = position;
            Radius = radius;
            PushedEnemies = pushedEnemies;
        }
    }

    /// <summary>
    /// Sprint 21.7: an elemental reaction happened (Freeze, Stun, Shatter, Thermal Shock, Wildfire …).
    /// Feeds reaction labels, the "new reaction" toast, achievements and telemetry.
    /// </summary>
    public struct ReactionTriggeredEvent
    {
        public ProjectB.Elements.ReactionId Reaction;
        public Vector3 Position;
        /// <summary>A boss or mini-boss was Staggered instead of being frozen or stunned.</summary>
        public bool Staggered;
        /// <summary>Size of a surface or cloud reaction (21.7c); 0 for a reaction on one enemy.</summary>
        public float Radius;

        public ReactionTriggeredEvent(ProjectB.Elements.ReactionId reaction, Vector3 position, bool staggered, float radius = 0f)
        {
            Reaction = reaction;
            Position = position;
            Staggered = staggered;
            Radius = radius;
        }

        public bool IsSurfaceReaction => Radius > 0f;
    }

    /// <summary>
    /// Sprint 21.18: a reaction running through a puddle (an explosion rolling through poison, fire racing across
    /// tar) reached more cells. Visuals only: the reaction itself was counted once by <see cref="ReactionTriggeredEvent"/>.
    /// </summary>
    public struct SurfaceReactionBurstEvent
    {
        public ProjectB.Elements.ReactionId Reaction;
        public Vector3 Position;
        public float Radius;

        public SurfaceReactionBurstEvent(ProjectB.Elements.ReactionId reaction, Vector3 position, float radius)
        {
            Reaction = reaction;
            Position = position;
            Radius = radius;
        }
    }

    /// <summary>Sprint 21.7e: a reaction happened for the first time on this save.</summary>
    public struct ReactionDiscoveredEvent
    {
        public ProjectB.Elements.ReactionId Reaction;
        /// <summary>Reactions known on this save after this one.</summary>
        public int DiscoveredCount;

        public ReactionDiscoveredEvent(ProjectB.Elements.ReactionId reaction, int discoveredCount)
        {
            Reaction = reaction;
            DiscoveredCount = discoveredCount;
        }
    }

    public enum AbilityVfxType
    {
        SkyfallTelegraph = 0,
        SkyfallStrike = 1,
        GlacialFreeze = 2,
        GlacialShatter = 3,
        DecoyDeploy = 4,
        DecoyDetonate = 5,
        ChakramRicochet = 6,
        VampiricHeal = 10
    }

    /// <summary>
    /// Sprint 11: generic visual/audio feedback for the new abilities and ultimates.
    /// </summary>
    public struct AbilityVfxEvent
    {
        public AbilityVfxType VfxType;
        public Vector3 Position;
        public float Radius;

        public AbilityVfxEvent(AbilityVfxType vfxType, Vector3 position, float radius)
        {
            VfxType = vfxType;
            Position = position;
            Radius = radius;
        }
    }

    /// <summary>
    /// Sprint 16.2: Splitter Slime split into smaller slimelets upon death.
    /// </summary>
    public struct EnemySplitEvent
    {
        public Vector3 Position;
        public int SpawnedCount;

        public EnemySplitEvent(Vector3 position, int spawnedCount)
        {
            Position = position;
            SpawnedCount = spawnedCount;
        }
    }

    /// <summary>
    /// Sprint 16.2: Frost Wisp spawned a slowing frost zone on death.
    /// </summary>
    public struct FrostWispZoneSpawnedEvent
    {
        public Vector3 Position;
        public float Radius;

        public FrostWispZoneSpawnedEvent(Vector3 position, float radius)
        {
            Position = position;
            Radius = radius;
        }
    }

    /// <summary>
    /// Sprint 16.2: Siege Golemite's stone shell shattered into Phase 2 (exposed fast core).
    /// </summary>
    public struct SiegeShellBrokenEvent
    {
        public Vector3 Position;
        public float Scale;

        public SiegeShellBrokenEvent(Vector3 position, float scale)
        {
            Position = position;
            Scale = scale;
        }
    }

    /// <summary>
    /// Sprint 16.3: A wave mutator (Fog, Elite Surge, Glass Horde) started; since 22.1d1 it lasts combat seconds.
    /// </summary>
    public struct WaveMutatorStartedEvent
    {
        public WaveMutatorType MutatorType;
        public string Title;
        public string Subtitle;
        public float DurationSeconds;

        public WaveMutatorStartedEvent(
            WaveMutatorType mutatorType,
            string title,
            string subtitle,
            float durationSeconds)
        {
            MutatorType = mutatorType;
            Title = title;
            Subtitle = subtitle;
            DurationSeconds = durationSeconds;
        }
    }

    /// <summary>A kind of scheduled moment of the run (22.1d1).</summary>
    public enum RunBeatKind : byte
    {
        MiniBoss = 0,
        EventSlot = 1,
        LivingArena = 2
    }

    /// <summary>
    /// 22.1d1: a moment of the run schedule has come (<see cref="ProjectB.Core.RunTimeline"/>). The service of that
    /// kind does the action: the mini-boss spawner, the event stream, the arena. <see cref="Index"/> is the entry's
    /// index in its schedule block, <see cref="Seconds"/> the moment's run second (with the slot jitter).
    /// </summary>
    public struct RunBeatEvent
    {
        public RunBeatKind Kind;
        public int Index;
        public float Seconds;

        public RunBeatEvent(RunBeatKind kind, int index, float seconds)
        {
            Kind = kind;
            Index = index;
            Seconds = seconds;
        }
    }

    /// <summary>The phase of a run (22.1d2): the horde, then the map's boss fight, then (22.1e) the victory.</summary>
    public enum RunPhase : byte
    {
        Horde = 0,
        Boss = 1,
        Victory = 2
    }

    /// <summary>
    /// 22.1e: the map's boss was killed by damage (<see cref="ProjectB.Enemies.MapBossDirector"/>): the run is won.
    /// <see cref="RunSeconds"/> is the run second of the victory, <see cref="FightSeconds"/> how long the fight lasted.
    /// </summary>
    public struct RunVictoryEvent
    {
        public BossData Boss;
        public float RunSeconds;
        public float FightSeconds;

        public RunVictoryEvent(BossData boss, float runSeconds, float fightSeconds)
        {
            Boss = boss;
            RunSeconds = runSeconds;
            FightSeconds = fightSeconds;
        }
    }

    /// <summary>
    /// 22.1d2: the run's phase changed (<see cref="ProjectB.Enemies.MapBossDirector"/>): the map's boss arrived
    /// (<see cref="RunPhase.Boss"/>) or is gone (back to <see cref="RunPhase.Horde"/>). <see cref="Seconds"/> is the run second.
    /// </summary>
    public struct RunPhaseChangedEvent
    {
        public RunPhase Previous;
        public RunPhase Current;
        public float Seconds;

        public RunPhaseChangedEvent(RunPhase previous, RunPhase current, float seconds)
        {
            Previous = previous;
            Current = current;
            Seconds = seconds;
        }
    }

    /// <summary>
    /// Sprint 16.3: Active wave mutator ended cleanly.
    /// </summary>
    public struct WaveMutatorEndedEvent
    {
        public WaveMutatorType MutatorType;
        public bool Completed;

        public WaveMutatorEndedEvent(WaveMutatorType mutatorType, bool completed)
        {
            MutatorType = mutatorType;
            Completed = completed;
        }
    }

    /// <summary>
    /// Босс впал в ярость по таймеру боя (анти-кайт): быстрее и больнее с каждым шагом.
    /// </summary>
    public struct BossEnragedEvent
    {
        public Vector3 Position;
        public string BossId;
        public int Level;

        public BossEnragedEvent(Vector3 position, string bossId, int level)
        {
            Position = position;
            BossId = bossId;
            Level = level;
        }
    }

    /// <summary>
    /// Plan 22.4d: what kind of damage reached the hero. A <see cref="Hit"/> (an enemy, a projectile, a boss, a trap,
    /// the Explosion) always plays its full feedback; a <see cref="Status"/> tick (Burning, Poisoned, current) plays
    /// the feedback the hero status config allows (<c>HeroStatusConfig.statusFeedback</c>).
    /// </summary>
    public enum HeroDamageKind : byte
    {
        Hit = 0,
        Status = 1
    }

    /// <summary>
    /// Герой получил урон от врага, снаряда, босса или ловушки.
    /// </summary>
    public struct HeroDamagedEvent
    {
        public int Damage;
        public int CurrentHp;
        public int MaxHp;
        public string SourceId;
        /// <summary>A hit or a status tick (22.4d): subscribers need not guess by <see cref="SourceId"/>.</summary>
        public HeroDamageKind Kind;

        public HeroDamagedEvent(int damage, int currentHp, int maxHp, string sourceId,
            HeroDamageKind kind = HeroDamageKind.Hit)
        {
            Damage = damage;
            CurrentHp = currentHp;
            MaxHp = maxHp;
            SourceId = sourceId;
            Kind = kind;
        }
    }

    /// <summary>
    /// Игроку показан набор карточек LevelUp (начальный или после реролла).
    /// </summary>
    public struct CardOfferShownEvent
    {
        public int HeroLevel;
        public CardData Card0;
        public CardData Card1;
        public CardData Card2;
        public int OfferedCount;
        public int FreeSlotsCount;
        public bool IsReroll;

        public CardOfferShownEvent(
            int heroLevel,
            CardData card0,
            CardData card1,
            CardData card2,
            int offeredCount,
            int freeSlotsCount,
            bool isReroll)
        {
            HeroLevel = heroLevel;
            Card0 = card0;
            Card1 = card1;
            Card2 = card2;
            OfferedCount = offeredCount;
            FreeSlotsCount = freeSlotsCount;
            IsReroll = isReroll;
        }
    }

    /// <summary>
    /// Карточка LevelUp выбрана игроком или автоматизацией.
    /// </summary>
    public struct CardSelectedEvent
    {
        public int HeroLevel;
        public CardData SelectedCard;
        public CardData Offered0;
        public CardData Offered1;
        public CardData Offered2;
        public int OfferedCount;
        public int FreeSlotsCount;
        public bool WasRerolled;
        public bool WasAutoPicked;

        public CardSelectedEvent(
            int heroLevel,
            CardData selectedCard,
            CardData offered0,
            CardData offered1,
            CardData offered2,
            int offeredCount,
            int freeSlotsCount,
            bool wasRerolled,
            bool wasAutoPicked = false)
        {
            HeroLevel = heroLevel;
            SelectedCard = selectedCard;
            Offered0 = offered0;
            Offered1 = offered1;
            Offered2 = offered2;
            OfferedCount = offeredCount;
            FreeSlotsCount = freeSlotsCount;
            WasRerolled = wasRerolled;
            WasAutoPicked = wasAutoPicked;
        }
    }

    /// <summary>
    /// Герой применил ульту (для ачивок и аналитики).
    /// </summary>
    public struct UltimateActivatedEvent
    {
        public HeroUltimateType UltimateType;

        public UltimateActivatedEvent(HeroUltimateType ultimateType)
        {
            UltimateType = ultimateType;
        }
    }

    /// <summary>
    /// Heavy boss impact (Stone Golem slam / leap landing) for shockwave feedback.
    /// </summary>
    public struct BossImpactEvent
    {
        public Vector3 Position;
        public float Radius;
        public bool IsLeapLanding;

        public BossImpactEvent(Vector3 position, float radius, bool isLeapLanding)
        {
            Position = position;
            Radius = radius;
            IsLeapLanding = isLeapLanding;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using ProjectB.Player;
using ProjectB.UI;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Meta;
using VContainer;
using ProjectB.Abilities;

namespace ProjectB.LevelUp
{
    public class UpgradeManager : MonoBehaviour
    {
        [Tooltip("Количество карточек на выбор при повышении уровня")]
        public int maxCardsToOffer = 3;

        [System.NonSerialized] public List<CardData> cardPool; // Test override pool; production reads injected CardCatalog
        private List<CardData> dynamicPool = new List<CardData>(); // Пул добавленных модификаторов
        private readonly Dictionary<CardData, int> modifierPickCounts = new Dictionary<CardData, int>();
        private readonly HashSet<CardData> banishedCards = new HashSet<CardData>();
        private int banishChargesRemaining;

        private CardCatalog cardCatalog;
        private RunRulesConfig runRulesConfig;
        private CardSelectionUI cardUI;
        private HeroExperience heroExp;
        private GameManager gameManager;
        private HeroAbilities heroAbilities;
        private UpgradeApplier upgradeApplier;
        private SaveManager saveManager;
        private HeroRuntimeStats runtimeStats;
        private ProjectB.Combat.HeroCombat heroCombat;
        private GameEventBus eventBus;
        private HudTopStack hudTopStack;
        private AutoPickToastUI autoPickToast;
        
        private readonly Queue<int> pendingLevelUps = new Queue<int>();
        private bool isProcessingLevelUps;
        private int freeRerollsRemaining = 0;

        public int FreeRerollsRemaining => freeRerollsRemaining;
        /// <summary>Constellation "Banish" charges left this run (Sprint 21.6d).</summary>
        public int BanishChargesRemaining => banishChargesRemaining;
        public bool IsBanished(CardData card) => card != null && banishedCards.Contains(card);
        public bool AutoPickAvailable => saveManager != null && saveManager.AutoPickCardsAvailable;

        public IReadOnlyList<CardData> ResolvedCardPool
        {
            get
            {
                if (cardPool != null && cardPool.Count > 0) return cardPool;
                return cardCatalog != null ? cardCatalog.cards : null;
            }
        }

        public void SetCardCatalog(CardCatalog catalog)
        {
            cardCatalog = catalog;
        }

        public void SetRunRulesConfig(RunRulesConfig rules)
        {
            runRulesConfig = rules;
        }

        public void Construct(
            GameManager gameManager,
            CardSelectionUI cardUI = null,
            HeroExperience heroExp = null,
            HeroAbilities heroAbilities = null,
            UpgradeApplier upgradeApplier = null,
            SaveManager saveManager = null,
            HeroRuntimeStats runtimeStats = null,
            ProjectB.Combat.HeroCombat heroCombat = null,
            CardCatalog cardCatalog = null,
            RunRulesConfig runRulesConfig = null,
            GameEventBus eventBus = null,
            HudTopStack hudTopStack = null,
            RunLaunchContext launchContext = null)
        {
            this.runtimeStats = runtimeStats;
            this.heroCombat = heroCombat;
            this.gameManager = gameManager;
            this.cardUI = cardUI;
            this.heroExp = heroExp;
            this.heroAbilities = heroAbilities;
            this.upgradeApplier = upgradeApplier;
            this.saveManager = saveManager;
            this.eventBus = eventBus;
            this.hudTopStack = hudTopStack;
            this.launchContext = launchContext;
            if (cardCatalog != null) this.cardCatalog = cardCatalog;
            if (runRulesConfig != null) this.runRulesConfig = runRulesConfig;
            if (cardUI != null) cardUI.SetPickLimitSource(this);
        }

        [Inject]
        private void InjectFromContainer(IObjectResolver resolver)
        {
            if (resolver == null) return;
            resolver.TryResolve(out GameManager resolvedGm);
            resolver.TryResolve(out CardSelectionUI resolvedCardUi);
            resolver.TryResolve(out HeroExperience resolvedExp);
            resolver.TryResolve(out HeroAbilities resolvedAbilities);
            resolver.TryResolve(out UpgradeApplier resolvedApplier);
            resolver.TryResolve(out SaveManager resolvedSave);
            resolver.TryResolve(out HeroRuntimeStats resolvedStats);
            resolver.TryResolve(out ProjectB.Combat.HeroCombat resolvedCombat);
            resolver.TryResolve(out CardCatalog resolvedCards);
            resolver.TryResolve(out RunRulesConfig resolvedRules);
            resolver.TryResolve(out GameEventBus resolvedBus);
            resolver.TryResolve(out HudTopStack resolvedHud);
            resolver.TryResolve(out RunLaunchContext resolvedLaunch);
            resolver.TryResolve(out ProjectB.Arena.ArenaGenerator resolvedArena);
            arenaGenerator = resolvedArena;
            Construct(resolvedGm, resolvedCardUi, resolvedExp, resolvedAbilities, resolvedApplier,
                resolvedSave, resolvedStats, resolvedCombat, resolvedCards, resolvedRules,
                resolvedBus, resolvedHud, resolvedLaunch);
        }

        private RunLaunchContext launchContext;
        private bool IsAttractMode => launchContext != null && launchContext.IsAttract;

        private ProjectB.Arena.ArenaGenerator arenaGenerator;
        private readonly CardRandom cardRandom = new CardRandom();
        private int cardRandomRunSeed;

        // Built once: method groups passed to ShowCards made two new delegates on every LevelUp.
        private System.Action<CardData> cachedOnCardSelected;
        private System.Func<List<CardData>, bool, List<CardData>> cachedRerollHandler;

        /// <summary>The stream the offers draw from (tests, telemetry).</summary>
        public CardRandom CardRng => cardRandom;

        /// <summary>Seeds the card stream from a run seed (tests; in a run it follows the arena seed by itself).</summary>
        public void SeedCards(int runSeed)
        {
            cardRandomRunSeed = runSeed;
            cardRandom.Reseed(CardRandom.DeriveSeed(runSeed));
        }

        /// <summary>Follows the arena (run) seed: the first roll of a run seeds the stream, a new arena seed reseeds it.</summary>
        private void EnsureCardRandomSeeded()
        {
            int runSeed = arenaGenerator != null ? arenaGenerator.CurrentSeed : 0;
            if (runSeed != 0 && runSeed != cardRandomRunSeed) SeedCards(runSeed);
        }

        private void Start()
        {
            if (heroExp != null)
            {
                heroExp.OnLevelUp += HandleLevelUp;
            }
            if (gameManager != null)
            {
                gameManager.OnGameOver += HandleGameOver;
                gameManager.OnPauseStateChanged += HandlePauseStateChanged;
            }
            
            // Формируем пул на текущий забег: фиксируем снапшот разблокированных способностей на старте забега,
            // чтобы способности, открытые ачивками посреди забега, появлялись начиная со следующего забега.
            InitializeRunPool();

            // Выдаём стартовые выборы карточек за купленный мета-апгрейд StartLevel
            if (!IsAttractMode && heroExp != null)
            {
                int startingLevelUps = heroExp.ConsumeStartingLevelUps();
                if (startingLevelUps > 0)
                {
                    StartCoroutine(GrantStartingLevelUpsNextFrame(startingLevelUps));
                }
            }
        }

        /// <summary>How many times a modifier card was picked this run (for <see cref="AbilityModifierCardData.maxPicks"/>).</summary>
        public int GetModifierPickCount(CardData card)
        {
            return card != null && modifierPickCounts.TryGetValue(card, out int count) ? count : 0;
        }

        /// <summary>
        /// Per-run pick limit of a card: modifier <see cref="AbilityModifierCardData.maxPicks"/> or weapon
        /// <see cref="WeaponUpgradeCardData.maxStacks"/>. Returns false for unlimited cards.
        /// </summary>
        public bool TryGetPickLimit(CardData card, out int picked, out int max)
        {
            picked = 0;
            max = 0;
            switch (card)
            {
                case AbilityModifierCardData modifierCard when modifierCard.maxPicks > 0:
                    picked = GetModifierPickCount(modifierCard);
                    max = modifierCard.maxPicks;
                    return true;
                case WeaponUpgradeCardData weaponCard when weaponCard.maxStacks > 0:
                    picked = heroCombat != null ? heroCombat.GetWeaponUpgradeStacks(weaponCard.upgradeType) : 0;
                    max = weaponCard.maxStacks;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Called by <see cref="UpgradeApplier"/> after a modifier card actually upgraded its ability.</summary>
        public void RecordModifierPick(AbilityModifierCardData card)
        {
            if (card == null) return;
            modifierPickCounts[card] = GetModifierPickCount(card) + 1;
        }

        public void InitializeRunPool()
        {
            dynamicPool.Clear();
            modifierPickCounts.Clear();
            banishedCards.Clear();
            banishChargesRemaining = IsAttractMode || runtimeStats == null ? 0 : Mathf.Max(0, runtimeStats.BanishCharges);
            int baseFreeRerolls = runRulesConfig != null ? runRulesConfig.freeRerollsPerRun : RunRulesConfig.DEFAULT_FREE_REROLLS_PER_RUN;
            freeRerollsRemaining = Mathf.Max(0, baseFreeRerolls) + (runtimeStats != null ? runtimeStats.FreeRerollBonus : 0);

            IReadOnlyList<CardData> sourcePool = ResolvedCardPool;
            if (sourcePool == null) return;

            for (int i = 0; i < sourcePool.Count; i++)
            {
                var card = sourcePool[i];
                if (card == null) continue;

                if (card is AbilityCardData abilityCard)
                {
                    if (abilityCard.abilityData == null)
                    {
                        Debug.LogWarning($"[UpgradeManager] AbilityCardData '{abilityCard.name}' has null abilityData. Skipping.");
                        continue;
                    }

                    if (!IsAbilityUnlockedForRun(abilityCard.abilityData))
                    {
                        continue;
                    }
                }

                if (!dynamicPool.Contains(card))
                {
                    dynamicPool.Add(card);
                }
            }
        }

        private bool IsAbilityUnlockedForRun(AbilityData abilityData)
        {
            if (abilityData == null) return false;
            if (IsAttractMode)
            {
                return abilityData.id != "BlackHole";
            }
            if (abilityData.unlockedByDefault) return true;
            return saveManager != null && saveManager.IsAbilityUnlocked(abilityData.id);
        }

        private System.Collections.IEnumerator GrantStartingLevelUpsNextFrame(int count)
        {
            yield return null;
            if (gameManager != null && gameManager.IsGameOver) yield break;

            for (int level = 2; level <= count + 1; level++) pendingLevelUps.Enqueue(level);
            ProcessNextLevelUp();
        }

        private void OnDestroy()
        {
            if (heroExp != null)
            {
                heroExp.OnLevelUp -= HandleLevelUp;
            }
            if (gameManager != null)
            {
                gameManager.OnGameOver -= HandleGameOver;
                gameManager.OnPauseStateChanged -= HandlePauseStateChanged;
            }
        }

        private void HandleGameOver(int wave, int coins)
        {
            pendingLevelUps.Clear();
            autoPickToast?.Clear();
            if (cardUI != null && cardUI.IsActive)
            {
                cardUI.Hide();
            }
        }

        private void HandleLevelUp(int newLevel)
        {
            if (gameManager != null && gameManager.IsGameOver) return;
            pendingLevelUps.Enqueue(newLevel);
            ProcessNextLevelUp();
        }

        private void HandlePauseStateChanged(bool paused)
        {
            if (!paused && pendingLevelUps.Count > 0) ProcessNextLevelUp();
        }

        private void ProcessNextLevelUp()
        {
            if (isProcessingLevelUps || (cardUI != null && cardUI.IsActive)) return;
            if (gameManager != null && gameManager.IsGameOver)
            {
                pendingLevelUps.Clear();
                return;
            }

            if (gameManager != null && gameManager.CurrentState == GameState.Paused) return;

            isProcessingLevelUps = true;
            try
            {
                while (pendingLevelUps.Count > 0 && (gameManager == null || !gameManager.IsGameOver))
                {
                    int level = pendingLevelUps.Dequeue();
                    List<CardData> offer = GetRandomCards(maxCardsToOffer);
                    if (offer.Count == 0) continue;

                    int freeCount = Mathf.Min(offer.Count, cardUI != null ? cardUI.FreeSlotsCount : maxCardsToOffer);
                    if (IsAttractMode)
                    {
                        int index = FindAutoPick(offer, freeCount);
                        if (index >= 0)
                        {
                            ApplyPickedCard(offer[index]);
                        }
                        continue;
                    }
                    if (saveManager != null && saveManager.AutoPickCardsEnabled)
                    {
                        int index = FindAutoPick(offer, freeCount);
                        if (index >= 0)
                        {
                            PublishAutomaticPick(level, offer, freeCount, offer[index]);
                            ApplyPickedCard(offer[index]);
                            ShowAutoPickToast(offer[index]);
                        }
                        continue;
                    }

                    if (cardUI == null) continue;
                    if (gameManager != null && !gameManager.PauseForLevelUp()) return;
                    cachedOnCardSelected ??= OnCardSelected;
                    cachedRerollHandler ??= HandleRerollRequested;
                    cardUI.ShowCards(offer, cachedOnCardSelected, cachedRerollHandler, freeRerollsRemaining);
                    return;
                }

                if (gameManager != null && gameManager.CurrentState == GameState.LevelUp)
                    gameManager.ResumeFromLevelUp();
            }
            finally
            {
                isProcessingLevelUps = false;
            }
        }

        internal int FindAutoPick(IReadOnlyList<CardData> offer, int freeCount)
        {
            if (offer == null) return -1;
            bool canAddActive = heroAbilities == null || heroAbilities.CanAddActive();
            bool canAddPassive = heroAbilities == null || heroAbilities.CanAddPassive();
            int bestIndex = -1;
            float bestScore = float.NegativeInfinity;
            for (int i = 0; i < Mathf.Min(freeCount, offer.Count); i++)
            {
                CardData card = offer[i];
                if (!IsCardEligible(card, canAddActive, canAddPassive)) continue;
                float score = AutoPickCardPolicy.Score(card, heroAbilities, runRulesConfig);
                if (score <= bestScore) continue;
                bestScore = score;
                bestIndex = i;
            }
            return bestIndex;
        }

        internal void EnableAutoPick() => saveManager?.SetAutoPickCards(true);

        internal void ShowAutoPickToast(CardData card)
        {
            if (hudTopStack == null) return;
            if (autoPickToast == null) autoPickToast = AutoPickToastUI.Create(hudTopStack);
            autoPickToast.Enqueue(card);
        }

        private void PublishAutomaticPick(int level, IReadOnlyList<CardData> offer, int freeCount, CardData picked)
        {
            if (eventBus == null) return;
            CardData c0 = offer.Count > 0 ? offer[0] : null;
            CardData c1 = offer.Count > 1 ? offer[1] : null;
            CardData c2 = offer.Count > 2 ? offer[2] : null;
            eventBus.Publish(new CardOfferShownEvent(level, c0, c1, c2, offer.Count, freeCount, isReroll: false));
            eventBus.Publish(new CardSelectedEvent(level, picked, c0, c1, c2, offer.Count, freeCount,
                wasRerolled: false, wasAutoPicked: true));
        }

        public void AddCardsToPool(List<CardData> newCards)
        {
            if (newCards == null) return;
            for (int i = 0; i < newCards.Count; i++)
            {
                var card = newCards[i];
                if (card != null && !dynamicPool.Contains(card))
                {
                    dynamicPool.Add(card);
                }
            }
        }

        private List<CardData> BuildValidPool()
        {
            List<CardData> validPool = new List<CardData>();
            bool canAddActive = heroAbilities == null || heroAbilities.CanAddActive();
            bool canAddPassive = heroAbilities == null || heroAbilities.CanAddPassive();

            foreach (var card in dynamicPool)
            {
                if (IsCardEligible(card, canAddActive, canAddPassive)) validPool.Add(card);
            }

            return validPool;
        }

        private bool IsCardEligible(CardData card, bool canAddActive, bool canAddPassive)
        {
            if (card == null || banishedCards.Contains(card)) return false;
            switch (card)
            {
                case AbilityCardData abilityCard:
                    var ability = abilityCard.abilityData;
                    return ability != null &&
                        (heroAbilities == null || !heroAbilities.HasAbility(ability.id)) &&
                        (ability.type != AbilityType.Active || canAddActive) &&
                        (ability.type != AbilityType.Passive || canAddPassive);
                case AbilityModifierCardData modifier:
                    return !string.IsNullOrEmpty(modifier.targetAbilityId) &&
                        (heroAbilities == null || (heroAbilities.HasAbility(modifier.targetAbilityId) &&
                            !heroAbilities.IsAbilityAtMaxLevel(modifier.targetAbilityId))) &&
                        (modifier.maxPicks <= 0 || GetModifierPickCount(modifier) < modifier.maxPicks);
                case WeaponUpgradeCardData weapon:
                    if (heroCombat == null) return weapon.upgradeType != WeaponUpgradeType.Radius;
                    return heroCombat.SupportsWeaponUpgrade(weapon.upgradeType) &&
                        (weapon.maxStacks <= 0 || heroCombat.GetWeaponUpgradeStacks(weapon.upgradeType) < weapon.maxStacks);
                default:
                    return true;
            }
        }

        public List<CardData> GetRandomCards(int count)
        {
            List<CardData> validPool = BuildValidPool();
            if (validPool.Count == 0 || count <= 0) return new List<CardData>();

            int countToSelect = Mathf.Min(count, validPool.Count);
            List<CardData> selectedCards = new List<CardData>(countToSelect);

            for (int i = 0; i < countToSelect; i++)
            {
                CardData selectedCard = GetWeightedRandomCard(validPool);
                if (selectedCard != null)
                {
                    selectedCards.Add(selectedCard);
                    validPool.Remove(selectedCard);
                }
            }
            
            return selectedCards;
        }

        public List<CardData> GetRerolledCards(List<CardData> previousCards, int count)
        {
            List<CardData> validPool = BuildValidPool();
            if (validPool.Count == 0 || count <= 0) return new List<CardData>();

            int countToSelect = Mathf.Min(count, validPool.Count);
            List<CardData> freshPool = new List<CardData>(validPool.Count);
            for (int i = 0; i < validPool.Count; i++)
            {
                var card = validPool[i];
                if (previousCards == null || !previousCards.Contains(card))
                {
                    freshPool.Add(card);
                }
            }

            List<CardData> selectedCards = new List<CardData>(countToSelect);
            while (selectedCards.Count < countToSelect && freshPool.Count > 0)
            {
                CardData selectedCard = GetWeightedRandomCard(freshPool);
                if (selectedCard == null) break;
                selectedCards.Add(selectedCard);
                freshPool.Remove(selectedCard);
                validPool.Remove(selectedCard);
            }

            while (selectedCards.Count < countToSelect && validPool.Count > 0)
            {
                CardData selectedCard = GetWeightedRandomCard(validPool);
                if (selectedCard == null) break;
                selectedCards.Add(selectedCard);
                validPool.Remove(selectedCard);
            }

            return selectedCards;
        }

        /// <summary>
        /// Constellation "Banish" (Sprint 21.6d): removes <paramref name="card"/> from the pool for the rest of the run
        /// and spends a charge. <paramref name="replacement"/> is a weighted-random eligible card that is not already in
        /// <paramref name="currentOffer"/>. Refused (no charge spent) when there are no charges or no replacement.
        /// Auto-pick and BalanceBot never call this.
        /// </summary>
        public bool TryBanish(CardData card, IReadOnlyList<CardData> currentOffer, out CardData replacement)
        {
            replacement = null;
            if (card == null || banishChargesRemaining <= 0 || banishedCards.Contains(card)) return false;

            List<CardData> candidates = BuildValidPool();
            for (int i = candidates.Count - 1; i >= 0; i--)
            {
                CardData candidate = candidates[i];
                if (candidate == card || ContainsCard(currentOffer, candidate)) candidates.RemoveAt(i);
            }
            if (candidates.Count == 0) return false;

            replacement = GetWeightedRandomCard(candidates);
            if (replacement == null) return false;

            banishedCards.Add(card);
            banishChargesRemaining--;
            return true;
        }

        private static bool ContainsCard(IReadOnlyList<CardData> cards, CardData card)
        {
            if (cards == null) return false;
            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i] == card) return true;
            }
            return false;
        }

        private List<CardData> HandleRerollRequested(List<CardData> currentOffered, bool usedFreeReroll)
        {
            if (usedFreeReroll && freeRerollsRemaining > 0)
            {
                freeRerollsRemaining--;
            }
            return GetRerolledCards(currentOffered, maxCardsToOffer);
        }

        private CardData GetWeightedRandomCard(List<CardData> validPool)
        {
            float totalWeight = 0f;
            foreach (var card in validPool)
            {
                totalWeight += GetRarityWeight(card.rarity);
            }

            EnsureCardRandomSeeded();
            float randomValue = cardRandom.Range(0f, totalWeight);
            float currentWeight = 0f;

            foreach (var card in validPool)
            {
                currentWeight += GetRarityWeight(card.rarity);
                if (randomValue <= currentWeight)
                {
                    return card;
                }
            }

            return validPool[0]; // Fallback
        }

        private float GetRarityWeight(CardRarity rarity)
        {
            switch (rarity)
            {
                case CardRarity.Common: return 50f;
                case CardRarity.Rare: return 30f;
                case CardRarity.Epic: return 15f;
                case CardRarity.Legendary: return 5f;
                default: return 50f;
            }
        }

        /// <summary>
        /// Grants a random unlocked Rare+ ability directly (used by Mystery Crystal secret item).
        /// Falls back to any unowned unlocked ability if no Rare+ abilities remain.
        /// </summary>
        public AbilityData GrantRandomRareAbility()
        {
            if (heroAbilities == null || dynamicPool == null) return null;

            List<AbilityCardData> rareCandidates = new List<AbilityCardData>();
            List<AbilityCardData> fallbackCandidates = new List<AbilityCardData>();

            bool canAddActive = heroAbilities.CanAddActive();
            bool canAddPassive = heroAbilities.CanAddPassive();

            for (int i = 0; i < dynamicPool.Count; i++)
            {
                if (dynamicPool[i] is AbilityCardData abilityCard && abilityCard.abilityData != null)
                {
                    var ab = abilityCard.abilityData;
                    if (heroAbilities.HasAbility(ab.id)) continue;
                    if (ab.type == AbilityType.Active && !canAddActive) continue;
                    if (ab.type == AbilityType.Passive && !canAddPassive) continue;

                    if (ab.rarity >= CardRarity.Rare || abilityCard.rarity >= CardRarity.Rare)
                    {
                        rareCandidates.Add(abilityCard);
                    }
                    else
                    {
                        fallbackCandidates.Add(abilityCard);
                    }
                }
            }

            var source = rareCandidates.Count > 0 ? rareCandidates : fallbackCandidates;
            if (source.Count == 0) return null;

            EnsureCardRandomSeeded();
            AbilityCardData chosen = source[cardRandom.Range(0, source.Count)];
            if (chosen.isConsumable)
            {
                dynamicPool.Remove(chosen);
            }

            ApplyCardEffect(chosen);
            return chosen.abilityData;
        }

        private void OnCardSelected(CardData selectedCard)
        {
            if (gameManager != null && gameManager.IsGameOver) return;
            ApplyPickedCard(selectedCard);
            ProcessNextLevelUp();
        }

        private void ApplyPickedCard(CardData selectedCard)
        {
            if (selectedCard.isConsumable)
            {
                dynamicPool.Remove(selectedCard);
                DevLog.Log($"[UpgradeManager] Removed consumable card {selectedCard.cardName} from pool.");
            }
            
            ApplyCardEffect(selectedCard);
        }

        private void ApplyCardEffect(CardData card)
        {
            DevLog.Log($"[UpgradeManager] Applying card: {card.cardName}");
            if (upgradeApplier != null)
            {
                upgradeApplier.ApplyCard(card, this);
            }
        }

    }
}

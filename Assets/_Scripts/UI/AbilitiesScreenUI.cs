using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using VContainer;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Data.Platform;
using ProjectB.LevelUp;
using ProjectB.Meta;

namespace ProjectB.UI
{
    public enum AbilityCollectionFilter
    {
        Active = 0,
        Passive = 1
    }

    /// <summary>
    /// Abilities collection (Sprint 13.2): chip header (<c>16/27</c>, <c>Slots 3/6 · 3/6</c>), segmented filter
    /// Active / Passive, rarity-framed cards and locked entries as a silhouette with a lock and the unlocking condition.
    /// Sprint 21.7e: a reactions line on every active card and a "Reactions" button (top right, mirroring Back) that
    /// opens the reaction codex.
    /// </summary>
    public class AbilitiesScreenUI : MonoBehaviour
    {
        private const int CATEGORY_COUNT = 2;
        private const int INITIAL_BATCH_SIZE = 8;
        private const int BATCH_PER_FRAME = 6;

        [SerializeField] private AbilityCatalog abilityCatalog;
        [SerializeField] private Transform contentContainer;
        [SerializeField] private AbilityCollectionItemUI itemPrefab;
        [SerializeField] private TextMeshProUGUI headerText;

        [Header("Sprint 13: chips & filter")]
        [SerializeField] private TMP_Text collectedChipText;
        [SerializeField] private TMP_Text slotsChipText;
        [SerializeField] private Button[] filterButtons = new Button[CATEGORY_COUNT];
        [SerializeField] private Image[] filterBackgrounds = new Image[CATEGORY_COUNT];
        [SerializeField] private TMP_Text[] filterLabels = new TMP_Text[CATEGORY_COUNT];
        [SerializeField] private ScrollRect scrollRect;

        private SaveManager saveManager;
        private AchievementManager achievementManager;
        private AbilitySlotService abilitySlotService;

        private readonly PanelCanvasVisibility panelVisibility = new PanelCanvasVisibility();
        private readonly List<AbilityCollectionItemUI>[] categoryItems =
        {
            new List<AbilityCollectionItemUI>(20),
            new List<AbilityCollectionItemUI>(12)
        };
        private readonly bool[] categoryDirty = { true, true };

        private readonly List<AbilityData> activeAbilities = new List<AbilityData>(20);
        private readonly List<AbilityData> passiveAbilities = new List<AbilityData>(12);
        private readonly Dictionary<string, AchievementData> unlockAchievementByAbilityId = new Dictionary<string, AchievementData>(16, StringComparer.Ordinal);

        private AbilityCatalog indexedAbilityCatalog;
        private AchievementManager indexedAchievementManager;
        private bool catalogIndexesBuilt;
        private bool unlockIndexBuilt;

        private AbilityCollectionFilter filter = AbilityCollectionFilter.Active;
        private bool listenersAdded;
        private bool headerDirty = true;
        private bool eventsSubscribed;
        private Coroutine populateCoroutine;
        private int lastAppliedFilter = -1;
        private int unlockedActiveCount;
        private int unlockedPassiveCount;

        private SaveManager subscribedSaveManager;
        private AbilitySlotService subscribedSlotService;
        private AchievementManager subscribedAchievementManager;
        private LocalizationService subscribedLocalization;
        private Action cachedDataInvalidated;

        public AbilityCollectionFilter Filter => filter;
        public bool IsVisible => panelVisibility.IsVisible;
        public bool IsReactionCodexOpen => reactionCodex != null && reactionCodex.IsOpen;
        public ThemedButton ReactionsButton => reactionsButton;
        public ReactionCodexUI ReactionCodex => reactionCodex;

        private const string BACK_BUTTON_NAME = "AbilitiesBackButton";
        private const float REACTIONS_BUTTON_MIN_WIDTH = 300f;
        private ThemedButton reactionsButton;
        private ReactionCodexUI reactionCodex;
        private Func<ProjectB.Elements.ReactionId, bool> cachedIsDiscovered;

        public Selectable GetFirstSelectable()
        {
            if (filterButtons != null && filterButtons.Length > 0 && filterButtons[0] != null &&
                filterButtons[0].gameObject.activeInHierarchy && filterButtons[0].interactable)
            {
                return filterButtons[0];
            }
            return UiFocusHelper.FindFirstInteractable(transform);
        }

        [Inject]
        public void Construct(
            SaveManager saveManager,
            AchievementManager achievementManager = null,
            AbilitySlotService abilitySlotService = null)
        {
            bool achChanged = !ReferenceEquals(this.achievementManager, achievementManager);
            this.saveManager = saveManager;
            this.achievementManager = achievementManager;
            this.abilitySlotService = abilitySlotService;

            if (achChanged)
            {
                unlockIndexBuilt = false;
            }

            MarkAllDirty();

            if (isActiveAndEnabled && panelVisibility.IsVisible)
            {
                EnsureEventSubscriptions();
                RefreshVisible(immediate: !Application.isPlaying);
            }
        }

        private void Awake()
        {
            AddFilterListeners();
        }

        private void OnEnable()
        {
            panelVisibility.SyncOnEnable(gameObject);
            EnsureEventSubscriptions();
            RefreshIfNeeded();
        }

        private void OnDisable()
        {
            StopPopulateCoroutine();
            panelVisibility.SyncOnDisable();
        }

        private void OnDestroy()
        {
            StopPopulateCoroutine();
            UnsubscribeEventSubscriptions();
        }

        public void Show()
        {
            EnsureReactionsButton();
            bool wasAlreadyActive = panelVisibility.BeginShow(gameObject);
            if (wasAlreadyActive)
            {
                RefreshIfNeeded();
                panelVisibility.FinishShow(true);
            }
            else if (!Application.isPlaying)
            {
                EnsureEventSubscriptions();
                RefreshIfNeeded();
            }
        }

        public void Hide()
        {
            if (IsReactionCodexOpen) reactionCodex.Hide();
            StopPopulateCoroutine();
            if (scrollRect != null) scrollRect.StopMovement();
            panelVisibility.Hide(gameObject);
        }

        /// <summary>Closes the reaction codex if it is open; true when it was (Esc goes to the codex first).</summary>
        public bool TryCloseReactionCodex()
        {
            if (!IsReactionCodexOpen) return false;
            reactionCodex.Hide();
            return true;
        }

        public void OpenReactionCodex()
        {
            if (reactionCodex == null) reactionCodex = ReactionCodexUI.Create(transform);
            cachedIsDiscovered ??= IsReactionDiscovered;
            reactionCodex.Show(cachedIsDiscovered, reactionsButton != null ? reactionsButton.Button : null);
        }

        private bool IsReactionDiscovered(ProjectB.Elements.ReactionId reaction) =>
            ReactionCodexButton.IsDiscovered(saveManager, reaction);

        /// <summary>"Reactions" — a copy of Back mirrored to the top-right corner in both layouts.</summary>
        private void EnsureReactionsButton()
        {
            if (reactionsButton != null || !Application.isPlaying) return;
            Transform back = transform.Find(BACK_BUTTON_NAME);
            if (back == null) return;
            reactionsButton = ReactionCodexButton.Create(back, transform, back.GetSiblingIndex() + 1, OpenReactionCodex);
            if (reactionsButton == null) return;

            var rect = (RectTransform)reactionsButton.transform;
            if (reactionsButton.TryGetComponent(out ResponsiveRect responsive))
            {
                if (responsive.HasPreset(LayoutMode.Portrait))
                    responsive.SetPreset(LayoutMode.Portrait, MirrorToRight(responsive.GetPreset(LayoutMode.Portrait)));
                if (responsive.HasPreset(LayoutMode.Landscape))
                    responsive.SetPreset(LayoutMode.Landscape, MirrorToRight(responsive.GetPreset(LayoutMode.Landscape)));
                responsive.ApplyLayoutMode(responsive.AppliedMode);
            }
            else
            {
                MirrorToRight(RectPreset.Capture(rect)).ApplyTo(rect);
            }
        }

        private static RectPreset MirrorToRight(RectPreset preset)
        {
            RectPreset mirrored = preset;
            mirrored.anchorMin = new Vector2(1f - preset.anchorMax.x, preset.anchorMin.y);
            mirrored.anchorMax = new Vector2(1f - preset.anchorMin.x, preset.anchorMax.y);
            mirrored.pivot = new Vector2(1f - preset.pivot.x, preset.pivot.y);
            mirrored.anchoredPosition = new Vector2(-preset.anchoredPosition.x, preset.anchoredPosition.y);
            mirrored.sizeDelta = new Vector2(Mathf.Max(preset.sizeDelta.x, REACTIONS_BUTTON_MIN_WIDTH), preset.sizeDelta.y);
            return mirrored;
        }

        private void AddFilterListeners()
        {
            if (listenersAdded || filterButtons == null) return;
            listenersAdded = true;
            for (int i = 0; i < filterButtons.Length && i < CATEGORY_COUNT; i++)
            {
                if (filterButtons[i] == null) continue;
                var f = (AbilityCollectionFilter)i;
                filterButtons[i].onClick.AddListener(() => SetFilter(f));
            }
        }

        private void EnsureEventSubscriptions()
        {
            cachedDataInvalidated ??= HandleDataInvalidated;
            if (eventsSubscribed
                && ReferenceEquals(subscribedSaveManager, saveManager)
                && ReferenceEquals(subscribedSlotService, abilitySlotService)
                && ReferenceEquals(subscribedAchievementManager, achievementManager)
                && ReferenceEquals(subscribedLocalization, LocalizationService.Current))
            {
                return;
            }

            UnsubscribeEventSubscriptions();

            subscribedSaveManager = saveManager;
            if (subscribedSaveManager != null) subscribedSaveManager.OnDataChanged += cachedDataInvalidated;

            subscribedSlotService = abilitySlotService;
            if (subscribedSlotService != null) subscribedSlotService.OnSlotCapacityChanged += cachedDataInvalidated;

            subscribedAchievementManager = achievementManager;
            if (subscribedAchievementManager != null) subscribedAchievementManager.OnAchievementUnlocked += HandleAchievementUnlocked;

            subscribedLocalization = LocalizationService.Current;
            if (subscribedLocalization != null) subscribedLocalization.LanguageChanged += cachedDataInvalidated;

            eventsSubscribed = true;
        }

        private void UnsubscribeEventSubscriptions()
        {
            if (!eventsSubscribed) return;

            if (subscribedSaveManager != null) subscribedSaveManager.OnDataChanged -= cachedDataInvalidated;
            if (subscribedSlotService != null) subscribedSlotService.OnSlotCapacityChanged -= cachedDataInvalidated;
            if (subscribedAchievementManager != null) subscribedAchievementManager.OnAchievementUnlocked -= HandleAchievementUnlocked;
            if (subscribedLocalization != null) subscribedLocalization.LanguageChanged -= cachedDataInvalidated;

            subscribedSaveManager = null;
            subscribedSlotService = null;
            subscribedAchievementManager = null;
            subscribedLocalization = null;
            eventsSubscribed = false;
        }

        private void HandleAchievementUnlocked(AchievementData _)
        {
            HandleDataInvalidated();
        }

        private void HandleDataInvalidated()
        {
            MarkAllDirty();
            if (panelVisibility.IsVisible && isActiveAndEnabled)
            {
                RefreshVisible(immediate: !Application.isPlaying);
            }
        }

        private void MarkAllDirty()
        {
            headerDirty = true;
            for (int i = 0; i < CATEGORY_COUNT; i++)
            {
                categoryDirty[i] = true;
            }
        }

        public void SetFilter(AbilityCollectionFilter newFilter)
        {
            if (filter == newFilter && !categoryDirty[(int)newFilter] && lastAppliedFilter == (int)newFilter)
            {
                if (scrollRect != null) scrollRect.verticalNormalizedPosition = 1f;
                return;
            }

            StopPopulateCoroutine();
            filter = newFilter;
            EnsureCategoryPopulatedAndUpdated(filter, immediate: !Application.isPlaying);
            if (scrollRect != null) scrollRect.verticalNormalizedPosition = 1f;
        }

        public void RefreshUI()
        {
            MarkAllDirty();
            RefreshVisible(immediate: !Application.isPlaying);
        }

        private void RefreshIfNeeded()
        {
            if (abilityCatalog == null || itemPrefab == null || contentContainer == null) return;

            if (!catalogIndexesBuilt || !ReferenceEquals(indexedAbilityCatalog, abilityCatalog))
            {
                MarkAllDirty();
            }

            int idx = (int)filter;
            int targetCount = GetCategoryCount(filter);
            bool needsHeader = headerDirty;
            bool needsCategory = categoryDirty[idx] || lastAppliedFilter != idx || categoryItems[idx].Count < targetCount;

            if (!needsHeader && !needsCategory) return;

            RefreshVisible(immediate: !Application.isPlaying);
        }

        private void RefreshVisible(bool immediate)
        {
            if (abilityCatalog == null || itemPrefab == null || contentContainer == null)
            {
                Debug.LogWarning("[AbilitiesScreenUI] Missing catalog, prefab, or contentContainer.");
                return;
            }

            StopPopulateCoroutine();
            EnsureIndexes();

            if (headerDirty)
            {
                RefreshHeader();
            }

            AddFilterListeners();
            EnsureCategoryPopulatedAndUpdated(filter, immediate);
        }

        private void EnsureIndexes()
        {
            if (!catalogIndexesBuilt || !ReferenceEquals(indexedAbilityCatalog, abilityCatalog))
            {
                indexedAbilityCatalog = abilityCatalog;
                activeAbilities.Clear();
                passiveAbilities.Clear();

                if (abilityCatalog != null && abilityCatalog.abilities != null)
                {
                    var abilities = abilityCatalog.abilities;
                    for (int i = 0; i < abilities.Count; i++)
                    {
                        var data = abilities[i];
                        if (data == null) continue;

                        if (data.type == AbilityType.Passive) passiveAbilities.Add(data);
                        else activeAbilities.Add(data);
                    }
                }

                catalogIndexesBuilt = true;
            }

            if (!unlockIndexBuilt || !ReferenceEquals(indexedAchievementManager, achievementManager))
            {
                indexedAchievementManager = achievementManager;
                unlockAchievementByAbilityId.Clear();
                if (achievementManager != null)
                {
                    var allAchievements = achievementManager.GetAllAchievements();
                    for (int i = 0; i < allAchievements.Count; i++)
                    {
                        var ach = allAchievements[i];
                        if (ach == null || ach.rewardType != AchievementRewardType.UnlockAbility || string.IsNullOrEmpty(ach.rewardId)) continue;
                        if (!unlockAchievementByAbilityId.ContainsKey(ach.rewardId))
                        {
                            unlockAchievementByAbilityId.Add(ach.rewardId, ach);
                        }
                    }
                }
                unlockIndexBuilt = true;
            }
        }

        private void RefreshHeader()
        {
            int unlockedActive = 0;
            for (int i = 0; i < activeAbilities.Count; i++)
            {
                if (IsAbilityUnlocked(activeAbilities[i])) unlockedActive++;
            }
            int unlockedPassive = 0;
            for (int i = 0; i < passiveAbilities.Count; i++)
            {
                if (IsAbilityUnlocked(passiveAbilities[i])) unlockedPassive++;
            }

            int unlockedCount = unlockedActive + unlockedPassive;
            int totalCount = activeAbilities.Count + passiveAbilities.Count;

            unlockedActiveCount = unlockedActive;
            unlockedPassiveCount = unlockedPassive;

            int act = abilitySlotService != null ? abilitySlotService.MaxActiveSlots : AbilitySlotService.BASE_ACTIVE_SLOTS;
            int pas = abilitySlotService != null ? abilitySlotService.MaxPassiveSlots : AbilitySlotService.BASE_PASSIVE_SLOTS;

            if (collectedChipText != null) SetTextIfChanged(collectedChipText, $"{unlockedCount}/{totalCount}");
            if (slotsChipText != null)
            {
                SetTextIfChanged(slotsChipText, Loc.Format("ui.abilities.slots_chip", $"{act}/{AbilitySlotService.MAX_ACTIVE_SLOTS}", $"{pas}/{AbilitySlotService.MAX_PASSIVE_SLOTS}"));
            }

            if (headerText != null)
            {
                string title = collectedChipText != null
                    ? Loc.Get("ui.abilities.title", "ABILITIES")
                    : $"Abilities ({unlockedCount}/{totalCount})  •  Slots {act}/{AbilitySlotService.MAX_ACTIVE_SLOTS}A {pas}/{AbilitySlotService.MAX_PASSIVE_SLOTS}P";
                SetTextIfChanged(headerText, title);
            }

            headerDirty = false;
            UpdateFilterVisuals();
        }

        private void EnsureCategoryPopulatedAndUpdated(AbilityCollectionFilter targetFilter, bool immediate)
        {
            if (abilityCatalog == null || itemPrefab == null || contentContainer == null) return;
            EnsureIndexes();

            int targetIdx = (int)targetFilter;
            bool layoutChanged = lastAppliedFilter != targetIdx;

            for (int c = 0; c < CATEGORY_COUNT; c++)
            {
                if (c == targetIdx) continue;
                var otherPool = categoryItems[c];
                for (int i = 0; i < otherPool.Count; i++)
                {
                    if (otherPool[i] != null && otherPool[i].gameObject.activeSelf)
                    {
                        otherPool[i].gameObject.SetActive(false);
                        layoutChanged = true;
                    }
                }
            }

            UpdateFilterVisuals();

            var pool = categoryItems[targetIdx];
            int total = GetCategoryCount(targetFilter);
            bool dirty = categoryDirty[targetIdx];

            int existingToProcess = Mathf.Min(pool.Count, total);
            for (int i = 0; i < existingToProcess; i++)
            {
                var item = pool[i];
                if (item == null) continue;
                if (!item.gameObject.activeSelf)
                {
                    item.gameObject.SetActive(true);
                    layoutChanged = true;
                }
                if (dirty)
                {
                    BindItem(targetFilter, i, item);
                }
            }

            for (int i = total; i < pool.Count; i++)
            {
                if (pool[i] != null && pool[i].gameObject.activeSelf)
                {
                    pool[i].gameObject.SetActive(false);
                    layoutChanged = true;
                }
            }

            if (pool.Count < total)
            {
                int syncTarget = immediate ? total : Mathf.Min(total, Mathf.Max(pool.Count, INITIAL_BATCH_SIZE));
                while (pool.Count < syncTarget)
                {
                    SpawnAndBindNext(targetFilter, pool);
                    layoutChanged = true;
                }

                if (pool.Count < total && Application.isPlaying && isActiveAndEnabled)
                {
                    populateCoroutine = StartCoroutine(PopulateRemainingCoroutine(targetFilter, total));
                }
            }

            if (pool.Count >= total)
            {
                categoryDirty[targetIdx] = false;
            }
            lastAppliedFilter = targetIdx;

            if (layoutChanged && contentContainer != null)
            {
                LayoutRebuilder.MarkLayoutForRebuild(contentContainer as RectTransform);
            }
        }

        private IEnumerator PopulateRemainingCoroutine(AbilityCollectionFilter targetFilter, int total)
        {
            int targetIdx = (int)targetFilter;
            var pool = categoryItems[targetIdx];
            bool dirty = categoryDirty[targetIdx];

            while (pool.Count < total)
            {
                yield return null;
                if (!panelVisibility.IsVisible || filter != targetFilter || !isActiveAndEnabled)
                {
                    populateCoroutine = null;
                    yield break;
                }

                int spawnedThisFrame = 0;
                while (pool.Count < total && spawnedThisFrame < BATCH_PER_FRAME)
                {
                    SpawnAndBindNext(targetFilter, pool);
                    spawnedThisFrame++;
                }

                if (dirty)
                {
                    int existing = Mathf.Min(pool.Count, total);
                    for (int i = 0; i < existing; i++)
                    {
                        if (pool[i] != null) BindItem(targetFilter, i, pool[i]);
                    }
                    dirty = false;
                }

                if (contentContainer != null)
                {
                    LayoutRebuilder.MarkLayoutForRebuild(contentContainer as RectTransform);
                }
            }

            categoryDirty[targetIdx] = false;
            populateCoroutine = null;
        }

        private void StopPopulateCoroutine()
        {
            if (populateCoroutine != null)
            {
                StopCoroutine(populateCoroutine);
                populateCoroutine = null;
            }
        }

        private int GetCategoryCount(AbilityCollectionFilter targetFilter)
        {
            return targetFilter switch
            {
                AbilityCollectionFilter.Passive => passiveAbilities.Count,
                _ => activeAbilities.Count
            };
        }

        private void SpawnAndBindNext(AbilityCollectionFilter targetFilter, List<AbilityCollectionItemUI> pool)
        {
            int index = pool.Count;
            var item = Instantiate(itemPrefab, contentContainer);
            BindItem(targetFilter, index, item);
            pool.Add(item);
        }

        private void BindItem(AbilityCollectionFilter targetFilter, int index, AbilityCollectionItemUI item)
        {
            AbilityData data = targetFilter == AbilityCollectionFilter.Passive
                ? passiveAbilities[index]
                : activeAbilities[index];

            bool isUnlocked = IsAbilityUnlocked(data);
            string requirementText = isUnlocked ? string.Empty : FindUnlockRequirement(data.id);

            // Sprint 21.7e: reactions under the description; the ones seen on the save are bright, as in the codex.
            cachedIsDiscovered ??= IsReactionDiscovered;
            string reactionLine = ReactionHints.BuildCompactLine(data, 0,
                isUnlocked ? ReactionHints.DiscoveredMask(cachedIsDiscovered) : 0);
            item.Setup(data, isUnlocked, requirementText, reactionLine);
        }

        private void UpdateFilterVisuals()
        {
            if (filterButtons == null || filterButtons.Length == 0 || filterButtons[0] == null) return;

            UiTheme theme = UiTheme.Current;
            for (int i = 0; filterBackgrounds != null && i < filterBackgrounds.Length && i < CATEGORY_COUNT; i++)
            {
                bool selected = i == (int)filter;
                if (filterBackgrounds[i] != null)
                {
                    filterBackgrounds[i].color = selected ? theme.accent : theme.surfaceRaised;
                    if (theme.surfaceMaterial != null && filterBackgrounds[i].material == theme.surfaceMaterial)
                    {
                        filterBackgrounds[i].material = null;
                    }
                }
                if (filterLabels != null && i < filterLabels.Length && filterLabels[i] != null)
                {
                    filterLabels[i].color = selected ? theme.white : theme.textSecondary;
                    if (catalogIndexesBuilt)
                    {
                        string chipText = i switch
                        {
                            (int)AbilityCollectionFilter.Passive => $"{Loc.Get("ui.abilities.passive", "Passive")}  {unlockedPassiveCount}/{passiveAbilities.Count}",
                            _ => $"{Loc.Get("ui.abilities.active", "Active")}  {unlockedActiveCount}/{activeAbilities.Count}"
                        };
                        SetTextIfChanged(filterLabels[i], chipText);
                    }
                }
            }

            if (filterButtons[0].transform.parent is RectTransform filterParent)
            {
                LayoutRebuilder.MarkLayoutForRebuild(filterParent);
            }
        }

        private bool IsAbilityUnlocked(AbilityData data)
        {
            if (data == null) return false;
            if (data.unlockedByDefault) return true;
            return saveManager != null && saveManager.IsAbilityUnlocked(data.id);
        }

        private string FindUnlockRequirement(string abilityId)
        {
            if (string.IsNullOrEmpty(abilityId) || !unlockAchievementByAbilityId.TryGetValue(abilityId, out AchievementData ach) || ach == null)
            {
                return string.Empty;
            }

            string desc = Loc.Desc(ach);
            return !string.IsNullOrEmpty(desc) ? desc : Loc.Title(ach);
        }

        private static void SetTextIfChanged(TMP_Text textComponent, string value)
        {
            if (!string.Equals(textComponent.text, value, StringComparison.Ordinal))
            {
                textComponent.text = value;
            }
        }
    }
}

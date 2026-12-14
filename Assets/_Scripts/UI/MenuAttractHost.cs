using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VContainer;
using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Meta;

namespace ProjectB.UI
{
    /// <summary>
    /// Hosts the additive live <c>Gameplay</c> attract battle behind the main-menu hub (Sprint 21.4b),
    /// manages the static pre-rendered fallback backdrop, checks the fight's frame time after it appears
    /// (<see cref="AttractFrameGuard"/>; a slow device steps down for the session through
    /// <see cref="MenuBackgroundState.ReportLiveTooSlow"/>: calm fight first, backdrop only if even that is too slow),
    /// and runs the soft-reset fades. The fight follows the hub's cards (22.10): once browsing settles
    /// (<see cref="AttractModeConfig.selectionSettleSeconds"/>) the hero card's hero takes over under the fade, and a
    /// playable map other than the fight's reloads the fight on that map. A locked hero (the card does not select it) or
    /// a map that is not playable leaves the background as it is.
    /// </summary>
    public sealed class MenuAttractHost : MonoBehaviour
    {
        [SerializeField] private Camera fallbackCamera;
        [SerializeField] private Image staticBackdropImage;
        [SerializeField] private CanvasGroup fadeVeilGroup;

        private RunLaunchContext launchContext;
        private MenuBackgroundState backgroundState;
        private SelectedHeroService selectedHeroService;
        private AudioManager audioManager;
        private MapSelectionService mapSelection;
        private AttractModeConfig attractConfig;

        private Scene attractScene;
        private Coroutine transitionCoroutine;
        private MenuBackgroundMode desiredMode;
        private bool isLoadingAttract;
        private bool isUnloadingAttract;
        private bool isFadingReset;
        private bool transitioningToRun;
        private bool subscribed;
        private bool reloadRequested;
        // Run at the next peak of the fade (soft resets, calm switch, hero switch): requests made during a fade wait for it.
        private Action peakActions;

        // The hub's cards while browsing settles, and the map the loaded fight runs on (null: the campaign's first).
        private readonly SettlingChoice<HeroData> heroChoice = new SettlingChoice<HeroData>();
        private readonly SettlingChoice<MapData> mapChoice = new SettlingChoice<MapData>();
        private MapData attractMap;
        private MapData pendingAttractMap;

        private readonly AttractFrameGuard frameGuard = new AttractFrameGuard();

        private Action<MenuBackgroundMode> cachedBackgroundChangedHandler;
        private Action<HeroData> cachedHeroChangedHandler;
        private Action<Action> cachedFadeRequestHandler;
        private Action<MapData> cachedMapChangedHandler;

        public bool IsAttractLoaded => attractScene.IsValid() && attractScene.isLoaded;
        public bool IsUsingStaticBackdrop { get; private set; }

        /// <summary>Times the hub's cards changed the fight: hero switches and map reloads (tests, DEV probe).</summary>
        public int SelectionChanges { get; private set; }

        /// <summary>The map the loaded fight runs on (null: the campaign's first map).</summary>
        public MapData AttractMap => attractMap;

        /// <summary>
        /// The live background is loading, switching, fading or being timed (<see cref="AttractFrameGuard"/>), a hub card's
        /// choice is settling into a switch, or a run is starting: a long frame now would skew the calm / static verdict
        /// or delay the run. The menu's quiet moment (<see cref="MenuQuietMoments"/>) waits for this to end.
        /// </summary>
        public bool IsBusyForQuietWork =>
            transitioningToRun || isLoadingAttract || isUnloadingAttract || isFadingReset || reloadRequested ||
            (IsAttractLoaded && !IsUsingStaticBackdrop && (heroChoice.HasPending || mapChoice.HasPending)) ||
            (IsAttractLoaded && !IsUsingStaticBackdrop && frameGuard.Verdict == AttractFrameVerdict.Pending &&
             ActiveBackgroundState.CanStepDown);

        private MenuBackgroundState ActiveBackgroundState => backgroundState ?? MenuBackgroundState.Current;

        [Inject]
        public void Construct(
            RunLaunchContext launchContext = null,
            MenuBackgroundState backgroundState = null,
            SelectedHeroService selectedHeroService = null,
            AudioManager audioManager = null,
            MapSelectionService mapSelection = null)
        {
            Unsubscribe();
            this.launchContext = launchContext;
            this.backgroundState = backgroundState;
            this.selectedHeroService = selectedHeroService;
            this.audioManager = audioManager;
            this.mapSelection = mapSelection;
            if (isActiveAndEnabled && !transitioningToRun)
            {
                Subscribe();
            }
        }

        private void Awake()
        {
            if (fallbackCamera == null)
            {
                fallbackCamera = FindSceneCamera();
            }

            attractConfig = Resources.Load<AttractModeConfig>(AttractModeConfig.RESOURCE_PATH);
            if (attractConfig == null)
            {
                attractConfig = AttractModeConfig.CreateRuntimeDefault();
            }

            if (staticBackdropImage != null && staticBackdropImage.TryGetComponent(out MenuStaticBackdropView backdropView))
            {
                backdropView.Configure(attractConfig);
            }

            EnsureDelegatesInitialized();
        }

        private void EnsureDelegatesInitialized()
        {
            cachedBackgroundChangedHandler ??= HandleBackgroundModeChanged;
            cachedHeroChangedHandler ??= HandleHeroChanged;
            cachedFadeRequestHandler ??= HandleFadeRequested;
            cachedMapChangedHandler ??= HandleMapChanged;
        }

        private void Start()
        {
            Subscribe();

            if (ActiveBackgroundState.EffectiveMode == MenuBackgroundMode.Static)
            {
                desiredMode = MenuBackgroundMode.Static;
                ActivateStaticBackdropImmediate();
            }
            else
            {
                desiredMode = MenuBackgroundMode.Live;
                StartTransitionTo(MenuBackgroundMode.Live);
            }
        }

        private void OnEnable()
        {
            if (!transitioningToRun && cachedBackgroundChangedHandler != null)
            {
                Subscribe();
            }
        }

        private void OnDisable()
        {
            Unsubscribe();
            transitionCoroutine = null;
            isLoadingAttract = false;
            isUnloadingAttract = false;
            // The fade stopped with the coroutines: what waited for its peak runs now (the scene is going away).
            isFadingReset = false;
            RunPeakActions();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            audioManager?.SetGameplaySfxMultiplier(1f);

            if (!transitioningToRun && IsAttractLoaded)
            {
                launchContext?.SetNormal();
                if (gameObject.scene.IsValid() && gameObject.scene.isLoaded)
                {
                    SceneManager.SetActiveScene(gameObject.scene);
                }
                SceneManager.UnloadSceneAsync(attractScene);
            }
        }

        private void Update()
        {
            // Frames under a fade (soft reset, the switch to the calm fight) are not the fight's usual frames.
            if (transitioningToRun || !IsAttractLoaded || IsUsingStaticBackdrop || isLoadingAttract || isUnloadingAttract ||
                isFadingReset || reloadRequested)
            {
                return;
            }

            if (TickSelection(Time.unscaledTime)) return;

            // One check per step: the live fight, then (if it turned calm) the calm fight.
            if (frameGuard.Verdict != AttractFrameVerdict.Pending) return;
            MenuBackgroundState bg = ActiveBackgroundState;
            if (!bg.CanStepDown) return;
            // A hidden tab gets throttled frames that say nothing about the device.
            if (WebBrowserBridge.IsPageHidden()) return;

            if (frameGuard.Observe(Time.unscaledDeltaTime) == AttractFrameVerdict.TooSlow)
            {
                bool wasCalm = bg.IsLiveCalm;
                DevLog.Log($"[MenuAttractHost] Attract avg frame {frameGuard.AverageMs:F1} ms; " +
                           (wasCalm ? "static backdrop" : "calm live fight") + " for this session.");
                bg.ReportLiveTooSlow();
                // Calm now: the attract fight resets itself behind a fade; measure the calm fight once more.
                if (!wasCalm && bg.IsLiveCalm && bg.CanStepDown) BeginFrameCheck();
            }
        }

        private void BeginFrameCheck()
        {
            bool calm = ActiveBackgroundState.IsLiveCalm;
            float thresholdMs = calm ? attractConfig.perfStaticAvgFrameMs : attractConfig.perfCalmAvgFrameMs;
            frameGuard.Begin(
                attractConfig.perfWarmupSeconds,
                Mathf.Max(0.5f, attractConfig.perfSampleWindowSeconds),
                Mathf.Max(10f, thresholdMs));
        }

        /// <summary>
        /// Must be called right before loading a real run so additive Attract shuts down cleanly without resetting Normal mode.
        /// </summary>
        public void PrepareForRunTransition()
        {
            if (transitioningToRun) return;
            transitioningToRun = true;
            StopAllCoroutines();
            transitionCoroutine = null;
            isLoadingAttract = false;
            isUnloadingAttract = false;
            Unsubscribe();
            launchContext?.SetNormal();
            audioManager?.SetGameplaySfxMultiplier(1f);
            SetVeilAlpha(0f);
        }

        private void Subscribe()
        {
            if (subscribed) return;
            EnsureDelegatesInitialized();
            subscribed = true;

            MenuBackgroundState bg = ActiveBackgroundState;
            if (bg != null && cachedBackgroundChangedHandler != null)
            {
                bg.Changed -= cachedBackgroundChangedHandler;
                bg.Changed += cachedBackgroundChangedHandler;
            }

            if (selectedHeroService != null && cachedHeroChangedHandler != null)
            {
                selectedHeroService.OnSelectedHeroChanged -= cachedHeroChangedHandler;
                selectedHeroService.OnSelectedHeroChanged += cachedHeroChangedHandler;
            }

            if (launchContext != null && cachedFadeRequestHandler != null)
            {
                launchContext.BindAttractFadeHost(cachedFadeRequestHandler);
            }

            if (mapSelection != null && cachedMapChangedHandler != null)
            {
                mapSelection.SelectionChanged -= cachedMapChangedHandler;
                mapSelection.SelectionChanged += cachedMapChangedHandler;
            }
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            subscribed = false;

            MenuBackgroundState bg = ActiveBackgroundState;
            if (bg != null && cachedBackgroundChangedHandler != null)
            {
                bg.Changed -= cachedBackgroundChangedHandler;
            }

            if (selectedHeroService != null && cachedHeroChangedHandler != null)
            {
                selectedHeroService.OnSelectedHeroChanged -= cachedHeroChangedHandler;
            }

            if (launchContext != null && cachedFadeRequestHandler != null)
            {
                launchContext.UnbindAttractFadeHost(cachedFadeRequestHandler);
            }

            if (mapSelection != null && cachedMapChangedHandler != null)
            {
                mapSelection.SelectionChanged -= cachedMapChangedHandler;
            }
        }

        private void HandleBackgroundModeChanged(MenuBackgroundMode newMode)
        {
            if (transitioningToRun) return;
            StartTransitionTo(newMode);
        }

        private void StartTransitionTo(MenuBackgroundMode mode)
        {
            desiredMode = mode;
            if (transitionCoroutine == null && isActiveAndEnabled)
            {
                transitionCoroutine = StartCoroutine(RunModeTransitionLoop());
            }
        }

        private IEnumerator RunModeTransitionLoop()
        {
            while (!transitioningToRun)
            {
                if (desiredMode == MenuBackgroundMode.Static)
                {
                    if (!IsUsingStaticBackdrop || IsAttractLoaded)
                    {
                        yield return SwitchToStaticAsync();
                    }
                    else
                    {
                        break;
                    }
                }
                else
                {
                    if (!IsAttractLoaded || IsUsingStaticBackdrop)
                    {
                        yield return LoadAttractAsync();
                    }
                    else if (reloadRequested)
                    {
                        yield return ReloadAttractAsync();
                    }
                    else
                    {
                        break;
                    }
                }
            }
            transitionCoroutine = null;
        }

        // The hero card selects only unlocked heroes: a locked one never gets here.
        private void HandleHeroChanged(HeroData hero)
        {
            if (transitioningToRun || hero == null) return;
            heroChoice.Offer(hero, Time.unscaledTime);
        }

        private void HandleMapChanged(MapData map)
        {
            if (transitioningToRun) return;
            // The newest choice counts (22.5a6): browsing on to a map without a background (ComingSoon) drops one still settling.
            if (map != null && mapSelection != null && mapSelection.HasMenuBackground(map))
                mapChoice.Offer(map, Time.unscaledTime);
            else
                mapChoice.Clear();
        }

        /// <summary>
        /// The hub's cards settled (<see cref="AttractModeConfig.selectionSettleSeconds"/> since the last press): another
        /// map reloads the fight on it (with the selected hero), another hero takes over under the fade. True when a
        /// change started.
        /// </summary>
        public bool TickSelection(float now)
        {
            float settle = attractConfig != null ? attractConfig.selectionSettleSeconds : 0.35f;
            if (mapChoice.TryTake(now, settle, out MapData map) && map != ResolveAttractMap(attractMap))
            {
                // The reload brings the selected hero along.
                heroChoice.Clear();
                pendingAttractMap = map;
                SelectionChanges++;
                reloadRequested = true;
                StartTransitionTo(MenuBackgroundMode.Live);
                return true;
            }

            HeroData current = launchContext != null ? launchContext.ResolveHero(selectedHeroService) : null;
            if (heroChoice.TryTake(now, settle, out HeroData hero) && hero != current)
            {
                SelectionChanges++;
                HandleFadeRequested(() => launchContext?.NotifyAttractHeroChanged(hero));
                return true;
            }
            return false;
        }

        // The map a launch without one runs on (the campaign's first): the same fight as an explicit choice of it.
        private MapData ResolveAttractMap(MapData map) => map != null ? map : mapSelection?.DefaultMap;

        private void HandleFadeRequested(Action onPeak)
        {
            if (transitioningToRun || !isActiveAndEnabled)
            {
                onPeak?.Invoke();
                return;
            }
            // A request during a fade waits for its peak, or for the next fade once this one is past its peak: a soft
            // reset of the cycle may come while a hero switch is fading, and neither may be lost.
            peakActions += onPeak;
            if (!isFadingReset) StartCoroutine(FadeResetCoroutine());
        }

        private IEnumerator FadeResetCoroutine()
        {
            isFadingReset = true;
            float fadeSec = attractConfig != null ? Mathf.Max(0.05f, attractConfig.fadeDurationSeconds) : 0.45f;
            while (peakActions != null && !transitioningToRun)
            {
                yield return FadeVeil(GetVeilAlpha(), 1f, fadeSec);
                if (transitioningToRun) break;
                RunPeakActions();
                yield return HoldVeilWhileFramesAreLong();
                yield return FadeVeil(1f, 0f, fadeSec);
            }
            isFadingReset = false;
        }

        private void RunPeakActions()
        {
            Action actions = peakActions;
            peakActions = null;
            actions?.Invoke();
        }

        private IEnumerator LoadAttractAsync()
        {
            if (isLoadingAttract || isUnloadingAttract || transitioningToRun || IsAttractLoaded)
            {
                yield break;
            }

            isLoadingAttract = true;
            IsUsingStaticBackdrop = false;

            ApplyStaticBackdropVisual(visible: true);
            SetVeilAlpha(1f);

            // Disable the menu fallback camera/listener before Gameplay loads so there is never a duplicate AudioListener or Camera.main.
            SetFallbackCameraActive(false);

            HeroData hero = selectedHeroService != null ? selectedHeroService.GetSelectedHero() : null;
            int seed = UnityEngine.Random.Range(1, 999999);
            // The hub's map card (22.5a6): Playable or Locked maps with an arena & schedule run behind the menu; otherwise default.
            MapData candidate = pendingAttractMap != null ? pendingAttractMap : mapSelection?.SelectedMap;
            pendingAttractMap = null;
            attractMap = candidate != null && mapSelection != null && mapSelection.HasMenuBackground(candidate)
                ? candidate
                : mapSelection?.DefaultMap;
            heroChoice.Clear();
            mapChoice.Clear();
            launchContext?.SetAttract(hero, seed, attractMap);

            AsyncOperation loadOp = SceneManager.LoadSceneAsync(BootRouter.GAMEPLAY_SCENE, LoadSceneMode.Additive);
            if (loadOp == null)
            {
                isLoadingAttract = false;
                ActivateStaticBackdropImmediate();
                yield break;
            }

            while (!loadOp.isDone)
            {
                if (transitioningToRun)
                {
                    isLoadingAttract = false;
                    yield break;
                }
                yield return null;
            }

            Scene loaded = SceneManager.GetSceneByName(BootRouter.GAMEPLAY_SCENE);
            if (loaded.IsValid() && loaded.isLoaded)
            {
                attractScene = loaded;
                SceneManager.SetActiveScene(attractScene);
                ApplyStaticBackdropVisual(visible: false);
                BeginFrameCheck();

                float fadeSec = attractConfig != null ? Mathf.Max(0.05f, attractConfig.fadeDurationSeconds) : 0.45f;
                yield return HoldVeilWhileFramesAreLong();
                yield return FadeVeil(1f, 0f, fadeSec);
            }
            else
            {
                ActivateStaticBackdropImmediate();
            }

            isLoadingAttract = false;
        }

        /// <summary>The fight on another map: out under the veil, unloaded, loaded again on the selected map.</summary>
        private IEnumerator ReloadAttractAsync()
        {
            reloadRequested = false;
            if (isUnloadingAttract || isLoadingAttract || transitioningToRun || !IsAttractLoaded) yield break;

            isUnloadingAttract = true;
            float fadeSec = attractConfig != null ? Mathf.Max(0.05f, attractConfig.fadeDurationSeconds) : 0.45f;
            yield return FadeVeil(GetVeilAlpha(), 1f, fadeSec);
            if (transitioningToRun)
            {
                isUnloadingAttract = false;
                yield break;
            }

            if (gameObject.scene.IsValid() && gameObject.scene.isLoaded)
            {
                SceneManager.SetActiveScene(gameObject.scene);
            }
            AsyncOperation unloadOp = SceneManager.UnloadSceneAsync(attractScene);
            if (unloadOp != null)
            {
                while (!unloadOp.isDone) yield return null;
            }
            attractScene = default;
            isUnloadingAttract = false;

            yield return LoadAttractAsync();
        }

        private IEnumerator SwitchToStaticAsync()
        {
            if (isUnloadingAttract || transitioningToRun)
            {
                yield break;
            }

            isUnloadingAttract = true;
            IsUsingStaticBackdrop = true;

            float fadeSec = attractConfig != null ? Mathf.Max(0.05f, attractConfig.fadeDurationSeconds) : 0.45f;
            if (IsAttractLoaded)
            {
                yield return FadeVeil(GetVeilAlpha(), 1f, fadeSec * 0.6f);
            }

            if (transitioningToRun)
            {
                isUnloadingAttract = false;
                yield break;
            }

            if (attractScene.IsValid() && attractScene.isLoaded)
            {
                if (gameObject.scene.IsValid() && gameObject.scene.isLoaded)
                {
                    SceneManager.SetActiveScene(gameObject.scene);
                }

                AsyncOperation unloadOp = SceneManager.UnloadSceneAsync(attractScene);
                if (unloadOp != null)
                {
                    while (!unloadOp.isDone)
                    {
                        yield return null;
                    }
                }
                attractScene = default;
            }

            launchContext?.SetNormal();
            audioManager?.SetGameplaySfxMultiplier(1f);

            ApplyStaticBackdropVisual(visible: true);
            SetFallbackCameraActive(true);
            yield return FadeVeil(1f, 0f, fadeSec);

            isUnloadingAttract = false;
        }

        private void ActivateStaticBackdropImmediate()
        {
            desiredMode = MenuBackgroundMode.Static;
            IsUsingStaticBackdrop = true;
            launchContext?.SetNormal();
            ApplyStaticBackdropVisual(visible: true);
            SetFallbackCameraActive(true);
            SetVeilAlpha(0f);
        }

        private void ApplyStaticBackdropVisual(bool visible)
        {
            if (staticBackdropImage == null) return;
            if (visible && staticBackdropImage.sprite == null && attractConfig != null && attractConfig.staticFallbackSprite != null)
            {
                staticBackdropImage.sprite = attractConfig.staticFallbackSprite;
            }
            staticBackdropImage.gameObject.SetActive(visible);
        }

        private void SetFallbackCameraActive(bool active)
        {
            if (fallbackCamera != null && fallbackCamera.gameObject.activeSelf != active)
            {
                fallbackCamera.gameObject.SetActive(active);
            }

            Scene scene = gameObject.scene;
            if (!scene.IsValid()) return;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (root == null) continue;
                if (root.GetComponent<Light>() != null || root.name == "Global Volume")
                {
                    if (root.activeSelf != active) root.SetActive(active);
                }
            }
        }

        private Camera FindSceneCamera()
        {
            Scene scene = gameObject.scene;
            if (!scene.IsValid()) return null;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                Camera cam = roots[i].GetComponentInChildren<Camera>(true);
                if (cam != null) return cam;
            }
            return null;
        }

        private float GetVeilAlpha() => fadeVeilGroup != null ? fadeVeilGroup.alpha : 0f;

        private void SetVeilAlpha(float alpha)
        {
            if (fadeVeilGroup != null)
            {
                fadeVeilGroup.alpha = Mathf.Clamp01(alpha);
            }
        }

        /// <summary>A frame this long or longer still counts as the reset's stall.</summary>
        private const float LongFrameSeconds = 0.05f;

        /// <summary>
        /// How long frames must stay short before the veil opens. Counting frames is not enough: in the browser the
        /// GPU runs two or three frames behind, and the tablet's 100-165 ms stall came after two short frames.
        /// </summary>
        private const float SettledSeconds = 0.15f;

        /// <summary>
        /// The veil stays shut after a reset or a load until frames have been short for <see cref="SettledSeconds"/>
        /// (<see cref="AttractModeConfig.veilHoldMaxSeconds"/> at most): the respawned fight's first frames stall, and a
        /// stall inside the fade-out would also jump the veil half open at once.
        /// </summary>
        private IEnumerator HoldVeilWhileFramesAreLong()
        {
            float limit = attractConfig != null ? attractConfig.veilHoldMaxSeconds : 0.6f;
            float start = Time.realtimeSinceStartup;
            float settled = 0f;
            do
            {
                yield return null;
                if (transitioningToRun) yield break;
                float dt = Time.unscaledDeltaTime;
                settled = dt < LongFrameSeconds ? settled + dt : 0f;
            }
            while (settled < SettledSeconds && Time.realtimeSinceStartup - start < limit);
        }

        private IEnumerator FadeVeil(float from, float to, float duration)
        {
            if (fadeVeilGroup == null || duration <= 0.001f)
            {
                SetVeilAlpha(to);
                yield break;
            }

            float elapsed = 0f;
            SetVeilAlpha(from);
            while (elapsed < duration)
            {
                if (transitioningToRun) yield break;
                elapsed += Time.unscaledDeltaTime;
                SetVeilAlpha(Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration)));
                yield return null;
            }
            SetVeilAlpha(to);
        }
    }
}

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
    /// and forwards live hero switches & soft-reset fades.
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
        private AttractModeConfig attractConfig;

        private Scene attractScene;
        private Coroutine transitionCoroutine;
        private MenuBackgroundMode desiredMode;
        private bool isLoadingAttract;
        private bool isUnloadingAttract;
        private bool isFadingReset;
        private bool transitioningToRun;
        private bool subscribed;

        private readonly AttractFrameGuard frameGuard = new AttractFrameGuard();

        private Action<MenuBackgroundMode> cachedBackgroundChangedHandler;
        private Action<HeroData> cachedHeroChangedHandler;
        private Action<Action> cachedFadeRequestHandler;

        public bool IsAttractLoaded => attractScene.IsValid() && attractScene.isLoaded;
        public bool IsUsingStaticBackdrop { get; private set; }

        /// <summary>
        /// The live background is loading, switching, fading or being timed (<see cref="AttractFrameGuard"/>), or a run
        /// is starting: a long frame now would skew the calm / static verdict or delay the run. The menu's quiet moment
        /// (<see cref="MenuQuietMoments"/>) waits for this to end.
        /// </summary>
        public bool IsBusyForQuietWork =>
            transitioningToRun || isLoadingAttract || isUnloadingAttract || isFadingReset ||
            (IsAttractLoaded && !IsUsingStaticBackdrop && frameGuard.Verdict == AttractFrameVerdict.Pending &&
             ActiveBackgroundState.CanStepDown);

        private MenuBackgroundState ActiveBackgroundState => backgroundState ?? MenuBackgroundState.Current;

        [Inject]
        public void Construct(
            RunLaunchContext launchContext = null,
            MenuBackgroundState backgroundState = null,
            SelectedHeroService selectedHeroService = null,
            AudioManager audioManager = null)
        {
            Unsubscribe();
            this.launchContext = launchContext;
            this.backgroundState = backgroundState;
            this.selectedHeroService = selectedHeroService;
            this.audioManager = audioManager;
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
                isFadingReset)
            {
                return;
            }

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
                    else
                    {
                        break;
                    }
                }
            }
            transitionCoroutine = null;
        }

        private void HandleHeroChanged(HeroData hero)
        {
            if (transitioningToRun || hero == null) return;
            launchContext?.NotifyAttractHeroChanged(hero);
        }

        private void HandleFadeRequested(Action onPeak)
        {
            if (transitioningToRun || !isActiveAndEnabled)
            {
                onPeak?.Invoke();
                return;
            }
            if (isFadingReset)
            {
                return;
            }
            StartCoroutine(FadeResetCoroutine(onPeak));
        }

        private IEnumerator FadeResetCoroutine(Action onPeak)
        {
            isFadingReset = true;
            float fadeSec = attractConfig != null ? Mathf.Max(0.05f, attractConfig.fadeDurationSeconds) : 0.45f;
            yield return FadeVeil(0f, 1f, fadeSec);
            if (!transitioningToRun)
            {
                onPeak?.Invoke();
                yield return null;
                yield return FadeVeil(1f, 0f, fadeSec);
            }
            isFadingReset = false;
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
            launchContext?.SetAttract(hero, seed);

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
                yield return FadeVeil(1f, 0f, fadeSec);
            }
            else
            {
                ActivateStaticBackdropImmediate();
            }

            isLoadingAttract = false;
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

using System;
using ProjectB.Core;
using ProjectB.Data.Platform;
using ProjectB.Meta;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using VContainer;
using VContainer.Unity;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Adaptive graphics quality (root singleton). Applies a level of <see cref="GraphicsQualityConfig"/> as it lands on
    /// this device (<see cref="GraphicsLevelState"/>): the floor shader path (a runtime copy of the floor material
    /// switches keywords, so the asset never changes; the lowest levels draw it from a bake once
    /// <see cref="FloorBakeReady"/>), the canvas pixel ratio on Web (only ever lowered from the
    /// loader's), the URP render scale of the 3D camera, the local light cap, the cheap-effects shader keyword and the
    /// physics rate (the fixed timestep; the project's own value at the levels that do not set one).
    /// During gameplay it watches frame times and steps down while frames are slower than the target and wait
    /// for the GPU; a step that draws fewer pixels without shortening the frame is undone and the ladder holds there.
    /// Every scene starts at the device's start level. Steps in the first seconds of a run (a light opening) move the
    /// start level and are saved; later steps answer a crowd or a screen of effects and last until the next scene. A run
    /// opening with a display refresh of headroom steps up once, and the start level follows once the frames confirm it;
    /// an opening that dropped below its own start level (a cold start: shaders compiling) keeps stepping back up while
    /// each step is confirmed. A step up that was too slow goes back and is remembered, so the device never tries that
    /// level again. On Web the display refresh comes from requestAnimationFrame timestamps (vsync-aligned). Menu frames
    /// (pages over the scene, the attract fight) say little about a run: there the ladder only steps down, for the scene.
    /// </summary>
    public sealed class GraphicsQualityService : IStartable, IDisposable
    {
        /// <summary>Saved start level of this device.</summary>
        public const string LevelPrefsKey = "gfx.level.v2";
        /// <summary>Saved level a step up was too slow at on this device (-1: none); it and better levels are not tried.</summary>
        public const string FailedUpPrefsKey = "gfx.upfail.v2";
        // Frames are vsync-rounded and the timer jitters: a frame this close above the step-up bound still counts.
        private const float UpToleranceMs = 0.75f;
        /// <summary>Global shader keyword of the cheap puddles and ground effects (ElementSurface, GroundFX).</summary>
        public const string LiteEffectsKeyword = "PROJECTB_FX_LITE";

        private const string ReliefKeyword = "_GROUND_RELIEF";
        private const string GroovesKeyword = "_GROUND_GROOVES";
        public const string BakedKeyword = "_GROUND_BAKED";
        private const string ReliefProperty = "_GroundRelief";

        private readonly GraphicsQualityConfig config;
        private readonly RunLaunchContext launchContext;
        // Touch players: frames without a moving finger are skipped (TouchIdleFrames). Null in tests.
        private readonly InputModeService inputMode;
        private readonly GraphicsTierCalibrator calibrator = new GraphicsTierCalibrator();
        private FrameTimingSampler sampler;
        private Action<float, float> onFrame;

        private Material floorSource;
        private Material floorCopy;
        private bool floorBakeReady;
        // The URP asset the levels change (render scale, shadow distance) and its own values, written back in Dispose.
        private UniversalRenderPipelineAsset scaledAsset;
        private float assetBaseScale = 1f;
        private float assetBaseShadowDistance;
        // The project's fixed timestep, kept from the first change: in the Editor Time.fixedDeltaTime is the TimeManager
        // setting, so Dispose writes it back.
        private bool fixedStepOwned;
        private float baseFixedDeltaTime;
        private bool started;
        private bool autoCalibrate;
        private bool atBottom;
        private float stoppedSeconds;
        // Gameplay seconds since the scene loaded: steps inside the start window of a run set the start level.
        private float sceneSeconds;
        // A real run is on screen (not the menu, its pages or its attract fight). Tests have no scenes: always a run.
        private bool inRun = true;
        // The main menu or its attract fight is on screen: the menu profile draws it lighter (22.10). Not the Boot scene:
        // its loading screen warms the shader states of the scene that follows.
        private bool inMenu;
        // DEV: the menu profile switched off from the device probe, to measure the menu with and without it.
        private bool menuProfileOff;
        private int startLevel;
        // The start level came from a saved calibration (not the level 0 of a first visit).
        private bool startLevelSaved;
        // One step up per scene opening past the level the scene opened at; below it (a cold start that dropped the
        // ladder while the GPU compiled shaders) the opening keeps climbing while each step is confirmed. The start level
        // follows a step up once the next window is fast enough.
        private bool upTried;
        private int sceneOpenLevel;
        private bool upPending;
        private int upFrom = -1;
        // The level a step up was too slow at (saved): neither it nor a better level is tried again.
        private int failedUpLevel = -1;
        // The level the step under check came from (-1: none), and where a step that did not pay off was undone (both
        // for the current scene only).
        private int stepFrom = -1;
        private int holdLevel = -1;
        private float holdMs;
        // On Web the display refresh comes from requestAnimationFrame timestamps (vsync-aligned), not from the frame
        // intervals the sampler measures inside the frame: those drift off the vsync grid while the main thread is busy.
        private bool refreshFromVsync;
        private readonly float[] vsyncIntervals = new float[64];
        // The last counted frame came from an idle touch device: a window holds idle or active frames, never both.
        private bool lastTouchIdle;

        public GraphicsQualityService(GraphicsQualityConfig config) : this(config, null, null)
        {
        }

        [Inject]
        public GraphicsQualityService(GraphicsQualityConfig config, RunLaunchContext launchContext,
                                      InputModeService inputMode)
        {
            this.config = config != null ? config : GraphicsQualityConfig.CreateRuntimeDefault();
            this.launchContext = launchContext;
            this.inputMode = inputMode;
            CurrentState = this.config.Resolve(0, 0f);
        }

        /// <summary>The app-wide instance once the root scope has started it (for code outside the DI graph).</summary>
        public static GraphicsQualityService Current { get; private set; }

        public GraphicsQualityConfig Config => config;
        public int Level { get; private set; }
        public int LevelCount => config.LevelCount;
        public GraphicsLevel CurrentLevel => config.GetLevel(Level);
        /// <summary>The current level as it lands on this device (pixel ratio, render scale, ...).</summary>
        public GraphicsLevelState CurrentState { get; private set; }

        /// <summary>Calibration on: off in the Editor by default, and while the DEV probe or menu sets levels by hand.</summary>
        public bool AutoCalibrate
        {
            get => autoCalibrate;
            set
            {
                if (value == autoCalibrate) return;
                autoCalibrate = value;
                calibrator.Reset(config.settleSeconds);
                calibrator.CancelStepCheck();
                stepFrom = -1;
            }
        }

        public CalibrationVerdict LastVerdict => calibrator.LastVerdict;
        public float LastFrameMs => calibrator.LastFrameMs;
        public float LastCpuMs => calibrator.LastCpuMs;
        public float RefreshMs => calibrator.RefreshMs;
        /// <summary>Level where a step down did not shorten the frame (-1: none), and the frame then, ms.</summary>
        public int HoldLevel => holdLevel;
        public float HoldMs => holdMs;
        /// <summary>Pixel ratio the loader gave and the one in use after the caps (Web; 0 elsewhere).</summary>
        public float LoaderPixelRatio { get; private set; }
        public float PixelRatio { get; private set; }

        /// <summary>Level every scene starts at on this device (saved).</summary>
        public int StartLevel => startLevel;

        /// <summary>
        /// The cheap-effects keyword (<see cref="LiteEffectsKeyword"/>) may flip in the first seconds of a run, so the Web
        /// shader warmup warms both of its states behind the loading screen. See <see cref="LiteEffectsMayFlip"/>.
        /// </summary>
        public bool LiteEffectsMayFlipSoon => autoCalibrate && LiteEffectsMayFlip(config, startLevel, startLevelSaved);

        /// <summary>
        /// True when the ladder may cross the cheap-effects boundary soon after <paramref name="startLevel"/>: the level is
        /// no saved calibration (a first visit starts at level 0, and a slow device drops several levels in its first
        /// seconds), or one step up or down from it switches the keyword. Measured on the tablet (21.17): a first visit
        /// steps from level 0 into the cheap effects within seconds, and the cheap GroundFX left for later then compiled
        /// in a 0.4–0.7 s frame.
        /// </summary>
        public static bool LiteEffectsMayFlip(GraphicsQualityConfig config, int startLevel, bool startLevelSaved)
        {
            if (config == null || config.LevelCount < 2) return false;
            if (!startLevelSaved) return true;
            int level = Mathf.Clamp(startLevel, 0, config.LevelCount - 1);
            bool lite = config.GetLevel(level).liteEffects;
            return (level > 0 && config.GetLevel(level - 1).liteEffects != lite)
                || (level < config.LevelCount - 1 && config.GetLevel(level + 1).liteEffects != lite);
        }
        /// <summary>Level a step up was too slow at on this device (-1: none): it and better levels are not tried again.</summary>
        public int FailedUpLevel => failedUpLevel;
        /// <summary>Gameplay seconds since the scene loaded (pauses excluded).</summary>
        public float SceneSeconds => sceneSeconds;
        /// <summary>A real run is on screen (its frames can move the start level).</summary>
        public bool InRun => inRun;
        /// <summary>The main menu or its attract fight is on screen and drawn with the menu profile (22.10).</summary>
        public bool MenuProfileActive => inMenu && config.menuProfile && !menuProfileOff;
        /// <summary>Steps now still move the start level: the opening of a run.</summary>
        public bool InStartWindow => inRun && sceneSeconds <= config.startWindowSeconds;

        public event Action<int> LevelChanged;

        /// <summary>The floor material drawn now: the runtime copy <see cref="GetFloorMaterial"/> made (null before).</summary>
        public Material FloorMaterial => floorCopy;

        /// <summary>The level wants the floor baked (the floor's GroundSurfaceBakeDriver keeps the bake around the camera).</summary>
        public bool WantsBakedFloor => CurrentState.Floor == FloorDetail.Baked;

        /// <summary>
        /// The floor bake holds the whole view (the driver sets this): the floor draws from it. False keeps the grooves
        /// path, while the first bake is spread over frames or the level does not bake. Off the baked levels it is false.
        /// </summary>
        public bool FloorBakeReady
        {
            get => floorBakeReady;
            set
            {
                bool ready = value && WantsBakedFloor;
                if (ready == floorBakeReady) return;
                floorBakeReady = ready;
                ApplyFloor();
            }
        }

        public void Start()
        {
            // VContainer runs the entry points of a container built in edit mode (EditMode DI tests) on the next player
            // loop tick, which a player build also runs: outside Play Mode the service leaves the URP asset, Time and
            // the scene alone (DontDestroyOnLoad would throw there anyway).
            if (started || !Application.isPlaying) return;
            started = true;
            Current = this;

            if (WebBrowserBridge.SupportsDevicePixelRatio)
            {
                LoaderPixelRatio = WebBrowserBridge.GetLoaderDevicePixelRatio();
                PixelRatio = LoaderPixelRatio;
            }
            autoCalibrate = !Application.isEditor || config.calibrateInEditor;
            // The Editor keeps the full picture unless calibration is on there: a level saved by a DEV test would blur it.
            int saved = autoCalibrate ? PlayerPrefs.GetInt(LevelPrefsKey, 0) : 0;
            startLevelSaved = autoCalibrate && PlayerPrefs.HasKey(LevelPrefsKey);
            Level = Mathf.Clamp(saved, 0, Mathf.Max(0, LevelCount - 1));
            startLevel = Level;
            failedUpLevel = autoCalibrate ? PlayerPrefs.GetInt(FailedUpPrefsKey, -1) : -1;
            sceneSeconds = 0f;

            refreshFromVsync = WebBrowserBridge.StartVsyncClock();
            sampler = FrameTimingSampler.Create();
            onFrame = OnFrameMeasured;
            sampler.FrameMeasured += onFrame;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
            RefreshInRun();
            calibrator.Reset(config.settleSeconds);
            PostAtSceneResolution.Enabled = config.postAtSceneResolution;
            Apply();
        }

        /// <summary>
        /// The floor material to draw with: a runtime copy of <paramref name="source"/> whose relief keywords follow the
        /// level. One copy per source; later level changes update it in place.
        /// </summary>
        public Material GetFloorMaterial(Material source)
        {
            if (source == null) return null;
            if (floorSource != source || floorCopy == null)
            {
                DestroyFloorCopy();
                floorSource = source;
                floorCopy = new Material(source) { name = source.name + " (Quality)", hideFlags = HideFlags.DontSave };
            }
            ApplyFloor();
            return floorCopy;
        }

        /// <summary>
        /// Goes to <paramref name="level"/> at once; <paramref name="persist"/> also makes it the start level (saved for
        /// the next scenes and sessions).
        /// </summary>
        public void SetLevel(int level, bool persist)
        {
            calibrator.CancelStepCheck();
            stepFrom = -1;
            upPending = false;
            upFrom = -1;
            ChangeLevel(level, persist);
        }

        /// <summary>
        /// A scene loaded (the service calls this itself; tests call it directly): back to the start level, a fresh
        /// window and start window, and the holds of the last scene are gone. <paramref name="run"/>: a real run (only
        /// its frames move the start level or step up), not a menu.
        /// </summary>
        public void BeginScene(bool run)
        {
            inRun = run;
            SetMenu(!run);
            BeginScene();
        }

        /// <summary>
        /// The menu (or its attract fight) is on screen: <paramref name="menu"/> applies the menu profile over the level,
        /// false drops it. The level and the saved start level do not change.
        /// </summary>
        public void SetMenu(bool menu)
        {
            if (menu == inMenu) return;
            inMenu = menu;
            Apply();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>DEV: the menu profile on or off (the config keeps its value), for an A/B of the menu on a device.</summary>
        public void DevSetMenuProfile(bool on)
        {
            if (menuProfileOff == !on) return;
            menuProfileOff = !on;
            Apply();
        }
#endif

        private void BeginScene()
        {
            calibrator.Reset(config.settleSeconds);
            // Another scene is not comparable with the frames before the step.
            calibrator.CancelStepCheck();
            stepFrom = -1;
            upTried = false;
            upPending = false;
            upFrom = -1;
            sceneSeconds = 0f;
            holdLevel = -1;
            holdMs = 0f;
            if (autoCalibrate && Level != startLevel) ChangeLevel(startLevel, persist: false);
            sceneOpenLevel = Level;
        }

        public void Dispose()
        {
            if (sampler != null)
            {
                sampler.FrameMeasured -= onFrame;
                DestroySafe(sampler.gameObject);
                sampler = null;
            }
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            // URP assets are shared project assets: in the Editor a changed render scale would outlive Play Mode.
            ReleaseAsset();
            if (fixedStepOwned) Time.fixedDeltaTime = WholeRateStep(baseFixedDeltaTime);
            fixedStepOwned = false;
            LocalLightService.LightCap = LocalLightService.MaxLights;
            ProjectB.Arena.ArenaDecorationRenderer.GrassShare = 1f;
            // Global keywords outlive Play Mode in the Editor too.
            Shader.DisableKeyword(LiteEffectsKeyword);
            // A static render callback: only the started service turned it on.
            if (started) PostAtSceneResolution.Enabled = false;
            DestroyFloorCopy();
            if (Current == this) Current = null;
        }

        private void ChangeLevel(int level, bool persist)
        {
            int clamped = Mathf.Clamp(level, 0, Mathf.Max(0, LevelCount - 1));
            if (persist) SaveStartLevel(clamped);
            calibrator.Reset(config.settleSeconds);
            if (clamped == Level) return;
            Level = clamped;
            Apply();
            LevelChanged?.Invoke(Level);
        }

        private void SaveStartLevel(int level)
        {
            if (level == startLevel) return;
            startLevel = level;
            // Only the started app-wide service saves (a service built in a test never touches PlayerPrefs).
            if (!started) return;
            PlayerPrefs.SetInt(LevelPrefsKey, level);
            PlayerPrefs.Save();
            startLevelSaved = true;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            RefreshInRun();
            BeginScene();
        }

        private void OnActiveSceneChanged(Scene previous, Scene next) => RefreshInRun();

        private void RefreshInRun()
        {
            // The menu loads Gameplay additively for its attract fight and makes it the active scene; only a run started
            // from Play (or the first run from Boot) has Gameplay active outside attract mode.
            string active = SceneManager.GetActiveScene().name;
            bool attract = launchContext != null && launchContext.IsAttract;
            inRun = !attract && active == BootRouter.GAMEPLAY_SCENE;
            SetMenu(attract || active == BootRouter.MAIN_MENU_SCENE);
        }

        private void OnFrameMeasured(float intervalMs, float cpuMs)
        {
            if (refreshFromVsync)
            {
                int n = WebBrowserBridge.ReadVsyncIntervals(vsyncIntervals);
                for (int i = 0; i < n; i++) calibrator.ObserveInterval(vsyncIntervals[i]);
            }
            bool touchIdle = inputMode != null && TouchIdleFrames.IsIdle(inputMode.Mode, Time.realtimeSinceStartupAsDouble,
                inputMode.LastTouchTime, config.touchIdleSeconds);
            HandleFrame(intervalMs, cpuMs, CountsForCalibration(Time.timeScale, Application.isFocused,
                WebBrowserBridge.IsPageHidden(), intervalMs, config.maxFrameMs), touchIdle);
        }

        /// <summary>
        /// Whether a frame says anything about the device: game time flows, the page has focus and is visible, and the
        /// frame is not a throttled one. A background tab gets a frame every 0.5–6 s; counted, those frames walked the
        /// ladder to the bottom (and in a run would have saved it as the start level). The visibility flags alone are not
        /// enough: a tab opened in the background never sends blur or visibilitychange, and on a Galaxy S10 a hidden tab
        /// under a debugger still reported itself visible and focused.
        /// </summary>
        public static bool CountsForCalibration(float timeScale, bool focused, bool pageHidden, float intervalMs,
                                                float maxFrameMs) =>
            timeScale > 0.05f && focused && !pageHidden && intervalMs <= maxFrameMs;

        /// <summary>
        /// One measured frame (the sampler calls this every frame; tests call it directly). <paramref name="running"/>:
        /// game time flows and the page has focus. <paramref name="touchIdle"/>: a touch player has no finger moving
        /// (<see cref="TouchIdleFrames"/>). Idle frames are judged against <see cref="GraphicsQualityConfig.touchIdleTargetFps"/>
        /// in windows of their own: they step down only when even that is missed and never step up or confirm one.
        /// </summary>
        public void HandleFrame(float intervalMs, float cpuMs, bool running, bool touchIdle = false)
        {
            if (!refreshFromVsync) calibrator.ObserveInterval(intervalMs);
            // Only running gameplay counts: pause, LevelUp and hit-stop hold time at 0, and their frames differ. A
            // hit-stop is short and frequent in a busy fight, so it keeps the window; a real stop restarts it.
            if (!running)
            {
                stoppedSeconds += intervalMs * 0.001f;
                return;
            }
            if (touchIdle && (config.touchIdleTargetFps <= 0f || upPending)) return;
            if (touchIdle != lastTouchIdle)
            {
                // Little cores and big cores run different frames: start a new window, and a step under check is kept.
                lastTouchIdle = touchIdle;
                calibrator.Reset(0f);
                calibrator.CancelStepCheck();
                stepFrom = -1;
            }
            if (stoppedSeconds > config.pauseResetSeconds) calibrator.Reset(config.settleSeconds);
            stoppedSeconds = 0f;
            sceneSeconds += intervalMs * 0.001f;
            if (!autoCalibrate) return;
            // At the bottom only a pending check or a possible step up at the scene opening still needs decisions.
            if (atBottom && !calibrator.StepCheckPending && !upPending && !CanStepUp) return;

            float targetFps = touchIdle ? config.touchIdleTargetFps : config.targetFps;
            CalibrationVerdict verdict = calibrator.AddFrame(intervalMs, cpuMs, config, targetFps, out int steps);
            if (verdict == CalibrationVerdict.Sampling) return;
            if (verdict == CalibrationVerdict.Revert)
            {
                RevertStep();
                return;
            }
            if (stepFrom >= 0)
            {
                // The step under check paid off (or only made effects cheaper): a hold at its origin is over.
                if (stepFrom == holdLevel) ClearHold();
                stepFrom = -1;
            }
            if (upPending)
            {
                // The first window after a step up decides: fast enough makes it the start level; too slow goes back.
                upPending = false;
                if (verdict == CalibrationVerdict.FastEnough) SaveStartLevel(Level);
                else
                {
                    FailStepUp();
                    return;
                }
            }
            if (verdict == CalibrationVerdict.FastEnough && !touchIdle && CanStepUp &&
                HasHeadroomForStepUp(calibrator.LastFrameMs))
            {
                StepUp();
                return;
            }
            if (verdict == CalibrationVerdict.StepDown) StepDown(steps);
            else if (verdict == CalibrationVerdict.CpuBound) StepDownForCpu();
        }

        /// <summary>
        /// Frames slower than the target and held by the CPU: fewer pixels would not help, a next level that takes less
        /// main-thread work (no shadows, physics less often) and keeps the pixels does.
        /// </summary>
        private void StepDownForCpu()
        {
            float frameMs = calibrator.LastFrameMs;
            if (Level == holdLevel && frameMs < holdMs * config.retryAfterSlowdown) return;
            int target = config.CpuStepDown(Level, LoaderPixelRatio);
            if (target == Level) return;
            bool persist = InStartWindow;
            ProjectB.Core.DevLog.Log($"[GraphicsQuality] frames {frameMs:0.0} ms held by the CPU ({calibrator.LastCpuMs:0.0} ms) " +
                                     $"→ level {Level} → {target}{(persist ? ", start level" : "")} at {sceneSeconds:0} s");
            stepFrom = Level;
            ChangeLevel(target, persist);
            calibrator.BeginStepCheck(false);
        }

        private void StepDown(int steps)
        {
            float frameMs = calibrator.LastFrameMs;
            // A step from here did not shorten the frame before: wait until frames are clearly slower than then.
            if (Level == holdLevel && frameMs < holdMs * config.retryAfterSlowdown) return;
            int target = config.StepDown(Level, steps, LoaderPixelRatio);
            if (target == Level) return;
            GraphicsLevelState before = CurrentState;
            bool persist = InStartWindow;
            ProjectB.Core.DevLog.Log($"[GraphicsQuality] frames {frameMs:0.0} ms (CPU {calibrator.LastCpuMs:0.0} ms) " +
                                     $"→ level {Level} → {target}{(persist ? ", start level" : "")} at {sceneSeconds:0} s");
            stepFrom = Level;
            ChangeLevel(target, persist);
            calibrator.BeginStepCheck(CurrentState.HasFewerPixelsThan(before));
        }

        /// <summary>
        /// One step up is possible: still in this scene's opening, not at the top, the level above is cheaper than one a
        /// step up was too slow at on this device, and either no step up was tried in this opening or the ladder is still
        /// below the level the scene opened at. The last case is a cold start: the first seconds of a first visit run at
        /// a few frames a second while the browser's GPU process compiles shaders, the ladder drops several levels, and
        /// one step back per run would leave a new player's first runs blurrier than the device needs.
        /// </summary>
        private bool CanStepUp
        {
            get
            {
                if (!InStartWindow) return false;
                if (upTried && Level <= sceneOpenLevel) return false;
                int target = config.StepUp(Level, LoaderPixelRatio);
                return target != Level && target > failedUpLevel;
            }
        }

        /// <summary>
        /// A frame with at least <see cref="GraphicsQualityConfig.upHeadroomRefreshes"/> display refreshes to spare under
        /// the target. Frames are vsync-rounded: on a 90 Hz screen a 30 fps target sits on 33.3 ms, so 22.2 ms frames
        /// leave one refresh, and only 11.1 ms frames were under the old 60 %-of-target bound (20 ms).
        /// </summary>
        public bool HasHeadroomForStepUp(float frameMs)
        {
            float targetMs = 1000f / Mathf.Max(1f, config.targetFps);
            return frameMs <= targetMs - config.upHeadroomRefreshes * calibrator.RefreshMs + UpToleranceMs;
        }

        private void StepUp()
        {
            int target = config.StepUp(Level, LoaderPixelRatio);
            upTried = true;
            ProjectB.Core.DevLog.Log($"[GraphicsQuality] frames {calibrator.LastFrameMs:0.0} ms (CPU " +
                                     $"{calibrator.LastCpuMs:0.0} ms, refresh {calibrator.RefreshMs:0.0} ms) → level {Level} → " +
                                     $"{target} (up) at {sceneSeconds:0} s");
            stepFrom = -1;
            upFrom = Level;
            // Not saved yet: the next window confirms it (fast enough) or goes back.
            upPending = true;
            ChangeLevel(target, persist: false);
        }

        /// <summary>The level above was too slow: back to where the step started, and that level is not tried again.</summary>
        private void FailStepUp()
        {
            int failed = Level;
            int back = upFrom >= 0 ? upFrom : config.StepDown(Level, 1, LoaderPixelRatio);
            upFrom = -1;
            failedUpLevel = Mathf.Max(failedUpLevel, failed);
            if (started)
            {
                PlayerPrefs.SetInt(FailedUpPrefsKey, failedUpLevel);
                PlayerPrefs.Save();
            }
            ProjectB.Core.DevLog.Log($"[GraphicsQuality] level {failed} after a step up: frames {calibrator.LastFrameMs:0.0} ms " +
                                     $"→ back to level {back}, level {failed} and better not tried again");
            ChangeLevel(back, persist: InStartWindow);
        }

        private void RevertStep()
        {
            if (stepFrom < 0) return;
            int back = stepFrom;
            stepFrom = -1;
            holdLevel = back;
            holdMs = calibrator.StepCheckBaselineMs;
            bool persist = InStartWindow;
            ProjectB.Core.DevLog.Log($"[GraphicsQuality] level {Level} drew fewer pixels but frames stayed at " +
                                     $"{calibrator.LastFrameMs:0.0} ms (were {holdMs:0.0} ms) → back to level {back}, hold");
            ChangeLevel(back, persist);
        }

        private void ClearHold()
        {
            holdLevel = -1;
            holdMs = 0f;
        }

        private void Apply()
        {
            GraphicsLevelState state = config.Resolve(Level, LoaderPixelRatio);
            if (MenuProfileActive) state = config.ApplyMenuProfile(state);
            CurrentState = state;
            atBottom = config.IsBottom(Level, LoaderPixelRatio);
            // A bake made for an earlier stay on a baked level is gone (the driver releases it off those levels).
            if (!WantsBakedFloor) floorBakeReady = false;
            ApplyFloor();
            ApplyPixelRatio(state.PixelRatio);
            ApplyRenderScale(state.RenderScale);
            ApplyShadows(state.Shadows);
            LocalLightService.LightCap = Mathf.Min(LocalLightService.MaxLights, Mathf.Max(1, state.LightCap));
            ProjectB.Arena.ArenaDecorationRenderer.GrassShare = state.GrassShare;
            if (state.LiteEffects) Shader.EnableKeyword(LiteEffectsKeyword);
            else Shader.DisableKeyword(LiteEffectsKeyword);
            ApplyPhysicsRate(state.PhysicsHz);
        }

        private void ApplyPhysicsRate(int hz)
        {
            if (!fixedStepOwned)
            {
                if (hz <= 0) return;
                baseFixedDeltaTime = Time.fixedDeltaTime;
                fixedStepOwned = true;
            }
            Time.fixedDeltaTime = hz > 0 ? 1f / hz : WholeRateStep(baseFixedDeltaTime);
        }

        /// <summary>
        /// The timestep to write back: 1/50 rather than the float read from Time.fixedDeltaTime. Unity keeps the step as a
        /// fraction, and writing the read value back lands one count lower (0.019999993 → 0.019999986); in the Editor that
        /// change is saved into ProjectSettings/TimeManager.asset and every restore would shift it again.
        /// </summary>
        public static float WholeRateStep(float step)
        {
            if (step <= 0f) return step;
            float hz = Mathf.Round(1f / step);
            return hz > 0f && Mathf.Abs(1f / hz - step) < 1e-6f ? 1f / hz : step;
        }

        /// <summary>Physics steps per second now (the fixed timestep as a rate).</summary>
        public static float PhysicsRate => Time.fixedDeltaTime > 0f ? 1f / Time.fixedDeltaTime : 0f;

        private void ApplyFloor()
        {
            if (floorCopy == null || floorSource == null) return;
            // The asset decides whether the floor has relief at all; the level only picks the cheaper path for it.
            bool relief = floorSource.HasProperty(ReliefProperty)
                ? floorSource.GetFloat(ReliefProperty) > 0.5f
                : floorSource.IsKeywordEnabled(ReliefKeyword);
            // A baked level draws the grooves path until its bake is ready (the bake itself is the grooves look).
            bool baked = WantsBakedFloor && floorBakeReady;
            bool grooves = relief && !baked && CurrentState.Floor != FloorDetail.Full;
            SetKeyword(floorCopy, ReliefKeyword, relief && !grooves && !baked);
            SetKeyword(floorCopy, GroovesKeyword, grooves);
            SetKeyword(floorCopy, BakedKeyword, baked);
        }

        private void ApplyPixelRatio(float ratio)
        {
            if (!WebBrowserBridge.SupportsDevicePixelRatio || LoaderPixelRatio <= 0f) return;
            // Always written (it is one JS property): the DEV menu may have changed it behind the service's back.
            // At the loader's own value, 0 hands it back exactly.
            WebBrowserBridge.SetDevicePixelRatio(ratio >= LoaderPixelRatio - 0.001f ? 0f : ratio);
            PixelRatio = ratio;
        }

        private void ApplyRenderScale(float scale)
        {
            UniversalRenderPipelineAsset asset = OwnAsset();
            if (asset != null) asset.renderScale = Mathf.Clamp(assetBaseScale * scale, 0.1f, 2f);
        }

        /// <summary>
        /// Sun shadows on or off. Off is the asset's shadow distance at 0: URP then neither culls nor draws shadow casters
        /// and binds its empty shadow map with neutral parameters (the camera's own Render Shadows toggle takes the same
        /// path), so the shader variants with shadows keep working although the build strips the ones without.
        /// </summary>
        private void ApplyShadows(bool on)
        {
            UniversalRenderPipelineAsset asset = OwnAsset();
            if (asset != null) asset.shadowDistance = on ? assetBaseShadowDistance : 0f;
        }

        /// <summary>The active URP asset, its own values kept on first use (another asset after a quality switch).</summary>
        private UniversalRenderPipelineAsset OwnAsset()
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (asset == null || asset == scaledAsset) return asset;
            ReleaseAsset();
            scaledAsset = asset;
            assetBaseScale = asset.renderScale;
            assetBaseShadowDistance = asset.shadowDistance;
            return asset;
        }

        private void ReleaseAsset()
        {
            if (scaledAsset != null)
            {
                scaledAsset.renderScale = assetBaseScale;
                scaledAsset.shadowDistance = assetBaseShadowDistance;
            }
            scaledAsset = null;
        }

        private void DestroyFloorCopy()
        {
            if (floorCopy != null) DestroySafe(floorCopy);
            floorCopy = null;
            floorSource = null;
        }

        private static void DestroySafe(UnityEngine.Object obj)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        private static void SetKeyword(Material material, string keyword, bool on)
        {
            if (on) material.EnableKeyword(keyword);
            else material.DisableKeyword(keyword);
        }
    }
}

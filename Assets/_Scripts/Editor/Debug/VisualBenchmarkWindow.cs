using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using ProjectB.Core.BalanceBot;
using ProjectB.Core.Benchmark;
using ProjectB.Data.Enemies;

namespace ProjectB.EditorScripts
{
    /// <summary>Serializable options of the Visual Benchmark (EditorPrefs + hand-off across the Play Mode domain reload).</summary>
    [Serializable]
    public sealed class VisualBenchmarkOptions
    {
        public string label = "before";
        public string outputRoot = "Screenshots/Sprint19";
        public int seed = 1900;
        public string heroId = "knight";
        public string metaProfilePath = BalanceBotEditorStartup.FULL_PROFILE_PATH;
        public float stagedMinute = 10f;
        public bool sceneNatural = true;
        public bool sceneHorde = true;
        public bool sceneBoss = true;
        public bool sceneReactions = true;
        public bool sceneBarrels = true;
        public bool sceneGroundFx;
        public bool sceneAbilities;
        public bool sceneSurfaces;
        public bool sceneHitFlash;
        public bool sceneNumberColours;
        public bool sceneFrozen;
        public bool sceneEnemyAttacks;
        public bool landscape = true;
        public bool portrait = true;
        public string landscapeFovs = "50, 44, 40";
        public float settleSeconds = 2f;
        public float measureSeconds = 4f;
        public float naturalSettleSeconds = 12f;
        public bool captureScreenshots = true;
        /// <summary>Shoot on the Web quality level (as shipped); off = the Editor's PC level.</summary>
        public bool webQualityLevel = true;
        public bool suppressBossIntro = true;
        public bool captureLightingPresets = true;
        public bool captureDamageNumberModes = true;
        /// <summary>Soft-edge widths of the hero's puddles, metres, e.g. "0, 0.6, 1.2"; empty = no edge shots.</summary>
        public string surfaceEdgeWidths = string.Empty;
        /// <summary>Share of the light rim kept in the edge shots; negative = SurfaceVisualConfig value.</summary>
        public float surfaceEdgeRim = -1f;
        public bool exitPlayModeWhenDone = true;
        public string bossAssetPath = "Assets/_ScriptableObjects/Bosses/DemonLordBossData.asset";

        public string ResolveOutputDirectory()
        {
            string root = string.IsNullOrEmpty(outputRoot) ? "Screenshots/Sprint19" : outputRoot;
            string sub = string.IsNullOrEmpty(label) ? "run" : label;
            return Path.GetFullPath(Path.Combine(Application.dataPath, "..", root, sub));
        }

        public List<float> ParseFovs()
        {
            var list = new List<float>();
            if (string.IsNullOrEmpty(landscapeFovs)) return list;
            string[] parts = landscapeFovs.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (string.Equals(p, "cfg", StringComparison.OrdinalIgnoreCase)) list.Add(0f);
                else if (float.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && f >= 0f) list.Add(f);
            }
            return list;
        }

        public List<float> ParseSurfaceEdgeWidths()
        {
            var list = new List<float>();
            if (string.IsNullOrEmpty(surfaceEdgeWidths)) return list;
            string[] parts = surfaceEdgeWidths.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                if (float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float w) && w >= 0f
                    && !list.Contains(w)) list.Add(w);
            }
            return list;
        }
    }

    /// <summary>Starts the benchmark now (Play Mode) or after entering Play Mode, and wires editor-only hooks.</summary>
    [InitializeOnLoad]
    public static class VisualBenchmarkLauncher
    {
        private const string PENDING_KEY = "ProjectB_VisualBenchmark_Pending";
        private const string PREFS_KEY = "ProjectB_VisualBenchmark_Options";
        private const string RESOLUTION_NAME = "Visual Benchmark";

        private static readonly string[] HordeMixAssets =
        {
            "SkeletonData", "SlimeData", "SkeletonData", "OrcChargerData", "SlimeData", "ShieldOrcData", "BatData", "SkeletonData"
        };

        // Every biting type of the first map (22.3f); the Bomb Slime explodes instead of biting.
        private static readonly string[] AttackBiterAssets =
        {
            "SlimeData", "BatData", "GoblinRaiderData", "OilSlimeData", "OrcChargerData", "ShieldOrcData",
            "SplitterSlimeData", "SiegeGolemiteData"
        };

        static VisualBenchmarkLauncher()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        public static VisualBenchmarkOptions LoadOptions()
        {
            string json = EditorPrefs.GetString(PREFS_KEY, string.Empty);
            var options = new VisualBenchmarkOptions();
            if (!string.IsNullOrEmpty(json))
            {
                try { EditorJsonUtility.FromJsonOverwrite(json, options); }
                catch (Exception) { options = new VisualBenchmarkOptions(); }
            }
            return options;
        }

        public static void SaveOptions(VisualBenchmarkOptions options)
        {
            EditorPrefs.SetString(PREFS_KEY, EditorJsonUtility.ToJson(options));
        }

        /// <summary>Runs the benchmark with <paramref name="options"/>; enters Play Mode first when needed.</summary>
        public static void Launch(VisualBenchmarkOptions options)
        {
            options ??= LoadOptions();
            if (EditorApplication.isPlaying)
            {
                StartInPlayMode(options);
                return;
            }
            SessionState.SetString(PENDING_KEY, EditorJsonUtility.ToJson(options));
            EditorApplication.isPlaying = true;
        }

        /// <summary>Default options entry point for automation (MCP eval / CLI).</summary>
        public static void LaunchWithSavedOptions() => Launch(LoadOptions());

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                string json = SessionState.GetString(PENDING_KEY, string.Empty);
                if (string.IsNullOrEmpty(json)) return;
                SessionState.EraseString(PENDING_KEY);
                var options = new VisualBenchmarkOptions();
                EditorJsonUtility.FromJsonOverwrite(json, options);
                StartInPlayMode(options);
            }
            else if (state == PlayModeStateChange.ExitingPlayMode)
            {
                SessionState.EraseString(PENDING_KEY);
            }
        }

        private static void StartInPlayMode(VisualBenchmarkOptions options)
        {
            VisualBenchmarkSettings settings = BuildSettings(options);
            var runner = VisualBenchmarkRunner.StartBenchmark(settings);
            if (runner == null) return;
            bool exit = options.exitPlayModeWhenDone;
            runner.OnFinished += r =>
            {
                if (!string.IsNullOrEmpty(r.LastReportPath)) Debug.Log($"[VisualBenchmark] Report: {r.LastReportPath}");
                if (exit) EditorApplication.delayCall += () => EditorApplication.isPlaying = false;
            };
        }

        public static VisualBenchmarkSettings BuildSettings(VisualBenchmarkOptions o)
        {
            var settings = new VisualBenchmarkSettings
            {
                Seed = o.seed,
                HeroId = string.IsNullOrEmpty(o.heroId) ? "knight" : o.heroId,
                BotConfigTemplate = AssetDatabase.LoadAssetAtPath<BalanceBotConfig>(BalanceBotEditorStartup.DEFAULT_CONFIG_PATH),
                MetaProfile = AssetDatabase.LoadAssetAtPath<BalanceBotMetaProfile>(o.metaProfilePath),
                StagedMinute = Mathf.Max(0f, o.stagedMinute),
                CaptureLandscape = o.landscape,
                CapturePortrait = o.portrait,
                LandscapeFovVariants = o.ParseFovs(),
                SettleSeconds = Mathf.Max(0.5f, o.settleSeconds),
                MeasureSeconds = Mathf.Max(1f, o.measureSeconds),
                NaturalSettleSeconds = Mathf.Max(2f, o.naturalSettleSeconds),
                CaptureScreenshots = o.captureScreenshots,
                UseWebQualityLevel = o.webQualityLevel,
                SuppressBossIntro = o.suppressBossIntro,
                CaptureLightingPresets = o.captureLightingPresets,
                CaptureGroundFx = o.sceneGroundFx,
                CaptureAbilities = o.sceneAbilities,
                CaptureDamageNumberModes = o.captureDamageNumberModes,
                SurfaceEdgeWidths = o.ParseSurfaceEdgeWidths(),
                SurfaceEdgeRim = o.surfaceEdgeRim,
                OutputDirectory = o.ResolveOutputDirectory(),
                Label = o.label,
                RingEnemy = LoadEnemy("SkeletonData"),
                Boss = AssetDatabase.LoadAssetAtPath<EnemyData>(o.bossAssetPath),
                SetRenderResolution = SetRenderResolution,
                GetRenderResolution = GetRenderResolution
            };

            settings.Scenes.Clear();
            if (o.sceneNatural) settings.Scenes.Add(VisualBenchmarkScene.NaturalW34);
            if (o.sceneHorde) settings.Scenes.Add(VisualBenchmarkScene.Horde);
            if (o.sceneBoss) settings.Scenes.Add(VisualBenchmarkScene.Boss);
            if (o.sceneReactions) settings.Scenes.Add(VisualBenchmarkScene.Reactions);
            if (o.sceneBarrels) settings.Scenes.Add(VisualBenchmarkScene.Barrels);
            // Last: the scene unbinds the bot so the hero stands still.
            if (o.sceneSurfaces) settings.Scenes.Add(VisualBenchmarkScene.Surfaces);
            if (o.sceneHitFlash) settings.Scenes.Add(VisualBenchmarkScene.HitFlash);
            if (o.sceneNumberColours) settings.Scenes.Add(VisualBenchmarkScene.NumberColours);
            if (o.sceneFrozen) settings.Scenes.Add(VisualBenchmarkScene.Frozen);
            if (o.sceneEnemyAttacks) settings.Scenes.Add(VisualBenchmarkScene.EnemyAttacks);

            for (int i = 0; i < HordeMixAssets.Length; i++)
            {
                EnemyData data = LoadEnemy(HordeMixAssets[i]);
                if (data != null) settings.HordeMix.Add(data);
            }
            for (int i = 0; i < AttackBiterAssets.Length; i++)
            {
                EnemyData data = LoadEnemy(AttackBiterAssets[i]);
                if (data != null) settings.AttackBiters.Add(data);
            }
            settings.AttackShooter = LoadEnemy("GoblinData");
            settings.AttackShaman = LoadEnemy("GoblinShamanData");
            return settings;
        }

        private static EnemyData LoadEnemy(string assetName)
        {
            return AssetDatabase.LoadAssetAtPath<EnemyData>($"Assets/_ScriptableObjects/Enemies/{assetName}.asset");
        }

        private static bool SetRenderResolution(int width, int height)
        {
            if (width <= 0 || height <= 0) return false;
            PlayModeWindow.SetCustomRenderingResolution((uint)width, (uint)height, RESOLUTION_NAME);
            return true;
        }

        private static Vector2Int GetRenderResolution()
        {
            PlayModeWindow.GetRenderingResolution(out uint width, out uint height);
            return new Vector2Int((int)width, (int)height);
        }
    }

    /// <summary>ProjectB/Debug/Visual Benchmark — staged fixed-seed scenes, frame captures and a baseline report (Sprint 19.0).</summary>
    public sealed class VisualBenchmarkWindow : EditorWindow
    {
        private VisualBenchmarkOptions options;
        private BalanceBotMetaProfile metaProfile;
        private EnemyData boss;
        private Vector2 scroll;

        [MenuItem("ProjectB/Debug/Visual Benchmark")]
        public static void Open()
        {
            var window = GetWindow<VisualBenchmarkWindow>("Visual Benchmark");
            window.minSize = new Vector2(420f, 560f);
            window.Show();
        }

        private void OnEnable()
        {
            options = VisualBenchmarkLauncher.LoadOptions();
            metaProfile = AssetDatabase.LoadAssetAtPath<BalanceBotMetaProfile>(options.metaProfilePath);
            boss = AssetDatabase.LoadAssetAtPath<EnemyData>(options.bossAssetPath);
        }

        private void OnInspectorUpdate()
        {
            if (VisualBenchmarkRunner.IsRunningNow) Repaint();
        }

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUI.BeginChangeCheck();

            EditorGUILayout.LabelField("Output", EditorStyles.boldLabel);
            options.outputRoot = EditorGUILayout.TextField(new GUIContent("Root (project-relative)"), options.outputRoot);
            options.label = EditorGUILayout.TextField(new GUIContent("Label", "Subfolder and report title, e.g. before / after"), options.label);
            EditorGUILayout.LabelField(" ", options.ResolveOutputDirectory(), EditorStyles.miniLabel);

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Run", EditorStyles.boldLabel);
            options.seed = EditorGUILayout.IntField("Arena seed", options.seed);
            options.heroId = EditorGUILayout.TextField("Hero id", options.heroId);
            metaProfile = (BalanceBotMetaProfile)EditorGUILayout.ObjectField("Meta profile", metaProfile, typeof(BalanceBotMetaProfile), false);
            options.stagedMinute = EditorGUILayout.Slider("Staged minute", options.stagedMinute, 0f, 20f);
            boss = (EnemyData)EditorGUILayout.ObjectField("Boss", boss, typeof(EnemyData), false);

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Scenes", EditorStyles.boldLabel);
            options.sceneNatural = EditorGUILayout.ToggleLeft("Natural W34 (real spawning, no staging)", options.sceneNatural);
            options.sceneHorde = EditorGUILayout.ToggleLeft("Horde W34 (staged ring)", options.sceneHorde);
            options.sceneBoss = EditorGUILayout.ToggleLeft("Boss", options.sceneBoss);
            options.sceneReactions = EditorGUILayout.ToggleLeft("Reactions Lv 20 + Ultimate", options.sceneReactions);
            options.sceneBarrels = EditorGUILayout.ToggleLeft("Barrels", options.sceneBarrels);
            options.sceneGroundFx = EditorGUILayout.ToggleLeft("Ground FX Lv 1 / Lv 20 (radius x3)", options.sceneGroundFx);
            options.sceneAbilities = EditorGUILayout.ToggleLeft("Abilities (isolated Lv 1 / 10 / 30, Web quality)", options.sceneAbilities);
            options.sceneSurfaces = EditorGUILayout.ToggleLeft("Puddle shapes Lv 1 / Lv 20 and reaction fronts (no enemies)", options.sceneSurfaces);
            options.sceneHitFlash = EditorGUILayout.ToggleLeft("Hit flash styles, frame by frame (for GIFs)", options.sceneHitFlash);
            options.sceneNumberColours = EditorGUILayout.ToggleLeft("Damage number colour styles (one ability per element, frequent crits)", options.sceneNumberColours);
            options.sceneFrozen = EditorGUILayout.ToggleLeft("Frozen look (wide and close up)", options.sceneFrozen);
            options.sceneEnemyAttacks = EditorGUILayout.ToggleLeft("Enemy attack motion, frame by frame (for videos)", options.sceneEnemyAttacks);

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Variants", EditorStyles.boldLabel);
            options.landscape = EditorGUILayout.ToggleLeft("Landscape 1920×1080", options.landscape);
            using (new EditorGUI.DisabledScope(!options.landscape))
            {
                options.landscapeFovs = EditorGUILayout.TextField(new GUIContent("Landscape FOVs", "Comma-separated; 'cfg' = CameraConfig value (decision D2)"), options.landscapeFovs);
            }
            options.portrait = EditorGUILayout.ToggleLeft("Portrait 1080×1920", options.portrait);
            options.captureScreenshots = EditorGUILayout.ToggleLeft("Save PNG captures", options.captureScreenshots);
            options.webQualityLevel = EditorGUILayout.ToggleLeft("Web quality level (as shipped)", options.webQualityLevel);
            options.suppressBossIntro = EditorGUILayout.ToggleLeft("Skip boss intro for combat captures", options.suppressBossIntro);
            options.captureLightingPresets = EditorGUILayout.ToggleLeft("Lighting presets: one shot each (D3)", options.captureLightingPresets);
            options.captureDamageNumberModes = EditorGUILayout.ToggleLeft(
                new GUIContent("Damage numbers: Full / Compact / Off", "Extra shots at the first FOV, one folder per mode (decision D5)"),
                options.captureDamageNumberModes);
            options.surfaceEdgeWidths = EditorGUILayout.TextField(
                new GUIContent("Puddle edges (m)", "Soft-edge widths of the hero's puddles, e.g. \"0, 0.6, 1.2\" (0 = crisp): the same frame once per width, camera only, no HUD"),
                options.surfaceEdgeWidths);
            options.surfaceEdgeRim = EditorGUILayout.Slider(
                new GUIContent("  Rim kept", "Share of the light rim in those shots; -1 = SurfaceVisualConfig value"),
                options.surfaceEdgeRim, -1f, 1f);

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Timing (game seconds)", EditorStyles.boldLabel);
            options.settleSeconds = EditorGUILayout.Slider("Settle", options.settleSeconds, 0.5f, 10f);
            options.measureSeconds = EditorGUILayout.Slider("Measure", options.measureSeconds, 1f, 20f);
            options.naturalSettleSeconds = EditorGUILayout.Slider("Natural settle", options.naturalSettleSeconds, 2f, 30f);
            options.exitPlayModeWhenDone = EditorGUILayout.ToggleLeft("Exit Play Mode when done", options.exitPlayModeWhenDone);

            if (EditorGUI.EndChangeCheck())
            {
                options.metaProfilePath = metaProfile != null ? AssetDatabase.GetAssetPath(metaProfile) : string.Empty;
                options.bossAssetPath = boss != null ? AssetDatabase.GetAssetPath(boss) : string.Empty;
                VisualBenchmarkLauncher.SaveOptions(options);
            }
            EditorGUILayout.EndScrollView();

            EditorGUILayout.Space(6f);
            VisualBenchmarkRunner runner = VisualBenchmarkRunner.ActiveInstance;
            if (runner != null && runner.IsRunning)
            {
                EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(false, 22f), runner.Progress, runner.Status);
                if (GUILayout.Button("Stop", GUILayout.Height(30f))) VisualBenchmarkRunner.StopActive();
            }
            else
            {
                using (new EditorGUI.DisabledScope(BalanceBotRunner.IsBatchRunning))
                {
                    if (GUILayout.Button(EditorApplication.isPlaying ? "Run Benchmark" : "Enter Play Mode && Run", GUILayout.Height(32f)))
                    {
                        VisualBenchmarkLauncher.SaveOptions(options);
                        VisualBenchmarkLauncher.Launch(options);
                    }
                }
                if (runner != null && !string.IsNullOrEmpty(runner.LastError))
                {
                    EditorGUILayout.HelpBox(runner.LastError, MessageType.Error);
                }
            }

            EditorGUILayout.BeginHorizontal();
            string outDir = options.ResolveOutputDirectory();
            if (GUILayout.Button("Open Output Folder") && Directory.Exists(outDir)) EditorUtility.RevealInFinder(outDir);
            string reportPath = Path.Combine(outDir, "report.md");
            using (new EditorGUI.DisabledScope(!File.Exists(reportPath)))
            {
                if (GUILayout.Button("Open report.md")) EditorUtility.OpenWithDefaultApp(reportPath);
            }
            EditorGUILayout.EndHorizontal();
        }
    }
}

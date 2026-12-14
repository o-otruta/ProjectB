#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Globalization;
using System.Text;
using ProjectB.Data;
using ProjectB.Enemies;
using ProjectB.Meta;
using ProjectB.Visuals;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;

namespace ProjectB.UI.DevMenu
{
    /// <summary>
    /// The device probe in the main menu (DEV builds, 22.10): <c>window.projectBProbe</c> answers there too, so the menu
    /// background is measured on a phone or tablet with the same graphics and profiler commands as a run
    /// (<see cref="DeviceProbeCore"/>, tools/webcheck/phone_probe.py), plus the background's own: its state, its crowd and
    /// the menu graphics profile. The run's probe takes the page's hook over when a run starts.
    /// </summary>
    public sealed class MenuDevProbe : MonoBehaviour
    {
        private const string Help =
            "status | alive <n> | calm 0|1 | menuprofile 0|1 | hero next|prev | map next|prev | run <map id> | restore | " + DeviceProbeCore.Help;

        private readonly DeviceProbeCore core = new DeviceProbeCore(new GraphicsDebugToggles());
        private AttractModeConfig attractConfig;
        private int originalPlateau = -1;
        private int fpsFrames;
        private float fpsWindowStart;
        private float fps;

        /// <summary>A probe under <paramref name="parent"/> (the menu's scope), gone with the menu scene.</summary>
        public static MenuDevProbe Create(Transform parent)
        {
            var go = new GameObject(nameof(MenuDevProbe));
            go.transform.SetParent(parent, false);
            return go.AddComponent<MenuDevProbe>();
        }

        private void Start()
        {
            attractConfig = Resources.Load<AttractModeConfig>(AttractModeConfig.RESOURCE_PATH);
            WebBrowserBridge.RegisterProbe(gameObject.name);
            fpsWindowStart = Time.unscaledTime;
        }

        private void Update()
        {
            core.Tick();
            fpsFrames++;
            float elapsed = Time.unscaledTime - fpsWindowStart;
            if (elapsed < 0.5f) return;
            fps = fpsFrames / elapsed;
            fpsFrames = 0;
            fpsWindowStart = Time.unscaledTime;
        }

        private void OnDestroy()
        {
            core.Dispose();
            RestoreBackground();
        }

        /// <summary>Called from the page through SendMessage; the reply goes back through the jslib bridge.</summary>
        [Preserve]
        public void ProbeCommand(string line)
        {
            string reply;
            try
            {
                reply = Run(line ?? string.Empty);
            }
            catch (Exception e)
            {
                reply = "error: " + e.Message;
            }
            WebBrowserBridge.ProbeReply(reply);
        }

        private string Run(string line)
        {
            string[] a = line.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (a.Length == 0) return Help;
            if (core.TryRun(line, a, out string shared)) return shared;
            switch (a[0].ToLowerInvariant())
            {
                case "help": return Help;
                case "status": return Status();
                // The crowd behind the menu: the attract fight's plateau of live enemies (the calm fight scales it).
                case "alive":
                    if (attractConfig == null) return "no attract config";
                    if (originalPlateau < 0) originalPlateau = attractConfig.targetAlivePlateau;
                    attractConfig.targetAlivePlateau = Mathf.Max(1, DeviceProbeCore.Int(a, 1, attractConfig.targetAlivePlateau));
                    return "ok";
                // The calm step on or off (the fight resets behind its fade), to measure the full fight on a device the
                // frame check already stepped down.
                case "calm":
                    MenuBackgroundState.Current.DevSetLiveCalm(DeviceProbeCore.Bool(a));
                    return "ok";
                // Presses on the hub's cards, as a player browses them (the background follows once browsing settles).
                case "hero":
                {
                    var heroes = FindAnyObjectByType<HeroSelectionUI>();
                    if (heroes == null) return "no hero card";
                    if (a.Length > 1 && a[1] == "prev") heroes.SelectPrevious();
                    else heroes.SelectNext();
                    return "ok";
                }
                case "map":
                {
                    var maps = FindAnyObjectByType<MapSelectionUI>();
                    if (maps == null) return "no map card";
                    if (a.Length > 1 && a[1] == "prev") maps.SelectPrevious();
                    else maps.SelectNext();
                    return "ok";
                }
                // A run on any map, a locked one too (the hub's PLAY stays shut for those).
                case "run":
                {
                    MapData map = DevMapLaunch.Find(a.Length > 1 ? a[1] : string.Empty);
                    if (map == null) return "no such map; maps: " + DevMapLaunch.PlayableIds();
                    // The background's shutdown resets the launch to a plain run, so the map goes in after it.
                    FindAnyObjectByType<MenuAttractHost>()?.PrepareForRunTransition();
                    if (!DevMapLaunch.TryPrepare(map)) return "cannot start " + map.id;
                    SceneManager.LoadScene(ProjectB.Core.BootRouter.GAMEPLAY_SCENE, LoadSceneMode.Single);
                    return "ok";
                }
                case "menuprofile":
                {
                    GraphicsQualityService q = GraphicsQualityService.Current;
                    if (q == null) return "no graphics quality service";
                    q.DevSetMenuProfile(DeviceProbeCore.Bool(a));
                    return "ok";
                }
                case "restore":
                    core.Restore();
                    RestoreBackground();
                    return "ok";
                default: return "unknown command; " + Help;
            }
        }

        private void RestoreBackground()
        {
            if (attractConfig != null && originalPlateau >= 0) attractConfig.targetAlivePlateau = originalPlateau;
            originalPlateau = -1;
            GraphicsQualityService.Current?.DevSetMenuProfile(true);
        }

        private string Status()
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(320);
            MenuBackgroundState background = MenuBackgroundState.Current;
            var enemySpawner = FindAnyObjectByType<EnemySpawner>();
            GraphicsQualityService q = GraphicsQualityService.Current;
            sb.Append("{\"scene\":\"").Append(SceneManager.GetActiveScene().name).Append('"');
            sb.Append(",\"background\":\"").Append(background.EffectiveMode).Append('"');
            sb.Append(",\"calm\":").Append(background.IsLiveCalm ? "true" : "false");
            sb.Append(",\"alive\":").Append(enemySpawner != null ? enemySpawner.Registry.Count : 0);
            sb.Append(",\"plateau\":").Append(attractConfig != null ? attractConfig.targetAlivePlateau : 0);
            sb.Append(",\"menuProfile\":").Append(q != null && q.MenuProfileActive ? "true" : "false");
            var host = FindAnyObjectByType<MenuAttractHost>();
            sb.Append(",\"cardChanges\":").Append(host != null ? host.SelectionChanges : 0);
            var hero = FindAnyObjectByType<ProjectB.Player.HeroHealth>();
            sb.Append(",\"hero\":\"").Append(hero != null && hero.ActiveHeroData != null ? hero.ActiveHeroData.id : "none").Append('"');
            sb.Append(",\"map\":\"").Append(host != null && host.AttractMap != null ? host.AttractMap.id : "default").Append('"');
            sb.Append(",\"timeScale\":").Append(Time.timeScale.ToString("0.###", inv));
            sb.Append(",\"fps\":").Append(fps.ToString("0.#", inv));
            sb.Append(",\"screen\":\"").Append(Screen.width).Append('x').Append(Screen.height).Append('"');
            sb.Append(",\"dpr\":").Append(WebBrowserBridge.GetDevicePixelRatio().ToString("0.###", inv));
            sb.Append(",\"loaderDpr\":").Append(WebBrowserBridge.GetLoaderDevicePixelRatio().ToString("0.###", inv));
            sb.Append(",\"lightCap\":").Append(LocalLightService.LightCap);
            sb.Append(",\"graphics\":\"").Append(DeviceProbeCore.Quality(new[] { "gfx" }).Replace("\"", "'")).Append("\"}");
            return sb.ToString();
        }
    }
}
#endif

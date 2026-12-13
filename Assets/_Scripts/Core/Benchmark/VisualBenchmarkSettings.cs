#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using UnityEngine;
using ProjectB.Core.BalanceBot;
using ProjectB.Data.Enemies;
using ProjectB.Visuals;

namespace ProjectB.Core.Benchmark
{
    /// <summary>Staged scenes of the Visual Benchmark (Sprint 19.0, AUDIT 8.6).</summary>
    public enum VisualBenchmarkScene
    {
        /// <summary>The staged moment (10:00) with natural spawning: what the player really sees (frame 01 of the audit).</summary>
        Natural = 0,
        /// <summary>Frozen spawn at the staged moment, a big mixed ring converging on the hero, starting Lv 1 build.</summary>
        Horde = 1,
        /// <summary>Boss spawned next to the hero with a skeleton ring, weak build (boss survives and is readable).</summary>
        Boss = 2,
        /// <summary>Elemental build at Lv 20 (puddles, statuses and reactions) with the Ultimate, mixed ring.</summary>
        Reactions = 3,
        /// <summary>Rings of barrels inside a ring of enemies, first ring detonated on cue.</summary>
        Barrels = 4,
        GroundFxBase = 5,
        GroundFxLv20 = 6,
        GroundFxDanger = 7,
        Abilities = 8,
        /// <summary>Sprint 21.18: no enemies; the puddle shape of each spilling ability at Lv 1 and Lv 20, then the four reaction fronts frame by frame. Runs last: it unbinds the bot.</summary>
        Surfaces = 9,
        /// <summary>Sprint 21.11: one staged fight shot frame by frame per hit-flash style. Runs last: it unbinds the bot.</summary>
        HitFlash = 10,
        /// <summary>Sprint 21.11: one ability per element plus swords with frequent crits, shot per damage-number colour style. Runs last: it unbinds the bot.</summary>
        NumberColours = 11,
        /// <summary>Sprint 21.11: a frozen ring with an unfrozen one around it, wide and close up. Runs last: it unbinds the bot.</summary>
        Frozen = 12,
        /// <summary>22.3f: a ring of biters around the unarmed hero, frame by frame per lunge variant, then the default motion with a thrower and a shaman. Runs last: it unbinds the bot.</summary>
        EnemyAttacks = 13
    }

    /// <summary>One capture variant: an orientation (render resolution) and, in landscape, a FOV override.</summary>
    public struct VisualBenchmarkPass
    {
        public string Label;
        public bool IsLandscape;
        public bool GroundFxOnly;
        public string AbilityId;
        public Vector2Int Resolution;
        /// <summary>FOV overrides captured at every shot (0 = CameraConfig value). Portrait passes use a single 0.</summary>
        public float[] Fovs;
    }

    /// <summary>
    /// Runtime settings for <see cref="VisualBenchmarkRunner"/>. Built by the editor window (assets resolved through AssetDatabase);
    /// editor-only hooks (render resolution) are delegates so the runtime assembly stays free of UnityEditor.
    /// </summary>
    public sealed class VisualBenchmarkSettings
    {
        public int Seed = 1900;
        public string HeroId = "knight";
        public BalanceBotConfig BotConfigTemplate;
        public BalanceBotMetaProfile MetaProfile;
        /// <summary>Run minute the staged scenes hold (22.1h; was wave 34, 10:06).</summary>
        public float StagedMinute = 10f;
        public float StagedSeconds => Mathf.Max(0f, StagedMinute) * 60f;
        public List<VisualBenchmarkScene> Scenes = new List<VisualBenchmarkScene>
        {
            VisualBenchmarkScene.Natural,
            VisualBenchmarkScene.Horde,
            VisualBenchmarkScene.Boss,
            VisualBenchmarkScene.Reactions,
            VisualBenchmarkScene.Barrels
        };

        public bool CaptureLandscape = true;
        public bool CapturePortrait = true;
        public Vector2Int LandscapeResolution = new Vector2Int(1920, 1080);
        public Vector2Int PortraitResolution = new Vector2Int(1080, 1920);
        /// <summary>Landscape FOV variants (decision D2). 0 = CameraConfig value.</summary>
        public List<float> LandscapeFovVariants = new List<float> { 50f, 44f, 40f };

        public float SettleSeconds = 2f;
        public float MeasureSeconds = 4f;
        public float NaturalSettleSeconds = 12f;
        public bool CaptureScreenshots = true;
        /// <summary>
        /// Shoot every scene on the Web quality level (`Mobile_Renderer`, Forward), the one the game ships with. The
        /// Editor otherwise runs the PC level (Forward+), where objects drawn outside the SRP Batcher (the hero while it
        /// flashes, bosses, some ability visuals) get no sun, so its frames differ from the game. Off = the Editor's level.
        /// </summary>
        public bool UseWebQualityLevel = true;
        public bool SuppressBossIntro = true;
        /// <summary>Sprint 19.7 (D3): also capture every lighting preset at the first FOV, each into "{pass}_light_{id}".</summary>
        public bool CaptureLightingPresets = true;
        public bool CaptureGroundFx;
        public bool CaptureAbilities;
        /// <summary>Sprint 19.3 (D5): also capture Full / Compact / Off at the first FOV, each into "{pass}_dmg_{mode}".</summary>
        public bool CaptureDamageNumberModes = true;
        /// <summary>Damage-number mode during the measure windows (restored afterwards, not persisted).</summary>
        public DamageNumberMode MeasureDamageNumberMode = DamageNumberMode.Compact;
        public static readonly DamageNumberMode[] DamageNumberModeVariants =
        {
            DamageNumberMode.Full, DamageNumberMode.Compact, DamageNumberMode.Off
        };
        /// <summary>
        /// Puddle edge variants (21 backlog): soft-edge widths of the hero's puddles, metres (0 = crisp). Each is shot
        /// from the same frame as the first FOV shot, by the camera alone (no HUD), into "{pass}_edge_{cm}".
        /// </summary>
        public List<float> SurfaceEdgeWidths = new List<float>();
        /// <summary>Share of the light rim kept in those shots; negative = the SurfaceVisualConfig value.</summary>
        public float SurfaceEdgeRim = -1f;
        public string OutputDirectory;
        /// <summary>Free-form label written into the report ("before" / "after").</summary>
        public string Label = "before";

        public List<EnemyData> HordeMix = new List<EnemyData>();
        public EnemyData RingEnemy;
        public EnemyData Boss;
        /// <summary>Enemy attacks scene (22.3f): every biting type of the map, one each in the ring.</summary>
        public List<EnemyData> AttackBiters = new List<EnemyData>();
        public EnemyData AttackShooter;
        public EnemyData AttackShaman;
        public int HordeCount = 90;
        public int HordeTopUp = 110;
        public int BossRingCount = 24;
        public int BossRingTopUp = 30;
        public int BarrelRingEnemies = 60;
        public int BarrelRingTopUp = 70;
        public int ReactionAbilityLevel = 20;
        /// <summary>
        /// Hero level the element power table uses in scenes of a Lv 1 build (22.4a): puddles, statuses and reactions
        /// hit as at the start of a run.
        /// </summary>
        public int ElementHeroLevelLv1 = 1;
        /// <summary>
        /// Hero level the element power table uses in scenes of a Lv 20 build (Reactions, Ground FX Lv 20): the level a
        /// hero reaches with abilities that high (brief 22.4, section 14.6).
        /// </summary>
        public int ElementHeroLevelLv20 = 43;

        /// <summary>Active abilities pre-filled at Lv 1 so bot picks cannot add carpet effects (Black Hole, Tornado, Poison).</summary>
        public string[] PrefillActiveIds =
        {
            "orbital_small_sword", "Fireball", "ChainLightning", "SkyfallSpire", "EarthquakeSlam",
            "Boomerang", "GuardianShield", "MiniDragon", "Shooter", "BuzzsawChakram"
        };

        /// <summary>The only active abilities of the reactions scene, raised to <see cref="ReactionAbilityLevel"/>.</summary>
        public string[] ReactionAbilityIds = { "RainCloud", "ChainLightning", "Fireball", "PoisonAlchemist", "TarFlask", "GlacialShatter" };
        public string[] ReactionPassiveIds = { "AreaTome" };
        public int ReactionPassiveLevel = 5;

        /// <summary>Editor hook: sets the Game view render resolution. Null in players (captures use the current screen).</summary>
        public Func<int, int, bool> SetRenderResolution;
        /// <summary>Editor hook: current Game view render resolution.</summary>
        public Func<Vector2Int> GetRenderResolution;

        public List<VisualBenchmarkPass> BuildPasses()
        {
            var passes = new List<VisualBenchmarkPass>(2);
            if (CaptureLandscape)
            {
                var fovs = new List<float>();
                if (LandscapeFovVariants != null)
                {
                    for (int i = 0; i < LandscapeFovVariants.Count; i++)
                    {
                        float f = LandscapeFovVariants[i];
                        if (f >= 0f && !fovs.Contains(f)) fovs.Add(f);
                    }
                }
                if (fovs.Count == 0) fovs.Add(0f);
                passes.Add(new VisualBenchmarkPass
                {
                    Label = "landscape",
                    IsLandscape = true,
                    Resolution = LandscapeResolution,
                    Fovs = fovs.ToArray()
                });
            }
            if (CapturePortrait)
            {
                passes.Add(new VisualBenchmarkPass
                {
                    Label = "portrait",
                    IsLandscape = false,
                    Resolution = PortraitResolution,
                    Fovs = new[] { 0f }
                });
            }
            VisualBenchmarkPass[] orientations = passes.ToArray();
            if (Scenes.Count == 0) passes.Clear();
            if (CaptureGroundFx)
            {
                int orientationCount = orientations.Length;
                for (int i = 0; i < orientationCount; i++)
                {
                    VisualBenchmarkPass pass = orientations[i];
                    pass.GroundFxOnly = true;
                    passes.Add(pass);
                }
            }
            if (CaptureAbilities)
            {
                foreach (VisualBenchmarkPass orientation in orientations)
                {
                    foreach (string id in VisualBenchmarkRunner.IsolatedAbilityIds)
                    {
                        VisualBenchmarkPass pass = orientation;
                        pass.AbilityId = id;
                        pass.Fovs = new[] { pass.IsLandscape ? 50f : 0f };
                        passes.Add(pass);
                    }
                }
            }
            return passes;
        }

        /// <summary>Folder of a puddle edge variant: "landscape_edge_000" (crisp), "portrait_edge_120" (1.2 m soft edge).</summary>
        public static string EdgeFolder(VisualBenchmarkPass pass, float width) =>
            $"{pass.Label}_edge_{Mathf.RoundToInt(Mathf.Max(0f, width) * 100f):000}";

        /// <summary>Folder of a lighting preset variant: "landscape_light_dusk".</summary>
        public static string LightingFolder(VisualBenchmarkPass pass, string presetId) => pass.Label + "_light_" + presetId;

        /// <summary>Folder of a damage-number mode variant: "landscape_dmg_compact", "portrait_dmg_off".</summary>
        public static string DamageModeFolder(VisualBenchmarkPass pass, DamageNumberMode mode)
        {
            switch (mode)
            {
                case DamageNumberMode.Full: return pass.Label + "_dmg_full";
                case DamageNumberMode.Off: return pass.Label + "_dmg_off";
                default: return pass.Label + "_dmg_compact";
            }
        }

        /// <summary>Folder name of one variant: "portrait", "landscape_fov50" or "landscape_fovcfg".</summary>
        public static string VariantFolder(VisualBenchmarkPass pass, float fov)
        {
            if (!pass.IsLandscape) return pass.Label;
            return fov > 0f ? $"{pass.Label}_fov{Mathf.RoundToInt(fov)}" : $"{pass.Label}_fovcfg";
        }

        public static string SceneFileName(VisualBenchmarkScene scene)
        {
            switch (scene)
            {
                case VisualBenchmarkScene.Natural: return "01_natural";
                case VisualBenchmarkScene.Horde: return "02_horde";
                case VisualBenchmarkScene.Boss: return "03_boss";
                case VisualBenchmarkScene.Reactions: return "04_reactions_lv20";
                case VisualBenchmarkScene.Barrels: return "05_barrels";
                case VisualBenchmarkScene.GroundFxBase: return "06_groundfx_lv1";
                case VisualBenchmarkScene.GroundFxLv20: return "07_groundfx_lv20_radius_x3";
                case VisualBenchmarkScene.GroundFxDanger: return "08_groundfx_danger";
                case VisualBenchmarkScene.Surfaces: return "09_surfaces";
                case VisualBenchmarkScene.HitFlash: return "10_hit_flash";
                case VisualBenchmarkScene.NumberColours: return "11_number_colours";
                case VisualBenchmarkScene.Frozen: return "12_frozen";
                case VisualBenchmarkScene.EnemyAttacks: return "13_enemy_attacks";
                default: return scene.ToString();
            }
        }
    }
}
#endif

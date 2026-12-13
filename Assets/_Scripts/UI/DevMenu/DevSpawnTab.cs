#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Text;
using ProjectB.Core;
using ProjectB.Data.Enemies;
using UnityEngine;

namespace ProjectB.UI.DevMenu
{
    /// <summary>
    /// Spawning by hand: any enemy type (bosses, the map's roster, formation enemies, summons, event enemies, the old
    /// wave list; in the editor also enemies no map spawns yet) next to the hero, with count,
    /// elite and the wave whose HP / damage scaling they get; the horde's formations (22.3b); arena objects and secrets.
    /// </summary>
    public sealed class DevSpawnTab : IDevMenuTab
    {
        private readonly DevMenuContext c;
        private readonly List<EnemyData> types = new List<EnemyData>();
        private readonly List<string> labels = new List<string>();
        private DevMenuBuilder list;
        private Transform listRoot;
        private int count = 1;
        private bool elite;
        private string notice;

        public DevSpawnTab(DevMenuContext context) => c = context;

        public string Title => "Spawn";

        public void Build(DevMenuBuilder b)
        {
            b.Text(StatusLine, DevMenuStyle.Status);

            b.Section("Options");
            b.Toggle("Test mode", () => c.TestMode, on =>
            {
                c.SetTestMode(on);
                notice = null;
            });
            b.Button("Clear mobs", () =>
            {
                c.ClearAllMobs();
                notice = null;
            }, DevMenuStyle.Neutral);
            b.Button(() => $"Count: x{count}", () => count = count == 1 ? 3 : count == 3 ? 5 : count == 5 ? 10 : 1);
            b.Toggle("Elite", () => elite, on => elite = on);

            b.Section("Scaling moment");
            ScaleButton(b, "-1 min", -60f);
            ScaleButton(b, "-15 s", -15f);
            ScaleButton(b, "+15 s", 15f);
            ScaleButton(b, "+1 min", 60f);
            b.Button("15:00", () => SetScalingTime(c.Waves != null ? c.Waves.Scaling.Schedule.bossTimeSeconds : 900f), DevMenuStyle.Boss);

            b.Section("Arena");
            b.Button("Barrel", () => Close(() => c.Arena?.SpawnBarrelNearHero(4.5f)), DevMenuStyle.Fire);
            b.Button("Vacuum Magnet", () => Close(() => c.Magnets?.SpawnNearHero(3.5f)), DevMenuStyle.Frost);
            b.Button("Shrine", () => Close(() => c.Arena?.SpawnShrineNearHero(5.5f)), DevMenuStyle.Magic);
            b.Button("All 3 secrets", () => Close(() => c.Secrets?.SpawnAllSecretsNearHero(5f)), DevMenuStyle.Magic);

            b.Section("Formations");
            FormationButtons(b);
            b.Note("A formation comes now, around the hero, even before its enemy's debut; the corridor keeps coming for its seconds.");

            b.Section("Enemies");
            listRoot = b.Group("EnemyList");
            list = b.Into(listRoot, 3);
            Rebuild();
        }

        public void OnShown()
        {
            notice = null;
            if (types.Count == 0) Rebuild();
        }

        private void Close(Action action)
        {
            action();
            c.CloseMenu();
        }

        private void ScaleButton(DevMenuBuilder b, string label, float deltaSeconds) =>
            b.Button(label, () => SetScalingTime((c.Waves != null ? c.Waves.RunSeconds : 0f) + deltaSeconds), DevMenuStyle.Action);

        /// <summary>Moves the run clock (HP / damage scaling and roster of spawned enemies); clears the map like any jump.</summary>
        private void SetScalingTime(float seconds)
        {
            if (c.Waves == null) return;
            c.Waves.JumpToTime(Mathf.Max(0f, seconds));
            if (c.TestMode) c.HideBossBar();
            notice = c.TestMode ? null : "Spawning runs: turn on Test mode to stop it";
        }

        /// <summary>One button per formation of the density config: "Formation: bat ring", "Formation: goblin corridor"...</summary>
        private void FormationButtons(DevMenuBuilder b)
        {
            DensityCurveConfig density = c.Waves != null ? c.Waves.DensityConfig : null;
            if (density == null || density.patterns == null) return;
            for (int i = 0; i < density.patterns.Count; i++)
            {
                SpawnPatternData pattern = density.patterns[i];
                if (pattern == null) continue;
                string label = "Formation: " + (string.IsNullOrEmpty(pattern.patternId) ? pattern.name : pattern.patternId.Replace('_', ' '));
                b.Button(label, () => Close(() => SpawnFormation(pattern)),
                    pattern.overrideEnemy != null ? DevMenuStyle.Warn : DevMenuStyle.Action);
            }
        }

        private void SpawnFormation(SpawnPatternData pattern)
        {
            if (c.Waves == null) return;
            int spawned = c.Waves.Director.SpawnPattern(pattern);
            DevLog.Log($"[DevMenu] Formation {pattern.patternId}: {spawned} spawned at {c.Waves.Scaling.Seconds:0}s");
        }

        private string StatusLine()
        {
            if (!string.IsNullOrEmpty(notice)) return "<color=#FF9966>" + notice + "</color>";
            int seconds = c.Waves != null ? Mathf.FloorToInt(c.Waves.RunSeconds) : 0;
            return $"{seconds / 60}:{seconds % 60:00} scaling  |  {(c.TestMode ? "test mode: spawning stopped" : "spawning runs")}";
        }

        private void Rebuild()
        {
            if (list == null) return;
            list.Clear(listRoot);
            CollectTypes();
            for (int i = 0; i < types.Count; i++)
            {
                EnemyData data = types[i];
                list.Button(labels[i], () => Spawn(data), data is BossData ? DevMenuStyle.Boss : DevMenuStyle.Neutral);
            }
            list.EndRow();
        }

        private void Spawn(EnemyData data)
        {
            if (c.Waves == null || data == null) return;
            bool boss = data is BossData;
            int total = boss ? 1 : count;
            int spawned = 0;
            for (int i = 0; i < total; i++)
            {
                if (c.Waves.DebugSpawnEnemyNearHero(data, 6f + i * 0.6f, elite && !boss) != null) spawned++;
            }
            notice = spawned > 0 ? null : "Spawn failed (enemy limit reached?)";
        }

        private void CollectTypes()
        {
            types.Clear();
            labels.Clear();
            WaveConfig config = c.Waves != null ? c.Waves.Config : null;
            if (config == null) return;

            // The map's boss first (22.1d2), then the other maps' bosses, which only come by hand for now.
            BossData mapBoss = c.Waves.Scaling.Schedule.boss;
            if (mapBoss != null) Add(mapBoss, $"BOSS {mapBoss.bossDisplayName} (map)");
            if (config.bosses != null)
            {
                for (int i = 0; i < config.bosses.Count; i++)
                {
                    BossData boss = config.bosses[i];
                    if (boss != null) Add(boss, $"BOSS {boss.bossDisplayName}");
                }
            }
            // The map's roster by run time (22.1c) and the formations' own enemies.
            RunScheduleConfig schedule = c.Waves.Scaling.Schedule;
            if (schedule != null && schedule.enemies != null)
            {
                for (int i = 0; i < schedule.enemies.Length; i++)
                {
                    RunEnemyEntry entry = schedule.enemies[i];
                    if (entry != null && entry.enemy != null) Add(entry.enemy, $"{Pretty(entry.enemy)} {Clock(entry.debutSeconds)}");
                }
            }
            DensityCurveConfig density = c.Waves.DensityConfig;
            if (density != null && density.patterns != null)
            {
                for (int i = 0; i < density.patterns.Count; i++)
                {
                    EnemyData own = density.patterns[i] != null ? density.patterns[i].overrideEnemy : null;
                    Add(own, $"{Pretty(own)} (formation)");
                }
            }
            // The old wave list: enemies that left this map (Skeleton Runner, Void Summoner, Frost Wisp in 22.3b).
            if (config.enemySchedule != null)
            {
                for (int i = 0; i < config.enemySchedule.Count; i++)
                {
                    EnemyWaveEntry entry = config.enemySchedule[i];
                    if (entry != null && entry.enemy != null) Add(entry.enemy, $"{Pretty(entry.enemy)} (other maps)");
                }
            }

            // Summons and special spawns outside the regular schedule.
            int scheduled = types.Count;
            for (int i = 0; i < scheduled; i++)
            {
                EnemyData data = types[i];
                if (data is SummonerEnemyData summoner) Add(summoner.minionData, $"{Pretty(summoner.minionData)} (summon)");
                else if (data is SplitterEnemyData splitter) Add(splitter.splitChildData, $"{Pretty(splitter.splitChildData)} (split)");
                else if (data is BossData boss) Add(boss.minionData, $"{Pretty(boss.minionData)} (boss summon)");
            }
            Add(config.goldGoblinData, "Gold Goblin (event)");
#if UNITY_EDITOR
            // Enemies no map spawns yet (a new enemy before it joins a roster): editor only, players have no asset list.
            string[] guids = UnityEditor.AssetDatabase.FindAssets("t:EnemyData", new[] { "Assets/_ScriptableObjects/Enemies" });
            for (int i = 0; i < guids.Length; i++)
            {
                var data = UnityEditor.AssetDatabase.LoadAssetAtPath<EnemyData>(UnityEditor.AssetDatabase.GUIDToAssetPath(guids[i]));
                if (data == null || data is BossData || data.modelPrefab == null) continue;
                Add(data, $"{Pretty(data)} (not in run)");
            }
#endif
        }

        private static string Clock(float seconds)
        {
            int total = Mathf.Max(0, Mathf.RoundToInt(seconds));
            return $"{total / 60}:{total % 60:00}";
        }

        private void Add(EnemyData data, string label)
        {
            if (data == null || types.Contains(data)) return;
            types.Add(data);
            labels.Add(label);
        }

        private static string Pretty(EnemyData data)
        {
            if (data == null) return string.Empty;
            string raw = data.name;
            if (raw.EndsWith("Data", StringComparison.Ordinal)) raw = raw.Substring(0, raw.Length - 4);
            var sb = new StringBuilder(raw.Length + 4);
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (i > 0 && char.IsUpper(ch) && !char.IsUpper(raw[i - 1])) sb.Append(' ');
                sb.Append(ch == '_' ? ' ' : ch);
            }
            return sb.ToString();
        }
    }
}
#endif

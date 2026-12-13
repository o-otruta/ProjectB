using System.Collections.Generic;
using UnityEngine;

namespace ProjectB.Data
{
    /// <summary>
    /// Plan 22.7d: every kind of endless quest (<c>Resources/QuestCatalog.asset</c>, the quests in
    /// <c>Assets/_ScriptableObjects/Quests/</c>). <see cref="DefaultSpecs"/> is the brief's table: the asset builder
    /// writes it into the assets, the tests compare the assets with it, and scenes without the asset run on it.
    /// </summary>
    [CreateAssetMenu(fileName = "QuestCatalog", menuName = "ProjectB/Data/QuestCatalog")]
    public sealed class QuestCatalog : ScriptableObject
    {
        public const string RESOURCE_PATH = "QuestCatalog";

        public QuestDefinition[] quests = new QuestDefinition[0];

        private Dictionary<string, QuestDefinition> byId;

        public int Count => quests == null ? 0 : quests.Length;

        public QuestDefinition Get(int index) => quests[index];

        /// <summary>The quest with <paramref name="id"/>, or null. The lookup table is built on the first call.</summary>
        public QuestDefinition Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (byId == null) BuildLookup();
            return byId.TryGetValue(id, out QuestDefinition quest) ? quest : null;
        }

        /// <summary>Builds the id lookup now (the quest service calls it at boot, so a run never builds it).</summary>
        public void BuildLookup()
        {
            byId = new Dictionary<string, QuestDefinition>(Count);
            for (int i = 0; i < Count; i++)
            {
                QuestDefinition quest = quests[i];
                if (quest != null && !string.IsNullOrEmpty(quest.id)) byId[quest.id] = quest;
            }
        }

        private void OnValidate() => byId = null;

        /// <summary>
        /// The brief's quests (22.7d, table 3.5): start targets, +5 % per completion (author 13.12.2026: the player should
        /// finish quests every run). The two one-run quests stop growing where a strong run still gets (bot, 22.3e: Mid reaches level 25 and combo ×95–134, Full
        /// level 31–45 and combo ×117–166), so a quest on the board never becomes impossible.
        /// </summary>
        public static QuestSpec[] DefaultSpecs() => new[]
        {
            Spec("kill_enemies", QuestKind.KillEnemies, "Kill enemies", "skull", 300, starter: true),
            Spec("reactions", QuestKind.TriggerReactions, "Trigger reactions", "spark", 30),
            Spec("kill_elites", QuestKind.KillElites, "Kill elite enemies", "crown", 5),
            Spec("kill_mini_bosses", QuestKind.KillMiniBosses, "Defeat mini-bosses", "sword", 1),
            Spec("survive_minutes", QuestKind.SurviveMinutes, "Survive in runs", "clock", 10, starter: true,
                format: QuestProgressFormat.Minutes),
            Spec("collect_coins", QuestKind.CollectCoins, "Collect coins in runs", "coin", 300),
            Spec("hero_level", QuestKind.ReachHeroLevel, "Reach a hero level", "star", 10, max: 30, oneRun: true),
            Spec("combo", QuestKind.ReachCombo, "Reach a combo", "flame", 30, max: 150, oneRun: true,
                format: QuestProgressFormat.Combo),
            Spec("barrels", QuestKind.ExplodeBarrels, "Blow up barrels", "barrel", 5, starter: true),
        };

        private static QuestSpec Spec(string id, QuestKind kind, string title, string icon, int start, int step = 0,
            int max = 0, bool oneRun = false, bool starter = false, QuestProgressFormat format = QuestProgressFormat.Plain) => new QuestSpec
        {
            id = id,
            kind = kind,
            titleKey = "ui.quest." + id,
            titleFallback = title,
            iconName = icon,
            startTarget = start,
            growthPercent = 5f,
            growthStep = step,
            maxTarget = max,
            oneRun = oneRun,
            starter = starter,
            progressFormat = format
        };

        /// <summary>A catalog built from <see cref="DefaultSpecs"/> (no icons), for tests and scenes without the asset.</summary>
        public static QuestCatalog CreateRuntimeDefault()
        {
            var catalog = CreateInstance<QuestCatalog>();
            catalog.hideFlags = HideFlags.DontSave;
            QuestSpec[] specs = DefaultSpecs();
            catalog.quests = new QuestDefinition[specs.Length];
            for (int i = 0; i < specs.Length; i++)
            {
                QuestDefinition quest = CreateInstance<QuestDefinition>();
                quest.hideFlags = HideFlags.DontSave;
                quest.name = specs[i].id;
                quest.Apply(specs[i]);
                catalog.quests[i] = quest;
            }
            return catalog;
        }
    }
}

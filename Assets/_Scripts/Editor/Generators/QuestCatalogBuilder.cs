using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using ProjectB.Data;

namespace ProjectB.Editor
{
    /// <summary>
    /// Plan 22.7d: builds the endless quest assets from <see cref="QuestCatalog.DefaultSpecs"/> — one
    /// <see cref="QuestDefinition"/> per kind in <see cref="QUESTS_FOLDER"/> and the catalog in Resources.
    /// Icons are the UI kit's pixel icons (<c>Assets/_UI/Kit/Icons/icon_&lt;name&gt;.png</c>). Idempotent: a second run
    /// with unchanged specs leaves every asset untouched; balance tweaks made in the inspector are overwritten, so change
    /// the specs instead.
    /// </summary>
    public static class QuestCatalogBuilder
    {
        public const string QUESTS_FOLDER = "Assets/_ScriptableObjects/Quests";
        public const string CATALOG_ASSET = "Assets/Resources/QuestCatalog.asset";
        public const string ICONS_FOLDER = "Assets/_UI/Kit/Icons";

        [MenuItem("ProjectB/Meta/Rebuild Quests")]
        public static void RebuildMenu()
        {
            int changed = Rebuild();
            Debug.Log($"[QuestCatalogBuilder] {changed} quest asset(s) written.");
        }

        /// <summary>Creates or updates the quest assets and the catalog. Returns how many assets changed.</summary>
        public static int Rebuild()
        {
            if (!AssetDatabase.IsValidFolder(QUESTS_FOLDER))
            {
                AssetDatabase.CreateFolder(Path.GetDirectoryName(QUESTS_FOLDER).Replace('\\', '/'), Path.GetFileName(QUESTS_FOLDER));
            }

            int changed = 0;
            QuestSpec[] specs = QuestCatalog.DefaultSpecs();
            var quests = new List<QuestDefinition>(specs.Length);
            for (int i = 0; i < specs.Length; i++)
            {
                quests.Add(EnsureQuest(specs[i], ref changed));
            }

            var catalog = AssetDatabase.LoadAssetAtPath<QuestCatalog>(CATALOG_ASSET);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<QuestCatalog>();
                catalog.quests = quests.ToArray();
                AssetDatabase.CreateAsset(catalog, CATALOG_ASSET);
                changed++;
            }
            else if (!SameList(catalog.quests, quests))
            {
                catalog.quests = quests.ToArray();
                EditorUtility.SetDirty(catalog);
                changed++;
            }

            if (changed > 0) AssetDatabase.SaveAssets();
            return changed;
        }

        private static QuestDefinition EnsureQuest(QuestSpec spec, ref int changed)
        {
            string path = $"{QUESTS_FOLDER}/Quest_{spec.id}.asset";
            Sprite icon = AssetDatabase.LoadAssetAtPath<Sprite>($"{ICONS_FOLDER}/icon_{spec.iconName}.png");
            if (icon == null) Debug.LogWarning($"[QuestCatalogBuilder] Icon '{spec.iconName}' is missing for quest '{spec.id}'.");

            var quest = AssetDatabase.LoadAssetAtPath<QuestDefinition>(path);
            if (quest == null)
            {
                quest = ScriptableObject.CreateInstance<QuestDefinition>();
                quest.Apply(spec);
                quest.icon = icon;
                AssetDatabase.CreateAsset(quest, path);
                changed++;
                return quest;
            }

            string before = EditorJsonUtility.ToJson(quest);
            quest.Apply(spec);
            quest.icon = icon;
            if (EditorJsonUtility.ToJson(quest) != before)
            {
                EditorUtility.SetDirty(quest);
                changed++;
            }
            return quest;
        }

        private static bool SameList(QuestDefinition[] current, List<QuestDefinition> wanted)
        {
            if (current == null || current.Length != wanted.Count) return false;
            for (int i = 0; i < current.Length; i++)
            {
                if (current[i] != wanted[i]) return false;
            }
            return true;
        }
    }
}

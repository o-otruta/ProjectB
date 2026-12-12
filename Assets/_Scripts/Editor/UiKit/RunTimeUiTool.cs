using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using ProjectB.UI;
using static ProjectB.EditorScripts.UiKit.UiBuilder;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// Plan 22.1f: the run is timed, so the gameplay UI shows time instead of waves, in place in <c>Gameplay.unity</c>
    /// (idempotent): the bar to the boss under the run timer (<see cref="UiRedesignHudTool.BuildBossTrack"/>), the
    /// pause's wave chip becomes the boss chip ("06:12 TO BOSS"), the Game Over's time tile becomes the hero's level
    /// tile (the run time moves to the line under the title) and that line is named for what it shows.
    /// </summary>
    public static class RunTimeUiTool
    {
        public const string BOSS_CHIP_NAME = "BossChip";
        public const string LEVEL_CHIP_NAME = "LevelChip";
        public const string RUN_TIME_TEXT_NAME = "RunTimeText";

        [MenuItem("ProjectB/UI/Run Time UI (Boss Track, Pause, Game Over)")]
        public static void ApplyMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Scene scene = EditorSceneManager.OpenScene(UiRedesignHudTool.GAMEPLAY_SCENE, OpenSceneMode.Single);
            Apply(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[RunTimeUiTool] Run time UI applied.");
        }

        public static void Apply(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                // Find the HUD first: building the track destroys the old wave widgets, which a running walk would hit.
                Transform hud = null;
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "SafeAreaHUD")
                    {
                        hud = t;
                        break;
                    }
                }
                if (hud != null) UiRedesignHudTool.BuildBossTrack(UiRedesignHudTool.FindTimerHud(hud));
                foreach (PauseMenuUI pause in root.GetComponentsInChildren<PauseMenuUI>(true)) ApplyPause(pause);
                foreach (GameOverUI gameOver in root.GetComponentsInChildren<GameOverUI>(true)) ApplyGameOver(gameOver);
            }
            EditorSceneManager.MarkSceneDirty(scene);
        }

        private static void ApplyPause(PauseMenuUI pause)
        {
            Transform chip = FindChip(pause.transform, BOSS_CHIP_NAME, "WaveChip");
            if (chip == null)
            {
                Debug.LogWarning("[RunTimeUiTool] Pause summary chip not found.");
                return;
            }
            chip.name = BOSS_CHIP_NAME;
            // The kills chip next to it is a white skull too: the boss's skull is red, like the boss node on the HUD bar.
            Image icon = SetIcon(chip, Theme.iconSkull);
            if (icon != null)
            {
                icon.color = Theme.danger;
                EditorUtility.SetDirty(icon);
            }
            LocalizedText caption = SetCaptionKey(chip, "ui.pause.boss_in_caption");
            Set(pause, "bossValueText", chip.Find("Value")?.GetComponent<TMP_Text>());
            Set(pause, "bossCaption", caption);
            Set(pause, "bossChip", chip.gameObject);
            EditorUtility.SetDirty(pause);
        }

        private static void ApplyGameOver(GameOverUI gameOver)
        {
            Transform chip = FindChip(gameOver.transform, LEVEL_CHIP_NAME, "TimeChip");
            if (chip == null)
            {
                Debug.LogWarning("[RunTimeUiTool] Game Over time tile not found.");
            }
            else
            {
                chip.name = LEVEL_CHIP_NAME;
                Image icon = SetIcon(chip, Theme.iconStar);
                LocalizedText caption = SetCaptionKey(chip, "ui.gameover.level_caption");
                Set(gameOver, "levelValueText", chip.Find("Value")?.GetComponent<TMP_Text>());
                Set(gameOver, "levelChipIcon", icon);
                Set(gameOver, "levelChipCaption", caption);
            }

            Transform line = FindChip(gameOver.transform, RUN_TIME_TEXT_NAME, "WaveText");
            if (line != null)
            {
                line.name = RUN_TIME_TEXT_NAME;
                EditorUtility.SetDirty(line.gameObject);
            }
            EditorUtility.SetDirty(gameOver);
        }

        private static Transform FindChip(Transform root, string name, string legacyName)
        {
            Transform legacy = null;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t;
                if (legacy == null && t.name == legacyName) legacy = t;
            }
            return legacy;
        }

        private static Image SetIcon(Transform chip, Sprite sprite)
        {
            Image icon = chip.Find("Icon")?.GetComponent<Image>();
            if (icon == null || sprite == null) return icon;
            icon.sprite = sprite;
            icon.preserveAspect = true;
            EditorUtility.SetDirty(icon);
            return icon;
        }

        private static LocalizedText SetCaptionKey(Transform chip, string key)
        {
            Transform caption = chip.Find("Caption");
            if (caption == null) return null;
            LocalizedText localized = GetOrAdd<LocalizedText>(caption.gameObject);
            var so = new SerializedObject(localized);
            so.FindProperty("key").stringValue = key;
            so.ApplyModifiedPropertiesWithoutUndo();
            if (caption.TryGetComponent(out TMP_Text text))
            {
                text.text = ProjectB.Core.Loc.Get(key, text.text);
                EditorUtility.SetDirty(text);
            }
            EditorUtility.SetDirty(localized);
            return localized;
        }
    }
}

using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using ProjectB.UI;

namespace ProjectB.EditorScripts.UiKit
{
    /// <summary>
    /// What the Game Over RESTART has beyond the gradient look every button gets (<see cref="GradientButtonSkin"/>,
    /// added by <see cref="ThemedButton.ApplyTheme"/>): the smooth arrow (<see cref="RestartIconSpec"/>) and a label a
    /// little larger than the other buttons' (author's mockup 16.12.2026). In place and idempotent; run after
    /// <c>UiKitGenerator.GenerateFramesOnly</c> and <c>UiThemeApplier.EnsureThemeAsset</c>.
    /// </summary>
    public static class GradientButtonTool
    {
        /// <summary>RESTART label size, reference units: a little larger than the toy buttons' 34 (author 16.12.2026).</summary>
        public const float RESTART_LABEL_SIZE = 40f;

        [MenuItem("ProjectB/UI/Game Over Restart Button")]
        public static void ApplyMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Scene scene = EditorSceneManager.OpenScene(UiRedesignHudTool.GAMEPLAY_SCENE, OpenSceneMode.Single);
            Apply(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[GradientButtonTool] Game Over RESTART styled.");
        }

        public static void Apply(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (GameOverUI gameOver in root.GetComponentsInChildren<GameOverUI>(true))
                {
                    Transform button = FindDescendant(gameOver.transform, "RestartButton");
                    if (button == null || !button.TryGetComponent(out ThemedButton themed))
                    {
                        Debug.LogWarning("[GradientButtonTool] RestartButton not found.");
                        continue;
                    }
                    StyleRestart(themed);
                }
            }
            EditorSceneManager.MarkSceneDirty(scene);
        }

        /// <summary>RESTART by the mockup: the smooth clockwise arrow and a slightly larger label.</summary>
        public static void StyleRestart(ThemedButton button)
        {
            if (button.Icon != null)
            {
                button.Icon.sprite = UiTheme.Current.restartIconSprite;
                button.Icon.preserveAspect = true;
                button.Icon.material = null;
                EditorUtility.SetDirty(button.Icon);
            }
            if (button.Label is TMP_Text label)
            {
                // The label's ThemedText owns its size (it re-applies it on every theme pass).
                if (label.TryGetComponent(out ThemedText themedLabel))
                {
                    themedLabel.SetFontSize(RESTART_LABEL_SIZE);
                    EditorUtility.SetDirty(themedLabel);
                }
                else
                {
                    label.enableAutoSizing = true;
                    label.fontSizeMax = RESTART_LABEL_SIZE;
                }
                EditorUtility.SetDirty(label);
            }
            button.ApplyTheme(UiTheme.Current);
            EditorUtility.SetDirty(button);
        }

        private static Transform FindDescendant(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t;
            }
            return null;
        }
    }
}

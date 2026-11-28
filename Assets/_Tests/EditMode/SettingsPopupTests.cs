using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ProjectB.UI;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Settings popup in both scenes: the dim backdrop closes the popup, so the window and the volume sliders must
    /// catch raycasts themselves — otherwise a click on the window body or a slider falls through to the dim.
    /// </summary>
    public class SettingsPopupTests
    {
        private static readonly string[] ScenePaths =
        {
            "Assets/_Scenes/MainMenu.unity",
            "Assets/_Scenes/Gameplay.unity",
        };

        [Test]
        public void SettingsWindowAndSliders_BlockRaycasts_SoOnlyClicksOutsideTheWindowClose()
        {
            foreach (string path in ScenePaths)
            {
                Scene loaded = SceneManager.GetSceneByPath(path);
                bool openedHere = !loaded.isLoaded;
                Scene scene = openedHere ? EditorSceneManager.OpenScene(path, OpenSceneMode.Additive) : loaded;
                try
                {
                    int found = 0;
                    foreach (GameObject root in scene.GetRootGameObjects())
                    {
                        foreach (SettingsPopupUI settings in root.GetComponentsInChildren<SettingsPopupUI>(true))
                        {
                            found++;
                            Transform window = settings.transform.Find("PopupPanel/Window");
                            Assert.IsNotNull(window, $"{path}: Settings window");
                            var windowGraphic = window.GetComponent<Graphic>();
                            Assert.IsNotNull(windowGraphic, $"{path}: Settings window graphic");
                            Assert.IsTrue(windowGraphic.raycastTarget, $"{path}: clicks on the window must not reach the dim backdrop");

                            Slider[] sliders = window.GetComponentsInChildren<Slider>(true);
                            Assert.AreEqual(2, sliders.Length, $"{path}: music + sfx sliders");
                            foreach (Slider slider in sliders)
                            {
                                Assert.IsTrue(slider.interactable, $"{path}: {slider.transform.parent.name} slider interactable");
                                Assert.IsTrue(HasRaycastTarget(slider, "Background"), $"{path}: {slider.transform.parent.name} track catches clicks");
                                Assert.IsTrue(HasRaycastTarget(slider, "Handle"), $"{path}: {slider.transform.parent.name} handle catches drags");
                            }
                        }
                    }
                    Assert.Greater(found, 0, $"{path}: SettingsPopupUI missing");
                }
                finally
                {
                    if (openedHere) EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        private static bool HasRaycastTarget(Slider slider, string childName)
        {
            foreach (Graphic graphic in slider.GetComponentsInChildren<Graphic>(true))
            {
                if (graphic.name == childName && graphic.raycastTarget) return true;
            }
            return false;
        }
    }
}

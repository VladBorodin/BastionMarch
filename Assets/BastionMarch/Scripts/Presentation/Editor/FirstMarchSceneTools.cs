using UnityEditor;
using UnityEditor.SceneManagement;

namespace BastionMarch.Presentation.EditorTools
{
    internal static class FirstMarchSceneTools
    {
        [MenuItem("BastionMarch/Design/Open First March")]
        private static void Open()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode &&
                EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene("Assets/BastionMarch/Scenes/BastionMarchDemo.unity", OpenSceneMode.Single);
        }
    }
}

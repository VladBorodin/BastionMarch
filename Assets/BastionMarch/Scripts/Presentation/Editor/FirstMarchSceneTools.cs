using UnityEditor;
using UnityEditor.SceneManagement;

namespace BastionMarch.Presentation.EditorTools
{
    internal static class FirstMarchSceneTools
    {
        [MenuItem("BastionMarch/Design/Open First March")]
        private static void Open() => Load("BastionMarchDemo");

        [MenuItem("BastionMarch/Design/Open Convoy")]
        private static void OpenConvoy() => Load("BastionConvoy");

        private static void Load(string scene)
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode &&
                EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene($"Assets/BastionMarch/Scenes/{scene}.unity", OpenSceneMode.Single);
        }
    }
}

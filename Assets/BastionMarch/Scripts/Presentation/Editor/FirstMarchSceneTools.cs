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

        [MenuItem("BastionMarch/Design/Open Duel")]
        private static void OpenDuel() => Load("BastionDuel");

        [MenuItem("BastionMarch/Design/Open Artillery Range")]
        private static void OpenArtillery() => Load("BastionArtillery");

        [MenuItem("BastionMarch/Design/Open Maneuver Range")]
        private static void OpenManeuver() => Load("BastionManeuver");

        [MenuItem("BastionMarch/Design/Open Operation")]
        private static void OpenOperation() => Load("BastionOperation");

        private static void Load(string scene)
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode &&
                EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene($"Assets/BastionMarch/Scenes/{scene}.unity", OpenSceneMode.Single);
        }
    }
}

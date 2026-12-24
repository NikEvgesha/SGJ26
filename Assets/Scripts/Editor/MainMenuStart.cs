using UnityEditor;
using UnityEditor.SceneManagement;

namespace LittlePlanet.Editor
{
    // Match the player entry scene without replacing the scene being edited.
    internal sealed class MainMenuStart : AssetPostprocessor
    {
        private const string Path="Assets/Scenes/MainMenu.unity";

        private static void OnPostprocessAllAssets(string[] imported,string[] deleted,
            string[] moved,string[] movedFrom,bool didDomainReload)
        {
            if (!didDomainReload && !System.Array.Exists(imported,asset=>asset==Path)) return;
            EditorSceneManager.playModeStartScene=AssetDatabase.LoadAssetAtPath<SceneAsset>(Path);
        }
    }
}

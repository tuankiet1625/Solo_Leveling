// Editor only. Creates the presentation shader-keeper materials (Assets/Resources/PresentationShaderKeepers) the first
// time the project is opened with the presentation layer, so player builds include the runtime shaders even when the
// arena scene has not been rebuilt.

using UnityEditor;

namespace MicroArena.Gameplay.Editor
{
    /// <summary>Runs <see cref="ArenaSceneBuilder.EnsureShaderKeepers"/> once after scripts load, when the keepers are missing.</summary>
    [InitializeOnLoad]
    public static class PresentationKeepersAutoCreate
    {
        private const string KeeperFolder = "Assets/Resources/PresentationShaderKeepers";

        static PresentationKeepersAutoCreate()
        {
            EditorApplication.delayCall += CreateIfMissing;
        }

        private static void CreateIfMissing()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || AssetDatabase.IsValidFolder(KeeperFolder))
            {
                return;
            }
            ArenaSceneBuilder.EnsureShaderKeepers();
            AssetDatabase.SaveAssets();
        }
    }
}

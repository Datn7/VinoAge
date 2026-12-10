using UnityEditor;

namespace VinoAge.EditorTools
{
    /// <summary>Removes the editor-only 3D world preview before entering Play mode.</summary>
    [InitializeOnLoad]
    static class WorldPreviewCleaner
    {
        static WorldPreviewCleaner()
        {
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.ExitingEditMode) WorldTools.ClearScenePreview(true);
            };
        }
    }
}

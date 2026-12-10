using System.IO;
using UnityEditor;

namespace VinoAge.EditorTools
{
    /// <summary>Builds the Login scene once, automatically, if it doesn't exist yet.</summary>
    [InitializeOnLoad]
    static class FirstRunSetup
    {
        const string Flag = "VinoAge.FirstRunSetup.Done";

        static FirstRunSetup()
        {
            if (EditorPrefs.GetBool(Flag, false) || File.Exists("Assets/VinoAge/Scenes/Login.unity"))
                return;

            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                    return;
                EditorPrefs.SetBool(Flag, true);
                LoginSceneBuilder.Build();
            };
        }
    }
}

using UnityEngine;

namespace VinoAge.Online
{
    /// <summary>
    /// Where the backend lives and how to sign in. One asset at Resources/VinoAgeOnline
    /// (VinoAge > Online > Settings creates it). The game server overrides these with
    /// command-line arguments, see <see cref="RealmServer"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "VinoAge/Online Config")]
    public class OnlineConfig : ScriptableObject
    {
        [Tooltip("VinoAge backend, e.g. https://api.vinoage.example. Quest builds cannot reach 'localhost' on your PC: use the PC's LAN IP while testing.")]
        public string backendUrl = "http://127.0.0.1:5080";

        [Tooltip("Meta Quest app id from the Meta Developer Dashboard (API page). Empty = use the Platform SDK settings asset.")]
        public string metaAppId = "";

        [Tooltip("Editor and desktop builds sign in with a dev identity instead of Meta. The backend must have AllowDevLogin on.")]
        public bool devLoginOutsideQuest = true;

        [Tooltip("Editor Play mode also runs the game server (host), so you can test without a server build.")]
        public bool editorHostsRealm = true;

        [Tooltip("Dev only: key for the backend's /internal API when the editor hosts the realm.")]
        public string devServerKey = "dev-only-server-key-0123";

        [Tooltip("Scene loaded after entering the realm.")]
        public string worldScene = "World_Kakheti";

        [Tooltip("How often the client reports its save state to the realm (seconds).")]
        public float saveInterval = 15f;

        static OnlineConfig cached;

        public static OnlineConfig Get()
        {
            if (cached == null) cached = Resources.Load<OnlineConfig>("VinoAgeOnline");
            if (cached == null) cached = CreateInstance<OnlineConfig>();
            return cached;
        }

        public static bool IsQuestDevice => Application.platform == RuntimePlatform.Android;
    }
}

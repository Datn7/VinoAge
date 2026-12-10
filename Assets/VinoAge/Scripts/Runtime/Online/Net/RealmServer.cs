using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Object;
using FishNet.Transporting;
using UnityEngine;

namespace VinoAge.Online.Net
{
    /// <summary>
    /// The game server's side of the realm: one session per signed-in player, spawns their
    /// avatar, stores their character on the backend. Lives on the NetworkManager.
    ///
    /// Dedicated server (Linux build of the Realm scene):
    ///   VinoAge.x86_64 -batchmode -nographics -port 7770 -backend https://api... -serverKey ...
    /// The server key can also come from the VINO_SERVER_KEY environment variable.
    /// </summary>
    [RequireComponent(typeof(NetworkManager))]
    public class RealmServer : MonoBehaviour
    {
        public class Session
        {
            public NetworkConnection conn;
            public string accountId, characterId, name;
            public int profession, level;
            public long xp;
            public string stateJson;
            public bool dirty;
            public float lastFlush;
            public NetworkAvatar avatar;
        }

        public static RealmServer Instance { get; private set; }

        [SerializeField] NetworkObject avatarPrefab;
        [Tooltip("Store dirty characters on the backend at most this often (seconds).")]
        [SerializeField] float flushInterval = 20f;

        public string BackendUrl { get; private set; }
        public string ServerKey { get; private set; }
        public ushort Port { get; private set; } = 7770;
        public IReadOnlyCollection<Session> Sessions => sessions.Values;

        NetworkManager nm;
        readonly Dictionary<NetworkConnection, Session> sessions = new();

        void Awake()
        {
            if (Instance != null && Instance != this) return;
            Instance = this;
            nm = GetComponent<NetworkManager>();

            var cfg = OnlineConfig.Get();
            BackendUrl = Arg("-backend") ?? cfg.backendUrl;
            ServerKey = Arg("-serverKey") ?? Environment.GetEnvironmentVariable("VINO_SERVER_KEY") ?? cfg.devServerKey;
            if (ushort.TryParse(Arg("-port"), out var p)) Port = p;
        }

        void Start()
        {
            nm.ServerManager.OnRemoteConnectionState += OnRemoteState;
            nm.ServerManager.RegisterBroadcast<EnterWorld>(OnEnterWorld);
            nm.ServerManager.RegisterBroadcast<SaveReport>(OnSaveReport);

            if (IsDedicated)
            {
                Application.targetFrameRate = 30;
                Debug.Log($"[Realm] Dedicated server on port {Port}, backend {BackendUrl}");
                StartRealm();
            }
        }

        public static bool IsDedicated =>
            Application.isBatchMode || Environment.GetCommandLineArgs().Contains("-realm");

        public bool IsRunning => nm.ServerManager.Started;

        public void StartRealm()
        {
            if (nm.ServerManager.Started) return;
            nm.TransportManager.Transport.SetPort(Port);
            nm.ServerManager.StartConnection();
        }

        // ------------------------------------------------------------------ sessions
        public void BeginSession(NetworkConnection conn, JoinResult join)
        {
            // One login per account: an older connection of the same account is kicked.
            foreach (var old in sessions.Values.Where(s => s.accountId == join.accountId).ToList())
            {
                nm.ServerManager.Broadcast(old.conn, new Kicked { Reason = "Signed in from another device" });
                old.conn.Disconnect(false);
            }

            sessions[conn] = new Session
            {
                conn = conn, accountId = join.accountId, characterId = join.id, name = join.name,
                profession = join.profession, level = join.level, xp = join.xp, stateJson = join.stateJson,
                lastFlush = Time.unscaledTime,
            };
            Debug.Log($"[Realm] {join.name} (Lv {join.level}) joined. Online: {sessions.Count}");
        }

        void OnEnterWorld(NetworkConnection conn, EnterWorld msg, Channel channel)
        {
            if (!sessions.TryGetValue(conn, out var s) || s.avatar != null) return;
            var nob = Instantiate(avatarPrefab);
            s.avatar = nob.GetComponent<NetworkAvatar>();
            s.avatar.ServerInit(s.name, s.level, s.profession);
            nm.ServerManager.Spawn(nob, conn);
        }

        void OnSaveReport(NetworkConnection conn, SaveReport r, Channel channel)
        {
            if (!sessions.TryGetValue(conn, out var s)) return;
            // Sanity checks while the client still runs the rules. Anything odd is logged and dropped.
            if (r.Level < s.level - 1 || r.Level > s.level + 5 || r.Level > 95 || r.Xp < 0 ||
                string.IsNullOrEmpty(r.StateJson) || r.StateJson.Length > 256 * 1024)
            {
                Debug.LogWarning($"[Realm] Rejected save from {s.name}: level {s.level} -> {r.Level}, {r.StateJson?.Length} bytes");
                return;
            }
            s.level = r.Level;
            s.xp = r.Xp;
            s.stateJson = r.StateJson;
            s.dirty = true;
            if (s.avatar != null) s.avatar.ServerSetLevel(s.level);
        }

        void OnRemoteState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState != RemoteConnectionState.Stopped) return;
            if (!sessions.TryGetValue(conn, out var s)) return;
            sessions.Remove(conn);
            Debug.Log($"[Realm] {s.name} left. Online: {sessions.Count}");
            if (s.dirty) _ = Flush(s);
        }

        void Update()
        {
            if (!IsRunning) return;
            foreach (var s in sessions.Values)
                if (s.dirty && Time.unscaledTime - s.lastFlush > flushInterval)
                    _ = Flush(s);
        }

        async System.Threading.Tasks.Task Flush(Session s)
        {
            s.dirty = false;
            s.lastFlush = Time.unscaledTime;
            var r = await BackendClient.SaveCharacterAsync(BackendUrl, ServerKey, s.characterId, s.level, s.xp, s.stateJson);
            if (!r.success)
            {
                s.dirty = true; // try again next round
                Debug.LogWarning($"[Realm] Could not save {s.name}: {r.error}");
            }
        }

        void OnApplicationQuit()
        {
            // Best effort: requests started here usually still leave before the process ends.
            foreach (var s in sessions.Values.Where(x => x.dirty)) _ = Flush(s);
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}

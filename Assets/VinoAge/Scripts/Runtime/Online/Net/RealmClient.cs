using System;
using System.Threading.Tasks;
using FishNet.Managing;
using FishNet.Transporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using VinoAge.Auth;
using VinoAge.Gameplay;

namespace VinoAge.Online.Net
{
    /// <summary>
    /// The player's side of the realm: connects, joins with the selected character, loads the
    /// world, and reports save state. Lives on the NetworkManager (which survives scene loads).
    /// </summary>
    [RequireComponent(typeof(NetworkManager))]
    public class RealmClient : MonoBehaviour
    {
        public static RealmClient Instance { get; private set; }

        /// <summary>True once joined: the world runs against the realm.</summary>
        public static bool InRealm => Instance != null && Instance.joined;

        public static event Action<string> Disconnected;

        NetworkManager nm;
        TaskCompletionSource<JoinResponse> pendingJoin;
        bool joined, saveDirty, leaving;
        float lastSave;
        string kickReason;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            nm = GetComponent<NetworkManager>();
        }

        void Start()
        {
            VinoAuthenticator.JoinAnswered += r => pendingJoin?.TrySetResult(r);
            nm.ClientManager.RegisterBroadcast<Kicked>((k, _) => kickReason = k.Reason);
            nm.ClientManager.OnClientConnectionState += OnClientState;
            SaveStore.Dirty += () => saveDirty = true;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        /// <summary>Connect and join with GameSession's character. Returns null on success, else an error.</summary>
        public async Task<string> JoinAsync(string host, int port)
        {
            if (joined) return null;
            kickReason = null;

#if UNITY_EDITOR
            // Dev: the editor can host the realm itself, so no server build is needed to test.
            var server = RealmServer.Instance;
            if (OnlineConfig.Get().editorHostsRealm && server != null)
            {
                server.StartRealm();
                host = "127.0.0.1";
                port = server.Port;
            }
#endif
            pendingJoin = new TaskCompletionSource<JoinResponse>();
            var transport = nm.TransportManager.Transport;
            transport.SetClientAddress(host);
            transport.SetPort((ushort)port);
            if (!nm.ClientManager.StartConnection())
                return "Could not start the connection";

            var timeout = Task.Delay(TimeSpan.FromSeconds(20));
            var first = await Task.WhenAny(pendingJoin.Task, timeout);
            if (first == timeout)
            {
                nm.ClientManager.StopConnection();
                return "The realm did not answer. Please try again.";
            }

            var r = pendingJoin.Task.Result;
            pendingJoin = null;
            if (!r.Ok)
            {
                nm.ClientManager.StopConnection();
                return string.IsNullOrEmpty(r.Error) ? "The realm refused the connection" : r.Error;
            }

            joined = true;
            leaving = false;
            SaveStore.BeginOnline(r.StateJson);
            Debug.Log($"[VinoAge] Joined the realm as {r.Name}");
            SceneManager.LoadSceneAsync(OnlineConfig.Get().worldScene);
            return null;
        }

        /// <summary>Leave on purpose (back to character select / quit).</summary>
        public void Leave()
        {
            if (!joined) return;
            SendSave();
            leaving = true;
            nm.ClientManager.StopConnection();
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (joined && scene.name == OnlineConfig.Get().worldScene)
                nm.ClientManager.Broadcast(new EnterWorld());
        }

        void OnClientState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Stopped)
            {
                // Pending join: the server closed the connection before answering.
                pendingJoin?.TrySetResult(new JoinResponse { Ok = false, Error = kickReason ?? "Lost connection to the realm" });
                if (!joined) return;
                joined = false;
                SaveStore.EndOnline();
                var reason = leaving ? null : (kickReason ?? "Lost connection to the realm");
                Debug.Log("[VinoAge] Left the realm" + (reason != null ? ": " + reason : ""));
                if (reason != null)
                {
                    Disconnected?.Invoke(reason);
                    LoginReturnReason = reason;
                    SceneManager.LoadSceneAsync(0); // the Login scene is first in Build Settings
                }
            }
        }

        /// <summary>Shown on the login screen after an unexpected disconnect.</summary>
        public static string LoginReturnReason;

        void Update()
        {
            if (!joined) return;
            if (saveDirty && Time.unscaledTime - lastSave > OnlineConfig.Get().saveInterval) SendSave();
        }

        void SendSave()
        {
            if (!joined || !nm.ClientManager.Started) return;
            saveDirty = false;
            lastSave = Time.unscaledTime;
            var p = PlayerProgress.Instance;
            nm.ClientManager.Broadcast(new SaveReport
            {
                Level = p != null ? p.Level : 1,
                Xp = p != null ? p.Xp : 0,
                StateJson = SaveStore.Snapshot(),
            });
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) SendSave(); // Quest: headset removed / app backgrounded
        }

        void OnApplicationQuit() => Leave();
    }
}

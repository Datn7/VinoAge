using System;
using FishNet.Authenticating;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting;
using UnityEngine;
using VinoAge.Auth;

namespace VinoAge.Online.Net
{
    /// <summary>
    /// Lets a connection in only after the backend confirms its session token and that the
    /// chosen character belongs to that account. Lives on the NetworkManager.
    /// </summary>
    public class VinoAuthenticator : Authenticator
    {
        public override event Action<NetworkConnection, bool> OnAuthenticationResult;

        /// <summary>Client side: the server's answer to our join request.</summary>
        public static event Action<JoinResponse> JoinAnswered;

        public override void InitializeOnce(NetworkManager networkManager)
        {
            base.InitializeOnce(networkManager);
            networkManager.ClientManager.OnClientConnectionState += OnClientState;
            networkManager.ServerManager.RegisterBroadcast<JoinRequest>(OnJoinRequest, false);
            networkManager.ClientManager.RegisterBroadcast<JoinResponse>((r, _) => JoinAnswered?.Invoke(r));
        }

        // ------------------------------------------------------------------ client
        void OnClientState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState != LocalConnectionState.Started) return;
            NetworkManager.ClientManager.Broadcast(new JoinRequest
            {
                Token = GameSession.Token,
                CharacterId = GameSession.CharacterId,
                ProtocolVersion = NetProtocol.Version,
            });
        }

        // ------------------------------------------------------------------ server
        async void OnJoinRequest(NetworkConnection conn, JoinRequest req, Channel channel)
        {
            if (conn.IsAuthenticated) { conn.Disconnect(true); return; }

            if (req.ProtocolVersion != NetProtocol.Version)
            {
                Answer(conn, false, "Please update VinoAge to the latest version");
                return;
            }
            if (string.IsNullOrEmpty(req.Token) || string.IsNullOrEmpty(req.CharacterId))
            {
                Answer(conn, false, "Not signed in");
                return;
            }

            var server = RealmServer.Instance;
            JoinResult join;
            try
            {
                join = await BackendClient.JoinAsync(server.BackendUrl, server.ServerKey, req.Token, req.CharacterId);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                join = new JoinResult { success = false, error = "The realm could not reach the account service" };
            }

            if (!conn.IsActive) return; // left while we waited
            if (!join.success)
            {
                Answer(conn, false, join.error);
                return;
            }

            server.BeginSession(conn, join);
            NetworkManager.ServerManager.Broadcast(conn, new JoinResponse
            {
                Ok = true, Name = join.name, Profession = join.profession, StateJson = join.stateJson,
            }, false);
            OnAuthenticationResult?.Invoke(conn, true);
        }

        void Answer(NetworkConnection conn, bool ok, string error)
        {
            NetworkManager.ServerManager.Broadcast(conn, new JoinResponse { Ok = ok, Error = error }, false);
            // Invoke after the broadcast so the message leaves before the kick.
            OnAuthenticationResult?.Invoke(conn, ok);
        }
    }
}

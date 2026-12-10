using FishNet.Broadcast;

namespace VinoAge.Online.Net
{
    /// <summary>Client → server, right after connecting: who I am and which character I play.</summary>
    public struct JoinRequest : IBroadcast
    {
        public string Token;
        public string CharacterId;
        public int ProtocolVersion;
    }

    /// <summary>Server → client: the join result and the character's saved state.</summary>
    public struct JoinResponse : IBroadcast
    {
        public bool Ok;
        public string Error;
        public string Name;
        public int Profession;
        public string StateJson;
    }

    /// <summary>Client → server: the world scene is loaded, spawn my avatar.</summary>
    public struct EnterWorld : IBroadcast { }

    /// <summary>
    /// Client → server: current save state (transitional: the client still runs the rules;
    /// the server sanity-checks and stores it).
    /// </summary>
    public struct SaveReport : IBroadcast
    {
        public int Level;
        public long Xp;
        public string StateJson;
    }

    /// <summary>Server → client: you are being disconnected, and why.</summary>
    public struct Kicked : IBroadcast
    {
        public string Reason;
    }

    public static class NetProtocol
    {
        /// <summary>Bump when messages change, so old clients get a clear "please update" error.</summary>
        public const int Version = 1;
    }
}

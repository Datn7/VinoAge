using System;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace VinoAge.Online
{
    [Serializable] public class ApiResult { public bool success; public string error; }

    [Serializable]
    public class LoginResult : ApiResult { public string token, accountId, username; }

    [Serializable]
    public class CharacterSummary { public string id, name; public int profession, level; }

    [Serializable]
    public class CharacterList : ApiResult { public int max; public CharacterSummary[] characters; }

    [Serializable]
    public class CharacterCreated : ApiResult { public CharacterSummary character; }

    [Serializable]
    public class RealmInfo : ApiResult { public string host; public int port; }

    /// <summary>What the game server gets back when a player joins.</summary>
    [Serializable]
    public class JoinResult : ApiResult
    {
        public string id, accountId, name, stateJson;
        public int profession, level;
        public long xp;
    }

    /// <summary>Everything the save system stores, as one JSON column on the backend.</summary>
    [Serializable]
    public class CharacterState { public string progress = ""; public string inventory = ""; }

    /// <summary>HTTP calls to the VinoAge backend. Field names match the backend's JSON.</summary>
    public static class BackendClient
    {
        [Serializable] class MetaLoginBody { public string metaUserId, nonce, displayName; }
        [Serializable] class NewCharacterBody { public string name; public int profession; }
        [Serializable] class JoinBody { public string token, characterId; }
        [Serializable] class SaveBody { public int level; public long xp; public string stateJson; }

        static string Base => OnlineConfig.Get().backendUrl.TrimEnd('/');

        // ------------------------------------------------------------------ player calls
        public static Task<LoginResult> MetaLoginAsync(string metaUserId, string nonce, string displayName) =>
            Send<LoginResult>("POST", "/api/auth/meta",
                new MetaLoginBody { metaUserId = metaUserId, nonce = nonce, displayName = displayName });

        public static Task<CharacterList> CharactersAsync() => Send<CharacterList>("GET", "/api/characters", null, Session);

        public static Task<CharacterCreated> CreateCharacterAsync(string name, int profession) =>
            Send<CharacterCreated>("POST", "/api/characters", new NewCharacterBody { name = name, profession = profession }, Session);

        public static Task<ApiResult> DeleteCharacterAsync(string id) => Send<ApiResult>("DELETE", "/api/characters/" + id, null, Session);

        public static Task<RealmInfo> RealmAsync() => Send<RealmInfo>("GET", "/api/realm", null, Session);

        static Action<UnityWebRequest> Session => r => r.SetRequestHeader("Authorization", "Bearer " + VinoAge.Auth.GameSession.Token);

        // ------------------------------------------------------------------ game server calls
        public static Task<JoinResult> JoinAsync(string backend, string serverKey, string token, string characterId) =>
            Send<JoinResult>("POST", "/internal/join", new JoinBody { token = token, characterId = characterId },
                r => r.SetRequestHeader("X-Server-Key", serverKey), backend);

        public static Task<ApiResult> SaveCharacterAsync(string backend, string serverKey, string characterId, int level, long xp, string stateJson) =>
            Send<ApiResult>("PUT", "/internal/characters/" + characterId, new SaveBody { level = level, xp = xp, stateJson = stateJson },
                r => r.SetRequestHeader("X-Server-Key", serverKey), backend);

        // ------------------------------------------------------------------ plumbing
        static async Task<T> Send<T>(string method, string path, object body, Action<UnityWebRequest> headers = null,
            string baseUrl = null) where T : ApiResult, new()
        {
            using var req = new UnityWebRequest((baseUrl ?? Base).TrimEnd('/') + path, method)
            {
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = 15,
            };
            if (body != null)
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(body)));
                req.SetRequestHeader("Content-Type", "application/json");
            }
            headers?.Invoke(req);

            var done = new TaskCompletionSource<bool>();
            req.SendWebRequest().completed += _ => done.TrySetResult(true);
            await done.Task;

            if (req.result == UnityWebRequest.Result.ConnectionError)
                return new T { success = false, error = "Cannot reach the VinoAge servers" };
            if (req.responseCode == 401 && string.IsNullOrEmpty(req.downloadHandler.text))
                return new T { success = false, error = "Your session expired. Please sign in again." };

            T result = null;
            try { result = JsonUtility.FromJson<T>(req.downloadHandler.text); }
            catch (Exception) { /* not JSON */ }
            if (result == null) return new T { success = false, error = $"Server error ({req.responseCode})" };
            if (req.result != UnityWebRequest.Result.Success)
            {
                result.success = false;
                if (string.IsNullOrEmpty(result.error)) result.error = $"Server error ({req.responseCode})";
            }
            return result;
        }
    }
}

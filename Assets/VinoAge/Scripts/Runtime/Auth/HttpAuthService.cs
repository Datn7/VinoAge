using System;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace VinoAge.Auth
{
    /// <summary>
    /// Client for the VinoAge Login API (Phase 1 backend).
    /// Contract:
    ///   POST {base}/api/auth/login     { username, password }        -> AuthResult JSON
    ///   POST {base}/api/auth/register  { username, email, password } -> AuthResult JSON
    /// Errors return non-2xx with { "success": false, "error": "..." }.
    /// </summary>
    public class HttpAuthService : IAuthService
    {
        readonly string baseUrl;

        public HttpAuthService(string baseUrl) => this.baseUrl = baseUrl.TrimEnd('/');

        [Serializable] class LoginRequest { public string username, password; }
        [Serializable] class RegisterRequest { public string username, email, password; }

        public Task<AuthResult> LoginAsync(string username, string password) =>
            Post("/api/auth/login", new LoginRequest { username = username, password = password });

        public Task<AuthResult> RegisterAsync(string username, string email, string password) =>
            Post("/api/auth/register", new RegisterRequest { username = username, email = email, password = password });

        async Task<AuthResult> Post(string path, object body)
        {
            using var req = new UnityWebRequest(baseUrl + path, UnityWebRequest.kHttpVerbPOST)
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(body))),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = 15
            };
            req.SetRequestHeader("Content-Type", "application/json");

            var done = new TaskCompletionSource<bool>();
            req.SendWebRequest().completed += _ => done.TrySetResult(true);
            await done.Task;

            var text = req.downloadHandler.text;
            AuthResult result = null;
            if (!string.IsNullOrEmpty(text))
            {
                try { result = JsonUtility.FromJson<AuthResult>(text); }
                catch (Exception) { /* not JSON */ }
            }

            if (req.result == UnityWebRequest.Result.ConnectionError)
                return AuthResult.Fail("Cannot reach the login server");
            if (result == null)
                return AuthResult.Fail($"Server error ({req.responseCode})");
            if (req.result != UnityWebRequest.Result.Success && string.IsNullOrEmpty(result.error))
                result.error = $"Server error ({req.responseCode})";
            if (req.result != UnityWebRequest.Result.Success)
                result.success = false;
            return result;
        }
    }
}

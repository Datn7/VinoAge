using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace VinoAge.Auth
{
    public enum AuthServiceMode
    {
        /// <summary>Offline accounts stored on the device (for development).</summary>
        Mock,
        /// <summary>Real backend (VinoAge Login API).</summary>
        Http
    }

    [Serializable]
    public class AuthResult
    {
        public bool success;
        public string error;
        public string token;
        public string accountId;
        public string username;

        public static AuthResult Fail(string message) => new AuthResult { success = false, error = message };
    }

    public interface IAuthService
    {
        Task<AuthResult> LoginAsync(string username, string password);
        Task<AuthResult> RegisterAsync(string username, string email, string password);
    }

    /// <summary>Who is logged in. Lives across scene loads.</summary>
    public static class GameSession
    {
        public static string Token { get; private set; }
        public static string AccountId { get; private set; }
        public static string Username { get; private set; }
        public static bool IsLoggedIn => !string.IsNullOrEmpty(Token);

        public static void Start(AuthResult r)
        {
            Token = r.token;
            AccountId = r.accountId;
            Username = r.username;
        }

        public static void Clear()
        {
            Token = AccountId = Username = null;
        }
    }

    /// <summary>Client-side validation. The server must repeat these checks.</summary>
    public static class AuthValidation
    {
        static readonly Regex UsernameRx = new Regex("^[A-Za-z0-9_]{4,16}$");
        static readonly Regex EmailRx = new Regex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$");

        public static string Username(string u) =>
            UsernameRx.IsMatch(u ?? "") ? null : "Username: 4-16 letters, digits or _";

        public static string Password(string p) =>
            (p ?? "").Length >= 6 ? null : "Password must be at least 6 characters";

        public static string Email(string e) =>
            EmailRx.IsMatch(e ?? "") ? null : "Enter a valid e-mail address";
    }
}

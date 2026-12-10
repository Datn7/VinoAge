using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace VinoAge.Backend;

public class VinoOptions
{
    /// <summary>Meta app id (Developer Dashboard > API).</summary>
    public string MetaAppId { get; set; } = "";
    /// <summary>Meta app secret. Keep it out of git: set VinoAge__MetaAppSecret on the server.</summary>
    public string MetaAppSecret { get; set; } = "";
    /// <summary>Signs session tokens. The game server needs the same value.</summary>
    public string JwtSecret { get; set; } = "";
    /// <summary>Key the game server sends on /internal calls.</summary>
    public string ServerKey { get; set; } = "";
    /// <summary>
    /// Accept the nonce "dev" without asking Meta, so the Unity editor can log in.
    /// Never enable on a public server.
    /// </summary>
    public bool AllowDevLogin { get; set; }
    /// <summary>Where clients connect to play (the FishNet game server).</summary>
    public string RealmHost { get; set; } = "127.0.0.1";
    public int RealmPort { get; set; } = 7770;
    public int MaxCharacters { get; set; } = 3;
    public int TokenHours { get; set; } = 12;
}

/// <summary>Checks a Meta Platform SDK user proof with Meta's servers.</summary>
public class MetaVerifier(HttpClient http, VinoOptions opt, ILogger<MetaVerifier> log)
{
    public async Task<bool> VerifyAsync(string metaUserId, string nonce)
    {
        if (opt.AllowDevLogin && nonce == "dev") return true;
        if (string.IsNullOrEmpty(opt.MetaAppId) || string.IsNullOrEmpty(opt.MetaAppSecret))
        {
            log.LogError("Meta login refused: MetaAppId/MetaAppSecret are not configured");
            return false;
        }
        var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["access_token"] = $"OC|{opt.MetaAppId}|{opt.MetaAppSecret}",
            ["nonce"] = nonce,
            ["user_id"] = metaUserId,
        });
        try
        {
            var res = await http.PostAsync("https://graph.oculus.com/user_nonce_validate", form);
            var body = await res.Content.ReadFromJsonAsync<NonceResponse>();
            return res.IsSuccessStatusCode && body?.is_valid == true;
        }
        catch (Exception e)
        {
            log.LogWarning(e, "Meta nonce validation failed");
            return false;
        }
    }

    record NonceResponse(bool is_valid);
}

public class Tokens(VinoOptions opt)
{
    public const string AccountClaim = "acc";

    public SymmetricSecurityKey Key => new(Encoding.UTF8.GetBytes(opt.JwtSecret));

    public string Issue(Account a)
    {
        var token = new JwtSecurityToken(
            issuer: "vinoage", audience: "vinoage",
            claims: new[] { new Claim(AccountClaim, a.Id.ToString()), new Claim(ClaimTypes.Name, a.DisplayName) },
            expires: DateTime.UtcNow.AddHours(opt.TokenHours),
            signingCredentials: new SigningCredentials(Key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public TokenValidationParameters Parameters => new()
    {
        ValidIssuer = "vinoage", ValidAudience = "vinoage",
        IssuerSigningKey = Key, ClockSkew = TimeSpan.FromMinutes(2),
    };
}

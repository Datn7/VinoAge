using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using VinoAge.Backend;

// VinoAge backend: Meta login, accounts, characters, and the game server's save endpoints.
// Response field names are camelCase so Unity's JsonUtility can read them.

var builder = WebApplication.CreateBuilder(args);
var opt = builder.Configuration.GetSection("VinoAge").Get<VinoOptions>() ?? new VinoOptions();
if (opt.JwtSecret.Length < 32) throw new InvalidOperationException("VinoAge:JwtSecret must be at least 32 characters");
if (opt.ServerKey.Length < 16) throw new InvalidOperationException("VinoAge:ServerKey must be at least 16 characters");

builder.Services.AddSingleton(opt);
builder.Services.AddSingleton<Tokens>();
builder.Services.AddHttpClient<MetaVerifier>();

var pg = builder.Configuration.GetConnectionString("Postgres");
builder.Services.AddDbContext<VinoDb>(o =>
{
    if (!string.IsNullOrEmpty(pg)) o.UseNpgsql(pg);
    else o.UseSqlite(builder.Configuration.GetConnectionString("Sqlite") ?? "Data Source=vinoage.db");
});

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o => o.TokenValidationParameters = new Tokens(opt).Parameters);
builder.Services.AddAuthorization();

var app = builder.Build();
using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<VinoDb>().Database.EnsureCreated();

app.UseAuthentication();
app.UseAuthorization();

var nameRx = new Regex("^[A-Za-z][A-Za-z0-9]{2,15}$");
static Guid AccountOf(ClaimsPrincipal u) => Guid.Parse(u.FindFirstValue(Tokens.AccountClaim)!);
static object Fail(string error) => new { success = false, error };
static object Summary(Character c) => new { id = c.Id, name = c.Name, profession = c.Profession, level = c.Level };

app.MapGet("/health", () => new { ok = true, time = DateTime.UtcNow });

// ---------- Login ----------
app.MapPost("/api/auth/meta", async (MetaLogin req, MetaVerifier meta, VinoDb db, Tokens tokens) =>
{
    if (string.IsNullOrWhiteSpace(req.metaUserId) || string.IsNullOrWhiteSpace(req.nonce))
        return Results.BadRequest(Fail("Missing Meta user proof"));
    if (!await meta.VerifyAsync(req.metaUserId, req.nonce))
        return Results.Json(Fail("Meta could not confirm your account"), statusCode: 401);

    var acc = await db.Accounts.FirstOrDefaultAsync(a => a.MetaUserId == req.metaUserId);
    if (acc == null)
    {
        acc = new Account { MetaUserId = req.metaUserId };
        db.Accounts.Add(acc);
    }
    if (acc.Banned) return Results.Json(Fail("This account is suspended"), statusCode: 403);
    acc.DisplayName = string.IsNullOrWhiteSpace(req.displayName) ? "Traveller" : req.displayName.Trim()[..Math.Min(32, req.displayName.Trim().Length)];
    acc.LastLoginUtc = DateTime.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(new { success = true, token = tokens.Issue(acc), accountId = acc.Id, username = acc.DisplayName });
});

// ---------- Player API (session token) ----------
var api = app.MapGroup("/api").RequireAuthorization();

api.MapGet("/realm", () => new { success = true, host = opt.RealmHost, port = opt.RealmPort });

api.MapGet("/characters", async (ClaimsPrincipal user, VinoDb db) =>
{
    var acc = AccountOf(user);
    var list = await db.Characters.Where(c => c.AccountId == acc).OrderBy(c => c.CreatedUtc).ToListAsync();
    return new { success = true, max = opt.MaxCharacters, characters = list.Select(Summary) };
});

api.MapPost("/characters", async (NewCharacter req, ClaimsPrincipal user, VinoDb db) =>
{
    var acc = AccountOf(user);
    var name = (req.name ?? "").Trim();
    if (!nameRx.IsMatch(name)) return Results.BadRequest(Fail("Name: 3-16 letters or digits, starting with a letter"));
    if (req.profession is < 0 or > 2) return Results.BadRequest(Fail("Unknown profession"));
    if (await db.Characters.CountAsync(c => c.AccountId == acc) >= opt.MaxCharacters)
        return Results.BadRequest(Fail($"You can have at most {opt.MaxCharacters} characters"));
    var key = name.ToLowerInvariant();
    if (await db.Characters.AnyAsync(c => c.NameKey == key)) return Results.Conflict(Fail("That name is taken"));

    var c = new Character { AccountId = acc, Name = name, NameKey = key, Profession = req.profession };
    db.Characters.Add(c);
    try { await db.SaveChangesAsync(); }
    catch (DbUpdateException) { return Results.Conflict(Fail("That name is taken")); }
    return Results.Ok(new { success = true, character = Summary(c) });
});

api.MapDelete("/characters/{id:guid}", async (Guid id, ClaimsPrincipal user, VinoDb db) =>
{
    var acc = AccountOf(user);
    var c = await db.Characters.FirstOrDefaultAsync(x => x.Id == id && x.AccountId == acc);
    if (c == null) return Results.NotFound(Fail("No such character"));
    db.Characters.Remove(c);
    await db.SaveChangesAsync();
    return Results.Ok(new { success = true });
});

// ---------- Game server API (server key) ----------
var inner = app.MapGroup("/internal").AddEndpointFilter(async (ctx, next) =>
{
    var key = ctx.HttpContext.Request.Headers["X-Server-Key"].ToString();
    return key == opt.ServerKey ? await next(ctx) : Results.Unauthorized();
});

// A player joins the realm: check their session token, and that the character is theirs.
inner.MapPost("/join", async (JoinRequest req, VinoDb db, Tokens tokens) =>
{
    Guid account;
    try
    {
        var principal = new JwtSecurityTokenHandler().ValidateToken(req.token, tokens.Parameters, out _);
        account = Guid.Parse(principal.FindFirstValue(Tokens.AccountClaim)!);
    }
    catch (Exception)
    {
        return Results.Json(Fail("Your session expired. Please sign in again."), statusCode: 401);
    }
    if (!Guid.TryParse(req.characterId, out var id)) return Results.BadRequest(Fail("Bad character id"));

    var acc = await db.Accounts.FindAsync(account);
    if (acc == null || acc.Banned) return Results.Json(Fail("This account cannot play"), statusCode: 403);
    var c = await db.Characters.FirstOrDefaultAsync(x => x.Id == id && x.AccountId == account);
    if (c == null) return Results.NotFound(Fail("Character not found on this account"));
    c.LastPlayedUtc = DateTime.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(new
    {
        success = true, id = c.Id, accountId = c.AccountId, name = c.Name,
        profession = c.Profession, level = c.Level, xp = c.Xp, stateJson = c.StateJson,
    });
});

inner.MapPut("/characters/{id:guid}", async (Guid id, CharacterSave req, VinoDb db) =>
{
    var c = await db.Characters.FindAsync(id);
    if (c == null) return Results.NotFound(Fail("No such character"));
    c.Level = Math.Clamp(req.level, 1, 95);
    c.Xp = Math.Max(0, req.xp);
    if (req.stateJson != null) c.StateJson = req.stateJson;
    c.LastPlayedUtc = DateTime.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(new { success = true });
});

app.Run();

record MetaLogin(string metaUserId, string nonce, string? displayName);
record NewCharacter(string? name, int profession);
record CharacterSave(int level, long xp, string? stateJson);
record JoinRequest(string token, string characterId);

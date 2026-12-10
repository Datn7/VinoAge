using Microsoft.EntityFrameworkCore;

namespace VinoAge.Backend;

/// <summary>One per Meta user (app-scoped Meta user id).</summary>
public class Account
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string MetaUserId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastLoginUtc { get; set; } = DateTime.UtcNow;
    public bool Banned { get; set; }
    public List<Character> Characters { get; set; } = new();
}

public class Character
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountId { get; set; }
    public Account? Account { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Lower-case copy of Name, unique: names are case-insensitive.</summary>
    public string NameKey { get; set; } = "";
    /// <summary>0 Vinewarden, 1 Qvevri Mystic, 2 Thornstalker (ProfessionId in the client).</summary>
    public int Profession { get; set; }
    public int Level { get; set; } = 1;
    public long Xp { get; set; }
    /// <summary>
    /// Everything else (bag, gear, warehouse, quests, skills, position) as JSON.
    /// Only the game server writes it: clients never send their own state.
    /// </summary>
    public string StateJson { get; set; } = "{}";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastPlayedUtc { get; set; } = DateTime.UtcNow;
}

public class VinoDb(DbContextOptions<VinoDb> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Character> Characters => Set<Character>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Account>().HasIndex(a => a.MetaUserId).IsUnique();
        b.Entity<Character>().HasIndex(c => c.NameKey).IsUnique();
        b.Entity<Character>().HasIndex(c => c.AccountId);
        b.Entity<Character>().Property(c => c.Name).HasMaxLength(16);
        b.Entity<Character>().Property(c => c.NameKey).HasMaxLength(16);
    }
}

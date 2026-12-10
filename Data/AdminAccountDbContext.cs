using Microsoft.EntityFrameworkCore;
using web_robotics.Models;

namespace web_robotics.Data;

public sealed class AdminAccount
{
    public const string Administrator = "Admin";
    public const string Editor = "Editor";
    public const string User = "User";
    public const string ContentRoles = Administrator + "," + Editor + "," + User;

    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string NormalizedUsername { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = Editor;
    public int? ManagingAdminId { get; set; }
    public string JobTitle { get; set; } = "";
    public string? GoogleSubject { get; set; }
    public int ContentPermissions { get; set; } = AdminAccess.All;
    public bool Enabled { get; set; } = true;

    public static string Normalize(string username) => username.Trim().ToUpperInvariant();
}

public sealed class AdminAccountDbContext(DbContextOptions<AdminAccountDbContext> options) : DbContext(options)
{
    public DbSet<AdminAccount> Accounts => Set<AdminAccount>();

    public DbSet<UserProfile> Profiles => Set<UserProfile>();

    public void EnsureAccountSchema()
    {
        Database.EnsureCreated();
        using var transaction = Database.BeginTransaction();
        if (Database.SqlQueryRaw<int>(
            """SELECT COUNT(*) AS "Value" FROM pragma_table_info('Accounts') WHERE name = 'ManagingAdminId'""")
            .AsEnumerable().Single() == 0)
        {
            Database.ExecuteSqlRaw("ALTER TABLE Accounts ADD COLUMN ManagingAdminId INTEGER NULL");
        }
        var hasPermissions = Database.SqlQueryRaw<int>(
            """SELECT COUNT(*) AS "Value" FROM pragma_table_info('Accounts') WHERE name = 'ContentPermissions'""")
            .AsEnumerable().Single() != 0;
        if (!hasPermissions)
        {
            // Accounts created before module permissions could manage every content type.
            Database.ExecuteSqlRaw("ALTER TABLE Accounts ADD COLUMN ContentPermissions INTEGER NOT NULL DEFAULT 4095");
        }
        var hasJobTitle = Database.SqlQueryRaw<int>(
            """SELECT COUNT(*) AS "Value" FROM pragma_table_info('Accounts') WHERE name = 'JobTitle'""")
            .AsEnumerable().Single() != 0;
        if (!hasJobTitle)
        {
            Database.ExecuteSqlRaw("ALTER TABLE Accounts ADD COLUMN JobTitle TEXT NOT NULL DEFAULT ''");
        }
        var hasGoogleSubject = Database.SqlQueryRaw<int>(
            """SELECT COUNT(*) AS "Value" FROM pragma_table_info('Accounts') WHERE name = 'GoogleSubject'""")
            .AsEnumerable().Single() != 0;
        if (!hasGoogleSubject)
            Database.ExecuteSqlRaw("ALTER TABLE Accounts ADD COLUMN GoogleSubject TEXT NULL");
        Database.ExecuteSqlRaw("CREATE UNIQUE INDEX IF NOT EXISTS IX_Accounts_GoogleSubject ON Accounts (GoogleSubject)");
        Database.ExecuteSqlRaw("""
            UPDATE Accounts
            SET Role = 'User', ContentPermissions = CASE (ContentPermissions >> 3) & 7
                WHEN 1 THEN 8 WHEN 3 THEN 40 WHEN 5 THEN 40 WHEN 7 THEN 40 ELSE 0 END
            WHERE GoogleSubject IS NOT NULL AND Role = 'Editor'
            """);
        Database.ExecuteSqlRaw("""
            CREATE TABLE IF NOT EXISTS Profiles (
                AccountId INTEGER PRIMARY KEY REFERENCES Accounts(Id) ON DELETE CASCADE,
                DisplayName TEXT, ContactEmail TEXT, Phone TEXT
            )
            """);
        // Older staff accounts predate manager tracking. The initial administrator owns those roots.
        Database.ExecuteSqlRaw("""
            UPDATE Accounts SET ManagingAdminId = 1
            WHERE Role = 'Admin' AND Id <> 1 AND ManagingAdminId IS NULL
              AND EXISTS (SELECT 1 FROM Accounts WHERE Id = 1 AND Role = 'Admin' AND ManagingAdminId IS NULL)
            """);
        transaction.Commit();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserProfile>().HasOne<AdminAccount>().WithOne().HasForeignKey<UserProfile>(p => p.AccountId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<AdminAccount>().HasIndex(account => account.NormalizedUsername).IsUnique();
        modelBuilder.Entity<AdminAccount>().HasIndex(account => account.GoogleSubject).IsUnique();
    }
}

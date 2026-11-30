using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using System.Text.Json;
using web_robotics.Models;

namespace web_robotics.Data;

public class MySqlRoboticsDbContext(DbContextOptions<MySqlRoboticsDbContext> options) : DbContext(options)
{
    public DbSet<LabMember> Members => Set<LabMember>();
    public DbSet<ProjectItem> Projects => Set<ProjectItem>();
    public DbSet<ResearchPublication> Publications => Set<ResearchPublication>();
    public DbSet<KnowledgeArticle> Articles => Set<KnowledgeArticle>();
    public DbSet<LabDocGuide> Documents => Set<LabDocGuide>();
    public DbSet<DatabaseSeedState> SeedHistory => Set<DatabaseSeedState>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProjectItem>().HasIndex(x => x.Slug).IsUnique();
        modelBuilder.Entity<KnowledgeArticle>().HasIndex(x => x.Slug).IsUnique();
        modelBuilder.Entity<ResearchPublication>().HasIndex(x => x.Year);
        modelBuilder.Entity<ProjectItem>().HasIndex(x => x.Category);
        modelBuilder.Entity<KnowledgeArticle>().HasIndex(x => x.Category);
        modelBuilder.Entity<LabDocGuide>().HasIndex(x => x.Category);

        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entity.GetProperties().Where(p => p.ClrType == typeof(string)))
                property.SetColumnType("longtext");
        }
        modelBuilder.Entity<Models.ProjectItem>().Property(x => x.Slug).HasColumnType("varchar(191)").HasMaxLength(191);
        modelBuilder.Entity<Models.KnowledgeArticle>().Property(x => x.Slug).HasColumnType("varchar(191)").HasMaxLength(191);
        modelBuilder.Entity<Models.ProjectItem>().Property(x => x.Category).HasColumnType("varchar(191)").HasMaxLength(191);
        modelBuilder.Entity<Models.KnowledgeArticle>().Property(x => x.Category).HasColumnType("varchar(191)").HasMaxLength(191);
        modelBuilder.Entity<Models.LabDocGuide>().Property(x => x.Category).HasColumnType("varchar(191)").HasMaxLength(191);
        ConfigureList(modelBuilder.Entity<Models.LabMember>().Property(x => x.Highlights));
        ConfigureList(modelBuilder.Entity<Models.ProjectItem>().Property(x => x.KeyFeatures));
        ConfigureList(modelBuilder.Entity<Models.KnowledgeArticle>().Property(x => x.Tags));
    }

    private static void ConfigureList(Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<List<string>> property)
    {
        property.HasConversion(
            value => JsonSerializer.Serialize(value, (JsonSerializerOptions?)null),
            value => JsonSerializer.Deserialize<List<string>>(value, (JsonSerializerOptions?)null) ?? new());
        property.HasColumnType("longtext");
        property.Metadata.SetValueComparer(new ValueComparer<List<string>>(
            (a, b) => a!.SequenceEqual(b!),
            value => value.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.GetHashCode())),
            value => value.ToList()));
    }
}

public class DatabaseSeedState
{
    public int Id { get; set; }
}

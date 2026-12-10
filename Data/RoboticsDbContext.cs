using Microsoft.EntityFrameworkCore;
using web_robotics.Models;

namespace web_robotics.Data;

public class RoboticsDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<LabMember> Members => Set<LabMember>();
    public DbSet<ProjectItem> Projects => Set<ProjectItem>();
    public DbSet<ProjectComment> ProjectComments => Set<ProjectComment>();
    public DbSet<ProjectDraft> ProjectDrafts => Set<ProjectDraft>();
    public DbSet<ResearchPublication> Publications => Set<ResearchPublication>();
    public DbSet<KnowledgeArticle> Articles => Set<KnowledgeArticle>();
    public DbSet<LabDocGuide> Documents => Set<LabDocGuide>();
    public DbSet<DatabaseSeedState> SeedHistory => Set<DatabaseSeedState>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProjectItem>().HasIndex(x => x.Slug).IsUnique();
        modelBuilder.Entity<ProjectDraft>().HasOne<ProjectItem>().WithOne()
            .HasForeignKey<ProjectDraft>(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ProjectDraft>().Property(x => x.Revision).IsConcurrencyToken();
        modelBuilder.Entity<ProjectComment>().HasOne<ProjectItem>().WithMany()
            .HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ProjectComment>().HasOne<ProjectComment>().WithMany()
            .HasForeignKey(x => x.ParentCommentId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<ProjectComment>().HasIndex(x => new { x.ProjectId, x.CreatedAtUtc });
        modelBuilder.Entity<ProjectComment>().HasIndex(x => x.ParentCommentId);
        modelBuilder.Entity<KnowledgeArticle>().HasIndex(x => x.Slug).IsUnique();
        modelBuilder.Entity<KnowledgeArticle>().HasQueryFilter(x => x.ReviewStatus == ArticleReviewStatus.Published);
        modelBuilder.Entity<KnowledgeArticle>().HasIndex(x => new { x.ReviewStatus, x.Id });
        modelBuilder.Entity<KnowledgeArticle>().HasIndex(x => new { x.SubmittedById, x.Id });
        modelBuilder.Entity<ResearchPublication>().HasIndex(x => x.Year);
        modelBuilder.Entity<ProjectItem>().HasIndex(x => x.Category);
        modelBuilder.Entity<KnowledgeArticle>().HasIndex(x => x.Category);
        modelBuilder.Entity<LabDocGuide>().HasIndex(x => x.Category);
    }
}

public class DatabaseSeedState
{
    public int Id { get; set; }
}

using Microsoft.EntityFrameworkCore;
using web_robotics.Services;

namespace web_robotics.Data;

public static class DatabaseInitializer
{
    public static void Initialize(MySqlRoboticsDbContext db)
    {
        if (db.Database.IsSqlite())
            db.Database.EnsureCreated();
        else
            db.Database.Migrate();
        using var transaction = db.Database.BeginTransaction();
        if (!db.SeedHistory.Any(x => x.Id == 1))
        {
            var samples = new RoboticsMockData();
            db.Members.AddRange(samples.GetMembers());
            db.Projects.AddRange(samples.GetProjects());
            db.Publications.AddRange(samples.GetPublications());
            db.Articles.AddRange(samples.GetKnowledgeArticles());
            db.Documents.AddRange(samples.GetLabDocs());
            db.SeedHistory.Add(new DatabaseSeedState { Id = 1 });
            db.SaveChanges();
        }
        transaction.Commit();
    }
}


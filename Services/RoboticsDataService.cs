using Microsoft.EntityFrameworkCore;
using web_robotics.Data;
using web_robotics.Models;

namespace web_robotics.Services;

public class RoboticsDataService(MySqlRoboticsDbContext db) : IRoboticsDataService
{
    public List<ProjectItem> GetProjects() => db.Projects.AsNoTracking().OrderBy(x => x.Id).ToList();
    public List<ResearchPublication> GetPublications() => db.Publications.AsNoTracking().OrderByDescending(x => x.Year).ThenBy(x => x.Id).ToList();
    public List<KnowledgeArticle> GetKnowledgeArticles() => db.Articles.AsNoTracking().OrderBy(x => x.Id).ToList();
    public List<LabDocGuide> GetLabDocs() => db.Documents.AsNoTracking().OrderBy(x => x.Id).ToList();

    public LabOverviewViewModel GetLabOverview() => new()
    {
        TotalProjects = db.Projects.Count(),
        CompletedProducts = db.Projects.Count(x => x.IsCompletedProduct),
        ActivePublications = db.Publications.Count(),
        FeaturedProjects = db.Projects.AsNoTracking().OrderBy(x => x.Id).Take(3).ToList(),
        RecentPublications = db.Publications.AsNoTracking().OrderByDescending(x => x.Year).ThenBy(x => x.Id).Take(3).ToList(),
        LatestArticles = db.Articles.AsNoTracking().AsEnumerable()
            .OrderByDescending(x => DateOnly.TryParseExact(x.PublishedDate, "dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : DateOnly.MinValue)
            .ThenByDescending(x => x.Id)
            .Take(3).ToList()
    };
}


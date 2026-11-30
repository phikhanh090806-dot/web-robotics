using web_robotics.Models;

namespace web_robotics.Services;

public interface IRoboticsDataService
{
    LabOverviewViewModel GetLabOverview();
    List<ProjectItem> GetProjects();
    List<ResearchPublication> GetPublications();
    List<KnowledgeArticle> GetKnowledgeArticles();
    List<LabDocGuide> GetLabDocs();
}

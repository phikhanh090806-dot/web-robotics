namespace web_robotics.Models;

public class AdminRow
{
    public int Id { get; init; }
    public string Title { get; init; } = "";
    public string Category { get; init; } = "";
    public string Detail { get; init; } = "";
    public string? Slug { get; init; }
    public int? Year { get; init; }
}

public class AdminIndexModel
{
    public const int PageSize = 10;
    public string Tab { get; init; } = "projects";
    public string Query { get; init; } = "";
    public string Category { get; init; } = "";
    public int Page { get; init; } = 1;
    public int Total { get; init; }
    public int Pages => Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize));
    public IReadOnlyList<AdminRow> Rows { get; init; } = [];
    public IReadOnlyList<string> Categories { get; init; } = [];
    public object? Editor { get; init; }
    public Guid DraftId { get; init; }
    public int DraftRevision { get; init; }
}

public record ProjectReviewRow(Guid Id, string Title, bool HasPublishedVersion, int Revision);
public record ProjectReviewList(IReadOnlyList<ProjectReviewRow> Rows, int Page, int Pages, int Count, string Query, string Category);

public record ArticleReviewRow(int Id, string Title, string Author, string Category, string Slug, ArticleReviewStatus Status);
public record ArticleReviewList(IReadOnlyList<ArticleReviewRow> Rows, int Page, int Pages, int Total);

public record AdminField(string Name, string Label, object? Value, string Kind = "text", string[]? Options = null, bool Required = false);

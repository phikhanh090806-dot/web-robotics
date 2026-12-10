using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace web_robotics.Services;

public static partial class MarkdownContentHelper
{
    [GeneratedRegex(@"^!\[(?<alt>.*)\]\((?<url>[^)\s]+)\)$")]
    private static partial Regex ImageLineRegex();

    public static string RenderWithImages(string? content, bool includeImageContent = false)
    {
        if (string.IsNullOrEmpty(content)) return string.Empty;

        var sb = new StringBuilder();
        var lines = content.Replace("\r\n", "\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].Trim();
            var match = ImageLineRegex().Match(trimmed);
            if (match.Success && IsSafeUrl(match.Groups["url"].Value))
            {
                var alt = WebUtility.HtmlEncode(match.Groups["alt"].Value);
                var url = WebUtility.HtmlEncode(match.Groups["url"].Value);
                sb.Append("<figure class=\"my-3 text-center\">");
                sb.Append($"<img src=\"{url}\" alt=\"{alt}\" class=\"img-fluid rounded-4 border border-secondary shadow-sm\" style=\"max-height:460px;object-fit:contain;\" />");
                if (!string.IsNullOrWhiteSpace(alt))
                {
                    sb.Append($"<figcaption class=\"fs-xs text-secondary mt-2\">{alt}</figcaption>");
                }
                sb.Append("</figure>");
                if (includeImageContent && i + 1 < lines.Length && lines[i + 1].StartsWith("> ", StringComparison.Ordinal))
                {
                    var paragraphs = new List<string>();
                    while (i + 1 < lines.Length && lines[i + 1].StartsWith("> ", StringComparison.Ordinal))
                        paragraphs.Add(lines[++i][2..]);
                    sb.Append("<p class=\"text-break\" style=\"white-space: pre-wrap\">");
                    sb.Append(WebUtility.HtmlEncode(string.Join("\n", paragraphs)));
                    sb.Append("</p>");
                }
            }
            else
            {
                sb.Append(WebUtility.HtmlEncode(lines[i]));
                if (i < lines.Length - 1) sb.Append("<br/>");
            }
        }
        return sb.ToString();
    }

    private static bool IsSafeUrl(string url) =>
        (url.StartsWith('/') && !url.StartsWith("//") && !url.Contains('\\')) ||
        (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https");
}

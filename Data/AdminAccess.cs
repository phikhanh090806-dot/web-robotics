using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc.Filters;

namespace web_robotics.Data;

public enum ContentAccess
{
    None = 0,
    Read = 1,
    Edit = 3,
    PublishArticles = 5,
    Manage = 7
}

public static class AdminAccess
{
    public const string Claim = "robolab:content-access";
    public const int All = 4095;
    public const string LoginProviderClaim = "robolab:login";

    public static ClaimsPrincipal CreatePrincipal(AdminAccount account) =>
        new(new ClaimsIdentity(new Claim[]
        {
            new(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new(ClaimTypes.Name, account.Username),
            new(ClaimTypes.Role, account.Role),
            new(Claim, account.ContentPermissions.ToString()),
            new(LoginProviderClaim, account.GoogleSubject == null ? "password" : "google")
        }, CookieAuthenticationDefaults.AuthenticationScheme));

    public static IReadOnlyList<(string Key, string Label)> Modules { get; } = Array.AsReadOnly(
        new[] { ("projects", "Dự án"), ("articles", "Bài viết"), ("publications", "Công bố"), ("documents", "Tài liệu") });

    public static bool Allows(this ClaimsPrincipal user, string module, ContentAccess required) =>
        user.IsInRole(AdminAccount.Administrator) ||
        (user.IsInRole(AdminAccount.Editor) && int.TryParse(user.FindFirstValue(Claim), out var permissions)
            && (Level(permissions, module) & required) == required)
        || (user.IsInRole(AdminAccount.User) && module == "articles"
            && int.TryParse(user.FindFirstValue(Claim), out var userPermissions)
            && (UserArticleLevel(userPermissions) & required) == required);

    public static ContentAccess UserArticleLevel(int permissions) => Level(permissions, "articles") switch
    {
        ContentAccess.Edit or ContentAccess.Manage or ContentAccess.PublishArticles => ContentAccess.PublishArticles,
        ContentAccess.Read => ContentAccess.Read,
        _ => ContentAccess.None
    };

    public static int UserPermissions(int permissions) => (int)UserArticleLevel(permissions) << 3;

    public static int ForRole(string role, int permissions) => role switch
    {
        AdminAccount.Administrator => All,
        AdminAccount.User => UserPermissions(permissions),
        _ => permissions
    };

    public static bool CanWriteArticle(this ClaimsPrincipal user) =>
        user.IsInRole(AdminAccount.User) || user.Allows("articles", ContentAccess.Edit)
        || user.Allows("articles", ContentAccess.PublishArticles);

    public static ContentAccess Level(int permissions, string module)
    {
        for (var index = 0; index < Modules.Count; index++)
        {
            if (Modules[index].Key == module)
                return (ContentAccess)((permissions >> (index * 3)) & 7);
        }
        return ContentAccess.None;
    }

    public static bool TryEncode(IReadOnlyDictionary<string, ContentAccess> levels, out int permissions)
    {
        permissions = 0;
        for (var index = 0; index < Modules.Count; index++)
        {
            if (!levels.TryGetValue(Modules[index].Key, out var level)
                || (level is not (ContentAccess.None or ContentAccess.Read or ContentAccess.Edit or ContentAccess.Manage)
                    && (Modules[index].Key != "articles" || level != ContentAccess.PublishArticles)))
                return false;
            permissions |= (int)level << (index * 3);
        }
        return true;
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class RequireContentAccessAttribute(string module, ContentAccess level) : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (!context.HttpContext.User.Allows(module, level))
            context.Result = new ForbidResult();
    }
}

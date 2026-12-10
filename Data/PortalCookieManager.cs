using Microsoft.AspNetCore.Authentication.Cookies;

namespace web_robotics.Data;

// Browsers share cookies across ports on the same host.
internal sealed class PortalCookieManager : ICookieManager
{
    private readonly ChunkingCookieManager cookies = new();

    private static string Name(string key) => key;

    public string? GetRequestCookie(HttpContext context, string key) =>
        cookies.GetRequestCookie(context, Name(key));

    public void AppendResponseCookie(HttpContext context, string key, string? value, CookieOptions options) =>
        cookies.AppendResponseCookie(context, Name(key), value, options);

    public void DeleteCookie(HttpContext context, string key, CookieOptions options) =>
        cookies.DeleteCookie(context, Name(key), options);
}

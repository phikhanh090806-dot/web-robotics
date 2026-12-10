using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using web_robotics.Data;
using web_robotics.Models;
using System.Net.Mail;
using System.Text.RegularExpressions;

namespace web_robotics.Controllers;

[Route("tai-khoan")]
public class AccountController(AdminAccountDbContext db, IPasswordHasher<AdminAccount> hasher, IConfiguration configuration) : Controller
{
    private static string? NormalizeContact(string? value)
    {
        var raw = value?.Trim();
        if (raw is not { Length: > 0 and <= 254 }) return null;
        if (MailAddress.TryCreate(raw, out var mail) && mail.Address == raw && mail.Host.Contains('.'))
            return raw;
        var phone = Regex.Replace(raw, @"[ ()-]", "");
        if (Regex.IsMatch(phone, "^0[1-9][0-9]{8}$")) phone = "+84" + phone[1..];
        return Regex.IsMatch(phone, @"^\+[1-9][0-9]{7,14}$") ? phone : null;
    }

    private string PublicHome => configuration["AdminPortal:PublicUrl"] ?? "http://localhost:5191";
    private string AdminPortalHome
    {
        get
        {
            if (Uri.TryCreate(configuration["AdminPortal:Url"], UriKind.Absolute, out var adminUri))
                return new Uri(adminUri, "/quan-tri-noi-bo").ToString();

            var publicUri = new Uri(PublicHome);
            return new UriBuilder(
                Uri.UriSchemeHttp,
                publicUri.Host,
                configuration.GetValue("AdminPortal:Port", 5192),
                "/quan-tri-noi-bo").Uri.ToString();
        }
    }

    [HttpGet("dang-nhap")]
    public IActionResult Login(string? returnUrl = null, bool googleError = false)
    {
        var adminPortal = HttpContext.Connection.LocalPort == configuration.GetValue("AdminPortal:Port", 5192);
        if (User.IsInRole(AdminAccount.Administrator) && !adminPortal)
            return Redirect(AdminPortalHome);

        if (User.Identity?.IsAuthenticated == true && Url.IsLocalUrl(returnUrl))
            return LocalRedirect(returnUrl);

        if (User.IsInRole(AdminAccount.User))
            return Redirect(PublicHome);

        if (User.Identity?.IsAuthenticated == true && (User.IsInRole(AdminAccount.Administrator) || User.IsInRole(AdminAccount.Editor)))
        {
            return RedirectToAction("Index", "Admin");
        }

        ViewBag.ReturnUrl = returnUrl;
        if (googleError) ViewBag.Error = "Không thể đăng nhập bằng Google. Vui lòng thử lại hoặc liên hệ Admin.";
        return View();
    }

    [HttpPost("dang-nhap-google")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GoogleLogin(string? returnUrl,
        [FromServices] IAuthenticationSchemeProvider schemes)
    {
        if (await schemes.GetSchemeAsync(GoogleDefaults.AuthenticationScheme) == null)
            return RedirectToAction(nameof(Login), new { googleError = true });

        return Challenge(new AuthenticationProperties
        {
            RedirectUri = Url.IsLocalUrl(returnUrl) ? returnUrl : PublicHome
        }, GoogleDefaults.AuthenticationScheme);
    }

    [HttpPost("dang-nhap")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string username, string password, string? returnUrl = null)
    {
        var normalizedUsername = AdminAccount.Normalize(username ?? "");
        var account = await db.Accounts.SingleOrDefaultAsync(
            candidate => candidate.NormalizedUsername == normalizedUsername, HttpContext.RequestAborted);
        var adminPortal = HttpContext.Connection.LocalPort == configuration.GetValue("AdminPortal:Port", 5192);
        if (account is { Enabled: true, GoogleSubject: null } &&
            (!adminPortal || account.Role == AdminAccount.Administrator) && password is { Length: <= 128 })
        {
            var result = hasher.VerifyHashedPassword(account, account.PasswordHash, password);
            if (result == PasswordVerificationResult.Failed)
                return LoginFailed(returnUrl);

            if (result == PasswordVerificationResult.SuccessRehashNeeded)
            {
                account.PasswordHash = hasher.HashPassword(account, password);
                await db.SaveChangesAsync(HttpContext.RequestAborted);
            }

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                AdminAccess.CreatePrincipal(account),
                new AuthenticationProperties { IsPersistent = true });

            if (account.Role == AdminAccount.Administrator)
            {
                if (!adminPortal)
                    return Redirect(AdminPortalHome);

                if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                    return LocalRedirect(returnUrl);

                return RedirectToAction("Index", "Admin");
            }

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            return account.Role == AdminAccount.User ? Redirect(PublicHome) : RedirectToAction("Index", "Admin");
        }

        return LoginFailed(returnUrl);
    }

    private IActionResult LoginFailed(string? returnUrl)
    {
        ViewBag.Error = "Tên đăng nhập hoặc mật khẩu chưa đúng.";
        ViewBag.ReturnUrl = returnUrl;
        return View(nameof(Login));
    }

    [HttpGet("dang-ky")]
    public IActionResult Register(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : Redirect(PublicHome);

        ViewBag.ReturnUrl = returnUrl;
        return View();
    }

    [HttpPost("dang-ky")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(string? username, string? contact, string? password, string? confirmPassword, string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true)
            return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : Redirect(PublicHome);

        username = username?.Trim();
        ViewBag.Username = username;
        ViewBag.Contact = contact;
        ViewBag.ReturnUrl = returnUrl;
        if (username is not { Length: >= 3 and <= 80 } ||
            !username.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
        {
            ViewBag.Error = "Tên đăng nhập phải có 3–80 ký tự, gồm chữ cái không dấu, số, dấu chấm, gạch dưới hoặc gạch ngang.";
            return View();
        }
        if (password is not { Length: >= 6 and <= 128 } || password != confirmPassword)
        {
            ViewBag.Error = "Mật khẩu phải có 6–128 ký tự và khớp với ô xác nhận.";
            return View();
        }

        contact = NormalizeContact(contact);
        if (contact == null)
        {
            ViewBag.Error = "Hãy nhập email hoặc số điện thoại hợp lệ.";
            return View();
        }
        var account = new AdminAccount
        {
            Username = username,
            NormalizedUsername = AdminAccount.Normalize(username),
            Role = AdminAccount.User,
            ContentPermissions = 0
        };
        account.PasswordHash = hasher.HashPassword(account, password);
        db.Accounts.Add(account);
        using var transaction = await db.Database.BeginTransactionAsync(HttpContext.RequestAborted);
        try
        {
            await db.SaveChangesAsync(HttpContext.RequestAborted);
            db.Profiles.Add(new UserProfile
            {
                AccountId = account.Id,
                ContactEmail = contact.Contains('@') ? contact : null,
                Phone = contact.Contains('@') ? null : contact
            });
            await db.SaveChangesAsync(HttpContext.RequestAborted);
            await transaction.CommitAsync(HttpContext.RequestAborted);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqliteException { SqliteExtendedErrorCode: 2067 })
        {
            ViewBag.Error = "Tên đăng nhập đã được sử dụng.";
            return View();
        }

        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, AdminAccess.CreatePrincipal(account));
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : Redirect(PublicHome);
    }

    [Authorize(Roles = AdminAccount.ContentRoles)]
    [HttpGet("chia-se-kien-thuc")]
    public IActionResult ShareKnowledge()
    {
        if (User.CanWriteArticle())
            return RedirectToAction("Index", "Admin", new { tab = "articles", edit = 0 });

        return User.IsInRole(AdminAccount.User)
            ? RedirectToAction(nameof(UserHome))
            : Forbid();
    }

    [Authorize(Roles = AdminAccount.ContentRoles)]
    [HttpGet("nguoi-dung")]
    public async Task<IActionResult> UserHome([FromServices] RoboticsDbContext content)
    {
        if (!User.IsInRole(AdminAccount.User))
        {
            if (User.IsInRole(AdminAccount.Administrator))
                return Redirect(AdminPortalHome);

            return RedirectToAction("Index", "Admin");
        }
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Forbid();

        var articles = await content.Articles.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.SubmittedById == userId).OrderByDescending(x => x.Id).Take(AdminIndexModel.PageSize)
            .Select(x => new ArticleReviewRow(x.Id, x.Title, x.Author, x.Category, x.Slug, x.ReviewStatus))
            .ToListAsync(HttpContext.RequestAborted);
        ViewBag.Profile = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.AccountId == userId, HttpContext.RequestAborted);
        return View(articles);
    }

    [Authorize(Roles = AdminAccount.User)]
    [HttpGet("ho-so/chinh-sua")]
    public async Task<IActionResult> EditProfile()
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return Forbid();
        return View(await db.Profiles.FindAsync(id) ?? new UserProfile());
    }

    [Authorize(Roles = AdminAccount.User)]
    [HttpPost("ho-so/chinh-sua")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditProfile([Bind("DisplayName,ContactEmail,Phone")] UserProfile input)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return Forbid();
        if (!ModelState.IsValid) return View(input);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Profiles (AccountId, DisplayName, ContactEmail, Phone)
            VALUES ({id}, {input.DisplayName?.Trim()}, {input.ContactEmail?.Trim()}, {input.Phone?.Trim()})
            ON CONFLICT(AccountId) DO UPDATE SET DisplayName = excluded.DisplayName,
                ContactEmail = excluded.ContactEmail, Phone = excluded.Phone
            """, HttpContext.RequestAborted);
        TempData["Success"] = "Đã lưu thông tin hồ sơ.";
        return RedirectToAction(nameof(UserHome));
    }

    [HttpPost("dang-xuat")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    [HttpGet("tu-choi")]
    public IActionResult AccessDenied()
    {
        return View();
    }

    [Authorize(Roles = AdminAccount.ContentRoles)]
    [HttpGet("doi-mat-khau")]
    public IActionResult ChangePassword()
    {
        if (User.HasClaim(AdminAccess.LoginProviderClaim, "google")) return Forbid();
        return View();
    }

    [Authorize(Roles = AdminAccount.ContentRoles)]
    [HttpPost("doi-mat-khau")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(string? currentPassword, string? newPassword, string? confirmPassword)
    {
        if (string.IsNullOrEmpty(currentPassword) || newPassword is not { Length: >= 6 and <= 128 })
        {
            ViewBag.Error = "Mật khẩu mới phải dài từ 6 đến 128 ký tự.";
            return View();
        }

        if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
        {
            ViewBag.Error = "Xác nhận mật khẩu mới chưa khớp.";
            ViewBag.ConfirmPasswordMismatch = true;
            return View();
        }

        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
        {
            return RedirectToAction(nameof(Login));
        }

        var cancellation = HttpContext.RequestAborted;
        var account = await db.Accounts.SingleOrDefaultAsync(x => x.Id == accountId, cancellation);
        if (account is not { Enabled: true, GoogleSubject: null })
        {
            return RedirectToAction(nameof(Login));
        }

        if (hasher.VerifyHashedPassword(account, account.PasswordHash, currentPassword) == PasswordVerificationResult.Failed)
        {
            ViewBag.Error = "Mật khẩu hiện tại chưa đúng.";
            return View();
        }

        account.PasswordHash = hasher.HashPassword(account, newPassword);
        await db.SaveChangesAsync(cancellation);
        ViewBag.Success = "Đã đổi mật khẩu thành công.";
        return View();
    }
}

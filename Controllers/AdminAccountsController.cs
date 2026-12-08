using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using web_robotics.Data;

namespace web_robotics.Controllers;

[Authorize(Roles = AdminAccount.Administrator)]
[Route("quan-tri-noi-bo/tai-khoan")]
public sealed class AdminAccountsController(AdminAccountDbContext db, IPasswordHasher<AdminAccount> hasher) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index() =>
        View(await db.Accounts.AsNoTracking().OrderBy(x => x.Username)
            .Select(x => new AccountRow(x.Id, x.Username, x.Role, x.JobTitle, x.Enabled, x.ContentPermissions, x.GoogleSubject != null))
            .ToListAsync(HttpContext.RequestAborted));

    [HttpPost("them")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string? username, string? password, string? role, string? jobTitle, Dictionary<string, ContentAccess> access)
    {
        username = username?.Trim();
        jobTitle = (jobTitle ?? "").Trim();
        if (jobTitle.Length > 100) jobTitle = jobTitle[..100];
        if (username is not { Length: > 0 and <= 80 } || password is not { Length: >= 6 and <= 128 } || !ValidRole(role))
            return Back("Hãy nhập tên đăng nhập tối đa 80 ký tự, mật khẩu 6–128 ký tự và chọn vai trò.");

        if (!ModelState.IsValid || !AdminAccess.TryEncode(access, out var permissions))
            return Back("Hãy chọn mức quyền hợp lệ cho từng nhóm nội dung.");

        var account = new AdminAccount
        {
            Username = username,
            NormalizedUsername = AdminAccount.Normalize(username),
            Role = role!,
            JobTitle = jobTitle,
            ContentPermissions = AdminAccess.ForRole(role!, permissions)
        };
        var cancellation = HttpContext.RequestAborted;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        if (await db.Accounts.AnyAsync(x => x.NormalizedUsername == account.NormalizedUsername, cancellation))
            return Back("Tên đăng nhập đã được sử dụng.");

        account.PasswordHash = hasher.HashPassword(account, password);
        db.Accounts.Add(account);
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return Back("Đã tạo tài khoản.", success: true);
    }

    [HttpPost("cap-nhat")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int id, string? role, string? jobTitle, bool enabled, Dictionary<string, ContentAccess> access)
    {
        if (!ModelState.IsValid || !ValidRole(role) || !AdminAccess.TryEncode(access, out var permissions))
            return Back("Vai trò hoặc trạng thái không hợp lệ.");
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) == id.ToString())
            return Back("Hãy dùng một tài khoản Admin khác để thay đổi quyền của tài khoản đang đăng nhập.");

        jobTitle = (jobTitle ?? "").Trim();
        if (jobTitle.Length > 100) jobTitle = jobTitle[..100];

        var cancellation = HttpContext.RequestAborted;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var account = await db.Accounts.SingleOrDefaultAsync(x => x.Id == id, cancellation);
        if (account == null)
            return Back("Không tìm thấy tài khoản.");
        if (account.GoogleSubject != null && role != AdminAccount.User)
            return Back("Tài khoản Google chỉ dùng vai trò Người dùng.");

        if (account.Enabled && account.Role == AdminAccount.Administrator &&
            (!enabled || role != AdminAccount.Administrator) &&
            !await db.Accounts.AnyAsync(x => x.Id != id && x.Enabled && x.Role == AdminAccount.Administrator, cancellation))
            return Back("Cần giữ ít nhất một tài khoản Admin đang hoạt động.");

        account.Role = role!;
        account.JobTitle = jobTitle;
        account.Enabled = enabled;
        account.ContentPermissions = AdminAccess.ForRole(role!, permissions);
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return Back("Đã cập nhật quyền tài khoản.", success: true);
    }

    private static bool ValidRole(string? role) => role is AdminAccount.Administrator or AdminAccount.Editor or AdminAccount.User;

    private IActionResult Back(string message, bool success = false)
    {
        TempData[success ? "Success" : "Error"] = message;
        return RedirectToAction(nameof(Index));
    }

    public sealed record AccountRow(int Id, string Username, string Role, string JobTitle, bool Enabled, int Permissions, bool UsesGoogle);
}

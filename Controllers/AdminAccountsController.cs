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
    private IQueryable<AdminAccount> StaffAccounts => db.Accounts.Where(a =>
        a.Role == AdminAccount.Administrator || a.Role == AdminAccount.Editor);

    [HttpGet("")]
    public async Task<IActionResult> Index() =>
        View(await StaffAccounts.AsNoTracking().OrderBy(x => x.Username)
            .Select(x => new AccountRow(x.Id, x.Username, x.Role, x.JobTitle, x.Enabled, x.ContentPermissions, x.ManagingAdminId))
            .ToListAsync(HttpContext.RequestAborted));

    [HttpPost("them")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(string? username, string? password, string? role, string? jobTitle, [Bind(Prefix = "access")] Dictionary<string, ContentAccess>? access)
    {
        username = username?.Trim();
        jobTitle = (jobTitle ?? "").Trim();
        if (jobTitle.Length > 100) jobTitle = jobTitle[..100];
        if (username is not { Length: > 0 and <= 80 } || password is not { Length: >= 6 and <= 128 } || !ValidRole(role))
            return Back("Hãy nhập tên đăng nhập tối đa 80 ký tự, mật khẩu 6–128 ký tự và chọn vai trò.");

        if (!ModelState.IsValid || !TryGetPermissions(role, access, out var permissions))
            return Back("Hãy chọn mức quyền hợp lệ cho từng nhóm nội dung.");

        var account = new AdminAccount
        {
            ManagingAdminId = role == AdminAccount.Administrator ? CurrentAdminId : null,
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

    private IQueryable<AdminAccount> UserAccounts => db.Accounts.Where(a => a.Role == AdminAccount.User);

    [HttpGet("/quan-ly-nguoi-dung")]
    public async Task<IActionResult> Users() =>
        View(await UserAccounts.AsNoTracking().OrderBy(a => a.Username)
            .Select(a => new UserRow(a.Id, a.Username, a.Enabled))
            .ToListAsync(HttpContext.RequestAborted));

    [HttpPost("/quan-ly-nguoi-dung/trang-thai")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetUserStatus(int id, bool enabled)
    {
        var changed = await UserAccounts.Where(a => a.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.Enabled, enabled), HttpContext.RequestAborted);
        return UserResult(changed, enabled ? "Đã mở khóa tài khoản." : "Đã khóa tài khoản.");
    }

    [HttpPost("/quan-ly-nguoi-dung/xoa")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteUser(int id)
    {
        var deleted = await UserAccounts.Where(a => a.Id == id).ExecuteDeleteAsync(HttpContext.RequestAborted);
        return UserResult(deleted, "Đã xóa tài khoản.");
    }

    private IActionResult UserResult(int affected, string message)
    {
        TempData[affected == 1 ? "Success" : "Error"] = affected == 1 ? message : "Không tìm thấy tài khoản người dùng.";
        return RedirectToAction(nameof(Users));
    }

    [HttpPost("cap-nhat")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Update(int id, string? role, string? jobTitle, bool enabled, [Bind(Prefix = "access")] Dictionary<string, ContentAccess>? access)
    {
        if (!ModelState.IsValid || !ValidRole(role) || !TryGetPermissions(role, access, out var permissions))
            return Back("Vai trò hoặc trạng thái không hợp lệ.");
        if (User.FindFirstValue(ClaimTypes.NameIdentifier) == id.ToString())
            return Back("Hãy dùng một tài khoản Admin khác để thay đổi quyền của tài khoản đang đăng nhập.");

        jobTitle = (jobTitle ?? "").Trim();
        if (jobTitle.Length > 100) jobTitle = jobTitle[..100];

        var cancellation = HttpContext.RequestAborted;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var account = await StaffAccounts.SingleOrDefaultAsync(x => x.Id == id, cancellation);
        if (account == null)
            return Back("Không tìm thấy tài khoản.");
        if (account.Role == AdminAccount.Administrator && account.ManagingAdminId != CurrentAdminId)
            return Back("Bạn chỉ có thể quản lý Admin trực tiếp dưới quyền.");

        if (account.Enabled && account.Role == AdminAccount.Administrator &&
            (!enabled || role != AdminAccount.Administrator) &&
            !await db.Accounts.AnyAsync(x => x.Id != id && x.Enabled && x.Role == AdminAccount.Administrator, cancellation))
            return Back("Cần giữ ít nhất một tài khoản Admin đang hoạt động.");

        if (account.Role == AdminAccount.Administrator && role != AdminAccount.Administrator)
        {
            await TransferSubordinates(id, cancellation);
            account.ManagingAdminId = null;
        }
        else if (account.Role != AdminAccount.Administrator && role == AdminAccount.Administrator)
            account.ManagingAdminId = CurrentAdminId;
        account.Role = role!;
        account.JobTitle = jobTitle;
        account.Enabled = enabled;
        account.ContentPermissions = AdminAccess.ForRole(role!, permissions);
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        return Back("Đã cập nhật quyền tài khoản.", success: true);
    }

    [HttpPost("xoa")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var cancellation = HttpContext.RequestAborted;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var deleted = await db.Accounts.Where(account => account.Id == id && account.Id != CurrentAdminId &&
            (account.Role == AdminAccount.Editor ||
             (account.Role == AdminAccount.Administrator && account.ManagingAdminId == CurrentAdminId)))
            .ExecuteDeleteAsync(cancellation);
        if (deleted == 0) return Back("Tài khoản không tồn tại hoặc bạn không có quyền xóa.");
        await TransferSubordinates(id, cancellation);
        await transaction.CommitAsync(cancellation);
        return Back("Đã xóa tài khoản.", success: true);
    }

    private int CurrentAdminId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private Task<int> TransferSubordinates(int id, CancellationToken cancellation) =>
        db.Accounts.Where(a => a.ManagingAdminId == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(a => a.ManagingAdminId, (int?)CurrentAdminId), cancellation);

    private static bool ValidRole(string? role) => role is AdminAccount.Administrator or AdminAccount.Editor;

    private static bool TryGetPermissions(string? role, Dictionary<string, ContentAccess>? access, out int permissions)
    {
        permissions = AdminAccess.All;
        return role == AdminAccount.Administrator || (access != null && AdminAccess.TryEncode(access, out permissions));
    }

    private IActionResult Back(string message, bool success = false)
    {
        TempData[success ? "Success" : "Error"] = message;
        return RedirectToAction(nameof(Index));
    }

    public sealed record AccountRow(int Id, string Username, string Role, string JobTitle, bool Enabled, int Permissions, int? ManagingAdminId);
    public sealed record UserRow(int Id, string Username, bool Enabled);
}

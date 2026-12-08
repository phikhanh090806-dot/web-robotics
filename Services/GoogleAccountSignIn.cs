using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using web_robotics.Data;

namespace web_robotics.Services;

internal static class GoogleAccountSignIn
{
    public static async Task CompleteAsync(TicketReceivedContext context)
    {
        var subject = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var email = context.Principal?.FindFirstValue(ClaimTypes.Email);
        var verified = context.Principal?.FindFirstValue("google:email_verified");
        if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(email) ||
            !bool.TryParse(verified, out var emailVerified) || !emailVerified)
        {
            Reject(context);
            return;
        }

        var db = context.HttpContext.RequestServices.GetRequiredService<AdminAccountDbContext>();
        var cancellation = context.HttpContext.RequestAborted;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
        var account = await db.Accounts.SingleOrDefaultAsync(x => x.GoogleSubject == subject, cancellation);
        if (account == null)
        {
            account = new AdminAccount
            {
                Username = email,
                NormalizedUsername = AdminAccount.Normalize($"google:{Guid.NewGuid():N}"),
                GoogleSubject = subject,
                Role = AdminAccount.User,
                ContentPermissions = 0
            };
            db.Accounts.Add(account);
        }
        if (!account.Enabled || account.Role != AdminAccount.User)
        {
            Reject(context);
            return;
        }

        account.Username = email;
        await db.SaveChangesAsync(cancellation);
        await transaction.CommitAsync(cancellation);
        context.Principal = AdminAccess.CreatePrincipal(account);
    }

    private static void Reject(TicketReceivedContext context)
    {
        context.Response.Redirect("/quan-tri-noi-bo/dang-nhap?googleError=true");
        context.HandleResponse();
    }
}

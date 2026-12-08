using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OAuth.Claims;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using web_robotics.Data;

namespace web_robotics
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.
            builder.Services.AddControllersWithViews();
            builder.Services.AddSingleton<Services.ReviewListUpdates>();
            var adminDatabase = Path.GetFullPath(
                builder.Configuration["AdminAuth:DatabasePath"] ?? "App_Data/admin-accounts.db",
                builder.Environment.ContentRootPath);
            Directory.CreateDirectory(Path.GetDirectoryName(adminDatabase)!);
            builder.Services.AddDbContext<AdminAccountDbContext>(options => options.UseSqlite(
                new SqliteConnectionStringBuilder { DataSource = adminDatabase }.ToString()));
            builder.Services.AddScoped<IPasswordHasher<AdminAccount>, PasswordHasher<AdminAccount>>();
            if (builder.Configuration["Database:Provider"] == "MySql")
            {
                builder.Services.AddDbContext<MySqlRoboticsDbContext>(options => options.UseMySQL(
                    builder.Configuration.GetConnectionString("MySqlDatabase")
                    ?? throw new InvalidOperationException("Configure ConnectionStrings:MySqlDatabase with User Secrets.")));
                builder.Services.AddScoped<RoboticsDbContext>(services => services.GetRequiredService<MySqlRoboticsDbContext>());
            }
            else
            {
            var connection = new SqliteConnectionStringBuilder(
                builder.Configuration.GetConnectionString("RoboticsDatabase")
                ?? "Data Source=App_Data/robotics.db");
            if (connection.DataSource != ":memory:")
            {
                connection.DataSource = Path.GetFullPath(connection.DataSource, builder.Environment.ContentRootPath);
                Directory.CreateDirectory(Path.GetDirectoryName(connection.DataSource)!);
            }
            builder.Services.AddDbContext<RoboticsDbContext>(options => options.UseSqlite(connection.ToString()));
            }
            builder.Services.AddSingleton<Services.SiteSettingsService>();
            builder.Services.AddScoped<Services.RoboticsDataService>();
            builder.Services.AddScoped<Services.RoboticsAssistantService>();
            var authentication = builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
                .AddCookie(options =>
                {
                    options.LoginPath = "/quan-tri-noi-bo/dang-nhap";
                    options.AccessDeniedPath = "/quan-tri-noi-bo/tu-choi";
                    options.ExpireTimeSpan = TimeSpan.FromHours(8);
                    options.Events.OnValidatePrincipal = async context =>
                    {
                        var principal = context.Principal;
                        var store = context.HttpContext.RequestServices.GetRequiredService<AdminAccountDbContext>();
                        var account = int.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
                            ? await store.Accounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, context.HttpContext.RequestAborted)
                            : null;
                        if (account is not { Enabled: true } || !principal!.IsInRole(account.Role) ||
                            principal.FindFirstValue(AdminAccess.Claim) != account.ContentPermissions.ToString())
                        {
                            context.RejectPrincipal();
                            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                        }
                    };
                });
            var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
            var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];
            if (!string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret))
            {
                authentication.AddGoogle(options =>
                {
                    options.ClientId = googleClientId;
                    options.ClientSecret = googleClientSecret;
                    options.CallbackPath = "/quan-tri-noi-bo/signin-google";
                    options.ClaimActions.MapJsonKey("google:email_verified", "email_verified");
                    options.Events.OnTicketReceived = Services.GoogleAccountSignIn.CompleteAsync;
                    options.Events.OnRemoteFailure = context =>
                    {
                        context.Response.Redirect("/quan-tri-noi-bo/dang-nhap?googleError=true");
                        context.HandleResponse();
                        return Task.CompletedTask;
                    };
                });
            }
            builder.Services.AddAuthorization();

            var app = builder.Build();

            using (var scope = app.Services.CreateScope())
            {
                DatabaseInitializer.Initialize(scope.ServiceProvider.GetRequiredService<RoboticsDbContext>());
                var accounts = scope.ServiceProvider.GetRequiredService<AdminAccountDbContext>();
                accounts.EnsureAccountSchema();
                using var setup = accounts.Database.BeginTransaction();
                if (!accounts.Accounts.Any())
                {
                    var username = (builder.Configuration["AdminAuth:Username"] ?? "admin").Trim();
                    var password = builder.Configuration["AdminAuth:Password"];
                    if (username.Length is > 0 and <= 80 && password is { Length: >= 6 and <= 128 })
                    {
                        var firstAdmin = new AdminAccount
                        {
                            Username = username,
                            NormalizedUsername = AdminAccount.Normalize(username),
                            Role = AdminAccount.Administrator
                        };
                        firstAdmin.PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AdminAccount>>()
                            .HashPassword(firstAdmin, password);
                        accounts.Accounts.Add(firstAdmin);
                        accounts.SaveChanges();
                    }
                    else
                    {
                        app.Logger.LogWarning("No administrator account exists. Configure AdminAuth:Username and AdminAuth:Password (6–128 characters) to create the first account.");
                    }
                }
                setup.Commit();
            }

            var adminPort = builder.Configuration.GetValue<int?>("AdminPortal:Port") ?? 5192;

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");
                app.UseHsts();
            }

            app.UseWhen(ctx => ctx.Connection.LocalPort != adminPort, branch => branch.UseHttpsRedirection());
            app.UseStaticFiles();
            app.UseRouting();

            app.Use(async (context, next) =>
            {
                var isAdminPort = context.Connection.LocalPort == adminPort;
                var isAdminPath = context.Request.Path.StartsWithSegments("/quan-tri-noi-bo", StringComparison.OrdinalIgnoreCase);

                if (!isAdminPort && isAdminPath)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                if (isAdminPort && !isAdminPath)
                {
                    if (context.Request.Path == "/")
                    {
                        context.Response.Redirect("/quan-tri-noi-bo");
                        return;
                    }

                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                await next();
            });

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}");

            app.Run();
        }
    }
}

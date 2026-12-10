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

            var adminPort = builder.Configuration.GetValue<int?>("AdminPortal:Port") ?? 5192;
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
                    options.CookieManager = new PortalCookieManager();
                    options.LoginPath = "/tai-khoan/dang-nhap";
                    options.AccessDeniedPath = "/tai-khoan/tu-choi";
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
                    options.CallbackPath = "/tai-khoan/signin-google";
                    options.ClaimActions.MapJsonKey("google:email_verified", "email_verified");
                    options.Events.OnTicketReceived = Services.GoogleAccountSignIn.CompleteAsync;
                    options.Events.OnRemoteFailure = context =>
                    {
                        context.Response.Redirect("/tai-khoan/dang-nhap?googleError=true");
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



            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");
                app.UseHsts();
            }

            if (!app.Environment.IsDevelopment())
                app.UseWhen(ctx => ctx.Connection.LocalPort != adminPort, branch => branch.UseHttpsRedirection());
            app.UseStaticFiles();
            app.UseRouting();

            app.Use(async (context, next) =>
            {
                var path = context.Request.Path;
                if (context.Connection.LocalPort == adminPort && path.StartsWithSegments("/tai-khoan/signin-google"))
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                await next();
            });
            app.UseAuthentication();
            app.Use(async (context, next) =>
            {
                var path = context.Request.Path;
                var controller = context.Request.RouteValues["controller"] as string;
                var action = context.Request.RouteValues["action"] as string;
                if (context.Connection.LocalPort == adminPort)
                {
                    if (HttpMethods.IsGet(context.Request.Method) && path == "/quan-tri-noi-bo/nguoi-dung")
                    {
                        var publicUrl = app.Configuration["AdminPortal:PublicUrl"] ?? "http://localhost:5191";
                        context.Response.Redirect(publicUrl.TrimEnd('/') + "/tai-khoan/nguoi-dung");
                        return;
                    }
                    if (path == "/" || path == "/quan-tri-noi-bo/dang-nhap")
                    {
                        context.Response.Redirect("/quan-tri-noi-bo");
                        return;
                    }
                    var adminAccountAction = controller == "Account" && action is "Login" or "Logout" or "AccessDenied" or "ChangePassword";
                    if (!adminAccountAction && controller is not ("Admin" or "AdminAccounts" or "AdminSite"))
                    {
                        context.Response.StatusCode = StatusCodes.Status404NotFound;
                        return;
                    }
                    if (context.User.Identity?.IsAuthenticated == true && !context.User.IsInRole(AdminAccount.Administrator))
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        return;
                    }
                }
                else if (controller is "Admin" or "AdminAccounts" or "AdminSite")
                {
                    var communityAction = action is "Index" or "SaveArticle" or "UploadImages" or "ImportWord";
                    if (controller != "Admin" || !(context.User.IsInRole(AdminAccount.Editor) ||
                        (context.User.IsInRole(AdminAccount.User) && communityAction)))
                    {
                        context.Response.StatusCode = StatusCodes.Status404NotFound;
                        return;
                    }
                }
                await next();
            });
            app.UseAuthorization();

            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}");

            app.Run();
        }
    }
}

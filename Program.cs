using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using web_robotics.Data;
using web_robotics.Services;

namespace web_robotics
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.
            builder.Services.AddControllersWithViews();
            var connectionString = builder.Configuration.GetConnectionString("MySqlDatabase");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                if (!builder.Environment.IsDevelopment())
                    throw new InvalidOperationException("Configure ConnectionStrings:MySqlDatabase before starting the website.");

                var dataDirectory = Path.Combine(builder.Environment.ContentRootPath, "App_Data");
                Directory.CreateDirectory(dataDirectory);
                var localDatabase = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
                {
                    DataSource = Path.Combine(dataDirectory, "robotics-development.db")
                };
                builder.Services.AddDbContext<MySqlRoboticsDbContext>(options => options.UseSqlite(localDatabase.ToString()));
            }
            else
            {
                builder.Services.AddDbContext<MySqlRoboticsDbContext>(options => options.UseMySQL(connectionString));
            }
            builder.Services.AddScoped<IRoboticsDataService, RoboticsDataService>();
            builder.Services.AddScoped<Services.RoboticsAssistantService>();
            builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
                .AddCookie(options =>
                {
                    options.LoginPath = "/quan-tri-noi-bo/dang-nhap";
                    options.AccessDeniedPath = "/quan-tri-noi-bo/tu-choi";
                    options.ExpireTimeSpan = TimeSpan.FromHours(8);
                });
            builder.Services.AddAuthorization();

            var app = builder.Build();

            using (var scope = app.Services.CreateScope())
            {
                DatabaseInitializer.Initialize(scope.ServiceProvider.GetRequiredService<MySqlRoboticsDbContext>());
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

                // Cho phép truy cập /quan-tri-noi-bo khi chạy môi trường Development hoặc khi chỉ bind 1 cổng chung
                if (!isAdminPort && isAdminPath && !app.Environment.IsDevelopment())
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

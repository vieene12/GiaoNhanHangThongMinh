// ============================================================================
// Program.cs — Điểm khởi động ứng dụng ASP.NET Core MVC SmartDelivery (SDMS)
// - Đăng ký DbContext (SQL Server), ASP.NET Core Identity và toàn bộ dịch vụ nghiệp vụ/AI.
// - Cấu hình ForwardedHeaders (Cloudflare Tunnel), HTTPS, Authentication/Authorization và Routing.
// - Hỗ trợ các lệnh CLI: --bootstrap-admin (tạo Admin đầu tiên) và --seed-demo (nạp dữ liệu mẫu).
// - Tự động chạy DatabaseSchemaGuard.EnsureCurrentAsync để đảm bảo schema CSDL luôn khớp.
// ============================================================================

using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Configure ConnectionStrings__DefaultConnection outside the repository.");

var isDemoSeed = args.Contains("--seed-demo", StringComparer.OrdinalIgnoreCase);
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString, sql =>
    {
        if (isDemoSeed) sql.MaxBatchSize(100).CommandTimeout(60);
    }));

// Configure ASP.NET Core Identity
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;

    options.Password.RequireDigit = true;
    options.Password.RequiredLength = 8;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;

    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan =
        TimeSpan.FromMinutes(15);
})
.AddEntityFrameworkStores<ApplicationDbContext>()
.AddDefaultUI()
.AddDefaultTokenProviders();

builder.Services.ConfigureApplicationCookie(options =>
    options.Events.OnValidatePrincipal = AccountSessionValidation.ValidateAsync);

// Register MVC and Razor Pages
builder.Services.AddControllersWithViews()
    .AddRazorRuntimeCompilation();

builder.Services.AddRazorPages();

// Register application services
builder.Services.AddScoped<AdminBootstrapper>();
builder.Services.AddScoped<DeliveryShiftService>();
builder.Services.AddScoped<DeliveryHandoverService>();
builder.Services.AddScoped<WarehouseInspectionService>();
builder.Services.AddOptions<DeliveryOperationsOptions>().Bind(builder.Configuration.GetSection("DeliveryOperations"))
    .ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<DeliveryOperationsService>();
builder.Services.AddScoped<CodLedgerService>();
builder.Services.AddScoped<DemandForecastService>();
builder.Services.AddScoped<OperationsAnalyticsService>();
builder.Services.AddScoped<OperationsAssistantService>();
builder.Services.AddScoped<SmartEtaService>();
builder.Services.AddScoped<SmartFeeAdvisorService>();
builder.Services.AddScoped<CustomerInsightsService>();
builder.Services.AddScoped<CustomerAssistantService>();
builder.Services.AddScoped<ShipperRouteAdvisorService>();
builder.Services.AddScoped<ShipperInsightsService>();
builder.Services.AddScoped<ShipperAssistantService>();
builder.Services.AddScoped<ShipperShiftGuardService>();
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders =
        ForwardedHeaders.XForwardedFor |
        ForwardedHeaders.XForwardedProto;

    options.KnownProxies.Add(IPAddress.Loopback);
    options.KnownProxies.Add(IPAddress.IPv6Loopback);
});

var app = builder.Build();

// Nhận diện HTTPS từ Cloudflare Tunnel
app.UseForwardedHeaders();

// Configure HTTP request pipeline
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

// Configure routes
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRazorPages();

// =====================================================
// ADMIN BOOTSTRAPPER
// =====================================================

if (args.Contains("--seed-demo", StringComparer.OrdinalIgnoreCase))
{
    using var scope = app.Services.CreateScope();
    try
    {
        var options = DemoSeedOptions.Parse(args);
        var seeder = new DemoDataSeeder(
            scope.ServiceProvider.GetRequiredService<ApplicationDbContext>(),
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>());
        Console.WriteLine(await seeder.RunAsync(options,
            Environment.GetEnvironmentVariable("SDMS_DEMO_PASSWORD") ?? ""));
    }
    catch (Exception error)
    {
        Console.Error.WriteLine("Demo seed failed; inspect stage and rollback logs: " + error.Message);
        Environment.ExitCode = 1;
    }
    return;
}

if (args.Contains(
    "--bootstrap-admin-help",
    StringComparer.OrdinalIgnoreCase))
{
    AdminBootstrapper.PrintHelp();
    return;
}

if (args.Contains(
    "--bootstrap-admin",
    StringComparer.OrdinalIgnoreCase))
{
    using var scope = app.Services.CreateScope();

    var bootstrapper = scope.ServiceProvider
        .GetRequiredService<AdminBootstrapper>();

    Environment.ExitCode =
        await bootstrapper.RunInteractiveAsync();

    return;
}

// Only required roles are created during normal startup.
using (var scope = app.Services.CreateScope())
{
    await DatabaseSchemaGuard.EnsureCurrentAsync(
        scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    await DbInitializer.SeedAsync(
        scope.ServiceProvider.GetRequiredService<ApplicationDbContext>(),
        scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
        scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>());
}

// Start application
app.Run();

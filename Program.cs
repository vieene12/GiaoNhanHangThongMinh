
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
var connectionString = builder.Configuration
    .GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "Connection string 'DefaultConnection' not found.");

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));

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

// Register MVC and Razor Pages
builder.Services.AddControllersWithViews()
    .AddRazorRuntimeCompilation();

builder.Services.AddRazorPages();

// Register application services
builder.Services.AddScoped<AdminBootstrapper>();
builder.Services.AddScoped<DeliveryShiftService>();

var app = builder.Build();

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
// TEMPORARILY DISABLE DATABASE SEEDING
// Purpose: Diagnose HTTP 500.30 on SmarterASP.NET
// =====================================================

/*
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;

    var context = services
        .GetRequiredService<ApplicationDbContext>();

    var userManager = services
        .GetRequiredService<UserManager<ApplicationUser>>();

    var roleManager = services
        .GetRequiredService<RoleManager<IdentityRole>>();

    var seedDemoData = builder.Configuration
        .GetValue<bool>("SeedDemoData");

    var seedDemoPassword =
        builder.Configuration["SeedDemoPassword"];

    await DbInitializer.SeedAsync(
        context,
        userManager,
        roleManager,
        seedDemoData,
        seedDemoPassword);
}
*/

// =====================================================
// ADMIN BOOTSTRAPPER
// =====================================================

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

// Start application
app.Run();

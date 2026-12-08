#nullable enable
using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public class AccountSessionTests
{
    private sealed class TestUserManager(ApplicationUser user) : UserManager<ApplicationUser>(
        new UserStore<ApplicationUser>(new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=Unused;Integrated Security=true").Options)),
        Microsoft.Extensions.Options.Options.Create(new IdentityOptions()), new PasswordHasher<ApplicationUser>(), [], [],
        new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), null!,
        NullLogger<UserManager<ApplicationUser>>.Instance)
    {
        public override Task<ApplicationUser?> GetUserAsync(ClaimsPrincipal principal) =>
            Task.FromResult(principal.FindFirstValue(ClaimTypes.NameIdentifier) == user.Id ? user : null);
    }

    private sealed class RenewalValidator : ISecurityStampValidator
    {
        public bool Called { get; private set; }
        public Task ValidateAsync(CookieValidatePrincipalContext context)
        {
            Called = true;
            return Task.CompletedTask;
        }
    }

    [Theory]
    [InlineData(RoleNames.Admin, true, false, false)]
    [InlineData(RoleNames.Customer, true, false, false)]
    [InlineData(RoleNames.Shipper, true, false, false)]
    [InlineData(RoleNames.Admin, false, true, false)]
    [InlineData(RoleNames.Customer, false, true, false)]
    [InlineData(RoleNames.Admin, false, false, true)]
    [InlineData(RoleNames.Customer, false, false, true)]
    public async Task Every_request_rejects_locked_accounts_and_revoked_cookies(
        string role, bool locked, bool staleStamp, bool accepted)
    {
        var user = new ApplicationUser
        {
            Id = "session-user", SecurityStamp = "current-stamp", LockoutEnabled = true,
            LockoutEnd = locked ? DateTimeOffset.UtcNow.AddYears(100) : null
        };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddIdentityCore<ApplicationUser>().AddSignInManager();
        services.AddAuthentication().AddIdentityCookies();
        services.AddScoped<UserManager<ApplicationUser>>(_ => new TestUserManager(user));
        services.AddSingleton<ISecurityStampValidator, RenewalValidator>();
        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id), new Claim(ClaimTypes.Role, role),
            new Claim(new IdentityOptions().ClaimsIdentity.SecurityStampClaimType,
                staleStamp ? "revoked-stamp" : user.SecurityStamp)
        }, IdentityConstants.ApplicationScheme));
        var ticket = new AuthenticationTicket(principal, IdentityConstants.ApplicationScheme);
        var context = new CookieValidatePrincipalContext(http,
            new AuthenticationScheme(IdentityConstants.ApplicationScheme, null, typeof(CookieAuthenticationHandler)),
            new CookieAuthenticationOptions(), ticket);

        await AccountSessionValidation.ValidateAsync(context);

        Assert.Equal(accepted, context.Principal != null);
        Assert.Equal(accepted, ((RenewalValidator)provider.GetRequiredService<ISecurityStampValidator>()).Called);
        if (!accepted) Assert.Contains(".AspNetCore.Identity.Application=;", http.Response.Headers.SetCookie.ToString());
    }
}

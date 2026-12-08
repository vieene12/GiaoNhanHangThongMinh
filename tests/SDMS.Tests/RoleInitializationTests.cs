#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SDMS.Data;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public class RoleInitializationTests
{
    private sealed class MemoryRoles() : RoleStore<IdentityRole, ApplicationDbContext>(
        new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=Unused;Integrated Security=true").Options))
    {
        public List<IdentityRole> StoredRoles { get; } = [];
        public bool FailCreation { get; set; }
        public int Created { get; private set; }
        public override Task<IdentityRole?> FindByNameAsync(string normalizedName, CancellationToken cancellationToken = default) =>
            Task.FromResult(StoredRoles.SingleOrDefault(r => r.NormalizedName == normalizedName));
        public override Task<IdentityResult> CreateAsync(IdentityRole role, CancellationToken cancellationToken = default)
        {
            if (FailCreation) return Task.FromResult(IdentityResult.Failed(new IdentityError { Description = "Create failed" }));
            StoredRoles.Add(role);
            Created++;
            return Task.FromResult(IdentityResult.Success);
        }
    }

    private static RoleManager<IdentityRole> Manager(MemoryRoles store) => new(store,
        [new RoleValidator<IdentityRole>()], new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(),
        NullLogger<RoleManager<IdentityRole>>.Instance);

    [Fact]
    public async Task Startup_creates_required_roles_once_without_touching_demo_users_or_business_data()
    {
        using var store = new MemoryRoles();
        var existing = new IdentityRole(RoleNames.Admin) { NormalizedName = "ADMIN" };
        store.StoredRoles.Add(existing);
        using var manager = Manager(store);
        await DbInitializer.SeedAsync(null!, null!, manager);
        await DbInitializer.SeedAsync(null!, null!, manager);

        Assert.Equal(2, store.Created);
        Assert.Same(existing, store.StoredRoles.Single(r => r.Name == RoleNames.Admin));
        foreach (var role in new[] { RoleNames.Admin, RoleNames.Customer, RoleNames.Shipper })
            Assert.True(await manager.RoleExistsAsync(role));
    }

    [Fact]
    public async Task Role_creation_failure_is_reported_instead_of_silently_starting_with_missing_roles()
    {
        using var store = new MemoryRoles { FailCreation = true };
        using var manager = Manager(store);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => DbInitializer.SeedAsync(null!, null!, manager));
        Assert.Contains(RoleNames.Admin, error.Message);
        Assert.Contains("Create failed", error.Message);
    }
}

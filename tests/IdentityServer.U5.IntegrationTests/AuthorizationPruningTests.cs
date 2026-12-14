using IdentityServer.Domain.Identity;
using IdentityServer.Domain.Tenants;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.U5.IntegrationTests;

public sealed class AuthorizationPruningTests
{
    [Theory]
    [InlineData(IsolationTier.Pooled)]
    [InlineData(IsolationTier.Dedicated)]
    public async Task PruningRetainsUnexpiredDependentsAndOtherTenants(IsolationTier tier)
    {
        await using var catalogFixture = new OperationalDatabase("IDENTITYSERVER_CATALOG_TEST_CONNECTION", "Admission");
        await using var store = new OperationalDatabase("IDENTITYSERVER_POOLED_TEST_CONNECTION", tier.ToString());
        await using var catalog = catalogFixture.Catalog();
        await catalog.Database.MigrateAsync();
        var tenant = NewTenant(tier);
        var otherTenant = NewTenant(tier);
        var cutoff = DateTimeOffset.UtcNow;
        catalog.Tenants.AddRange(tenant, otherTenant);
        await catalog.SaveChangesAsync();
        await using var database = store.Tenant(tenant.TenantId);
        await database.Database.MigrateAsync();
        var grantStillInUse = await SeedAsync(database, tenant.TenantId, cutoff, keepUnexpired: true);
        await using var otherDatabase = store.Tenant(otherTenant.TenantId);
        await SeedAsync(otherDatabase, otherTenant.TenantId, cutoff, keepUnexpired: false);
        await using var admission = new TenantOperationLease(catalog);
        Assert.True(await admission.AcquireAsync(tenant.TenantId, exclusive: false, CancellationToken.None));

        var pruner = new AuthorizationPruner(database, admission);
        var result = await pruner.PruneAsync(tenant, cutoff, 100, CancellationToken.None);

        Assert.True(result.Completed);
        Assert.Equal(2, result.Tokens);
        Assert.Equal(1, result.Authorizations);
        Assert.Equal(grantStillInUse, await database.Grants.Select(row => row.Id).SingleAsync());
        Assert.Single(await database.Tokens.ToListAsync());
        Assert.Equal(2, await otherDatabase.Tokens.CountAsync());
        await admission.DisposeAsync();
        Assert.False((await pruner.PruneAsync(tenant, cutoff, 100, CancellationToken.None)).Completed);
    }

    [Fact]
    public async Task StaleGenerationCannotWriteToAClosedSource()
    {
        await using var catalogFixture = new OperationalDatabase("IDENTITYSERVER_CATALOG_TEST_CONNECTION", "Admission");
        await using var store = new OperationalDatabase("IDENTITYSERVER_POOLED_TEST_CONNECTION", "Source");
        await using var catalog = catalogFixture.Catalog();
        await catalog.Database.MigrateAsync();
        var tenant = NewTenant(IsolationTier.Pooled);
        await using var database = store.Tenant(tenant.TenantId);
        await database.Database.MigrateAsync();
        var cutoff = DateTimeOffset.UtcNow;
        await SeedAsync(database, tenant.TenantId, cutoff, keepUnexpired: false);
        database.WriteFences.Add(new() { TenantId = tenant.TenantId, Closed = true,
            Generation = 1, OperationId = Guid.NewGuid() });
        await database.SaveChangesAsync();
        await using var admission = new TenantOperationLease(catalog);
        Assert.True(await admission.AcquireAsync(tenant.TenantId, exclusive: false, CancellationToken.None));

        var result = await new AuthorizationPruner(database, admission).PruneAsync(
            tenant, cutoff, 100, CancellationToken.None);
        Assert.False(result.Completed);
        Assert.Equal(2, await database.Tokens.CountAsync());
    }

    private static TenantRecord NewTenant(IsolationTier tier)
    {
        var id = Guid.NewGuid();
        return new(id, id.ToString("N"), "Operational fixture", TenantStatus.Active, tier, null, tier.ToString());
    }

    private static async Task<Guid> SeedAsync(TenantDbContext database, Guid tenant, DateTimeOffset cutoff,
        bool keepUnexpired)
    {
        var user = Guid.NewGuid();
        database.Users.Add(new(tenant, user, "synthetic@example.test", "synthetic",
            UserStatus.Active, AccountKind.Human, null));
        var inUse = new TenantGrant { Id = Guid.NewGuid(), TenantId = tenant, UserId = user, Subject = user.ToString(),
            Status = Statuses.Revoked, Type = AuthorizationTypes.Permanent, CreationDate = cutoff.AddDays(-2).UtcDateTime };
        var deletable = new TenantGrant { Id = Guid.NewGuid(), TenantId = tenant, UserId = user, Subject = user.ToString(),
            Status = Statuses.Revoked, Type = AuthorizationTypes.Permanent, CreationDate = cutoff.AddDays(-2).UtcDateTime };
        database.Grants.AddRange(inUse, deletable);
        database.Tokens.Add(new TenantToken { Id = Guid.NewGuid(), TenantId = tenant, Authorization = inUse,
            ExpirationDate = cutoff.AddDays(-1).UtcDateTime });
        database.Tokens.Add(new TenantToken { Id = Guid.NewGuid(), TenantId = tenant, Authorization = deletable,
            ExpirationDate = cutoff.AddDays(-1).UtcDateTime });
        if (keepUnexpired)
        {
            database.Tokens.Add(new TenantToken { Id = Guid.NewGuid(), TenantId = tenant, Authorization = inUse,
                ExpirationDate = cutoff.AddDays(1).UtcDateTime });
        }

        await database.SaveChangesAsync();
        return inUse.Id;
    }
}

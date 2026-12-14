using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Identity;
using IdentityServer.Domain.Tenants;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;

namespace IdentityServer.U1.IntegrationTests;

public sealed class TenantPersistenceTests(SqlFixture fixture) : IClassFixture<SqlFixture>
{
    [Fact]
    public async Task AppliesVersionedCatalogAndPooledMigrations()
    {
        await using var scope = fixture.OpenScope(Guid.NewGuid());
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        var tenantDatabase = scope.ServiceProvider.GetRequiredService<TenantDbContext>();

        Assert.Collection(await catalog.Database.GetAppliedMigrationsAsync(),
            migration => Assert.EndsWith("_InitialCatalog", migration),
            migration => Assert.EndsWith("_TenantAdministration", migration),
            migration => Assert.EndsWith("_AuditSpool", migration));
        Assert.Collection(await tenantDatabase.Database.GetAppliedMigrationsAsync(),
            migration => Assert.EndsWith("_InitialTenant", migration),
            migration => Assert.EndsWith("_Accounts", migration),
            migration => Assert.EndsWith("_DeviceAuthorization", migration),
            migration => Assert.EndsWith("_ClientCredentials", migration),
            migration => Assert.EndsWith("_ApiResourceProofPolicy", migration),
            migration => Assert.EndsWith("_TenantAdministration", migration),
            migration => Assert.EndsWith("_TenantApiReplay", migration),
            migration => Assert.EndsWith("_TenantManagementMetadata", migration),
            migration => Assert.EndsWith("_TenantUserDisplayName", migration));
        Assert.Empty(await catalog.Database.GetPendingMigrationsAsync());
        Assert.Empty(await tenantDatabase.Database.GetPendingMigrationsAsync());

        var id = Guid.NewGuid();
        var tenant = new TenantRecord(id, $"test-{id:N}", "Test tenant", TenantStatus.Active, IsolationTier.Pooled, null, "pooled");
        catalog.Tenants.Add(tenant);
        await catalog.SaveChangesAsync();
        Assert.Equal(tenant, await catalog.Tenants.AsNoTracking().SingleAsync(item => item.TenantId == id));
    }

    [Fact]
    public async Task IdenticalUserAndClientIdentifiersAreIsolatedByTenant()
    {
        var firstTenant = Guid.NewGuid();
        var secondTenant = Guid.NewGuid();
        var userId = Guid.NewGuid();
        const string clientId = "duplicate-between-tenants";

        foreach (var tenantId in new[] { firstTenant, secondTenant })
        {
            await using var write = fixture.OpenScope(tenantId);
            var database = write.ServiceProvider.GetRequiredService<TenantDbContext>();
            database.Users.Add(User(tenantId, userId));
            database.Applications.Add(Client(tenantId, clientId));
            await database.SaveChangesAsync();
        }

        foreach (var tenantId in new[] { firstTenant, secondTenant })
        {
            await using var read = fixture.OpenScope(tenantId);
            var database = read.ServiceProvider.GetRequiredService<TenantDbContext>();
            Assert.Equal(tenantId, (await database.Users.SingleAsync(user => user.UserId == userId)).TenantId);
            Assert.Equal(tenantId, (await database.Applications.SingleAsync(app => app.ClientId == clientId)).TenantId);
            var manager = read.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
            Assert.Equal(tenantId, Assert.IsType<TenantApplication>(await manager.FindByClientIdAsync(clientId)).TenantId);
        }
    }

    [Fact]
    public async Task RejectsDuplicateClientWithinSameTenant()
    {
        var tenantId = Guid.NewGuid();
        await using var scope = fixture.OpenScope(tenantId);
        var database = scope.ServiceProvider.GetRequiredService<TenantDbContext>();
        database.Applications.AddRange(Client(tenantId, "same"), Client(tenantId, "same"));
        await Assert.ThrowsAsync<DbUpdateException>(() => database.SaveChangesAsync());
    }

    [Fact]
    public async Task CannotGrantAnotherTenantsUserLocalAdminPermission()
    {
        var foreignTenant = Guid.NewGuid();
        var localTenant = Guid.NewGuid();
        var foreignUser = Guid.NewGuid();
        await using (var write = fixture.OpenScope(foreignTenant))
        {
            var database = write.ServiceProvider.GetRequiredService<TenantDbContext>();
            database.Users.Add(User(foreignTenant, foreignUser));
            await database.SaveChangesAsync();
        }

        await using var scope = fixture.OpenScope(localTenant);
        var local = scope.ServiceProvider.GetRequiredService<TenantDbContext>();
        local.AdminRoleGrants.Add(new AdminRoleGrant(Guid.NewGuid(), foreignUser, localTenant,
            AdminRoleGrant.TenantAdmin, [AdminRoleGrant.RegisterClient]));

        await Assert.ThrowsAsync<DbUpdateException>(() => local.SaveChangesAsync());
    }

    [Fact]
    public async Task FrameworkCodeRedemptionAllowsOneConcurrentWriter()
    {
        var tenantId = Guid.NewGuid();
        var codeId = Guid.NewGuid();
        await using (var seed = fixture.OpenScope(tenantId))
        {
            var database = seed.ServiceProvider.GetRequiredService<TenantDbContext>();
            database.Tokens.Add(new TenantToken
            {
                Id = codeId,
                TenantId = tenantId,
                Type = OpenIddictConstants.TokenTypeIdentifiers.Private.AuthorizationCode,
                Status = OpenIddictConstants.Statuses.Valid,
                ExpirationDate = DateTime.UtcNow.AddMinutes(2),
            });
            await database.SaveChangesAsync();
        }

        await using var first = fixture.OpenScope(tenantId);
        await using var second = fixture.OpenScope(tenantId);
        var firstManager = first.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var secondManager = second.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>();
        var firstCopy = await firstManager.FindByIdAsync(codeId.ToString());
        var secondCopy = await secondManager.FindByIdAsync(codeId.ToString());

        Assert.NotNull(firstCopy);
        Assert.NotNull(secondCopy);
        var results = await Task.WhenAll(firstManager.TryRedeemAsync(firstCopy).AsTask(),
            secondManager.TryRedeemAsync(secondCopy).AsTask());

        Assert.Single(results, static redeemed => redeemed);
    }

    [Fact]
    public async Task ContextRejectsWritesForAnotherTenant()
    {
        var tenantId = Guid.NewGuid();
        await using var scope = fixture.OpenScope(tenantId);
        var database = scope.ServiceProvider.GetRequiredService<TenantDbContext>();
        database.Users.Add(User(Guid.NewGuid(), Guid.NewGuid()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => database.SaveChangesAsync());
    }

    private static TenantApplication Client(Guid tenantId, string clientId) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = tenantId,
        ClientId = clientId,
        ClientType = OpenIddictConstants.ClientTypes.Confidential,
    };

    private static TenantUser User(Guid tenantId, Guid userId) =>
        new(tenantId, userId, "seed@example.test", "SEED@EXAMPLE.TEST", UserStatus.Active, AccountKind.Human, "fixture-verifier");
}

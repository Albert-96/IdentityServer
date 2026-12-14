using IdentityServer.Domain.Tenants;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.U1.Fixtures;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using System.Net;

namespace IdentityServer.U4.IntegrationTests;

public sealed class TenantMoveTests
{
    [Fact]
    public async Task TenantAdministrationMigrationsRoundTripOnADisposableDatabase()
    {
        var connection = DisposableConnection("IDENTITYSERVER_POOLED_TEST_CONNECTION", "Migrations", Guid.NewGuid().ToString("N"));
        await using var database = Tenant(connection, Guid.NewGuid());
        try
        {
            await database.Database.MigrateAsync();
            var migrator = database.GetService<IMigrator>();
            var predecessor = (await database.Database.GetAppliedMigrationsAsync())
                .Single(migration => migration.EndsWith("_ApiResourceProofPolicy", StringComparison.Ordinal));
            await migrator.MigrateAsync(predecessor);
            Assert.Equal(predecessor, (await database.Database.GetAppliedMigrationsAsync()).Last());
            await database.Database.MigrateAsync();
            Assert.Empty(await database.Database.GetPendingMigrationsAsync());
            Assert.Empty(await database.TenantApiReplays.ToArrayAsync());
        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task TwoLiveHostsPauseOnlyTheMovingTenantAndBothReadTheNewRoute()
    {
        await using var issuer = new LocalIssuer();
        var destination = DisposableConnection("IDENTITYSERVER_POOLED_TEST_CONNECTION", "Dedicated", Guid.NewGuid().ToString("N"));
        await using var target = Tenant(destination, issuer.TenantId);
        try
        {
            await target.Database.MigrateAsync();
            await issuer.StartAsync(configuration: new Dictionary<string, string> { ["ConnectionStrings__Dedicated"] = destination });
            var replica = await issuer.StartReplicaAsync();
            var cookies = new CookieContainer();
            using var primary = new IssuerHttp(issuer.BaseUri, cookies);
            using var secondary = new IssuerHttp(replica, cookies, new Uri(issuer.BaseUri).Authority);
            using var unrelated = new IssuerHttp(replica, host: new Uri(issuer.BaseUri).Authority);
            await using var pooled = issuer.TenantDatabase();
            var member = await pooled.Users.AsNoTracking().SingleAsync();
            await using (var other = issuer.TenantDatabase(issuer.OtherTenantId))
            {
                var user = member with { TenantId = issuer.OtherTenantId };
                other.Users.Add(user);
                other.AdminRoleGrants.Add(new(Guid.NewGuid(), user.UserId, issuer.OtherTenantId,
                    AdminRoleGrant.TenantAdmin, [AdminRoleGrant.RegisterClient]));
                await other.SaveChangesAsync();
            }

            await SignInAsync(primary, issuer, issuer.Organization);
            await SignInAsync(unrelated, issuer, "u1-second");
            Assert.Equal("Example organization", await ReadOrganizationAsync(primary));
            Assert.Equal("Example organization", await ReadOrganizationAsync(secondary));

            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Pooled"] = pooled.Database.GetConnectionString(),
                ["ConnectionStrings:Dedicated"] = destination,
                ["ConnectionStrings:Maintenance:Pooled"] = pooled.Database.GetConnectionString(),
                ["ConnectionStrings:Maintenance:Dedicated"] = destination,
            }).Build();
            var clock = new MoveClock(DateTimeOffset.UtcNow);
            var instant = clock.GetUtcNow().AddMinutes(1);
            var operation = Guid.NewGuid();
            await using (var catalog = issuer.CatalogDatabase())
            await using (var lease = new TenantOperationLease(catalog))
            {
                var moves = new TenantMoveStore(catalog, lease, configuration, clock);
                Assert.NotNull(await moves.ApproveAsync(issuer.TenantId, operation, "Dedicated", instant, instant.AddHours(1), default));
                clock.UtcNow = instant.AddMinutes(1);
                Assert.NotNull(await moves.CloseAndDrainAsync(issuer.TenantId, operation, default));
            }

            Assert.Null(await ReadOrganizationAsync(primary));
            Assert.Null(await ReadOrganizationAsync(secondary));
            Assert.Equal("Second organization", await ReadOrganizationAsync(unrelated));

            await using (var catalog = issuer.CatalogDatabase())
            await using (var lease = new TenantOperationLease(catalog))
            {
                var moves = new TenantMoveStore(catalog, lease, configuration, clock);
                Assert.True(await moves.CopyAndCutOverAsync(issuer.TenantId, operation,
                    new(Guid.NewGuid(), System.Diagnostics.ActivityTraceId.CreateRandom().ToString()), default));
            }

            Assert.Equal("Example organization", await ReadOrganizationAsync(primary));
            Assert.Equal("Example organization", await ReadOrganizationAsync(secondary));
            Assert.Equal("Second organization", await ReadOrganizationAsync(unrelated));
        }
        finally
        {
            await issuer.DisposeAsync();
            await target.Database.EnsureDeletedAsync();
        }
    }

    private static async Task SignInAsync(IssuerHttp client, LocalIssuer issuer, string organization)
    {
        const string path = "/api/u1/admin/session";
        using var signedIn = await client.PostAsync(path,
            new { organization, email = issuer.Email, password = issuer.Password }, await client.GetTokenAsync(path));
        signedIn.EnsureSuccessStatusCode();
    }

    private static async Task<string?> ReadOrganizationAsync(IssuerHttp client)
    {
        using var response = await client.GetAsync("/api/u1/admin/session");
        using var payload = await IssuerHttp.ReadJsonAsync(response);
        return payload.RootElement.GetProperty("organization").GetString();
    }

    [Fact]
    public async Task AnIndependentCatalogLeaseCannotDrainAnAdmittedOperation()
    {
        var connection = DisposableConnection("IDENTITYSERVER_CATALOG_TEST_CONNECTION", "Drain", Guid.NewGuid().ToString("N"));
        var tenant = Guid.NewGuid();
        await using var catalog = Catalog(connection);
        try
        {
            await catalog.Database.MigrateAsync();
            await using var firstHost = Catalog(connection);
            await using var nextHost = Catalog(connection);
            await using var admitted = new TenantOperationLease(firstHost);
            await using var operatorLease = new TenantOperationLease(nextHost);
            Assert.True(await admitted.AcquireAsync(tenant, exclusive: false, default));
            Assert.False(await operatorLease.AcquireAsync(tenant, exclusive: true, default));
            await admitted.DisposeAsync();
            Assert.True(await operatorLease.AcquireAsync(tenant, exclusive: true, default));

            await using var otherHost = Catalog(connection);
            await using var otherLease = new TenantOperationLease(otherHost);
            Assert.True(await otherLease.AcquireAsync(Guid.NewGuid(), exclusive: false, default));
        }
        finally
        {
            await catalog.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task MoveFencesTheOldRouteAndPreservesTenantRecords()
    {
        var run = Guid.NewGuid().ToString("N");
        var catalogConnection = DisposableConnection("IDENTITYSERVER_CATALOG_TEST_CONNECTION", "Catalog", run);
        var sourceConnection = DisposableConnection("IDENTITYSERVER_POOLED_TEST_CONNECTION", "Pooled", run);
        var targetConnection = DisposableConnection("IDENTITYSERVER_POOLED_TEST_CONNECTION", "Dedicated", run);
        var tenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var operation = Guid.NewGuid();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Pooled"] = sourceConnection,
            ["ConnectionStrings:Dedicated"] = targetConnection,
            ["ConnectionStrings:Maintenance:Pooled"] = sourceConnection,
            ["ConnectionStrings:Maintenance:Dedicated"] = targetConnection,
        }).Build();

        await using var catalog = Catalog(catalogConnection);
        await using var source = Tenant(sourceConnection, tenant);
        await using var target = Tenant(targetConnection, tenant);
        try
        {
            await catalog.Database.MigrateAsync();
            await source.Database.MigrateAsync();
            await target.Database.MigrateAsync();

            catalog.Tenants.AddRange(
                new TenantRecord(tenant, "move-me", "Move me", TenantStatus.Active, IsolationTier.Pooled, null, "Pooled"),
                new TenantRecord(otherTenant, "stay-here", "Stay here", TenantStatus.Active, IsolationTier.Pooled, null, "Pooled"));
            await catalog.SaveChangesAsync();
            var subject = Guid.NewGuid();
            source.Users.Add(new(tenant, subject, "member@example.test", "MEMBER",
                IdentityServer.Domain.Identity.UserStatus.Active, IdentityServer.Domain.Identity.AccountKind.Human, null));
            await source.SaveChangesAsync();

            var clock = new MoveClock(DateTimeOffset.UtcNow);
            var startsAt = clock.GetUtcNow().AddMinutes(5);
            await using (var lease = new TenantOperationLease(catalog))
            {
                var moves = new TenantMoveStore(catalog, lease, config, clock);
                Assert.NotNull(await moves.ApproveAsync(tenant, operation, "Dedicated", startsAt, startsAt.AddHours(1), default));
                Assert.Null(await moves.CloseAndDrainAsync(tenant, operation, default));
            }

            clock.UtcNow = startsAt.AddMinutes(1);
            await using (var lease = new TenantOperationLease(catalog))
            {
                var moves = new TenantMoveStore(catalog, lease, config, clock);
                Assert.NotNull(await moves.CloseAndDrainAsync(tenant, operation, default));
            }

            await using (var nextHost = Catalog(catalogConnection))
            await using (var lease = new TenantOperationLease(nextHost))
            {
                var moves = new TenantMoveStore(nextHost, lease, config, clock);
                var actor = new AdministrativeActor(Guid.NewGuid(), System.Diagnostics.ActivityTraceId.CreateRandom().ToString());
                Assert.True(await moves.CopyAndCutOverAsync(tenant, operation, actor, default));
                Assert.True(await moves.CopyAndCutOverAsync(tenant, operation, actor, default));
            }

            Assert.True((await source.WriteFences.AsNoTracking().SingleAsync()).Closed);
            Assert.False((await target.WriteFences.AsNoTracking().SingleAsync()).Closed);
            Assert.Equal(subject, (await target.Users.AsNoTracking().SingleAsync()).UserId);
            var routes = await catalog.Tenants.AsNoTracking().ToDictionaryAsync(row => row.TenantId);
            Assert.Equal("Dedicated", routes[tenant].ConnectionReference);
            Assert.Equal(TenantStatus.Active, routes[tenant].Status);
            Assert.Equal("Pooled", routes[otherTenant].ConnectionReference);
            Assert.NotNull(await catalog.AdministrativeAudit.SingleAsync(row => row.TenantId == tenant));
        }
        finally
        {
            await target.Database.EnsureDeletedAsync();
            await source.Database.EnsureDeletedAsync();
            await catalog.Database.EnsureDeletedAsync();
        }
    }

    private static CatalogDbContext Catalog(string connection) =>
        new(new DbContextOptionsBuilder<CatalogDbContext>().UseSqlServer(connection).Options);

    private static TenantDbContext Tenant(string connection, Guid tenant)
    {
        var binding = new TenantBinding();
        binding.Bind(tenant, connection);
        return new(new DbContextOptionsBuilder<TenantDbContext>().UseSqlServer(connection).Options, binding);
    }

    private static string DisposableConnection(string variable, string role, string run)
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(variable)
            ?? throw new InvalidOperationException($"Set {variable} for disposable local SQL fixtures."));
        if (connection.DataSource is not ("localhost" or "127.0.0.1" or ".") ||
            !string.IsNullOrEmpty(connection.AttachDBFilename))
        {
            throw new InvalidOperationException("U4 fixtures use local, separately named disposable databases.");
        }

        connection.InitialCatalog = $"IdentityServer_U4_Test_{role}_{run}";
        return connection.ConnectionString;
    }

    private sealed class MoveClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}

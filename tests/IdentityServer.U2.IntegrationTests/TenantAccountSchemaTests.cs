using System.Text.Json;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace IdentityServer.U2.IntegrationTests;

public sealed class TenantAccountSchemaTests
{
    [Fact]
    public async Task UpgradesPopulatedU1AndPreservesCompatibleWrites()
    {
        await using var fixture = new AutoDisposeFixture();
        var tenant = Guid.NewGuid();
        var subject = Guid.NewGuid();
        await using var database = fixture.Sql.Open(tenant);
        await database.GetService<IMigrator>().MigrateAsync(AccountSqlFixture.InitialTenant);
        await InsertU1UserAsync(database, tenant, subject, "legacy@example.test", "LEGACY");

        await database.Database.MigrateAsync();
        var legacy = await database.Users.SingleAsync(user => user.UserId == subject);
        Assert.Equal("u1-verifier", legacy.CredentialReference);
        Assert.Equal(0, legacy.CredentialVersion);
        Assert.Equal(0, legacy.FailedCredentialAttempts);
        Assert.Null(legacy.LockoutUntil);

        await InsertU1UserAsync(database, tenant, Guid.NewGuid(), "compatible@example.test", "COMPATIBLE");
        Assert.Equal(0, (await database.Users.SingleAsync(user => user.UserName == "COMPATIBLE")).CredentialVersion);
        Assert.False(database.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task DuplicateLegacyEmailStopsExpansionWithoutRetiringAnyAccount()
    {
        await using var fixture = new AutoDisposeFixture();
        var tenant = Guid.NewGuid();
        await using var database = fixture.Sql.Open(tenant);
        await database.GetService<IMigrator>().MigrateAsync(AccountSqlFixture.InitialTenant);
        await InsertU1UserAsync(database, tenant, Guid.NewGuid(), "duplicate@example.test", "FIRST");
        await InsertU1UserAsync(database, tenant, Guid.NewGuid(), " DUPLICATE@example.test ", "SECOND");

        var error = await Assert.ThrowsAsync<SqlException>(() => database.Database.MigrateAsync());
        Assert.Equal(50001, error.Number);
        Assert.Equal(2, await database.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM [Users] WHERE [TenantId] = {tenant}").SingleAsync());
        Assert.Equal(AccountSqlFixture.InitialTenant, Assert.Single(await database.Database.GetAppliedMigrationsAsync()));
    }

    [Fact]
    public async Task TenantEmailUniquenessAllowsAnIdenticalAddressInAnotherTenant()
    {
        await using var fixture = new AutoDisposeFixture();
        var tenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var subject = Guid.NewGuid();
        await using var database = fixture.Sql.Open(tenant);
        await database.Database.MigrateAsync();
        database.Users.Add(new(tenant, subject, "invitee@example.test", "FIRST", UserStatus.Invited, AccountKind.Human, null));
        await database.SaveChangesAsync();

        await using var other = fixture.Sql.Open(otherTenant);
        other.Users.Add(new(otherTenant, subject, "invitee@example.test", "FIRST", UserStatus.Invited, AccountKind.Human, null));
        await other.SaveChangesAsync();
        database.Users.Add(new(tenant, Guid.NewGuid(), " INVITEE@example.test ", "SECOND", UserStatus.Invited, AccountKind.Human, null));
        await Assert.ThrowsAsync<DbUpdateException>(() => database.SaveChangesAsync());
        Assert.Equal(otherTenant, (await other.Users.SingleAsync()).TenantId);
    }

    [Fact]
    public async Task InvitationCannotReferenceAnAccountFromAnotherTenant()
    {
        await using var fixture = new AutoDisposeFixture();
        var tenant = Guid.NewGuid();
        var foreignTenant = Guid.NewGuid();
        var foreignSubject = Guid.NewGuid();
        await using var foreign = fixture.Sql.Open(foreignTenant);
        await foreign.Database.MigrateAsync();
        foreign.Users.Add(new(foreignTenant, foreignSubject, "invitee@example.test", "INVITEE", UserStatus.Invited, AccountKind.Human, null));
        await foreign.SaveChangesAsync();

        await using var local = fixture.Sql.Open(tenant);
        local.Invitations.Add(new(tenant, Guid.NewGuid(), "invitee@example.test", foreignSubject,
            DateTimeOffset.UtcNow.AddMinutes(5), "fixture-verifier"));
        await Assert.ThrowsAsync<DbUpdateException>(() => local.SaveChangesAsync());
    }

    [Fact]
    public async Task OnlyOneScopeCanConsumeTheSamePendingProof()
    {
        await using var fixture = new AutoDisposeFixture();
        var tenant = Guid.NewGuid();
        var user = Guid.NewGuid();
        var operation = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using var database = fixture.Sql.Open(tenant);
        await database.Database.MigrateAsync();
        database.Users.Add(new(tenant, user, "user@example.test", "USER", UserStatus.Active, AccountKind.Human, "fixture"));
        database.AccountProofs.Add(new(tenant, user, operation, AccountProofPurpose.ResetPassword,
            "protected-binding", "protected-verifier", now.AddMinutes(5)));
        await database.SaveChangesAsync();

        await using var other = fixture.Sql.Open(tenant);
        var results = await Task.WhenAll(Consume(database), Consume(other));
        Assert.Equal([0, 1], results.Order());

        Task<int> Consume(TenantDbContext context) => context.AccountProofs
            .Where(proof => proof.OperationId == operation && proof.UserId == user &&
                proof.Status == AccountProofStatus.Pending && proof.ExpiresAt > now)
            .ExecuteUpdateAsync(update => update.SetProperty(proof => proof.Status, AccountProofStatus.Consumed));
    }

    [Fact]
    public void LegacySessionHasVersionZeroOnlyWithAnIdentifiableBinding()
    {
        var now = DateTimeOffset.UtcNow;
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var original = new { SessionId = Guid.NewGuid(), TenantId = tenantId, UserId = userId,
            Status = SessionStatus.Active, Expiry = now.AddMinutes(5) };
        var session = JsonSerializer.Deserialize<SharedSession>(JsonSerializer.Serialize(original))!;

        Assert.Equal(0, session.CredentialVersion);
        Assert.Equal(AuthenticationAssurance.Unknown, session.Assurance);
        Assert.True(session.IsUsable(tenantId, userId, now));
        Assert.False((session with { SessionId = Guid.Empty }).IsUsable(tenantId, userId, now));
        Assert.False((session with { AbsoluteExpiresAt = now }).IsUsable(tenantId, userId, now));
        Assert.False(session.IsUsable(Guid.NewGuid(), userId, now));
    }

    private static Task InsertU1UserAsync(TenantDbContext database, Guid tenant, Guid user, string email, string username) =>
        database.Database.ExecuteSqlAsync($"""
            INSERT INTO [Users] ([TenantId], [UserId], [Email], [UserName], [Status], [AccountKind], [CredentialReference])
            VALUES ({tenant}, {user}, {email}, {username}, 0, 0, 'u1-verifier')
            """);

    private sealed class AutoDisposeFixture : IAsyncDisposable
    {
        public AccountSqlFixture Sql { get; } = new();
        public ValueTask DisposeAsync() => new(Sql.DisposeAsync());
    }
}

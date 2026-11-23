using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;

namespace IdentityServer.U1.IntegrationTests;

public sealed class RepositoryTests(SqlFixture fixture) : IClassFixture<SqlFixture>
{
    [Fact]
    public async Task ConcurrentRegistrationHasOneWinnerAndStoresOnlyTheVerifier()
    {
        var tenantId = Guid.NewGuid();
        var registration = new ConfidentialClientRegistration(tenantId, "synthetic-client", "Synthetic client",
            [new Uri("https://localhost:7444/signin-oidc")], [], ["test-api"]);
        await using var first = fixture.OpenScope(tenantId);
        await using var second = fixture.OpenScope(tenantId);
        var firstStore = first.ServiceProvider.GetRequiredService<IClientRegistry>();
        var secondStore = second.ServiceProvider.GetRequiredService<IClientRegistry>();

        var outcomes = await Task.WhenAll(firstStore.TryRegisterAsync(registration, default),
            secondStore.TryRegisterAsync(registration, default));
        var winner = Assert.Single(outcomes, static result => result is not null);

        await using var read = fixture.OpenScope(tenantId);
        var database = read.ServiceProvider.GetRequiredService<TenantDbContext>();
        var stored = await database.Applications.AsNoTracking().SingleAsync(item => item.Id == winner!.ApplicationId);
        Assert.NotNull(stored.ClientSecret);
        Assert.NotEqual(winner!.Secret, stored.ClientSecret);
        var manager = read.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        Assert.True(await manager.ValidateClientSecretAsync(stored, winner.Secret));
        Assert.Null(await read.ServiceProvider.GetRequiredService<IClientRegistry>().TryRegisterAsync(registration, default));
    }

    [Fact]
    public async Task ScopedExportAndErasurePreserveOtherSubjectsAndTenants()
    {
        var tenant = Guid.NewGuid();
        var secondTenant = Guid.NewGuid();
        var subject = Guid.NewGuid();
        var unrelatedSubject = Guid.NewGuid();

        await SeedSubject(tenant, subject, "first");
        await SeedSubject(secondTenant, subject, "second");
        await SeedSubject(tenant, unrelatedSubject, "unrelated");

        await using var scope = fixture.OpenScope(tenant);
        var store = scope.ServiceProvider.GetRequiredService<IAuthorizationSubjectData>();
        var request = new VerifiedSubjectRequest(Guid.NewGuid(), tenant, subject);
        var page = await store.ExportAsync(request, null, default);
        Assert.Equal(3, page.Records.Count);
        Assert.Null(page.NextCursor);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            store.ExportAsync(request with { TenantId = secondTenant }, null, default));

        var erasure = await store.EraseAsync(request, DateTime.UtcNow, default);
        Assert.Equal(request.RequestId, erasure.RequestId);
        Assert.Equal(0, erasure.GrantsRemoved);
        Assert.Equal(1, erasure.TokensRemoved);
        Assert.True(erasure.RetainedRecords);
        Assert.Equal(0, (await store.EraseAsync(request, DateTime.UtcNow, default)).TokensRemoved);
        Assert.Equal(2, (await store.ExportAsync(request, null, default)).Records.Count);
        Assert.Equal(3, (await store.ExportAsync(request with { SubjectId = unrelatedSubject }, null, default)).Records.Count);
        await using var other = fixture.OpenScope(secondTenant);
        Assert.Equal(3, (await other.ServiceProvider.GetRequiredService<IAuthorizationSubjectData>()
            .ExportAsync(request with { TenantId = secondTenant }, null, default)).Records.Count);
    }

    private async Task SeedSubject(Guid tenant, Guid subject, string name)
    {
        await using var scope = fixture.OpenScope(tenant);
        var database = scope.ServiceProvider.GetRequiredService<TenantDbContext>();
        database.Users.Add(new TenantUser(tenant, subject, $"{name}@example.test", name.ToUpperInvariant(),
            UserStatus.Active, AccountKind.Human, "synthetic-verifier"));
        var grant = new TenantGrant
        {
            Id = Guid.NewGuid(), TenantId = tenant, UserId = subject,
            Subject = subject.ToString(), Status = OpenIddictConstants.Statuses.Valid,
        };
        database.Grants.Add(grant);
        database.Tokens.AddRange(Token(grant, DateTime.UtcNow.AddDays(-1)), Token(grant, DateTime.UtcNow.AddDays(1)));
        await database.SaveChangesAsync();
    }

    private static TenantToken Token(TenantGrant grant, DateTime expiry) => new()
    {
        Id = Guid.NewGuid(), TenantId = grant.TenantId, Authorization = grant,
        Subject = grant.Subject, ExpirationDate = expiry, Payload = "not-for-export",
    };
}

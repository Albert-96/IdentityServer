using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Application.Tenants;
using IdentityServer.Domain.Identity;
using IdentityServer.Domain.Tenants;

namespace IdentityServer.U1.Tests;

internal sealed class FixtureCatalog : ITenantCatalog
{
    public static readonly TenantRecord Tenant = new(Guid.NewGuid(), "sample", "Sample", TenantStatus.Active, IsolationTier.Pooled, null, "Pooled");
    public IReadOnlyList<TenantRecord> DomainMatches { get; init; } = [Tenant];
    public TenantRecord? SlugMatch { get; init; } = Tenant;
    public bool Unavailable { get; init; }

    public Task<TenantRecord?> FindByIdAsync(Guid tenantId, CancellationToken cancellationToken) =>
        Task.FromResult(SlugMatch?.TenantId == tenantId ? SlugMatch : null);

    public Task<TenantRecord?> FindBySlugAsync(string slug, CancellationToken cancellationToken) =>
        Task.FromResult(SlugMatch?.Slug == slug ? SlugMatch : null);

    public Task<IReadOnlyList<TenantRecord>> FindActiveByDomainAsync(string domain, CancellationToken cancellationToken) =>
        Unavailable
            ? Task.FromException<IReadOnlyList<TenantRecord>>(new InvalidOperationException("Fixture catalog unavailable."))
            : Task.FromResult(domain == "example.test" ? DomainMatches : []);
}

internal sealed class FixtureAccounts : ITenantAccounts
{
    public static readonly TenantUser User = new(FixtureCatalog.Tenant.TenantId, Guid.NewGuid(), "test@example.test",
        "TEST@EXAMPLE.TEST", UserStatus.Active, AccountKind.Human, "fixture-verifier");

    public TenantUser? Result { get; init; } = User;
    public bool Allowed { get; init; } = true;

    public Task<TenantUser?> FindByNameAsync(Guid tenantId, string normalizedName, CancellationToken cancellationToken) =>
        Task.FromResult(Result?.UserName == normalizedName ? Result : null);

    public Task<TenantUser?> FindByIdAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Result?.UserId == userId ? Result : null);

    public Task<bool> HasRegistrationPermissionAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Allowed && Result?.TenantId == tenantId && Result.UserId == userId);
}

internal sealed class FixtureCredentialVerifier : ICredentialVerifier
{
    public TenantUser? VerifiedUser { get; private set; }

    public bool Verify(TenantUser? user, string credential)
    {
        VerifiedUser = user;
        return credential == "fixture-password";
    }
}

internal sealed class FixtureClientRegistry : IClientRegistry
{
    public static readonly ClientPolicy Client = new(Guid.NewGuid(), FixtureCatalog.Tenant.TenantId, "sample-client", "Sample Client",
        true, ["https://localhost:7444/signin-oidc"], [], ["authorization_code"], ["sample.read"]);
    public ClientPolicy? Policy { get; init; } = Client;
    public bool Duplicate { get; init; }
    public ConfidentialClientRegistration? LastRegistration { get; private set; }

    public Task<ClientPolicy?> FindAsync(Guid tenantId, string clientId, CancellationToken cancellationToken) =>
        Task.FromResult(Policy?.ClientId == clientId ? Policy : null);

    public Task<IReadOnlyDictionary<string, string>> ReadScopeAudiencesAsync(Guid tenantId, string[] scopes, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { ["sample.read"] = "sample-api" });

    public Task<RegisteredConfidentialClient?> TryRegisterAsync(
        ConfidentialClientRegistration registration, CancellationToken cancellationToken)
    {
        LastRegistration = registration;
        return Task.FromResult(Duplicate ? null : new RegisteredConfidentialClient(Guid.NewGuid(), registration.ClientId, "synthetic-secret"));
    }
}

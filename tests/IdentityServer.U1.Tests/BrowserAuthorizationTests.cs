using IdentityServer.Application.Authorization;
using IdentityServer.Domain.Authorization;

namespace IdentityServer.U1.Tests;

public sealed class BrowserAuthorizationTests
{
    private static readonly Guid Tenant = FixtureCatalog.Tenant.TenantId;
    private readonly BrowserAuthorization authorization = new(new FixtureClientRegistry(), TimeProvider.System);

    [Fact]
    public async Task PendingRequestPreservesCallbackAndScopes()
    {
        var request = Pending();
        var result = await authorization.MatchClientAsync(Tenant, request, default);
        Assert.Equal(FixtureClientRegistry.Client, result);
        Assert.Equal("original-state", request.State);
        Assert.Equal("original-nonce", request.Nonce);
    }

    [Fact]
    public void ConsentExemptionRequiresFirstPartyAndTenantPermission()
    {
        var client = FixtureClientRegistry.Client;
        var approved = new HashSet<string> { client.ClientId };
        Assert.True(BrowserAuthorization.IsConsentExempt(client, approved));
        Assert.False(BrowserAuthorization.IsConsentExempt(client with { FirstParty = false }, approved));
        Assert.False(BrowserAuthorization.IsConsentExempt(client with { ScopeConsentRequired = true }, approved));
        Assert.False(BrowserAuthorization.IsConsentExempt(client, new HashSet<string>()));
    }

    [Fact]
    public async Task UnusableS256ChallengeCannotMatch()
    {
        var request = Pending() with { CodeChallenge = "short" };
        Assert.Null(await authorization.MatchClientAsync(Tenant, request, default));
    }

    [Fact]
    public async Task ExpiredRequestCannotMatch() =>
        Assert.Null(await authorization.MatchClientAsync(Tenant, Pending() with { Expiry = DateTimeOffset.UtcNow.AddSeconds(-1) }, default));

    [Fact]
    public void BoundSessionRequiresExactSessionAndSubject()
    {
        var session = RegistrationPermissionTests.Active();
        var request = Pending() with { TenantId = Tenant, UserId = session.UserId, SessionId = session.SessionId };
        Assert.True(BrowserAuthorization.IsBoundToSession(request, session, DateTimeOffset.UtcNow));
        Assert.False(BrowserAuthorization.IsBoundToSession(request, session with { UserId = Guid.NewGuid() }, DateTimeOffset.UtcNow));
        Assert.False(BrowserAuthorization.IsBoundToSession(request, session with { SessionId = Guid.NewGuid() }, DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task ReplayedRequestCannotMatch() =>
        Assert.Null(await authorization.MatchClientAsync(Tenant, Pending() with { Status = BrowserRequestStatus.Redeemed }, default));

    [Fact]
    public async Task NearMatchCallbackIsDenied() =>
        Assert.Null(await authorization.MatchClientAsync(Tenant, Pending() with { RedirectUri = "https://localhost:7444/signin-oidc/" }, default));

    [Fact]
    public async Task RequestCannotBeMovedToAnotherTenant()
    {
        var originalTenant = Guid.NewGuid();
        Assert.Null(await authorization.MatchClientAsync(Tenant, Pending() with { TenantId = originalTenant }, default));
    }

    private static BrowserAuthorizationRequest Pending() =>
        new(Guid.NewGuid(), "sample-client", "https://localhost:7444/signin-oidc", new string('A', 43),
            ["openid", "sample.read"], "original-state", "original-nonce", DateTimeOffset.UtcNow.AddMinutes(2));
}

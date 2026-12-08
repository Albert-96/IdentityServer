using System.Security.Claims;
using IdentityServer.Application.Authorization;
using IdentityServer.Domain.Authorization;

namespace IdentityServer.U3.Tests;

public sealed class ResourceTokenAuthorizationTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private const string Audience = "resource";
    private const string Scope = "sample.read";

    [Theory]
    [InlineData("user", OAuthSubjectKind.User, true)]
    [InlineData("service", OAuthSubjectKind.User, false)]
    [InlineData("user", OAuthSubjectKind.Service, false)]
    [InlineData("service", OAuthSubjectKind.Service, true)]
    [InlineData(null, OAuthSubjectKind.User, false)]
    public async Task EnforcesValidatedSubjectKind(string? actual, OAuthSubjectKind expected, bool allowed)
    {
        Assert.Equal(allowed, await CheckAsync(Principal(actual), new(Tenant, Audience, Scope, expected)));
    }

    [Fact]
    public async Task DeniesWrongTenantScopeOrAudience()
    {
        var principal = Principal("user");
        var policy = new ResourceTokenPolicy(Tenant, Audience, Scope, OAuthSubjectKind.User);

        Assert.False(await CheckAsync(principal, policy with { TenantId = Guid.NewGuid() }));
        Assert.False(await CheckAsync(principal, policy with { RequiredScope = "different" }));
        Assert.False(await CheckAsync(principal, policy with { Audience = "different" }));
    }

    [Fact]
    public async Task RequiredProofAndProofBoundTokensAreDeniedWithBearerAuthentication()
    {
        var policy = new ResourceTokenPolicy(Tenant, Audience, Scope, OAuthSubjectKind.User);
        Assert.False(await CheckAsync(Principal("user"), policy with { RequireDPoP = true }));
        Assert.False(await CheckAsync(Principal("user", true), policy));
    }

    private static Task<bool> CheckAsync(ClaimsPrincipal principal, ResourceTokenPolicy policy) =>
        new ResourceTokenAuthorization(new DPoPProofValidator(new RejectReplay(), TimeProvider.System))
            .AllowsAsync(principal, policy, "Bearer", "token", null, "GET", null, default);

    private static ClaimsPrincipal Principal(string? kind, bool bound = false)
    {
        var id = Guid.NewGuid().ToString("D");
        var claims = new ClaimsIdentity([
            new("sub", kind == "service" ? $"client:{id}" : id),
            new("tenant_id", Tenant.ToString()),
            new("aud", Audience),
            new("scope", Scope),
        ], "validated");
        if (kind is not null)
        {
            claims.AddClaim(new Claim("subject_kind", kind));
        }

        if (bound)
        {
            claims.AddClaim(new Claim("cnf", """{"jkt":"bound"}"""));
        }

        return new ClaimsPrincipal(claims);
    }

    private sealed class RejectReplay : IDPoPReplayStore
    {
        public Task<bool> TryReserveAsync(string proofKey, string proofId, TimeSpan lifetime, CancellationToken cancellationToken) =>
            Task.FromResult(false);
    }
}

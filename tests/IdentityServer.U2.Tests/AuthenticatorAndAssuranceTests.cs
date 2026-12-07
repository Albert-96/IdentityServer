using System.Text;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Authorization;

namespace IdentityServer.U2.Tests;

public sealed class AuthenticatorAndAssuranceTests
{
    [Theory]
    [InlineData("287082", -1, 1)]
    [InlineData("287082", 1, -1)]
    [InlineData("123456", -1, -1)]
    [InlineData("abcdef", -1, -1)]
    public void TotpCreditsOnlyAVerifiedUnusedStep(string code, long previous, long expected)
    {
        var secret = Encoding.ASCII.GetBytes("12345678901234567890");
        var accepted = AccountFactors.AcceptedTotpStep(secret, code, DateTimeOffset.FromUnixTimeSeconds(59),
            previous < 0 ? null : previous);
        Assert.Equal(expected < 0 ? null : expected, accepted);
    }

    [Fact]
    public void TenantAndClientPolicyUseTheStrongerRequirement()
    {
        var tenant = Guid.NewGuid();
        var client = Guid.NewGuid();
        var policies = new AccountPolicies(AccountPolicy.Default, new Dictionary<Guid, AccountPolicy>(),
            new Dictionary<(Guid, Guid), AuthenticationAssurance> { [(tenant, client)] = AuthenticationAssurance.MultiFactor },
            new HashSet<string>());
        Assert.Equal(AuthenticationAssurance.Primary, policies.RequiredAssurance(tenant, null));
        Assert.Equal(AuthenticationAssurance.MultiFactor, policies.RequiredAssurance(tenant, client));
        Assert.Equal(AuthenticationAssurance.Primary, policies.RequiredAssurance(Guid.NewGuid(), client));
    }

    [Fact]
    public void ReusedSessionKeepsOriginalAuthenticationTimeAndAssurance()
    {
        var fixture = new PolicyFixture();
        var service = fixture.Sessions;
        var session = service.Mint(fixture.Owner, AuthenticationAssurance.Primary, 0);
        Assert.False(service.Satisfies(session, AuthenticationAssurance.MultiFactor, null));
        Assert.True(service.Satisfies(session, AuthenticationAssurance.Primary, TimeSpan.Zero));
        fixture.Clock.Now = fixture.Clock.Now.AddMinutes(1);
        Assert.False(service.Satisfies(session, AuthenticationAssurance.Primary, TimeSpan.Zero));
    }
}

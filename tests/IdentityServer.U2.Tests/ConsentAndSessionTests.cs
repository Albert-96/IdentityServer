using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Domain.Authorization;

namespace IdentityServer.U2.Tests;

public sealed class ConsentAndSessionTests
{
    [Theory]
    [InlineData("valid", true)]
    [InlineData("extra-scope", false)]
    [InlineData("foreign-client", false)]
    [InlineData("stale-session", false)]
    public async Task ConsentRequiresAnOwnedCurrentSessionAndExactClientPolicy(string scenario, bool expected)
    {
        var fixture = new PolicyFixture();
        var client = new ClientPolicy(Guid.NewGuid(), fixture.Owner.TenantId, "test", null, false,
            ["https://app.example.test/callback"], [], ["authorization_code"], ["profile"]);
        var session = fixture.Sessions.Mint(fixture.Owner, AuthenticationAssurance.Primary, 0);
        var request = new BrowserAuthorizationRequest(Guid.NewGuid(), client.ClientId, client.RedirectUris[0],
            new string('A', 43), ["openid", "profile"], null, null, fixture.Clock.Now.AddMinutes(5),
            client.TenantId, client.ApplicationId, fixture.Owner.UserId, session.SessionId);
        switch (scenario)
        {
            case "extra-scope": request = request with { Scopes = ["privileged"] }; break;
            case "foreign-client": client = client with { TenantId = Guid.NewGuid() }; break;
            case "stale-session": fixture.Account.CredentialVersion++; break;
        }

        var grants = new AccountConsentService(fixture.Shared, fixture.Sessions, fixture.Clock);
        Assert.Equal(expected, await grants.ApproveAsync(session, client, request, default));
        Assert.Equal(expected ? 1 : 0, fixture.Shared.Consent.Count);
    }

    [Fact]
    public async Task RevocationTargetsOnlyTheSelectedSessionAndItsRefreshRecords()
    {
        var fixture = new PolicyFixture();
        var service = fixture.Sessions;
        var current = service.Mint(fixture.Owner, AuthenticationAssurance.MultiFactor, 0);
        var remote = service.Mint(fixture.Owner, AuthenticationAssurance.Primary, 0);
        await fixture.Shared.StoreSessionAsync(current);
        await fixture.Shared.StoreSessionAsync(remote);
        Assert.True(await service.RevokeAsync(current, remote.SessionId, default));
        Assert.Equal(remote.SessionId, Assert.Single(fixture.Shared.SessionRevocations));
        var remaining = Assert.IsType<AccountSessionPage>(await service.ReadAsync(current, null, default));
        Assert.Equal(current.SessionId, Assert.Single(remaining.Sessions).SessionId);
    }

    [Fact]
    public void SessionIsUnusableAtEitherExpiryBoundary()
    {
        var fixture = new PolicyFixture();
        var session = fixture.Sessions.Mint(fixture.Owner, AuthenticationAssurance.Primary, 0);
        Assert.True(session.IsUsable(fixture.Owner.TenantId, fixture.Owner.UserId, session.IdleExpiresAt!.Value.AddTicks(-1)));
        Assert.False(session.IsUsable(fixture.Owner.TenantId, fixture.Owner.UserId, session.IdleExpiresAt.Value));
        Assert.False((session with { IdleExpiresAt = null }).IsUsable(
            fixture.Owner.TenantId, fixture.Owner.UserId, session.AbsoluteExpiresAt!.Value));
    }
}

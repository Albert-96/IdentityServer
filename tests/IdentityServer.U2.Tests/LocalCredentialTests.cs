using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;

namespace IdentityServer.U2.Tests;

public sealed class LocalCredentialTests
{
    [Theory]
    [InlineData(UserStatus.Active, AccountKind.Human, true)]
    [InlineData(UserStatus.Invited, AccountKind.Human, false)]
    [InlineData(UserStatus.Disabled, AccountKind.Human, false)]
    [InlineData(UserStatus.Active, AccountKind.PlatformSupport, false)]
    public async Task PasswordDecisionRequiresActiveHumanMembership(UserStatus status, AccountKind kind, bool allowed)
    {
        var fixture = new PolicyFixture();
        fixture.Account = fixture.Account with { Status = status, AccountKind = kind, CredentialVersion = 7 };
        var result = await new LocalCredentials(fixture, new Verifier()).CheckAsync(
            fixture.Owner.TenantId, fixture.Account.Email, "fixture", default);
        Assert.Equal(allowed, result.Authenticated);
        Assert.Equal(allowed ? 7L : null, result.CredentialVersion);
    }

    [Fact]
    public async Task LockoutEndsExactlyAtTheDeadline()
    {
        var fixture = new PolicyFixture();
        fixture.Account.LockoutUntil = fixture.Clock.Now.AddSeconds(1);
        var credentials = new LocalCredentials(fixture, new Verifier(), clock: fixture.Clock);
        Assert.False((await credentials.CheckAsync(fixture.Owner.TenantId, fixture.Account.Email, "fixture", default)).Authenticated);
        fixture.Clock.Now = fixture.Account.LockoutUntil.Value;
        Assert.True((await credentials.CheckAsync(fixture.Owner.TenantId, fixture.Account.Email, "fixture", default)).Authenticated);
    }

    [Fact]
    public async Task WrongPasswordAndMatchingNameInOtherTenantNeverAuthenticate()
    {
        var fixture = new PolicyFixture();
        var credentials = new LocalCredentials(fixture, new Verifier());
        Assert.False((await credentials.CheckAsync(fixture.Owner.TenantId, fixture.Account.Email, "wrong", default)).Authenticated);
        Assert.Equal(new CredentialDecision(false, null),
            await credentials.CheckAsync(Guid.NewGuid(), fixture.Account.Email, "fixture", default));
    }

    [Fact]
    public void NewPasswordsMustMeetPolicyAndAvoidApprovedBreachDigests()
    {
        var fixture = new PolicyFixture();
        Assert.False(fixture.Policies.AllowsPassword(fixture.Owner.TenantId, "too short"));
        Assert.False(fixture.Policies.AllowsPassword(fixture.Owner.TenantId, "known leaked credential"));
        Assert.True(fixture.Policies.AllowsPassword(fixture.Owner.TenantId, "a valid fixture passphrase"));
    }

    private sealed class Verifier : ICredentialVerifier
    {
        public bool Verify(TenantUser? user, string credential) => user is not null && credential == "fixture";
    }
}

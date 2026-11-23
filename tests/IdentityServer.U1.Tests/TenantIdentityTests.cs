using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;

namespace IdentityServer.U1.Tests;

public sealed class TenantIdentityTests
{
    private static readonly TenantUser Account = FixtureAccounts.User;

    [Fact]
    public async Task ActiveLocalCredentialReturnsAuthorizedSubject()
    {
        var credentials = new LocalCredentials(new FixtureAccounts(), new FixtureCredentialVerifier());
        var result = await credentials.CheckAsync(Account.TenantId, Account.Email, "fixture-password", default);
        Assert.True(result.Authenticated);
        Assert.Equal(Account.UserId, result.KnownActor);
    }

    [Fact]
    public async Task InvalidSecretFails()
    {
        var credentials = new LocalCredentials(new FixtureAccounts(), new FixtureCredentialVerifier());
        Assert.False((await credentials.CheckAsync(Account.TenantId, Account.Email, "wrong", default)).Authenticated);
    }

    [Fact]
    public async Task DisabledUserFails()
    {
        var credentials = new LocalCredentials(
            new FixtureAccounts { Result = Account with { Status = UserStatus.Disabled } }, new FixtureCredentialVerifier());
        Assert.False((await credentials.CheckAsync(Account.TenantId, Account.Email, "fixture-password", default)).Authenticated);
    }

    [Fact]
    public async Task AUserFromAnotherTenantIsNeverVerified()
    {
        var verifier = new FixtureCredentialVerifier();
        var credentials = new LocalCredentials(new FixtureAccounts(), verifier);
        Assert.Equal(new CredentialDecision(false, null), await credentials.CheckAsync(Guid.NewGuid(), Account.Email, "fixture-password", default));
        Assert.Null(verifier.VerifiedUser);
    }

    [Fact]
    public async Task UnknownIdentityFailsWithNoActor()
    {
        var credentials = new LocalCredentials(new FixtureAccounts(), new FixtureCredentialVerifier());
        Assert.Equal(new CredentialDecision(false, null),
            await credentials.CheckAsync(Account.TenantId, "unknown@example.test", "fixture-password", default));
    }
}

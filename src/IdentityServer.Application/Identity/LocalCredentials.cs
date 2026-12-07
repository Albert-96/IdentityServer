using IdentityServer.Domain.Identity;

namespace IdentityServer.Application.Identity;

public interface ICredentialVerifier
{
    bool Verify(TenantUser? user, string credential);
}

public sealed record CredentialDecision(bool Authenticated, Guid? KnownActor)
{
    public long? CredentialVersion { get; init; }
}

public sealed class LocalCredentials(ITenantAccounts accounts, ICredentialVerifier verifier,
    IAccountAuthenticationStore? store = null, AccountPolicies? policies = null, TimeProvider? clock = null)
{
    public async Task<CredentialDecision> CheckAsync(
        Guid tenantId, string? email, string? password, CancellationToken cancellationToken)
    {
        if (email is not { Length: > 0 and <= 254 } || password is not { Length: > 0 and <= 1024 })
        {
            return new CredentialDecision(false, null);
        }

        var user = await accounts.FindByEmailAsync(tenantId, email.Trim().ToUpperInvariant(), cancellationToken);
        var sameTenant = user?.TenantId == tenantId;
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var eligible = sameTenant && user is { Status: UserStatus.Active, AccountKind: AccountKind.Human,
            CredentialReference.Length: > 0 } && (user.LockoutUntil is null || user.LockoutUntil <= now);
        var valid = verifier.Verify(eligible ? user : null, password);
        if (!eligible)
        {
            return new CredentialDecision(false, sameTenant ? user?.UserId : null);
        }

        var policy = policies?.Resolve(tenantId) ?? AccountPolicy.Default;
        var recorded = store is null || await store.RecordPasswordAttemptAsync(user!, now, valid, policy.MaximumFailures,
            policy.LockoutDuration, cancellationToken);
        return valid && recorded
            ? new CredentialDecision(true, user!.UserId) { CredentialVersion = user.CredentialVersion }
            : new CredentialDecision(false, user!.UserId);
    }
}

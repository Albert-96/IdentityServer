using IdentityServer.Domain.Identity;

namespace IdentityServer.Application.Identity;

public interface ICredentialVerifier
{
    bool Verify(TenantUser? user, string credential);
}

public sealed record CredentialDecision(bool Authenticated, Guid? KnownActor);

public sealed class LocalCredentials(ITenantAccounts accounts, ICredentialVerifier verifier)
{
    public async Task<CredentialDecision> CheckAsync(
        Guid tenantId, string? email, string? password, CancellationToken cancellationToken)
    {
        if (email is not { Length: > 0 and <= 254 } || password is not { Length: > 0 and <= 1024 })
        {
            return new CredentialDecision(false, null);
        }

        var user = await accounts.FindByNameAsync(tenantId, email.Trim().ToUpperInvariant(), cancellationToken);
        var sameTenant = user?.TenantId == tenantId;
        // Check the dummy verifier for unknown accounts and never verify another tenant's credential.
        var valid = verifier.Verify(sameTenant ? user : null, password);
        var authorized = sameTenant && user?.Status == UserStatus.Active && user.AccountKind == AccountKind.Human && valid;
        return new CredentialDecision(authorized, sameTenant ? user?.UserId : null);
    }
}

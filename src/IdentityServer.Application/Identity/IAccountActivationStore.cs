using IdentityServer.Domain.Identity;

namespace IdentityServer.Application.Identity;

public sealed record TenantAccountId(Guid TenantId, Guid UserId);
public sealed record ValidatedExternalIdentity(Guid TenantId, Guid ProviderId, long ProviderRevision,
    string Issuer, string Subject, string? VerifiedEmail);

public interface IAccountActivationStore
{
    Task<bool> TryCreateInvitationAsync(Invitation invitation, TenantUser pendingAccount, CancellationToken cancellationToken);
    Task<Invitation?> ReadInvitationAsync(Guid tenantId, Guid invitationId, DateTimeOffset now, CancellationToken cancellationToken);
    Task<bool> TryRedeemAsync(Invitation invitation, DateTimeOffset now, string? passwordVerifier,
        ValidatedExternalIdentity? externalIdentity, CancellationToken cancellationToken);
    Task<TenantIdentityProvider?> ReadProviderAsync(Guid tenantId, Guid providerId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TenantIdentityProvider>> ReadEnabledProvidersAsync(Guid tenantId, CancellationToken cancellationToken);
    Task<bool> TrySaveProviderAsync(TenantIdentityProvider provider, long? expectedRevision, CancellationToken cancellationToken);
    Task<TenantUser?> FindExternalAccountAsync(ValidatedExternalIdentity identity, CancellationToken cancellationToken);
    Task<bool> TryLinkAsync(TenantAccountId owner, long credentialVersion, ValidatedExternalIdentity identity, CancellationToken cancellationToken);
}

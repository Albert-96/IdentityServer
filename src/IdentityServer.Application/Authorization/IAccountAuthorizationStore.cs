using IdentityServer.Application.Identity;

namespace IdentityServer.Application.Authorization;

public sealed record AccountGrant(Guid GrantId, Guid ApplicationId, string ClientId, string? DisplayName,
    IReadOnlyList<string> Scopes, bool Revoked);
public sealed record AccountGrantPage(IReadOnlyList<AccountGrant> Grants, Guid? NextCursor);
public sealed record AccountConsent(TenantAccountId Owner, Guid ApplicationId, Guid OperationId, string[] Scopes,
    long? CredentialVersion = null);

public interface IAccountAuthorizationStore
{
    Task<bool> TryRecordConsentAsync(AccountConsent consent, DateTimeOffset now, CancellationToken cancellationToken);
    Task<bool> IsGrantActiveAsync(AccountConsent consent, CancellationToken cancellationToken);
    Task<AccountGrantPage> ReadGrantsAsync(TenantAccountId owner, Guid? cursor, CancellationToken cancellationToken);
    Task<bool> RevokeGrantAsync(TenantAccountId owner, Guid grantId, CancellationToken cancellationToken);
    Task RevokeSessionRefreshAsync(TenantAccountId owner, Guid sessionId, CancellationToken cancellationToken);
    Task<bool> IsRefreshBindingActiveAsync(TenantAccountId owner, Guid grantId, Guid sessionId,
        long credentialVersion, CancellationToken cancellationToken);
}

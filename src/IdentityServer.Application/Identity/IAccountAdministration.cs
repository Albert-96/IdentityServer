using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;

namespace IdentityServer.Application.Identity;

public enum AccountUserCommand { Create, UpdateProfile, Disable, Enable, Unlock, RequirePasswordReset, Delete }
public enum AccountManagementStatus { Completed, Pending, InvalidFields, NotFound, Denied, VersionConflict, Unavailable }
public sealed record AccountUserRequest(Guid RequestId, Guid UserId, AccountUserCommand Command, string? Email = null,
    long? ExpectedVersion = null);
public sealed record AccountManagementResult(AccountManagementStatus Status, AccountDeliveryStatus? Delivery = null, Guid? AuditRecoveryId = null);
public sealed record ProviderConfigurationResult(AccountManagementStatus Status, Guid? ProviderId = null, long? Revision = null,
    Guid? AuditRecoveryId = null);

public interface IAccountAdministration
{
    Task<AccountManagementResult> ManageUserAsync(SharedSession administrator, AccountUserRequest command,
        CancellationToken cancellationToken);
    Task<InvitationResult> InviteAsync(SharedSession administrator, Guid requestId, string? email, CancellationToken cancellationToken);
    Task<ProviderConfigurationResult> ConfigureProviderAsync(SharedSession administrator, TenantIdentityProvider provider, long? expectedRevision,
        CancellationToken cancellationToken);
}

public interface IAccountUserStore
{
    Task<bool> ChangeStateAsync(TenantAccountId owner, long credentialVersion, AccountUserCommand command,
        CancellationToken cancellationToken);
}

public interface IAccountProviderApproval
{
    bool Permits(TenantIdentityProvider provider);
}

using IdentityServer.Application.Identity;
using IdentityServer.Domain.Authorization;

namespace IdentityServer.Application.AdminPermissions;

public sealed class RegistrationPermission(ITenantAccounts accounts, TimeProvider clock)
{
    public Task<bool> CanRegisterAsync(
        Guid tenantId, Guid actorId, SharedSession? session, CancellationToken cancellationToken)
    {
        if (session is null || !session.IsUsable(tenantId, actorId, clock.GetUtcNow()))
        {
            return Task.FromResult(false);
        }

        return accounts.HasRegistrationPermissionAsync(tenantId, actorId, cancellationToken);
    }
}

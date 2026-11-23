using IdentityServer.Domain.Identity;

namespace IdentityServer.Application.Identity;

public interface ITenantAccounts
{
    Task<TenantUser?> FindByNameAsync(Guid tenantId, string normalizedName, CancellationToken cancellationToken);
    Task<TenantUser?> FindByIdAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken);
    Task<bool> HasRegistrationPermissionAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken);
}

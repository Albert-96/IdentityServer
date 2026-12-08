using IdentityServer.Domain.Identity;

namespace IdentityServer.Application.Identity;

public interface ITenantAccounts
{
    Task<TenantUser?> FindByNameAsync(Guid tenantId, string normalizedName, CancellationToken cancellationToken);
    Task<TenantUser?> FindByEmailAsync(Guid tenantId, string normalizedEmail, CancellationToken cancellationToken) =>
        FindByNameAsync(tenantId, normalizedEmail, cancellationToken);
    Task<TenantUser?> FindByIdAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken);
    Task<bool> HasRegistrationPermissionAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken);
    Task<bool> HasClientCredentialPermissionAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(false);
    Task<bool> HasAccountAdministrationPermissionAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(false);
}

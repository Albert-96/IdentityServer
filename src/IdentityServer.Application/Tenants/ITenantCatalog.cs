using IdentityServer.Domain.Tenants;

namespace IdentityServer.Application.Tenants;

public interface ITenantCatalog
{
    Task<TenantRecord?> FindByIdAsync(Guid tenantId, CancellationToken cancellationToken);
    Task<TenantRecord?> FindBySlugAsync(string slug, CancellationToken cancellationToken);
    Task<IReadOnlyList<TenantRecord>> FindActiveByDomainAsync(string domain, CancellationToken cancellationToken);
}

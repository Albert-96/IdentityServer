using IdentityServer.Application.Tenants;
using IdentityServer.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class TenantCatalog(CatalogDbContext database) : ITenantCatalog
{
    public Task<TenantRecord?> FindByIdAsync(Guid tenantId, CancellationToken cancellationToken) =>
        database.Tenants.AsNoTracking().SingleOrDefaultAsync(tenant => tenant.TenantId == tenantId, cancellationToken);

    public Task<TenantRecord?> FindBySlugAsync(string slug, CancellationToken cancellationToken) =>
        database.Tenants.AsNoTracking().SingleOrDefaultAsync(tenant => tenant.Slug == slug, cancellationToken);

    public async Task<IReadOnlyList<TenantRecord>> FindActiveByDomainAsync(string domain, CancellationToken cancellationToken) =>
        await (from mapping in database.EmailDomains.AsNoTracking()
               join tenant in database.Tenants.AsNoTracking() on mapping.TenantId equals tenant.TenantId
               where mapping.Domain == domain && tenant.Status == TenantStatus.Active
               orderby tenant.TenantId
               select tenant).Take(2).ToListAsync(cancellationToken);
}

public sealed class TenantRoute(ITenantCatalog catalog, IConfiguration configuration, TenantBinding binding,
    ITenantAdmissionGate? admission = null, TenantOperationLease? lease = null, ILogger<TenantRoute>? logger = null,
    IServiceProvider? services = null)
{
    public async Task<TenantRecord?> BindActiveAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        TenantRecord? tenant;
        try
        {
            if (lease is not null && !await lease.AcquireAsync(tenantId, exclusive: false, cancellationToken))
            {
                return null;
            }

            tenant = await catalog.FindByIdAsync(tenantId, cancellationToken);
        }
        catch (SqlException)
        {
            logger?.LogWarning("Authoritative tenant admission is unavailable.");
            return null;
        }

        if (tenant is null || tenant.Status != TenantStatus.Active ||
            admission is not null && !await admission.CanAdmitAsync(tenantId, cancellationToken))
        {
            return null;
        }

        var connection = configuration.GetConnectionString(tenant.ConnectionReference)
            ?? throw new InvalidOperationException("The configured tenant storage route is unavailable.");
        binding.Bind(tenant.TenantId, connection);
        if (tenant.AdmissionGeneration != 0)
        {
            try
            {
                var database = services?.GetRequiredService<TenantDbContext>();
                if (database is null || !await database.WriteFences.AsNoTracking().AnyAsync(fence =>
                    !fence.Closed && fence.TenantId == tenantId && fence.Generation == tenant.AdmissionGeneration,
                    cancellationToken))
                {
                    return null;
                }
            }
            catch (SqlException)
            {
                logger?.LogWarning("The authoritative tenant database fence is unavailable.");
                return null;
            }
        }

        return tenant;
    }
}

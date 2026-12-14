using IdentityServer.Domain.Tenants;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Host.U4;

internal sealed class AdministrativeAuditWorker(IServiceScopeFactory scopeFactory,
    ILogger<AdministrativeAuditWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await TickAsync(stoppingToken);
            }
            catch (Exception error) when (error is SqlException or DbUpdateException or TimeoutException)
            {
                logger.LogWarning("Administrative audit delivery will retry after a data dependency error ({ErrorType}).",
                    error.GetType().Name);
            }
        }
    }

    private async Task TickAsync(CancellationToken cancellationToken)
    {
        await using var platformScope = scopeFactory.CreateAsyncScope();
        var catalog = platformScope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        await platformScope.ServiceProvider.GetRequiredService<AdministrativeAuditDelivery>()
            .DeliverBatchAsync(catalog, cancellationToken);
        var tenants = await catalog.Tenants.AsNoTracking().Where(row => row.Status == TenantStatus.Active)
            .OrderBy(row => row.TenantId).Select(row => row.TenantId).ToListAsync(cancellationToken);
        foreach (var tenant in tenants)
        {
            await using var tenantScope = scopeFactory.CreateAsyncScope();
            var services = tenantScope.ServiceProvider;
            if (await services.GetRequiredService<TenantRoute>().BindActiveAsync(tenant, cancellationToken) is not null)
            {
                var database = services.GetRequiredService<TenantDbContext>();
                await services.GetRequiredService<AdministrativeAuditDelivery>()
                    .DeliverBatchAsync(database, cancellationToken);
                var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
                await database.TenantApiReplays.Where(row => row.TenantId == tenant && row.ExpiresAt <= now)
                    .OrderBy(row => row.ExpiresAt).Take(100).ExecuteDeleteAsync(cancellationToken);
            }
        }
    }
}
